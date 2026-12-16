using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Erp.Api.Services;

public record ImputationSaisie(int FactureId, decimal Montant, decimal MontantRetenue);

public record ReglementSaisie(int TierId, DateOnly Date, int ModePaiementId, decimal Montant, int? TauxRetenueId,
    decimal MontantRetenue, string? NumeroCertificat, string? Reference, int? BanqueId, DateOnly? DateEcheance,
    string? Notes, List<ImputationSaisie>? Imputations, int? CaisseId = null, int? CompteBanqueId = null);

public record EcheanceTraite(int? FactureId, DateOnly DateEcheance, decimal Montant);
public record EmissionTraites(int TierId, string? LieuCreation, int? BanqueId, string? Agence, string? RibTire, string? Notes,
    List<EcheanceTraite> Echeances, DateOnly? DateCreation = null);
public record EncaissementTraites(ReglementSaisie? Retenue, EmissionTraites Emission);
public record TraiteSaisie(decimal Montant, DateOnly DateEcheance, string? LieuCreation, int? BanqueId, string? Agence, string? RibTire,
    string? NomTire, string? AdresseTire, string? Notes);

public class ReglementService(ErpDbContext db, SequenceService sequences, CaisseService caisses, BanqueService banque)
{
    static readonly StatutDocument[] Ouverts = { StatutDocument.Valide, StatutDocument.PayePartiel };

    /// <summary>Ouvre une transaction, sauf si l'appelant en a déjà une (règlement + traites en une fois).</summary>
    async Task<IDbContextTransaction?> Transaction() => db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;

    public async Task<Reglement> Creer(ReglementSaisie s)
    {
        var tx = await Transaction();
        try
        {
            var reg = new Reglement { Numero = await sequences.Suivant("REG", s.Date) };
            await Appliquer(reg, s);
            if (tx != null) await tx.CommitAsync();
            return reg;
        }
        finally { if (tx != null) await tx.DisposeAsync(); }
    }

    /// <summary>
    /// Modification d'un règlement : ses imputations et son encaissement en caisse sont défaits puis refaits avec la saisie
    /// (même numéro). Interdit s'il est remis en banque sur un bordereau ou s'il provient du paiement d'une traite.
    /// </summary>
    public async Task<Reglement> Modifier(int id, ReglementSaisie s)
    {
        var reg = await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Id == id) ?? throw new ErreurMetier("Règlement introuvable.");
        await ControlerModifiable(reg);
        if (await db.Traites.AsNoTracking().FirstOrDefaultAsync(t => t.ReglementId == id) is { } tr)
            throw new ErreurMetier($"Ce règlement constate le paiement de la traite {tr.Numero} : supprimez-le, ou remettez la traite dans un autre statut.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await Defaire(reg);
        await db.SaveChangesAsync();
        await Appliquer(reg, s);
        await tx.CommitAsync();
        return reg;
    }

    public async Task Supprimer(int id)
    {
        var reg = await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Id == id)
                  ?? throw new ErreurMetier("Règlement introuvable.");
        await ControlerModifiable(reg);
        await using var tx = await db.Database.BeginTransactionAsync();
        await Defaire(reg);
        foreach (var t in await db.Traites.Where(t => t.ReglementId == id).ToListAsync())
        {
            t.ReglementId = null;
            t.Statut = StatutTraite.RemiseEncaissement;
        }
        db.Reglements.Remove(reg);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Chèque impayé : la part encaissée des imputations est retirée (les factures redeviennent dues) ; la retenue à la source,
    /// justifiée par son certificat, reste imputée.
    /// </summary>
    public async Task MarquerImpaye(int id, DateOnly date)
    {
        var reg = await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Id == id) ?? throw new ErreurMetier("Règlement introuvable.");
        if (reg.Impaye) return;
        foreach (var i in reg.Imputations.ToList())
        {
            if (i.Montant == 0) continue;
            if (await db.Documents.FindAsync(i.FactureId) is { } f)
            {
                f.MontantRegle -= i.Montant;
                CalculDocument.MajStatutPaiement(f);
            }
            i.Montant = 0;
            if (i.MontantRetenue == 0) { db.Imputations.Remove(i); reg.Imputations.Remove(i); }
        }
        reg.Impaye = true;
        reg.DateImpaye = date;
        await db.SaveChangesAsync();
    }

    /// <summary>Chèque représenté : il est de nouveau imputé sur les factures ouvertes du client, les plus anciennes d'abord.</summary>
    public async Task Representer(int id)
    {
        var reg = await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Id == id) ?? throw new ErreurMetier("Règlement introuvable.");
        if (!reg.Impaye) return;
        var factures = await db.Documents.Where(d => d.TierId == reg.TierId && d.Type == TypeDocument.Facture && Ouverts.Contains(d.Statut))
            .OrderBy(d => d.DateEcheance).ThenBy(d => d.Date).ToListAsync();
        var reste = reg.Montant;
        foreach (var f in factures)
        {
            if (reste <= 0) break;
            var m = Math.Min(reste, f.ResteAPayer);
            if (m <= 0) continue;
            var imp = reg.Imputations.FirstOrDefault(i => i.FactureId == f.Id);
            if (imp == null) reg.Imputations.Add(new Imputation { FactureId = f.Id, Montant = Montant.A3(m), Date = DateOnly.FromDateTime(DateTime.Today) });
            else imp.Montant += Montant.A3(m);
            f.MontantRegle += Montant.A3(m);
            CalculDocument.MajStatutPaiement(f);
            reste -= m;
        }
        reg.Impaye = false;
        reg.DateImpaye = null;
        await db.SaveChangesAsync();
    }

    async Task ControlerModifiable(Reglement reg)
    {
        var b = await db.LignesBordereau.AsNoTracking().Where(l => l.ReglementId == reg.Id)
            .Join(db.Bordereaux.Where(x => x.Statut != StatutBordereau.Annule), l => l.BordereauId, x => x.Id, (l, x) => x.Numero).FirstOrDefaultAsync();
        if (b != null) throw new ErreurMetier($"Règlement {reg.Numero} remis en banque sur le bordereau {b} : annulez d'abord le bordereau.");
    }

    /// <summary>Retire les imputations (les factures redeviennent dues) et l'encaissement en caisse.</summary>
    async Task Defaire(Reglement reg)
    {
        foreach (var i in reg.Imputations)
        {
            var f = await db.Documents.FindAsync(i.FactureId);
            if (f == null) continue;
            f.MontantRegle -= i.Montant + i.MontantRetenue;
            CalculDocument.MajStatutPaiement(f);
        }
        db.Imputations.RemoveRange(reg.Imputations);
        reg.Imputations.Clear();
        await caisses.AnnulerPaiement(reg.Id, null, reg.Numero);
        // Virement reçu : son écriture bancaire est retirée (refaite à la modification), sauf si elle est déjà rapprochée du relevé
        var ecritures = await db.MouvementsBanque.Where(m => m.ReglementId == reg.Id).ToListAsync();
        if (ecritures.Any(m => m.Pointe))
            throw new ErreurMetier($"Le virement du règlement {reg.Numero} est pointé sur le relevé bancaire : dépointez son écriture d'abord (Trésorerie › Banque).");
        db.MouvementsBanque.RemoveRange(ecritures);
    }

    /// <summary>
    /// Virement, versement direct ou prélèvement : encaissé directement sur un compte de la société
    /// (ni espèces → caisse, ni chèque / traite → bordereau de remise, ni carte → terminal).
    /// </summary>
    public static bool Virement(ModePaiement m) => !m.Especes && !m.Cheque && !m.Carte && !m.GenereTraite;

    /// <summary>Renseigne le règlement, l'impute sur les factures (choisies ou les plus anciennes) et encaisse les espèces en caisse.</summary>
    async Task Appliquer(Reglement reg, ReglementSaisie s)
    {
        if (s.Montant < 0 || s.MontantRetenue < 0) throw new ErreurMetier("Montants négatifs interdits.");
        if (s.Montant + s.MontantRetenue <= 0) throw new ErreurMetier("Le règlement est vide.");
        var mode = await db.ModesPaiement.FindAsync(s.ModePaiementId) ?? throw new ErreurMetier("Mode de paiement introuvable.");
        if (mode.NecessiteReference && s.Montant > 0 && string.IsNullOrWhiteSpace(s.Reference))
            throw new ErreurMetier($"La référence est obligatoire pour le mode « {mode.Libelle} ».");
        var caisse = s.Montant > 0 ? await caisses.PourPaiement(mode, s.CaisseId) : null;
        // Virement : compte de la société crédité (obligatoire dès qu'un compte est déclaré) ; la banque du client est la banque émettrice
        CompteBanque? compte = null;
        if (s.Montant > 0 && Virement(mode))
        {
            if (s.CompteBanqueId != null)
            {
                compte = await db.ComptesBanque.AsNoTracking().FirstOrDefaultAsync(c => c.Id == s.CompteBanqueId && c.Actif)
                         ?? throw new ErreurMetier("Compte bancaire introuvable ou inactif.");
                if (s.Date < compte.DateOuverture) throw new ErreurMetier($"Date antérieure à l'ouverture du compte ({compte.DateOuverture:dd/MM/yyyy}).");
            }
            else if (await db.ComptesBanque.AnyAsync(c => c.Actif))
                throw new ErreurMetier($"Choisissez le compte bancaire de la société qui reçoit ce règlement ({mode.Libelle}).");
        }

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

        reg.TierId = s.TierId; reg.Date = s.Date; reg.ModePaiementId = mode.Id; reg.Montant = Montant.A3(s.Montant);
        reg.MontantRetenue = Montant.A3(s.MontantRetenue); reg.TauxRetenueId = s.TauxRetenueId; reg.NumeroCertificat = s.NumeroCertificat;
        reg.Reference = s.Reference; reg.BanqueId = s.BanqueId; reg.CompteBanqueId = compte?.Id; reg.DateEcheance = s.DateEcheance; reg.Notes = s.Notes;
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
        if (reg.Id == 0) db.Reglements.Add(reg);
        await db.SaveChangesAsync();
        var client = await db.Tiers.AsNoTracking().Where(t => t.Id == s.TierId).Select(t => t.RaisonSociale).FirstOrDefaultAsync() ?? "";
        if (caisse != null) await caisses.EncaisserReglement(caisse, reg, client);
        if (compte != null)
        {
            var source = s.BanqueId == null ? null : await db.Banques.AsNoTracking().Where(x => x.Id == s.BanqueId).Select(x => x.Nom).FirstOrDefaultAsync();
            var m = banque.Ecrire(compte.Id, s.Date, TypeMouvementBanque.VirementRecu, reg.Montant, reg.Numero,
                $"{mode.Libelle} {reg.Numero} — {client}" + (source != null ? $" (de {source})" : ""), s.Reference);
            m.ReglementId = reg.Id;
            await db.SaveChangesAsync();
        }
    }

    // ------------------------------------------------------------------ Traites

    /// <summary>
    /// Émission de traites selon un échéancier libre (date et montant de chaque traite, facture couverte).
    /// Le total par facture ne dépasse pas son reste dû diminué des traites déjà en circulation.
    /// </summary>
    public async Task<List<Traite>> EmettreTraites(EmissionTraites e)
    {
        var echeances = e.Echeances.Where(x => x.Montant != 0).ToList();
        if (echeances.Count == 0) throw new ErreurMetier("L'échéancier est vide.");
        if (echeances.Any(x => x.Montant < 0)) throw new ErreurMetier("Montant de traite négatif.");
        var tier = await db.Tiers.Include(t => t.Comptes).AsNoTracking().FirstOrDefaultAsync(t => t.Id == e.TierId) ?? throw new ErreurMetier("Client introuvable.");
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        foreach (var g in echeances.Where(x => x.FactureId != null).GroupBy(x => x.FactureId!.Value))
        {
            var f = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == g.Key && d.TierId == e.TierId && d.Type == TypeDocument.Facture)
                    ?? throw new ErreurMetier("Facture introuvable pour ce client.");
            var enCirculation = await db.Traites.Where(t => t.DocumentId == f.Id && (t.Statut == StatutTraite.Emise || t.Statut == StatutTraite.Acceptee
                    || t.Statut == StatutTraite.RemiseEncaissement)).SumAsync(t => (decimal?)t.Montant) ?? 0;
            var plafond = f.ResteAPayer - enCirculation;
            if (g.Sum(x => x.Montant) > plafond + 0.0005m)
                throw new ErreurMetier($"Traites de {f.Numero} : {g.Sum(x => x.Montant):0.000} pour un reste à couvrir de {plafond:0.000}" +
                                       (enCirculation > 0 ? $" ({enCirculation:0.000} déjà en traites)." : "."));
        }
        if (echeances.Any(x => x.DateEcheance < aujourdhui.AddDays(-365))) throw new ErreurMetier("Date d'échéance invalide.");
        var rib = tier.Comptes.FirstOrDefault(c => c.Principal) ?? tier.Comptes.FirstOrDefault();

        var tx = await Transaction();
        try
        {
            var res = new List<Traite>();
            foreach (var x in echeances.OrderBy(x => x.FactureId).ThenBy(x => x.DateEcheance))
            {
                var t = new Traite
                {
                    Numero = await sequences.Suivant("TRA", e.DateCreation ?? aujourdhui), DocumentId = x.FactureId, TierId = tier.Id, Montant = Montant.A3(x.Montant),
                    DateCreation = e.DateCreation ?? aujourdhui, DateEcheance = x.DateEcheance, LieuCreation = string.IsNullOrWhiteSpace(e.LieuCreation) ? p.TraiteLieuCreation : e.LieuCreation.Trim(),
                    BanqueId = e.BanqueId ?? rib?.BanqueId, Agence = e.Agence ?? rib?.Agence, RibTire = e.RibTire ?? rib?.Rib,
                    NomTire = tier.NomComplet, AdresseTire = tier.AdresseComplete, Notes = e.Notes
                };
                db.Traites.Add(t);
                res.Add(t);
            }
            await db.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return res;
        }
        finally { if (tx != null) await tx.DisposeAsync(); }
    }

    /// <summary>Encaissement par traites depuis l'écran de règlement : retenue à la source (règlement sans encaissement) + échéancier, en une transaction.</summary>
    public async Task<(Reglement? Retenue, List<Traite> Traites)> EncaisserParTraites(ReglementSaisie? retenue, EmissionTraites e)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        Reglement? reg = null;
        if (retenue != null && retenue.MontantRetenue > 0) reg = await Creer(retenue with { Montant = 0 });
        var traites = await EmettreTraites(e);
        await tx.CommitAsync();
        return (reg, traites);
    }

    public async Task ModifierTraite(int id, TraiteSaisie s)
    {
        var t = await db.Traites.FindAsync(id) ?? throw new ErreurMetier("Traite introuvable.");
        if (t.Statut is not (StatutTraite.Emise or StatutTraite.Acceptee or StatutTraite.Impayee))
            throw new ErreurMetier("Traite remise à l'encaissement, payée ou annulée : modification impossible.");
        var montant = Montant.A3(s.Montant);
        if (montant <= 0) throw new ErreurMetier("Montant invalide.");
        if (t.DocumentId != null && montant != t.Montant)
        {
            var f = await db.Documents.AsNoTracking().FirstAsync(d => d.Id == t.DocumentId);
            var autres = await db.Traites.Where(x => x.DocumentId == f.Id && x.Id != t.Id && (x.Statut == StatutTraite.Emise || x.Statut == StatutTraite.Acceptee
                || x.Statut == StatutTraite.RemiseEncaissement)).SumAsync(x => (decimal?)x.Montant) ?? 0;
            if (montant > f.ResteAPayer - autres + 0.0005m) throw new ErreurMetier($"Montant supérieur au reste à couvrir de {f.Numero} ({f.ResteAPayer - autres:0.000}).");
        }
        t.Montant = montant; t.DateEcheance = s.DateEcheance; t.LieuCreation = s.LieuCreation ?? t.LieuCreation; t.BanqueId = s.BanqueId;
        t.Agence = s.Agence; t.RibTire = s.RibTire; t.NomTire = string.IsNullOrWhiteSpace(s.NomTire) ? t.NomTire : s.NomTire.Trim();
        t.AdresseTire = s.AdresseTire; t.Notes = s.Notes;
        await db.SaveChangesAsync();
    }

    /// <summary>Suppression d'une traite : seulement si elle n'est ni payée ni remise sur un bordereau en cours.</summary>
    public async Task SupprimerTraite(int id)
    {
        var t = await db.Traites.FindAsync(id) ?? throw new ErreurMetier("Traite introuvable.");
        if (t.Statut == StatutTraite.Payee || t.ReglementId != null)
            throw new ErreurMetier("Traite payée : supprimez d'abord le règlement qui constate son paiement.");
        var b = await db.LignesBordereau.AsNoTracking().Where(l => l.TraiteId == id)
            .Join(db.Bordereaux.Where(x => x.Statut != StatutBordereau.Annule), l => l.BordereauId, x => x.Id, (l, x) => x.Numero).FirstOrDefaultAsync();
        if (b != null) throw new ErreurMetier($"Traite remise sur le bordereau {b} : annulez d'abord le bordereau.");
        db.Traites.Remove(t);
        await db.SaveChangesAsync();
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
