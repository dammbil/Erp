using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <param name="PaiementTicketIds">Chèques encaissés au point de vente (sessions réceptionnées).</param>
public record BordereauSaisie(TypeBordereau Type, DateOnly Date, int CompteBanqueId, List<int> Ids, string? Notes, List<int>? PaiementTicketIds = null);
/// <param name="Credites">Lignes créditées par la banque (null : toutes) ; les autres deviennent impayées.</param>
public record CreditSaisie(DateOnly? Date, List<int>? Credites = null, string? MotifImpaye = null);
public record RemiseSaisie(DateOnly? Date);
public record SuiteImpaye(DateOnly? Date, string? Note);

/// <summary>
/// Bordereaux de remise en banque des chèques clients et des traites à l'encaissement.
/// Un chèque ou une traite ne figure que sur un bordereau non annulé ; une traite remise passe « remise à l'encaissement »,
/// puis « payée » (avec son règlement) quand le bordereau est crédité.
/// </summary>
[ApiController]
[Route("api/bordereaux")]
[ModuleDynamique]
public class BordereauxController(ErpDbContext db, Droits droits, SequenceService sequences, ReglementService reglements, AccesDepots acces, BanqueService banque) : ControllerBase
{
    static string ModuleDe(TypeBordereau t) => t == TypeBordereau.Cheques ? Modules.BordereauxCheques : Modules.BordereauxTraites;

    async Task Verifier(TypeBordereau t, ActionDroit a)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (t == TypeBordereau.Cheques ? !p.BordereauChequesActive : !p.BordereauTraitesActive)
            throw new ErreurMetier($"Les bordereaux de {(t == TypeBordereau.Cheques ? "chèques" : "traites")} sont désactivés (Administration › Modules).");
        await droits.Exiger(ModuleDe(t), a);
    }

    /// <summary>Éléments en cours sur un bordereau : non annulé, ligne remise ou créditée, ou impayé pas encore représenté.</summary>
    IQueryable<int> Remis(TypeBordereau t) => db.LignesBordereau
        .Where(l => l.Etat != EtatRemise.Represente && db.Bordereaux.Any(b => b.Id == l.BordereauId && b.Statut != StatutBordereau.Annule))
        .Select(l => (t == TypeBordereau.Cheques ? l.ReglementId : l.TraiteId) ?? 0);

    [HttpGet]
    public async Task<object> Liste(TypeBordereau type, DateOnly? du, DateOnly? au, StatutBordereau? statut)
    {
        await Verifier(type, ActionDroit.Lire);
        return await db.Bordereaux.AsNoTracking()
            .Where(b => b.Type == type && (du == null || b.Date >= du) && (au == null || b.Date <= au) && (statut == null || b.Statut == statut))
            .OrderByDescending(b => b.Date).ThenByDescending(b => b.Id).Take(500)
            .Select(b => new { b.Id, b.Numero, b.Date, b.Statut, b.DateCredit, b.DateRemise, b.Total, b.MontantCredite, b.Nombre, b.Utilisateur, Compte = b.CompteBanque!.Libelle,
                Impayes = b.Lignes.Count(l => l.Etat == EtatRemise.Impaye || l.Etat == EtatRemise.Represente || l.Etat == EtatRemise.Regularise) })
            .ToListAsync();
    }

    /// <summary>Chèques (règlements par chèque) ou traites (émises / acceptées) pas encore remis.</summary>
    [HttpGet("disponibles")]
    public async Task<object> Disponibles(TypeBordereau type, DateOnly? echeanceAu)
    {
        await Verifier(type, ActionDroit.Lire);
        var remis = Remis(type);
        if (type == TypeBordereau.Cheques)
        {
            var regs = await db.Reglements.AsNoTracking()
                .Where(r => r.ModePaiement!.Cheque && r.Montant > 0 && !remis.Contains(r.Id) && (echeanceAu == null || (r.DateEcheance ?? r.Date) <= echeanceAu))
                .OrderBy(r => r.DateEcheance ?? r.Date).ThenBy(r => r.Id)
                .Select(r => new { Source = "reglement", r.Id, Numero = r.Reference ?? r.Numero, Piece = r.Numero, Tireur = r.Tier!.RaisonSociale, Banque = r.Banque == null ? null : r.Banque.Nom,
                    r.Date, DateEcheance = r.DateEcheance ?? r.Date, r.Montant })
                .ToListAsync();
            // Chèques du point de vente : sessions réceptionnées, chèque pointé reçu
            var posRemis = db.LignesBordereau.Where(l => l.PaiementTicketId != null && l.Etat != EtatRemise.Represente && db.Bordereaux.Any(b => b.Id == l.BordereauId && b.Statut != StatutBordereau.Annule))
                .Select(l => l.PaiementTicketId!.Value);
            var pos = await db.PaiementsTicket.AsNoTracking()
                .Where(x => x.ModePaiement!.Cheque && x.Recu == true && !posRemis.Contains(x.Id))
                .Select(x => new { x, Ticket = db.TicketsPos.Where(t => t.Id == x.TicketId).Select(t => new { t.Numero, t.Date, t.ClientNom }).First() })
                .Where(y => echeanceAu == null || (y.x.DateEcheance ?? y.Ticket.Date) <= echeanceAu)
                .Select(y => new { Source = "pos", y.x.Id, Numero = y.x.Reference ?? "", Piece = y.Ticket.Numero, Tireur = y.x.Tireur ?? y.Ticket.ClientNom,
                    Banque = y.x.Banque == null ? null : y.x.Banque.Nom, y.Ticket.Date, DateEcheance = y.x.DateEcheance ?? y.Ticket.Date, y.x.Montant })
                .ToListAsync();
            return regs.Concat(pos).OrderBy(x => x.DateEcheance);
        }
        return await db.Traites.AsNoTracking()
            .Where(t => (t.Statut == StatutTraite.Emise || t.Statut == StatutTraite.Acceptee) && !remis.Contains(t.Id) && (echeanceAu == null || t.DateEcheance <= echeanceAu))
            .OrderBy(t => t.DateEcheance).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.Numero, Piece = t.Numero, Tireur = t.NomTire, Banque = t.Banque == null ? null : t.Banque.Nom, Date = t.DateCreation, t.DateEcheance, t.Montant, t.Statut })
            .ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var b = await db.Bordereaux.AsNoTracking().Include(x => x.Lignes).Include(x => x.CompteBanque).ThenInclude(c => c!.Banque).FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        await Verifier(b.Type, ActionDroit.Lire);
        return new
        {
            b.Id, b.Numero, b.Type, b.Date, b.Statut, b.DateCredit, b.DateRemise, b.Total, b.MontantCredite, b.Nombre, b.Notes, b.Utilisateur,
            Compte = new { b.CompteBanque!.Libelle, b.CompteBanque.Rib, b.CompteBanque.Iban, b.CompteBanque.Agence, Banque = b.CompteBanque.Banque?.Nom },
            Lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.Id, l.Numero, l.Tireur, l.Banque, l.Rib, l.DateEcheance, l.Montant, l.ReglementId, l.TraiteId, l.PaiementTicketId,
                l.Etat, l.DateImpaye, l.MotifImpaye, l.DateSuite, l.NoteSuite })
        };
    }

    [HttpPost]
    public async Task<object> Creer(BordereauSaisie s)
    {
        await Verifier(s.Type, ActionDroit.Creer);
        var ids = s.Ids.Distinct().ToList();
        var posIds = (s.PaiementTicketIds ?? new()).Distinct().ToList();
        if (ids.Count == 0 && posIds.Count == 0) throw new ErreurMetier(s.Type == TypeBordereau.Cheques ? "Sélectionnez les chèques à remettre." : "Sélectionnez les traites à remettre.");
        if (!await db.ComptesBanque.AnyAsync(c => c.Id == s.CompteBanqueId && c.Actif))
            throw new ErreurMetier("Compte bancaire de la société obligatoire (Paramétrage › Comptes bancaires).");
        var remis = await Remis(s.Type).Where(x => ids.Contains(x)).ToListAsync();
        if (remis.Count > 0) throw new ErreurMetier("Certains éléments figurent déjà sur un bordereau.");
        var b = new BordereauRemise { Type = s.Type, Date = s.Date, CompteBanqueId = s.CompteBanqueId, Notes = s.Notes, Utilisateur = acces.Login, Statut = StatutBordereau.Prepare };
        var ordre = 0;
        if (s.Type == TypeBordereau.Cheques)
        {
            var regs = await db.Reglements.Include(r => r.Tier).Include(r => r.Banque).Include(r => r.ModePaiement)
                .Where(r => ids.Contains(r.Id)).OrderBy(r => r.DateEcheance ?? r.Date).ThenBy(r => r.Id).ToListAsync();
            if (regs.Count != ids.Count || regs.Any(r => !r.ModePaiement!.Cheque)) throw new ErreurMetier("Seuls les règlements par chèque se remettent sur ce bordereau.");
            foreach (var r in regs)
                b.Lignes.Add(new LigneBordereau
                {
                    Ordre = ++ordre, ReglementId = r.Id, Numero = r.Reference ?? r.Numero, Tireur = r.Tier?.RaisonSociale ?? "",
                    Banque = r.Banque?.Nom, DateEcheance = r.DateEcheance ?? r.Date, Montant = r.Montant
                });
            if (posIds.Count > 0)
            {
                var dejaPos = await db.LignesBordereau.AnyAsync(l => l.PaiementTicketId != null && posIds.Contains(l.PaiementTicketId.Value) && l.Etat != EtatRemise.Represente
                                                                    && db.Bordereaux.Any(x => x.Id == l.BordereauId && x.Statut != StatutBordereau.Annule));
                if (dejaPos) throw new ErreurMetier("Certains chèques figurent déjà sur un bordereau.");
                var pays = await db.PaiementsTicket.Include(x => x.ModePaiement).Include(x => x.Banque).Where(x => posIds.Contains(x.Id)).ToListAsync();
                if (pays.Count != posIds.Count || pays.Any(x => !x.ModePaiement!.Cheque || x.Recu != true))
                    throw new ErreurMetier("Seuls les chèques du point de vente réceptionnés avec leur session se remettent.");
                var tickets = await db.TicketsPos.AsNoTracking().Where(t => pays.Select(x => x.TicketId).Contains(t.Id)).ToDictionaryAsync(t => t.Id);
                foreach (var x in pays)
                    b.Lignes.Add(new LigneBordereau
                    {
                        Ordre = ++ordre, PaiementTicketId = x.Id, Numero = x.Reference ?? "", Tireur = x.Tireur ?? tickets[x.TicketId].ClientNom,
                        Banque = x.Banque?.Nom, DateEcheance = x.DateEcheance ?? tickets[x.TicketId].Date, Montant = x.Montant
                    });
            }
        }
        else
        {
            var traites = await db.Traites.Include(t => t.Banque).Where(t => ids.Contains(t.Id)).OrderBy(t => t.DateEcheance).ThenBy(t => t.Id).ToListAsync();
            if (traites.Count != ids.Count || traites.Any(t => t.Statut is not (StatutTraite.Emise or StatutTraite.Acceptee)))
                throw new ErreurMetier("Seules les traites émises ou acceptées se remettent à l'encaissement.");
            foreach (var t in traites)
            {
                b.Lignes.Add(new LigneBordereau
                {
                    Ordre = ++ordre, TraiteId = t.Id, Numero = t.Numero, Tireur = t.NomTire, Banque = t.Banque?.Nom, Rib = t.RibTire,
                    DateEcheance = t.DateEcheance, Montant = t.Montant, StatutAvant = t.Statut
                });
                t.Statut = StatutTraite.RemiseEncaissement;
            }
        }
        b.Total = b.Lignes.Sum(l => l.Montant);
        b.Nombre = b.Lignes.Count;
        await using var tx = await db.Database.BeginTransactionAsync();
        b.Numero = await sequences.Suivant(s.Type == TypeBordereau.Cheques ? "BRQ" : "BRT", s.Date);
        db.Bordereaux.Add(b);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { b.Id, b.Numero, b.Total, b.Nombre };
    }

    /// <summary>Dépôt en banque d'un bordereau préparé : il ne se modifie ni ne se supprime plus (annulation possible tant qu'il n'est pas crédité).</summary>
    [HttpPost("{id:int}/remettre")]
    public async Task<object> Remettre(int id, RemiseSaisie s)
    {
        var b = await db.Bordereaux.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Modifier);
        if (b.Statut != StatutBordereau.Prepare) throw new ErreurMetier("Seul un bordereau préparé peut être remis en banque.");
        b.Statut = StatutBordereau.Remis;
        b.DateRemise = s.Date ?? DateOnly.FromDateTime(DateTime.Today);
        await db.SaveChangesAsync();
        return new { b.Id, b.Statut, b.DateRemise };
    }

    /// <summary>Suppression d'un bordereau non crédité (préparé, remis ou annulé) : les chèques et traites redeviennent disponibles.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var b = await db.Bordereaux.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Supprimer);
        if (b.Statut == StatutBordereau.Credite) throw new ErreurMetier("Un bordereau crédité ne se supprime pas : ses impayés se gèrent dans le suivi des impayés.");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var l in b.Lignes.Where(l => l.TraiteId != null))
            if (await db.Traites.FindAsync(l.TraiteId) is { Statut: StatutTraite.RemiseEncaissement } t) t.Statut = l.StatutAvant ?? StatutTraite.Acceptee;
        // Numéro rendu s'il s'agit du dernier bordereau de la série (numérotation continue)
        await sequences.Liberer(b.Type == TypeBordereau.Cheques ? "BRQ" : "BRT", b.Numero, b.Date);
        db.Bordereaux.Remove(b);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return NoContent();
    }

    /// <summary>
    /// Crédit du bordereau : les lignes cochées sont créditées (traites payées, règlement créé), les autres sont impayées
    /// (chèque : factures de nouveau dues ; traite : impayée). Le compte bancaire n'est crédité que du montant effectivement reçu.
    /// </summary>
    [HttpPost("{id:int}/crediter")]
    public async Task<object> Crediter(int id, CreditSaisie s)
    {
        var b = await db.Bordereaux.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Modifier);
        if (b.Statut != StatutBordereau.Remis) throw new ErreurMetier("Seul un bordereau remis en banque peut être crédité.");
        var date = s.Date ?? DateOnly.FromDateTime(DateTime.Today);
        var credites = s.Credites?.ToHashSet();
        if (credites != null && credites.Any(i => b.Lignes.All(l => l.Id != i))) throw new ErreurMetier("Ligne inconnue sur ce bordereau.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var payees = 0; var impayes = 0;
        foreach (var l in b.Lignes.OrderBy(l => l.Ordre))
        {
            if (credites == null || credites.Contains(l.Id))
            {
                l.Etat = EtatRemise.Credite;
                if (l.TraiteId != null && (await db.Traites.AsNoTracking().FirstAsync(x => x.Id == l.TraiteId)).Statut == StatutTraite.RemiseEncaissement)
                {
                    await reglements.ChangerStatutTraite(l.TraiteId.Value, StatutTraite.Payee);
                    payees++;
                }
                continue;
            }
            l.Etat = EtatRemise.Impaye; l.DateImpaye = date; l.MotifImpaye = string.IsNullOrWhiteSpace(s.MotifImpaye) ? null : s.MotifImpaye.Trim();
            if (l.ReglementId != null) await reglements.MarquerImpaye(l.ReglementId.Value, date);
            if (l.TraiteId != null && (await db.Traites.AsNoTracking().FirstAsync(x => x.Id == l.TraiteId)).Statut == StatutTraite.RemiseEncaissement)
                await reglements.ChangerStatutTraite(l.TraiteId.Value, StatutTraite.Impayee);
            impayes++;
        }
        b.Statut = StatutBordereau.Credite;
        b.DateCredit = date;
        b.MontantCredite = b.Lignes.Where(l => l.Etat == EtatRemise.Credite).Sum(l => l.Montant);
        // Encaissement sur le compte bancaire de remise : montant effectivement crédité
        if (b.MontantCredite > 0)
            banque.Ecrire(b.CompteBanqueId, date, b.Type == TypeBordereau.Cheques ? TypeMouvementBanque.RemiseCheques : TypeMouvementBanque.RemiseTraites,
                b.MontantCredite, b.Numero, BanqueService.LibelleBordereau(b) + (impayes > 0 ? $" ({impayes} impayé(s) exclu(s))" : ""), bordereauId: b.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { b.Id, b.Statut, payees, impayes, b.MontantCredite };
    }

    /// <summary>Suivi des impayés : chèques ou traites revenus impayés, représentés ou régularisés.</summary>
    [HttpGet("impayes")]
    public async Task<object> Impayes(TypeBordereau type, EtatRemise? etat, string? q)
    {
        await Verifier(type, ActionDroit.Lire);
        var r = db.LignesBordereau.AsNoTracking().Where(l => (l.Etat == EtatRemise.Impaye || l.Etat == EtatRemise.Represente || l.Etat == EtatRemise.Regularise)
            && db.Bordereaux.Any(b => b.Id == l.BordereauId && b.Type == type));
        if (etat != null) r = r.Where(l => l.Etat == etat);
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); r = r.Where(l => l.Numero.ToLower().Contains(t) || l.Tireur.ToLower().Contains(t)); }
        var lignes = await r.OrderByDescending(l => l.DateImpaye).ThenByDescending(l => l.Id).Take(500)
            .Select(l => new
            {
                l.Id, l.Numero, l.Tireur, l.Banque, l.DateEcheance, l.Montant, l.Etat, l.DateImpaye, l.MotifImpaye, l.DateSuite, l.NoteSuite,
                l.ReglementId, l.TraiteId, l.PaiementTicketId, l.BordereauId,
                Bordereau = db.Bordereaux.Where(b => b.Id == l.BordereauId).Select(b => b.Numero).First(),
                TierId = l.ReglementId != null ? db.Reglements.Where(x => x.Id == l.ReglementId).Select(x => (int?)x.TierId).First()
                    : l.TraiteId != null ? db.Traites.Where(x => x.Id == l.TraiteId).Select(x => (int?)x.TierId).First() : null,
                Reglement = l.ReglementId != null ? db.Reglements.Where(x => x.Id == l.ReglementId).Select(x => x.Numero).First() : null,
            }).ToListAsync();
        var enCours = lignes.Where(l => l.Etat == EtatRemise.Impaye).ToList();
        return new { lignes, EnCours = new { Nombre = enCours.Count, Montant = enCours.Sum(l => l.Montant) } };
    }

    async Task<(LigneBordereau Ligne, BordereauRemise Bordereau)> LigneImpayee(int id)
    {
        var l = await db.LignesBordereau.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ligne introuvable.");
        var b = await db.Bordereaux.AsNoTracking().FirstAsync(x => x.Id == l.BordereauId);
        await Verifier(b.Type, ActionDroit.Modifier);
        if (l.Etat != EtatRemise.Impaye) throw new ErreurMetier("Cet élément n'est pas (ou plus) impayé.");
        return (l, b);
    }

    /// <summary>Représentation d'un impayé : il redevient disponible pour un nouveau bordereau (chèque de nouveau imputé sur les factures du client).</summary>
    [HttpPost("lignes/{id:int}/representer")]
    public async Task<object> Representer(int id, SuiteImpaye s)
    {
        var (l, _) = await LigneImpayee(id);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (l.ReglementId != null) await reglements.Representer(l.ReglementId.Value);
        if (l.TraiteId != null && await db.Traites.FindAsync(l.TraiteId) is { Statut: StatutTraite.Impayee } t)
            t.Statut = l.StatutAvant is StatutTraite.Emise ? StatutTraite.Emise : StatutTraite.Acceptee;
        l.Etat = EtatRemise.Represente; l.DateSuite = s.Date ?? DateOnly.FromDateTime(DateTime.Today); l.NoteSuite = string.IsNullOrWhiteSpace(s.Note) ? null : s.Note.Trim();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { l.Id, l.Etat };
    }

    /// <summary>Régularisation d'un impayé (payé autrement, abandonné, contentieux clos) : il sort du suivi ; les factures restent dues tant qu'un autre règlement ne les solde pas.</summary>
    [HttpPost("lignes/{id:int}/regulariser")]
    public async Task<object> Regulariser(int id, SuiteImpaye s)
    {
        var (l, _) = await LigneImpayee(id);
        l.Etat = EtatRemise.Regularise; l.DateSuite = s.Date ?? DateOnly.FromDateTime(DateTime.Today); l.NoteSuite = string.IsNullOrWhiteSpace(s.Note) ? null : s.Note.Trim();
        await db.SaveChangesAsync();
        return new { l.Id, l.Etat };
    }

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id)
    {
        var b = await db.Bordereaux.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Modifier);
        if (b.Statut is not (StatutBordereau.Remis or StatutBordereau.Prepare)) throw new ErreurMetier("Un bordereau crédité ou annulé ne s'annule plus.");
        foreach (var l in b.Lignes.Where(l => l.TraiteId != null))
            if (await db.Traites.FindAsync(l.TraiteId) is { Statut: StatutTraite.RemiseEncaissement } t) t.Statut = l.StatutAvant ?? StatutTraite.Acceptee;
        b.Statut = StatutBordereau.Annule;
        await db.SaveChangesAsync();
        return new { b.Id, b.Statut };
    }
}
