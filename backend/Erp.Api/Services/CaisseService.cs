using System.Security.Claims;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record MouvementCaisseSaisie(int CaisseId, DateOnly Date, bool Entree, decimal Montant, string Libelle, string? Reference,
    int? TierId, int? CategorieChargeId);

public record TransfertSaisie(TypeTransfert Type, DateOnly Date, int? CaisseSourceId, int? CaisseCibleId, int? CompteBanqueId,
    decimal Montant, string? Reference, string? Notes);

public record ClotureSaisie(int CaisseId, DateOnly Date, decimal MontantCompte, string? Billetage, string? Notes);

/// <summary>
/// Caisses : accès (titulaire, utilisateurs partagés, administrateurs), mouvements, encaissements et décaissements en espèces
/// liés aux règlements, transferts caisse ↔ banque ↔ caisse, clôtures avec comptage.
/// Un mouvement arrêté par une clôture n'est plus supprimé : il est contre-passé.
/// </summary>
public class CaisseService(ErpDbContext db, SequenceService sequences, IHttpContextAccessor http, BanqueService banques)
{
    ClaimsPrincipal? User => http.HttpContext?.User;
    string? Login => User?.Identity?.Name;
    bool Admin => http.HttpContext == null || User?.IsInRole(nameof(RoleUtilisateur.Admin)) == true;
    int UtilisateurId => int.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var v) ? v : 0;

    public Task<bool> Active() => db.Parametres.AsNoTracking().AnyAsync(p => p.CaisseActive);

    public async Task VerifierActive()
    {
        if (!await Active()) throw new ErreurMetier("Le module Caisse est désactivé (Paramétrage › Paramètres généraux).");
    }

    /// <summary>Caisses accessibles à l'utilisateur courant (null = toutes : administrateur).</summary>
    public async Task<List<int>?> Autorisees()
    {
        if (Admin) return null;
        var id = UtilisateurId;
        return await db.Caisses.AsNoTracking().Where(c => c.ResponsableId == id || c.Utilisateurs.Any(u => u.UtilisateurId == id))
            .Select(c => c.Id).ToListAsync();
    }

    public async Task<IQueryable<Caisse>> Filtrer(IQueryable<Caisse> q)
    {
        var l = await Autorisees();
        return l == null ? q : q.Where(c => l.Contains(c.Id));
    }

    /// <summary>Caisse proposée : celle dont l'utilisateur est titulaire, sinon la première partagée.</summary>
    public async Task<int?> ParDefaut()
    {
        var id = UtilisateurId;
        var q = (await Filtrer(db.Caisses.AsNoTracking())).Where(c => c.Actif);
        return await q.OrderByDescending(c => c.ResponsableId == id).ThenBy(c => c.Code).Select(c => (int?)c.Id).FirstOrDefaultAsync();
    }

    public async Task<Caisse> Acceder(int caisseId)
    {
        var c = await db.Caisses.FirstOrDefaultAsync(x => x.Id == caisseId) ?? throw new ErreurMetier("Caisse introuvable.");
        if (!c.Actif) throw new ErreurMetier($"La caisse {c.Libelle} est inactive.");
        var l = await Autorisees();
        if (l != null && !l.Contains(c.Id)) throw new ErreurDroit($"Vous n'avez pas accès à la caisse {c.Libelle}.");
        return c;
    }

    public async Task<decimal> Solde(int caisseId, DateOnly? auDate = null)
    {
        var c = await db.Caisses.AsNoTracking().FirstAsync(x => x.Id == caisseId);
        var m = await db.MouvementsCaisse.Where(x => x.CaisseId == caisseId && (auDate == null || x.Date <= auDate)).SumAsync(x => (decimal?)x.Montant) ?? 0;
        return c.SoldeOuverture + m;
    }

    public async Task<DateOnly?> DerniereCloture(int caisseId) =>
        await db.CloturesCaisse.Where(c => c.CaisseId == caisseId).MaxAsync(c => (DateOnly?)c.Date);

    async Task<MouvementCaisse> Ajouter(Caisse c, DateOnly date, TypeMouvementCaisse type, decimal montant, string libelle,
        string? reference = null, int? tierId = null, Action<MouvementCaisse>? lien = null, bool controlerSolde = true)
    {
        montant = Montant.A3(montant);
        if (montant == 0) throw new ErreurMetier("Montant nul.");
        if (date < c.DateOuverture) throw new ErreurMetier($"Date antérieure à l'ouverture de la caisse {c.Libelle} ({c.DateOuverture:dd/MM/yyyy}).");
        if (await DerniereCloture(c.Id) is { } clo && date < clo)
            throw new ErreurMetier($"La caisse {c.Libelle} est clôturée au {clo:dd/MM/yyyy} : choisissez une date à partir du {clo:dd/MM/yyyy}.");
        if (controlerSolde && montant < 0 && !c.AutoriserNegatif)
        {
            var solde = await Solde(c.Id);
            if (solde + montant < -0.0005m) throw new ErreurMetier($"Solde insuffisant dans la caisse {c.Libelle} ({solde:0.000}).");
        }
        var m = new MouvementCaisse
        {
            Numero = await sequences.Suivant("MVC", date), CaisseId = c.Id, Date = date, Type = type, Montant = montant,
            Libelle = libelle, Reference = reference, TierId = tierId, Utilisateur = Login
        };
        lien?.Invoke(m);
        db.MouvementsCaisse.Add(m);
        await db.SaveChangesAsync();
        return m;
    }

    /// <summary>Supprime un mouvement non clôturé ; un mouvement clôturé est contre-passé à la date du jour.</summary>
    async Task Retirer(MouvementCaisse m, string motif)
    {
        if (m.ClotureId == null) { db.MouvementsCaisse.Remove(m); await db.SaveChangesAsync(); return; }
        var c = await db.Caisses.FirstAsync(x => x.Id == m.CaisseId);
        var date = DateOnly.FromDateTime(DateTime.Today);
        if (await DerniereCloture(c.Id) is { } clo && date < clo) date = clo;
        await Ajouter(c, date, m.Type, -m.Montant, $"Annulation {m.Numero} — {motif}", m.Reference, m.TierId,
            x => { x.ReglementId = m.ReglementId; x.PaiementFournisseurId = m.PaiementFournisseurId; x.TransfertId = m.TransfertId; x.TicketPosId = m.TicketPosId; x.OrdrePaiementId = m.OrdrePaiementId; }, controlerSolde: m.Montant > 0);
    }

    /// <summary>Différence d'un ticket POS modifié après la clôture de sa session : complément encaissé (+) ou remboursement (−).</summary>
    public async Task<MouvementCaisse> DifferenceTicket(int caisseId, decimal montant, string libelle, string reference, int ticketId)
    {
        await VerifierActive();
        var c = await Acceder(caisseId);
        return await Ajouter(c, DateOnly.FromDateTime(DateTime.Today), montant > 0 ? TypeMouvementCaisse.Encaissement : TypeMouvementCaisse.Sortie, montant,
            libelle, reference, lien: x => x.TicketPosId = ticketId);
    }

    // ------------------------------------------------------------------ Mouvements divers
    public async Task<MouvementCaisse> Saisir(MouvementCaisseSaisie s)
    {
        await VerifierActive();
        if (s.Montant <= 0) throw new ErreurMetier("Le montant doit être positif.");
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Le libellé est obligatoire.");
        var c = await Acceder(s.CaisseId);
        return await Ajouter(c, s.Date, s.Entree ? TypeMouvementCaisse.Entree : TypeMouvementCaisse.Sortie, s.Entree ? s.Montant : -s.Montant,
            s.Libelle.Trim(), s.Reference, s.TierId, x => x.CategorieChargeId = s.CategorieChargeId);
    }

    public async Task SupprimerMouvement(int id)
    {
        var m = await db.MouvementsCaisse.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Mouvement introuvable.");
        await Acceder(m.CaisseId);
        if (m.Type is not (TypeMouvementCaisse.Entree or TypeMouvementCaisse.Sortie))
            throw new ErreurMetier("Ce mouvement vient d'un règlement, d'un paiement ou d'un transfert : supprimez ou annulez l'opération d'origine.");
        if (m.ClotureId != null) throw new ErreurMetier("Mouvement arrêté par une clôture : saisissez une opération inverse.");
        db.MouvementsCaisse.Remove(m);
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Règlements clients et paiements fournisseurs en espèces
    /// <summary>Caisse à mouvementer pour un règlement : null si le module est inactif ou si le mode n'est pas « espèces ».</summary>
    public async Task<Caisse?> PourPaiement(ModePaiement mode, int? caisseId)
    {
        if (!mode.Especes || !await Active()) return null;
        var id = caisseId ?? await ParDefaut() ?? throw new ErreurMetier("Paiement en espèces : aucune caisse ne vous est affectée (Paramétrage › Caisses).");
        return await Acceder(id);
    }

    public Task EncaisserReglement(Caisse c, Reglement r, string client) =>
        Ajouter(c, r.Date, TypeMouvementCaisse.Encaissement, r.Montant, $"Règlement {r.Numero} — {client}", r.Reference, r.TierId, x => x.ReglementId = r.Id);

    public Task EncaisserTicket(Caisse c, TicketPos t, decimal especes) =>
        Ajouter(c, t.Date, TypeMouvementCaisse.Encaissement, especes, $"Ticket {t.Numero} — {t.ClientNom}", null, t.TierId, x => x.TicketPosId = t.Id);

    /// <summary>Fond prélevé à l'ouverture (montant négatif) ou espèces reçues d'une session de POS (positif).</summary>
    public Task MouvementSession(Caisse c, SessionPos s, decimal montant, string libelle) =>
        Ajouter(c, DateOnly.FromDateTime(DateTime.Today), montant > 0 ? TypeMouvementCaisse.TransfertEntrant : TypeMouvementCaisse.TransfertSortant, montant, libelle,
            s.Numero, lien: x => x.SessionPosId = s.Id);

    public Task DecaisserPaiement(Caisse c, PaiementFournisseur p, string fournisseur) =>
        Ajouter(c, p.Date, TypeMouvementCaisse.Decaissement, -p.MontantNet, $"Paiement {p.Numero} — {fournisseur}", p.Reference, p.FournisseurId,
            x => x.PaiementFournisseurId = p.Id);

    /// <summary>Exécution d'un ordre de paiement en espèces : sortie de caisse (solde contrôlé).</summary>
    public Task<MouvementCaisse> DecaisserOrdre(Caisse c, OrdrePaiement o, DateOnly date, string? reference) =>
        Ajouter(c, date, TypeMouvementCaisse.Decaissement, -o.Montant, $"Ordre de paiement {o.Numero} — {o.Beneficiaire}", reference ?? o.Numero, o.TierId,
            x => x.OrdrePaiementId = o.Id);

    /// <summary>Suppression d'un règlement ou d'un paiement : ses mouvements de caisse sont retirés (ou contre-passés si clôturés).</summary>
    public async Task AnnulerPaiement(int? reglementId, int? paiementId, string numero, int? ticketId = null, int? ordreId = null)
    {
        var ms = await db.MouvementsCaisse.Where(m => (reglementId != null && m.ReglementId == reglementId) || (paiementId != null && m.PaiementFournisseurId == paiementId)
                                                      || (ticketId != null && m.TicketPosId == ticketId) || (ordreId != null && m.OrdrePaiementId == ordreId))
            .OrderBy(m => m.Id).ToListAsync();
        if (ms.Count == 0) return;
        if (ms.All(m => m.ClotureId == null)) { db.MouvementsCaisse.RemoveRange(ms); await db.SaveChangesAsync(); return; }
        // Mouvement déjà arrêté par une clôture : contre-passation du solde restant
        var net = ms.Sum(m => m.Montant);
        if (net != 0) await Retirer(new MouvementCaisse
        {
            CaisseId = ms[0].CaisseId, Type = ms[0].Type, Montant = net, Numero = ms[0].Numero, Reference = ms[0].Reference, TierId = ms[0].TierId,
            ReglementId = reglementId, PaiementFournisseurId = paiementId, TicketPosId = ticketId, OrdrePaiementId = ordreId, ClotureId = -1
        }, $"suppression de {numero}");
    }

    // ------------------------------------------------------------------ Transferts
    public async Task<TransfertTresorerie> Transferer(TransfertSaisie s)
    {
        await VerifierActive();
        var montant = Montant.A3(s.Montant);
        if (montant <= 0) throw new ErreurMetier("Le montant doit être positif.");
        Caisse? src = null, cible = null;
        CompteBanque? banque = null;
        switch (s.Type)
        {
            case TypeTransfert.CaisseVersBanque:
                src = await Acceder(s.CaisseSourceId ?? throw new ErreurMetier("Caisse à verser obligatoire."));
                banque = await Compte(s.CompteBanqueId);
                break;
            case TypeTransfert.BanqueVersCaisse:
                banque = await Compte(s.CompteBanqueId);
                cible = await Acceder(s.CaisseCibleId ?? throw new ErreurMetier("Caisse à alimenter obligatoire."));
                break;
            default:
                src = await Acceder(s.CaisseSourceId ?? throw new ErreurMetier("Caisse d'origine obligatoire."));
                cible = await db.Caisses.FirstOrDefaultAsync(c => c.Id == s.CaisseCibleId && c.Actif) ?? throw new ErreurMetier("Caisse de destination introuvable ou inactive.");
                if (src.Id == cible.Id) throw new ErreurMetier("Les deux caisses doivent être différentes.");
                break;
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        var t = new TransfertTresorerie
        {
            Numero = await sequences.Suivant("TRS", s.Date), Date = s.Date, Type = s.Type, CaisseSourceId = src?.Id, CaisseCibleId = cible?.Id,
            CompteBanqueId = banque?.Id, Montant = montant, Reference = s.Reference, Notes = s.Notes, Utilisateur = Login
        };
        db.TransfertsTresorerie.Add(t);
        await db.SaveChangesAsync();
        var libelle = s.Type switch
        {
            TypeTransfert.CaisseVersBanque => $"Versement {t.Numero} → {banque!.Libelle}",
            TypeTransfert.BanqueVersCaisse => $"Retrait {t.Numero} ← {banque!.Libelle}",
            _ => $"Transfert {t.Numero} {src!.Libelle} → {cible!.Libelle}"
        };
        // Écriture sur le compte bancaire : versement (crédit) ou retrait pour alimenter la caisse (débit)
        if (banque != null && s.Type == TypeTransfert.CaisseVersBanque)
            banques.Ecrire(banque.Id, s.Date, TypeMouvementBanque.Versement, montant, t.Numero, $"Versement d'espèces — caisse {src!.Libelle}", s.Reference, transfertId: t.Id);
        else if (banque != null)
            banques.Ecrire(banque.Id, s.Date, TypeMouvementBanque.Retrait, -montant, t.Numero, $"Alimentation de la caisse {cible!.Libelle}", s.Reference, transfertId: t.Id);
        if (src != null) await Ajouter(src, s.Date, TypeMouvementCaisse.TransfertSortant, -montant, libelle, s.Reference, lien: x => x.TransfertId = t.Id);
        if (cible != null) await Ajouter(cible, s.Date, TypeMouvementCaisse.TransfertEntrant, montant, libelle, s.Reference, lien: x => x.TransfertId = t.Id);
        await tx.CommitAsync();
        return t;
    }

    async Task<CompteBanque> Compte(int? id) =>
        await db.ComptesBanque.FirstOrDefaultAsync(c => c.Id == id && c.Actif) ?? throw new ErreurMetier("Compte bancaire de la société obligatoire (Paramétrage › Comptes bancaires).");

    public async Task AnnulerTransfert(int id)
    {
        await VerifierActive();
        var t = await db.TransfertsTresorerie.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Transfert introuvable.");
        if (t.Annule) throw new ErreurMetier("Transfert déjà annulé.");
        if (t.CaisseSourceId != null) await Acceder(t.CaisseSourceId.Value); else await Acceder(t.CaisseCibleId!.Value);
        await using var tx = await db.Database.BeginTransactionAsync();
        // Le retour d'argent dans la caisse d'origine d'abord, pour le contrôle de solde de la caisse de destination
        foreach (var m in (await db.MouvementsCaisse.Where(m => m.TransfertId == id).ToListAsync()).OrderBy(m => m.Montant))
            await Retirer(m, $"annulation du transfert {t.Numero}");
        await banques.Annuler(db.MouvementsBanque.Where(m => m.TransfertId == id), $"transfert {t.Numero} annulé");
        t.Annule = true;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // ------------------------------------------------------------------ Clôtures
    public async Task<ClotureCaisse> Cloturer(ClotureSaisie s)
    {
        await VerifierActive();
        var c = await Acceder(s.CaisseId);
        if (s.MontantCompte < 0) throw new ErreurMetier("Montant compté négatif.");
        if (await DerniereCloture(c.Id) is { } clo && s.Date < clo) throw new ErreurMetier($"Une clôture plus récente existe déjà ({clo:dd/MM/yyyy}).");
        if (s.Date > DateOnly.FromDateTime(DateTime.Today)) throw new ErreurMetier("Clôture dans le futur impossible.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var theorique = await Solde(c.Id, s.Date);
        var cl = new ClotureCaisse
        {
            CaisseId = c.Id, Date = s.Date, SoldeTheorique = theorique, MontantCompte = Montant.A3(s.MontantCompte),
            Ecart = Montant.A3(s.MontantCompte - theorique), Billetage = s.Billetage, Notes = s.Notes, Utilisateur = Login
        };
        if (cl.Ecart != 0)
            await Ajouter(c, s.Date, TypeMouvementCaisse.Ecart, cl.Ecart, cl.Ecart > 0 ? "Excédent constaté à la clôture" : "Manquant constaté à la clôture",
                controlerSolde: false);
        db.CloturesCaisse.Add(cl);
        await db.SaveChangesAsync();
        await db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.ClotureId == null && m.Date <= s.Date)
            .ExecuteUpdateAsync(x => x.SetProperty(m => m.ClotureId, (int?)cl.Id));
        await tx.CommitAsync();
        return cl;
    }
}
