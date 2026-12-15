using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Destination d'un paiement choisie par le service demandeur : caisse (espèces) ou compte bancaire (virement, chèque).</summary>
public record DestinationPaiement(ModeOrdrePaiement Mode, int? CaisseId, int? CompteBanqueId, DateOnly? DateSouhaitee, string? Notes);

/// <summary>Ordre divers (hors RH) : bénéficiaire employé, tiers ou nom libre.</summary>
public record OrdreDiversSaisie(string? Beneficiaire, int? EmployeId, int? TierId, string? Rib, decimal Montant, string Motif, string? CompteComptable,
    DestinationPaiement Destination);

public record OrdreDepuisOrigine(int? PretSalarieId, int? BulletinPaieId, int? DemandeEmployeId, decimal? Montant, DestinationPaiement Destination);

public record ExecutionOrdre(DateOnly Date, string? Reference, int? CaisseId, int? CompteBanqueId, string? Notes);

public record ExecutionLot(List<int> Ids, DateOnly Date, string? Reference);

/// <summary>
/// Ordres de paiement : la paie ou les RH transmettent une demande de règlement à une caisse ou à un compte bancaire ;
/// le caissier / trésorier l'exécute (sortie de caisse ou écriture bancaire) ou la rejette. Au paiement, l'origine est mise à jour :
/// avance ou prêt versé, bulletin payé, demande de l'employé traitée.
/// </summary>
public class OrdresPaiementService(ErpDbContext db, Droits droits, SequenceService sequences, CaisseService caisses, BanqueService banques, IHttpContextAccessor http)
{
    string? Login => http.HttpContext?.User?.Identity?.Name;

    public static string Libelle(ModeOrdrePaiement m) => m switch { ModeOrdrePaiement.Especes => "Espèces", ModeOrdrePaiement.Cheque => "Chèque", _ => "Virement" };

    /// <summary>Mode de paiement du salaire de la fiche employé → mode de l'ordre (le mandat passe par la banque).</summary>
    public static ModeOrdrePaiement ModeSalaire(string? mode) => (mode ?? "").Trim().ToLowerInvariant() switch
    {
        "especes" or "espèces" => ModeOrdrePaiement.Especes, "cheque" or "chèque" => ModeOrdrePaiement.Cheque, _ => ModeOrdrePaiement.Virement,
    };

    static bool Actif(StatutOrdrePaiement s) => s is StatutOrdrePaiement.APayer or StatutOrdrePaiement.Paye;

    async Task Destination(OrdrePaiement o, DestinationPaiement d)
    {
        o.Mode = d.Mode; o.DateSouhaitee = d.DateSouhaitee; o.Notes = string.IsNullOrWhiteSpace(d.Notes) ? null : d.Notes.Trim();
        o.CaisseId = null; o.CompteBanqueId = null;
        if (d.Mode == ModeOrdrePaiement.Especes)
        {
            if (!await caisses.Active()) throw new ErreurMetier("Paiement en espèces : le module Caisse est désactivé (Paramétrage › Paramètres généraux).");
            var c = d.CaisseId == null ? null : await db.Caisses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == d.CaisseId && x.Actif);
            o.CaisseId = (c ?? throw new ErreurMetier("Choisissez la caisse qui remettra les espèces.")).Id;
        }
        else
        {
            var b = d.CompteBanqueId == null ? null : await db.ComptesBanque.AsNoTracking().FirstOrDefaultAsync(x => x.Id == d.CompteBanqueId && x.Actif);
            o.CompteBanqueId = (b ?? throw new ErreurMetier(d.Mode == ModeOrdrePaiement.Cheque ? "Choisissez le compte bancaire sur lequel le chèque sera tiré." : "Choisissez le compte bancaire à débiter.")).Id;
        }
    }

    async Task<OrdrePaiement> Enregistrer(OrdrePaiement o)
    {
        o.Montant = Montant.A3(o.Montant);
        if (o.Montant <= 0) throw new ErreurMetier("Le montant de l'ordre de paiement doit être positif.");
        if (string.IsNullOrWhiteSpace(o.Beneficiaire)) throw new ErreurMetier("Indiquez le bénéficiaire.");
        if (string.IsNullOrWhiteSpace(o.Motif)) throw new ErreurMetier("Indiquez le motif du paiement.");
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        o.Numero = await sequences.Suivant("OPA", o.Date);
        o.Statut = StatutOrdrePaiement.APayer; o.Demandeur = Login; o.CreeLe = DateTime.UtcNow;
        db.OrdresPaiement.Add(o);
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return o;
    }

    async Task Doublon(System.Linq.Expressions.Expression<Func<OrdrePaiement, bool>> origine)
    {
        var x = await db.OrdresPaiement.AsNoTracking().Where(origine).Where(o => o.Statut == StatutOrdrePaiement.APayer || o.Statut == StatutOrdrePaiement.Paye)
            .Select(o => new { o.Numero, o.Statut }).FirstOrDefaultAsync();
        if (x != null) throw new ErreurMetier(x.Statut == StatutOrdrePaiement.Paye ? $"Déjà payé (ordre {x.Numero})." : $"L'ordre de paiement {x.Numero} est déjà transmis et attend son paiement.");
    }

    /// <summary>Ordre pour une avance ou un prêt, un bulletin validé ou une demande de l'employé portant un montant.</summary>
    public async Task<OrdrePaiement> DepuisOrigine(OrdreDepuisOrigine s)
    {
        var o = new OrdrePaiement();
        if (s.PretSalarieId is { } pid)
        {
            // L'avance accordée depuis une demande d'employé relève des RH ; sinon de la paie
            if (!await droits.Peut(Modules.Rh, ActionDroit.Modifier)) await droits.Exiger(Modules.RhPaie, ActionDroit.Modifier);
            var p = await db.PretsSalaries.AsNoTracking().Include(x => x.Employe).FirstOrDefaultAsync(x => x.Id == pid) ?? throw new ErreurMetier("Avance ou prêt introuvable.");
            if (p.VerseLe != null) throw new ErreurMetier($"Déjà versé le {p.VerseLe:dd/MM/yyyy}.");
            await Doublon(x => x.PretSalarieId == pid);
            o.Origine = p.Type == TypePret.Pret ? OrigineOrdrePaiement.Pret : OrigineOrdrePaiement.Avance; o.PretSalarieId = pid;
            o.EmployeId = p.EmployeId; o.Beneficiaire = p.Employe!.NomComplet; o.Rib = p.Employe.Rib; o.Montant = p.Montant;
            o.Motif = $"{(p.Type == TypePret.Pret ? "Prêt" : "Avance sur salaire")} — {p.Employe.Matricule}{(string.IsNullOrWhiteSpace(p.Motif) ? "" : " — " + p.Motif)}";
        }
        else if (s.BulletinPaieId is { } bid)
        {
            await droits.Exiger(Modules.RhPaie, ActionDroit.Modifier);
            var b = await db.BulletinsPaie.AsNoTracking().FirstOrDefaultAsync(x => x.Id == bid) ?? throw new ErreurMetier("Bulletin introuvable.");
            if (b.Statut != StatutBulletin.Valide) throw new ErreurMetier($"Bulletin {b.Numero} : seuls les bulletins validés se paient.");
            if (b.Paye) throw new ErreurMetier($"Bulletin {b.Numero} déjà payé.");
            if (b.NetAPayer <= 0) throw new ErreurMetier($"Bulletin {b.Numero} : net à payer nul.");
            await Doublon(x => x.BulletinPaieId == bid);
            o.Origine = OrigineOrdrePaiement.Salaire; o.BulletinPaieId = bid; o.EmployeId = b.EmployeId; o.Beneficiaire = b.NomComplet; o.Rib = b.Rib;
            o.Montant = b.NetAPayer; o.Motif = $"Salaire {b.Mois:00}/{b.Annee} — {b.Matricule} (bulletin {b.Numero})";
        }
        else if (s.DemandeEmployeId is { } did)
        {
            await droits.Exiger(Modules.Rh, ActionDroit.Modifier);
            var d = await db.DemandesEmploye.AsNoTracking().Include(x => x.Employe).FirstOrDefaultAsync(x => x.Id == did) ?? throw new ErreurMetier("Demande introuvable.");
            if (d.Statut is StatutDemandeEmploye.Refusee or StatutDemandeEmploye.Annulee) throw new ErreurMetier("Demande refusée ou retirée : pas de paiement.");
            if (d.PretSalarieId != null) throw new ErreurMetier("Cette demande a donné une avance ou un prêt : transmettez le paiement depuis l'avance.");
            await Doublon(x => x.DemandeEmployeId == did);
            o.Origine = OrigineOrdrePaiement.DemandeEmploye; o.DemandeEmployeId = did; o.EmployeId = d.EmployeId; o.Beneficiaire = d.Employe!.NomComplet;
            o.Rib = d.Employe.Rib; o.Montant = s.Montant ?? d.Montant ?? 0; o.Motif = $"{d.Objet} — demande {d.Numero} ({d.Employe.Matricule})";
        }
        else throw new ErreurMetier("Origine du paiement manquante.");
        if (s.Montant is { } m && o.Origine != OrigineOrdrePaiement.Salaire) o.Montant = m;
        await Destination(o, s.Destination);
        return await Enregistrer(o);
    }

    /// <summary>Ordre divers émis depuis la trésorerie (frais, remboursement, acompte…).</summary>
    public async Task<OrdrePaiement> Divers(OrdreDiversSaisie s)
    {
        await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Creer);
        var o = new OrdrePaiement { Origine = OrigineOrdrePaiement.Autre, Montant = s.Montant, Motif = s.Motif?.Trim() ?? "", Rib = s.Rib, CompteComptable = s.CompteComptable?.Trim() };
        if (s.EmployeId is { } eid)
        {
            var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == eid) ?? throw new ErreurMetier("Employé introuvable.");
            o.EmployeId = eid; o.Beneficiaire = e.NomComplet; o.Rib ??= e.Rib;
        }
        else if (s.TierId is { } tid)
        {
            var t = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == tid) ?? throw new ErreurMetier("Tiers introuvable.");
            o.TierId = tid; o.Beneficiaire = t.RaisonSociale;
        }
        else o.Beneficiaire = s.Beneficiaire?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(o.CompteComptable)) o.CompteComptable = null;
        await Destination(o, s.Destination);
        return await Enregistrer(o);
    }

    async Task<OrdrePaiement> Charger(int id) =>
        await db.OrdresPaiement.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ordre de paiement introuvable.");

    /// <summary>Paiement : sortie de caisse ou écriture bancaire, puis mise à jour de l'origine.</summary>
    public async Task<OrdrePaiement> Payer(int id, ExecutionOrdre s)
    {
        await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Charger(id);
        if (o.Statut != StatutOrdrePaiement.APayer) throw new ErreurMetier($"L'ordre {o.Numero} n'est plus à payer.");
        var reference = string.IsNullOrWhiteSpace(s.Reference) ? null : s.Reference.Trim();
        if (o.Mode == ModeOrdrePaiement.Cheque && reference == null) throw new ErreurMetier("Indiquez le n° du chèque.");
        if (o.Mode == ModeOrdrePaiement.Especes)
        {
            var c = await caisses.Acceder(s.CaisseId ?? o.CaisseId ?? throw new ErreurMetier("Choisissez la caisse."));
            var m = await caisses.DecaisserOrdre(c, o, s.Date, reference);
            o.CaisseId = c.Id; o.MouvementCaisseId = m.Id; reference ??= m.Numero;
        }
        else
        {
            var cb = await db.ComptesBanque.FirstOrDefaultAsync(x => x.Id == (s.CompteBanqueId ?? o.CompteBanqueId) && x.Actif)
                     ?? throw new ErreurMetier("Compte bancaire introuvable ou inactif.");
            if (s.Date < cb.DateOuverture) throw new ErreurMetier($"Date antérieure à l'ouverture du compte ({cb.DateOuverture:dd/MM/yyyy}).");
            var m = banques.Ecrire(cb.Id, s.Date, TypeMouvementBanque.OrdrePaiement, -o.Montant, o.Numero,
                $"{(o.Mode == ModeOrdrePaiement.Cheque ? "Chèque" : "Virement")} — {o.Beneficiaire} — {o.Motif}", reference);
            m.OrdrePaiementId = o.Id;
            await db.SaveChangesAsync();
            o.CompteBanqueId = cb.Id; o.MouvementBanqueId = m.Id;
        }
        o.Statut = StatutOrdrePaiement.Paye; o.PayeLe = s.Date; o.Reference = reference; o.PayePar = Login; o.TraiteA = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(s.Notes)) o.Notes = string.IsNullOrWhiteSpace(o.Notes) ? s.Notes.Trim() : $"{o.Notes}\n{s.Notes.Trim()}";
        await Origine(o, true);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return o;
    }

    /// <summary>Paiement groupé (virements des salaires, remise d'espèces) : chaque ordre est indépendant, les refus sont listés.</summary>
    public async Task<object> PayerLot(ExecutionLot s)
    {
        await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Modifier);
        int n = 0; decimal total = 0; var erreurs = new List<string>();
        foreach (var id in s.Ids.Distinct())
        {
            try { var o = await Payer(id, new ExecutionOrdre(s.Date, s.Reference, null, null, null)); n++; total += o.Montant; }
            catch (ErreurMetier ex) { erreurs.Add(ex.Message); }
            catch (ErreurDroit ex) { erreurs.Add(ex.Message); }
            finally { db.ChangeTracker.Clear(); }
        }
        return new { Payes = n, Total = total, Erreurs = erreurs };
    }

    /// <summary>Met à jour l'origine au paiement (ou à l'annulation du paiement).</summary>
    async Task Origine(OrdrePaiement o, bool paye)
    {
        if (o.PretSalarieId is { } pid && await db.PretsSalaries.FirstOrDefaultAsync(x => x.Id == pid) is { } p)
        { p.VerseLe = paye ? o.PayeLe : null; p.ModeVersement = paye ? Libelle(o.Mode) : null; }
        if (o.BulletinPaieId is { } bid && await db.BulletinsPaie.FirstOrDefaultAsync(x => x.Id == bid) is { } b)
        { b.Paye = paye; b.PayeLe = paye ? o.PayeLe : null; }
        if (o.DemandeEmployeId is { } did && await db.DemandesEmploye.FirstOrDefaultAsync(x => x.Id == did) is { } d && paye && d.Statut is StatutDemandeEmploye.Envoyee or StatutDemandeEmploye.EnCours)
        { d.Statut = StatutDemandeEmploye.Traitee; d.TraitePar ??= Login; d.TraiteLe ??= DateTime.UtcNow; }
        // Avance née d'une demande : l'employé voit le versement dans la réponse
        if (paye && o.PretSalarieId is { } pid2 && await db.DemandesEmploye.FirstOrDefaultAsync(x => x.PretSalarieId == pid2) is { } dp)
            dp.Reponse = $"{dp.Reponse}{(string.IsNullOrWhiteSpace(dp.Reponse) ? "" : "\n")}Versé le {o.PayeLe:dd/MM/yyyy} ({Libelle(o.Mode).ToLowerInvariant()}).".Trim();
    }

    public async Task<OrdrePaiement> Rejeter(int id, string? motif)
    {
        await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Modifier);
        if (string.IsNullOrWhiteSpace(motif)) throw new ErreurMetier("Indiquez le motif du rejet (il est communiqué au service demandeur).");
        var o = await Charger(id);
        if (o.Statut != StatutOrdrePaiement.APayer) throw new ErreurMetier($"L'ordre {o.Numero} n'est plus à payer.");
        o.Statut = StatutOrdrePaiement.Rejete; o.MotifRejet = motif.Trim(); o.TraitePar = Login; o.TraiteA = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return o;
    }

    /// <summary>Retrait de l'ordre par le service demandeur (ou la trésorerie) tant qu'il n'est pas payé.</summary>
    public async Task<OrdrePaiement> Annuler(int id)
    {
        var o = await Charger(id);
        var origine = o.Origine switch
        {
            OrigineOrdrePaiement.Salaire => (Modules.RhPaie, ActionDroit.Modifier),
            OrigineOrdrePaiement.Avance or OrigineOrdrePaiement.Pret => (await droits.Peut(Modules.Rh, ActionDroit.Modifier) ? Modules.Rh : Modules.RhPaie, ActionDroit.Modifier),
            OrigineOrdrePaiement.DemandeEmploye => (Modules.Rh, ActionDroit.Modifier),
            _ => (Modules.OrdresPaiement, ActionDroit.Creer),
        };
        if (!await droits.Peut(origine.Item1, origine.Item2)) await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Supprimer);
        if (o.Statut != StatutOrdrePaiement.APayer) throw new ErreurMetier($"L'ordre {o.Numero} n'est plus à payer : il ne s'annule pas.");
        o.Statut = StatutOrdrePaiement.Annule; o.TraitePar = Login; o.TraiteA = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return o;
    }

    /// <summary>Annulation d'un paiement enregistré à tort : mouvement de caisse retiré (ou contre-passé), écriture bancaire annulée, ordre de nouveau à payer.</summary>
    public async Task<OrdrePaiement> AnnulerPaiement(int id, string? motif)
    {
        await droits.Exiger(Modules.OrdresPaiement, ActionDroit.Supprimer);
        if (string.IsNullOrWhiteSpace(motif)) throw new ErreurMetier("Indiquez le motif de l'annulation du paiement.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var o = await Charger(id);
        if (o.Statut != StatutOrdrePaiement.Paye) throw new ErreurMetier($"L'ordre {o.Numero} n'est pas payé.");
        if (await db.Ecritures.AnyAsync(e => e.CleSource == $"OP:{o.Id}"))
            throw new ErreurMetier("Le paiement est déjà comptabilisé : supprimez ou contre-passez d'abord son écriture comptable.");
        if (o.MouvementCaisseId != null) await caisses.AnnulerPaiement(null, null, o.Numero, ordreId: o.Id);
        if (o.MouvementBanqueId != null) await banques.Annuler(db.MouvementsBanque.Where(m => m.OrdrePaiementId == o.Id), $"paiement de {o.Numero} annulé");
        o.Statut = StatutOrdrePaiement.APayer; o.Notes = $"{o.Notes}\nPaiement du {o.PayeLe:dd/MM/yyyy} annulé par {Login} : {motif.Trim()}".Trim();
        o.PayeLe = null; o.Reference = null; o.MouvementCaisseId = null; o.MouvementBanqueId = null; o.PayePar = null;
        await Origine(o, false);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return o;
    }
}
