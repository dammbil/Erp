using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ImputationSaisie(int FactureId, decimal Montant, decimal MontantRetenue);

public record ReglementSaisie(int TierId, DateOnly Date, int ModePaiementId, decimal Montant, int? TauxRetenueId,
    decimal MontantRetenue, string? NumeroCertificat, string? Reference, int? BanqueId, DateOnly? DateEcheance,
    string? Notes, List<ImputationSaisie>? Imputations, int? CaisseId = null);

public class ReglementService(ErpDbContext db, SequenceService sequences, CaisseService caisses)
{
    static readonly StatutDocument[] Ouverts = { StatutDocument.Valide, StatutDocument.PayePartiel };

    public async Task<Reglement> Creer(ReglementSaisie s)
    {
        if (s.Montant < 0 || s.MontantRetenue < 0) throw new ErreurMetier("Montants négatifs interdits.");
        if (s.Montant + s.MontantRetenue <= 0) throw new ErreurMetier("Le règlement est vide.");
        var mode = await db.ModesPaiement.FindAsync(s.ModePaiementId) ?? throw new ErreurMetier("Mode de paiement introuvable.");
        if (mode.NecessiteReference && string.IsNullOrWhiteSpace(s.Reference))
            throw new ErreurMetier($"La référence est obligatoire pour le mode « {mode.Libelle} ».");
        var caisse = s.Montant > 0 ? await caisses.PourPaiement(mode, s.CaisseId) : null;

        var factures = await db.Documents
            .Where(d => d.TierId == s.TierId && d.Type == TypeDocument.Facture && Ouverts.Contains(d.Statut))
            .OrderBy(d => d.DateEcheance).ThenBy(d => d.Date).ToListAsync();

        var imputations = s.Imputations?.Where(i => i.Montant + i.MontantRetenue > 0).ToList() ?? new();
        if (imputations.Count == 0)
        {
            // Répartition automatique : factures les plus anciennes d'abord, retenue imputée en premier.
            decimal enc = s.Montant, ret = s.MontantRetenue;
            foreach (var f in factures)
            {
                if (enc + ret <= 0) break;
                var reste = f.ResteAPayer;
                var r = Math.Min(ret, reste); ret -= r; reste -= r;
                var e = Math.Min(enc, reste); enc -= e;
                if (r + e > 0) imputations.Add(new ImputationSaisie(f.Id, e, r));
            }
        }

        if (imputations.Sum(i => i.Montant) > s.Montant + 0.0005m || imputations.Sum(i => i.MontantRetenue) > s.MontantRetenue + 0.0005m)
            throw new ErreurMetier("Le total imputé dépasse le montant du règlement.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var reg = new Reglement
        {
            Numero = await sequences.Suivant("REG", s.Date),
            TierId = s.TierId, Date = s.Date, ModePaiementId = mode.Id, Montant = Montant.A3(s.Montant),
            MontantRetenue = Montant.A3(s.MontantRetenue), TauxRetenueId = s.TauxRetenueId, NumeroCertificat = s.NumeroCertificat,
            Reference = s.Reference, BanqueId = s.BanqueId, DateEcheance = s.DateEcheance, Notes = s.Notes
        };
        foreach (var i in imputations)
        {
            var f = factures.FirstOrDefault(x => x.Id == i.FactureId)
                    ?? throw new ErreurMetier("Facture non réglable (introuvable, autre client ou déjà soldée).");
            var total = Montant.A3(i.Montant + i.MontantRetenue);
            if (total > f.ResteAPayer + 0.0005m)
                throw new ErreurMetier($"Imputation supérieure au reste à payer de {f.Numero} ({f.ResteAPayer:0.000}).");
            reg.Imputations.Add(new Imputation { FactureId = f.Id, Montant = Montant.A3(i.Montant), MontantRetenue = Montant.A3(i.MontantRetenue), Date = s.Date });
            f.MontantRegle += total;
            CalculDocument.MajStatutPaiement(f);
        }
        db.Reglements.Add(reg);
        await db.SaveChangesAsync();
        if (caisse != null)
            await caisses.EncaisserReglement(caisse, reg, await db.Tiers.AsNoTracking().Where(t => t.Id == s.TierId).Select(t => t.RaisonSociale).FirstOrDefaultAsync() ?? "");
        await tx.CommitAsync();
        return reg;
    }

    public async Task Supprimer(int id)
    {
        var reg = await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Id == id)
                  ?? throw new ErreurMetier("Règlement introuvable.");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var i in reg.Imputations)
        {
            var f = await db.Documents.FindAsync(i.FactureId);
            if (f == null) continue;
            f.MontantRegle -= i.Montant + i.MontantRetenue;
            CalculDocument.MajStatutPaiement(f);
        }
        foreach (var t in await db.Traites.Where(t => t.ReglementId == id).ToListAsync())
        {
            t.ReglementId = null;
            t.Statut = StatutTraite.RemiseEncaissement;
        }
        await caisses.AnnulerPaiement(reg.Id, null, reg.Numero);
        db.Reglements.Remove(reg);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Changement de statut d'une traite ; « Payée » crée le règlement correspondant.</summary>
    public async Task<Traite> ChangerStatutTraite(int id, StatutTraite statut)
    {
        var t = await db.Traites.FindAsync(id) ?? throw new ErreurMetier("Traite introuvable.");
        if (t.Statut == StatutTraite.Payee && statut != StatutTraite.Payee)
            throw new ErreurMetier("Traite déjà payée : supprimez d'abord le règlement associé.");
        if (statut == StatutTraite.Payee && t.Statut != StatutTraite.Payee)
        {
            var mode = await db.ModesPaiement.FirstOrDefaultAsync(m => m.GenereTraite && m.Actif)
                       ?? throw new ErreurMetier("Aucun mode de paiement « traite » actif dans le paramétrage.");
            var imput = new List<ImputationSaisie>();
            if (t.DocumentId != null)
            {
                var f = await db.Documents.FindAsync(t.DocumentId);
                if (f != null && Ouverts.Contains(f.Statut))
                    imput.Add(new ImputationSaisie(f.Id, Math.Min(t.Montant, f.ResteAPayer), 0));
            }
            var reg = await Creer(new ReglementSaisie(t.TierId, DateOnly.FromDateTime(DateTime.Today), mode.Id, t.Montant, null, 0,
                null, t.Numero, t.BanqueId, t.DateEcheance, $"Paiement traite {t.Numero}", imput));
            t.ReglementId = reg.Id;
        }
        t.Statut = statut;
        await db.SaveChangesAsync();
        return t;
    }
}
