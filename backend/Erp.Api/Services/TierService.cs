using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record EncoursTier(decimal Factures, decimal Avoirs, decimal Encours, decimal Plafond, bool Depasse, int FacturesEchues);

public class TierService(ErpDbContext db, SequenceService sequences)
{
    static readonly StatutDocument[] Comptables = { StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye };

    static void SansNavigations(Tier t)
    {
        t.FormeJuridique = null; t.RegimeFiscal = null; t.TauxRetenue = null; t.TauxRetenueAchat = null;
        t.ModePaiement = null; t.ConditionPaiement = null;
        foreach (var c in t.Comptes) c.Banque = null;
    }

    public async Task Valider(Tier t)
    {
        SansNavigations(t);
        var p = await db.Parametres.FirstAsync();
        if (!(t.EstClient || t.EstFournisseur || t.EstProspect))
            throw new ErreurMetier("Cochez au moins un type : client, fournisseur ou prospect.");
        if (string.IsNullOrWhiteSpace(t.RaisonSociale))
            throw new ErreurMetier("La raison sociale / le nom est obligatoire.");
        if (t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal && !string.IsNullOrWhiteSpace(t.MatriculeFiscal))
        {
            if (!Validateurs.MatriculeFiscalValide(t.MatriculeFiscal))
                throw new ErreurMetier("Matricule fiscal invalide. Format attendu : 1234567A/A/M/000.");
            t.MatriculeFiscal = Validateurs.NormaliserMatriculeFiscal(t.MatriculeFiscal);
            if (await db.Tiers.AnyAsync(x => x.Id != t.Id && x.MatriculeFiscal == t.MatriculeFiscal))
                throw new ErreurMetier("Un tiers avec ce matricule fiscal existe déjà.");
        }
        if (t.FormeJuridiqueId != null && !t.EstProspect && t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal
            && string.IsNullOrWhiteSpace(t.MatriculeFiscal))
        {
            var fj = await db.FormesJuridiques.FindAsync(t.FormeJuridiqueId);
            if (fj?.TypePersonne == TypePersonne.Morale)
                throw new ErreurMetier("Le matricule fiscal est obligatoire pour une personne morale.");
        }
        if (t.SoumisRetenue && t.TauxRetenueId == null)
            throw new ErreurMetier("Choisissez le taux de retenue à la source pratiqué par ce client.");
        foreach (var c in t.Comptes)
        {
            c.Rib = (c.Rib ?? "").Replace(" ", "");
            var err = Validateurs.ErreurRib(c.Rib, p.VerifierCleRib);
            if (err != null) throw new ErreurMetier($"RIB {c.Rib} : {err}");
            if (c.Rib.Length == 20)
            {
                c.BanqueId ??= (await db.Banques.FirstOrDefaultAsync(b => b.Code == c.Rib.Substring(0, 2)))?.Id;
                if (string.IsNullOrWhiteSpace(c.Iban)) c.Iban = Validateurs.IbanDepuisRib(c.Rib);
            }
            if (!string.IsNullOrWhiteSpace(c.Iban) && !Validateurs.IbanValide(c.Iban))
                throw new ErreurMetier($"IBAN {c.Iban} invalide.");
        }
    }

    public static string SequenceTier(Tier t) => t.EstClient ? "CLI" : t.EstProspect ? "PRO" : "FRS";

    public async Task<Tier> Creer(Tier t)
    {
        t.Id = 0;
        await Valider(t);
        await using var tx = await db.Database.BeginTransactionAsync();
        t.Code = await sequences.Code(SequenceTier(t), t.Code, c => db.Tiers.AnyAsync(x => x.Code == c));
        db.Tiers.Add(t);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return t;
    }

    public async Task<Tier> Modifier(int id, Tier saisie)
    {
        var t = await db.Tiers.Include(x => x.Contacts).Include(x => x.Comptes).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new ErreurMetier("Tiers introuvable.");
        saisie.Id = id;
        saisie.CreeLe = t.CreeLe;
        saisie.Code = saisie.Code?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(saisie.Code) || await sequences.Mode(SequenceTier(t)) == ModeCodification.Automatique) saisie.Code = t.Code;
        else if (saisie.Code != t.Code && await db.Tiers.AnyAsync(x => x.Code == saisie.Code && x.Id != id)) throw new ErreurMetier($"Le code {saisie.Code} existe déjà.");
        await Valider(saisie);
        db.Entry(t).CurrentValues.SetValues(saisie);

        db.Contacts.RemoveRange(t.Contacts.Where(c => saisie.Contacts.All(s => s.Id != c.Id)));
        foreach (var s in saisie.Contacts)
        {
            s.TierId = id;
            var ex = t.Contacts.FirstOrDefault(c => c.Id == s.Id && s.Id != 0);
            if (ex != null) db.Entry(ex).CurrentValues.SetValues(s); else { s.Id = 0; t.Contacts.Add(s); }
        }
        db.ComptesBancaires.RemoveRange(t.Comptes.Where(c => saisie.Comptes.All(s => s.Id != c.Id)));
        foreach (var s in saisie.Comptes)
        {
            s.TierId = id;
            s.Banque = null;
            var ex = t.Comptes.FirstOrDefault(c => c.Id == s.Id && s.Id != 0);
            if (ex != null) db.Entry(ex).CurrentValues.SetValues(s); else { s.Id = 0; t.Comptes.Add(s); }
        }
        await db.SaveChangesAsync();
        return t;
    }

    public async Task<EncoursTier> Encours(int tierId, decimal plafond)
    {
        var docs = await db.Documents.Where(d => d.TierId == tierId && Comptables.Contains(d.Statut) && d.Type != TypeDocument.Devis)
            .Select(d => new { d.Type, Reste = d.TotalTtc - d.MontantRegle, d.DateEcheance }).ToListAsync();
        var f = docs.Where(d => d.Type == TypeDocument.Facture).Sum(d => d.Reste);
        var a = docs.Where(d => d.Type == TypeDocument.Avoir).Sum(d => d.Reste);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var echues = docs.Count(d => d.Type == TypeDocument.Facture && d.Reste > 0 && d.DateEcheance < today);
        var enc = f - a;
        return new EncoursTier(f, a, enc, plafond, plafond > 0 && enc > plafond, echues);
    }
}
