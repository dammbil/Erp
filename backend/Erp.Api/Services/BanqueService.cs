using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record MouvementBanqueSaisie(int CompteBanqueId, DateOnly Date, bool Credit, decimal Montant, string Libelle, string? Reference);

/// <summary>
/// Écritures des comptes bancaires de la société : versements d'espèces et retraits (transferts caisse ↔ banque),
/// remises de chèques et de traites créditées (bordereaux), crédits et débits divers saisis (frais, virements reçus…).
/// Solde = solde d'ouverture + somme des écritures. Une écriture automatique disparaît avec l'annulation de son origine,
/// sauf si elle est déjà pointée sur le relevé de la banque : elle est alors contre-passée.
/// </summary>
public class BanqueService(ErpDbContext db, SequenceService sequences, IHttpContextAccessor http)
{
    string? Login => http.HttpContext?.User?.Identity?.Name;

    public static string LibelleType(TypeMouvementBanque t) => t switch
    {
        TypeMouvementBanque.Versement => "Versement d'espèces",
        TypeMouvementBanque.Retrait => "Retrait (alimentation de caisse)",
        TypeMouvementBanque.RemiseCheques => "Remise de chèques",
        TypeMouvementBanque.RemiseTraites => "Remise de traites",
        TypeMouvementBanque.Credit => "Crédit divers",
        TypeMouvementBanque.PaiementFournisseur => "Paiement fournisseur",
        TypeMouvementBanque.EncaissementCarte => "Encaissement carte (POS)",
        TypeMouvementBanque.OrdrePaiement => "Ordre de paiement",
        TypeMouvementBanque.VirementRecu => "Virement client reçu",
        _ => "Débit divers",
    };

    public async Task<decimal> Solde(int compteId, DateOnly? au = null)
    {
        var c = await db.ComptesBanque.AsNoTracking().FirstAsync(x => x.Id == compteId);
        return c.SoldeOuverture + (await db.MouvementsBanque.Where(m => m.CompteBanqueId == compteId && (au == null || m.Date <= au))
            .SumAsync(m => (decimal?)m.Montant) ?? 0);
    }

    /// <summary>Écriture automatique (sans SaveChanges : enregistrée avec l'opération d'origine).</summary>
    public MouvementBanque Ecrire(int compteId, DateOnly date, TypeMouvementBanque type, decimal montant, string numero, string libelle,
        string? reference = null, int? transfertId = null, int? bordereauId = null, int? paiementFournisseurId = null, int? sessionPosId = null)
    {
        var m = new MouvementBanque
        {
            CompteBanqueId = compteId, Date = date, Type = type, Montant = Montant.A3(montant), Numero = numero, Libelle = libelle,
            Reference = reference, TransfertId = transfertId, BordereauId = bordereauId, PaiementFournisseurId = paiementFournisseurId, SessionPosId = sessionPosId, Utilisateur = Login
        };
        db.MouvementsBanque.Add(m);
        return m;
    }

    /// <summary>Annulation de l'origine : écritures non pointées supprimées, écritures pointées contre-passées à la date du jour.</summary>
    public async Task Annuler(IQueryable<MouvementBanque> ecritures, string motif)
    {
        foreach (var m in await ecritures.ToListAsync())
        {
            if (!m.Pointe) { db.MouvementsBanque.Remove(m); continue; }
            Ecrire(m.CompteBanqueId, DateOnly.FromDateTime(DateTime.Today), m.Type, -m.Montant, m.Numero, $"Annulation — {motif}", m.Reference,
                m.TransfertId, m.BordereauId, m.PaiementFournisseurId, m.SessionPosId);
        }
    }

    public async Task<MouvementBanque> Saisir(MouvementBanqueSaisie s)
    {
        var c = await db.ComptesBanque.FirstOrDefaultAsync(x => x.Id == s.CompteBanqueId && x.Actif) ?? throw new ErreurMetier("Compte bancaire introuvable ou inactif.");
        var montant = Montant.A3(s.Montant);
        if (montant <= 0) throw new ErreurMetier("Le montant doit être positif.");
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Libellé obligatoire.");
        if (s.Date < c.DateOuverture) throw new ErreurMetier($"Date antérieure à l'ouverture du compte ({c.DateOuverture:dd/MM/yyyy}).");
        await using var tx = await db.Database.BeginTransactionAsync();
        var m = Ecrire(c.Id, s.Date, s.Credit ? TypeMouvementBanque.Credit : TypeMouvementBanque.Debit, s.Credit ? montant : -montant,
            await sequences.Suivant("MVB", s.Date), s.Libelle.Trim(), s.Reference);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return m;
    }

    public async Task Supprimer(int id)
    {
        var m = await db.MouvementsBanque.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Écriture introuvable.");
        if (m.Type is not (TypeMouvementBanque.Credit or TypeMouvementBanque.Debit))
            throw new ErreurMetier("Écriture automatique : annulez son origine (transfert de caisse, bordereau ou paiement fournisseur).");
        if (m.Pointe) throw new ErreurMetier("Écriture pointée sur le relevé : dépointez-la d'abord.");
        db.MouvementsBanque.Remove(m);
        await db.SaveChangesAsync();
    }

    public async Task Pointer(int id, bool pointe)
    {
        var m = await db.MouvementsBanque.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Écriture introuvable.");
        m.Pointe = pointe;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Rattrapage au démarrage : écritures des transferts caisse ↔ banque et des bordereaux crédités enregistrés
    /// avant l'existence des écritures bancaires.
    /// </summary>
    public static async Task Rattraper(ErpDbContext db)
    {
        var transferts = await db.TransfertsTresorerie.AsNoTracking()
            .Where(t => t.CompteBanqueId != null && !t.Annule && t.Type != TypeTransfert.CaisseVersCaisse
                        && !db.MouvementsBanque.Any(m => m.TransfertId == t.Id))
            .Select(t => new { t.Id, t.Numero, t.Date, t.Type, t.Montant, t.Reference, t.CompteBanqueId, t.Utilisateur,
                Caisse = t.Type == TypeTransfert.CaisseVersBanque ? t.CaisseSource!.Libelle : t.CaisseCible!.Libelle })
            .ToListAsync();
        foreach (var t in transferts)
            db.MouvementsBanque.Add(new MouvementBanque
            {
                CompteBanqueId = t.CompteBanqueId!.Value, Date = t.Date, Numero = t.Numero, Reference = t.Reference, TransfertId = t.Id, Utilisateur = t.Utilisateur,
                Type = t.Type == TypeTransfert.CaisseVersBanque ? TypeMouvementBanque.Versement : TypeMouvementBanque.Retrait,
                Montant = t.Type == TypeTransfert.CaisseVersBanque ? t.Montant : -t.Montant,
                Libelle = t.Type == TypeTransfert.CaisseVersBanque ? $"Versement d'espèces — caisse {t.Caisse}" : $"Alimentation de la caisse {t.Caisse}",
            });
        // Bordereaux crédités avant le suivi des impayés : toutes leurs lignes ont été créditées
        foreach (var b in await db.Bordereaux.Include(x => x.Lignes).Where(b => b.Statut == StatutBordereau.Credite && b.MontantCredite == 0 && b.Total > 0
                     && !b.Lignes.Any(l => l.Etat != EtatRemise.Remis)).ToListAsync())
        {
            b.MontantCredite = b.Total;
            foreach (var l in b.Lignes) l.Etat = EtatRemise.Credite;
        }
        await db.SaveChangesAsync();
        var bordereaux = await db.Bordereaux.AsNoTracking()
            .Where(b => b.Statut == StatutBordereau.Credite && b.MontantCredite > 0 && !db.MouvementsBanque.Any(m => m.BordereauId == b.Id))
            .ToListAsync();
        foreach (var b in bordereaux)
            db.MouvementsBanque.Add(new MouvementBanque
            {
                CompteBanqueId = b.CompteBanqueId, Date = b.DateCredit ?? b.Date, Numero = b.Numero, BordereauId = b.Id, Utilisateur = b.Utilisateur,
                Type = b.Type == TypeBordereau.Cheques ? TypeMouvementBanque.RemiseCheques : TypeMouvementBanque.RemiseTraites, Montant = b.MontantCredite,
                Libelle = LibelleBordereau(b),
            });
        if (transferts.Count + bordereaux.Count > 0) await db.SaveChangesAsync();
        // Comptes créés avant la date d'ouverture : ramenée à la première écriture
        foreach (var c in await db.ComptesBanque.Where(c => db.MouvementsBanque.Any(m => m.CompteBanqueId == c.Id && m.Date < c.DateOuverture)).ToListAsync())
            c.DateOuverture = await db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id).MinAsync(m => m.Date);
        await db.SaveChangesAsync();
    }

    public static string LibelleBordereau(BordereauRemise b) =>
        $"Remise de {b.Nombre} {(b.Type == TypeBordereau.Cheques ? "chèque(s)" : "traite(s)")} — bordereau {b.Numero}";
}
