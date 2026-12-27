using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/inventaires")]
[Module(Modules.Inventaires)]
public class InventairesController(ErpDbContext db, InventaireService service, AccesDepots acces) : ControllerBase
{
    [HttpGet]
    public async Task<object> Liste(StatutInventaire? statut, int? depotId)
    {
        var autorises = await acces.Depots();
        return await db.Inventaires.AsNoTracking()
            .Where(i => (autorises == null || autorises.Contains(i.DepotId)) && (statut == null || i.Statut == statut) && (depotId == null || i.DepotId == depotId))
            .OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
            .Select(i => new
            {
                i.Id, i.Numero, i.Libelle, i.Date, i.Statut, Depot = i.Depot!.Libelle, Zone = i.Zone != null ? i.Zone.Code : null,
                NbLignes = i.Lignes.Count, NbComptees = i.Lignes.Count(l => l.QuantiteComptee != null),
                ValeurEcart = i.Lignes.Where(l => l.QuantiteComptee != null).Sum(l => (l.QuantiteComptee!.Value - l.QuantiteTheorique) * l.CoutUnitaire)
            }).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var i = await db.Inventaires.AsNoTracking().Include(x => x.Depot).Include(x => x.Zone).FirstOrDefaultAsync(x => x.Id == id);
        if (i == null) return NotFound();
        await acces.Verifier(i.DepotId);
        var lignes = await db.InventaireLignes.AsNoTracking().Where(l => l.InventaireId == id)
            .OrderBy(l => l.Zone!.Code).ThenBy(l => l.Article!.Code)
            .Select(l => new
            {
                l.Id, l.ArticleId, Code = l.Article!.Code, l.Article.Designation, l.Article.Suivi, Unite = l.Article.Unite != null ? l.Article.Unite.Code : null,
                l.ZoneId, Zone = l.Zone != null ? l.Zone.Code : null, l.LotId, Lot = l.Lot != null ? l.Lot.Numero : l.NouveauLot,
                Expiration = l.Lot != null ? l.Lot.DateExpiration : l.NouveauLotExpiration,
                l.NumeroSerieId, Serie = l.NumeroSerie != null ? l.NumeroSerie.Numero : l.NouvelleSerie,
                l.QuantiteTheorique, l.QuantiteComptee, l.CoutUnitaire
            }).ToListAsync();
        return new { inventaire = i, lignes };
    }

    [HttpPost]
    public async Task<object> Creer(CreationInventaire c) => new { (await service.Creer(c)).Id };

    [HttpPut("{id:int}/comptage")]
    public async Task<IActionResult> Compter(int id, List<ComptageLigne> lignes) { await service.Compter(id, lignes); return NoContent(); }

    [HttpPost("{id:int}/valider")]
    public async Task<IActionResult> Valider(int id, ValidationInventaire v) { await service.Valider(id, v); return NoContent(); }

    [HttpPost("{id:int}/annuler")]
    public async Task<IActionResult> Annuler(int id)
    {
        var i = await db.Inventaires.FindAsync(id) ?? throw new ErreurMetier("Inventaire introuvable.");
        await acces.Verifier(i.DepotId);
        if (i.Statut != StatutInventaire.EnComptage) throw new ErreurMetier("Inventaire déjà clôturé.");
        i.Statut = StatutInventaire.Annule;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Suppression d'un inventaire non validé (en comptage ou annulé) avec ses lignes de comptage. Un inventaire validé a passé
    /// ses écarts en mouvements de stock : il est conservé (traçabilité du stock).
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var i = await db.Inventaires.FindAsync(id) ?? throw new ErreurMetier("Inventaire introuvable.");
        await acces.Verifier(i.DepotId);
        if (i.Statut == StatutInventaire.Valide || await db.Mouvements.AnyAsync(m => m.InventaireId == id))
            throw new ErreurMetier("Un inventaire validé ne peut pas être supprimé : ses écarts sont passés en mouvements de stock.");
        db.Inventaires.Remove(i);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

public record StatutBcSaisie(StatutBonCommande Statut);

[ApiController]
[Route("api/achats")]
[Module(Modules.Commandes)]
public class AchatsController(ErpDbContext db, AchatService service, AccesDepots acces, Droits droits) : ControllerBase
{
    [HttpGet("commandes")]
    public async Task<object> Commandes(StatutBonCommande? statut, int? fournisseurId, string? q, bool? enAttente, bool demandes = false,
        DateOnly? du = null, DateOnly? au = null, int? depotId = null, string? numero = null, decimal? montantMin = null, decimal? montantMax = null)
    {
        var autorises = await acces.Depots();
        var r = db.BonsCommande.AsNoTracking().Where(b => (autorises == null || autorises.Contains(b.DepotId)) && b.EstDemandePrix == demandes);
        if (statut != null) r = r.Where(b => b.Statut == statut);
        if (enAttente == true) r = r.Where(b => b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu);
        if (fournisseurId != null) r = r.Where(b => b.FournisseurId == fournisseurId);
        if (du != null) r = r.Where(b => b.Date >= du);
        if (au != null) r = r.Where(b => b.Date <= au);
        if (depotId != null) r = r.Where(b => b.DepotId == depotId);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(b => (b.Numero ?? "").ToLower().Contains(n)); }
        if (montantMin != null) r = r.Where(b => b.TotalHt >= montantMin);
        if (montantMax != null) r = r.Where(b => b.TotalHt <= montantMax);
        if (!string.IsNullOrWhiteSpace(q)) r = r.Where(b => (b.Numero ?? "").ToLower().Contains(q.ToLower()) || b.Fournisseur!.RaisonSociale.ToLower().Contains(q.ToLower())
                                                            || (b.Notes ?? "").ToLower().Contains(q.ToLower()));
        return await r.OrderByDescending(b => b.Date).ThenByDescending(b => b.Id).Take(500).Select(b => new
        {
            b.Id, b.Numero, b.Date, b.DateLivraisonPrevue, b.Statut, b.FournisseurId, Fournisseur = b.Fournisseur!.RaisonSociale,
            Depot = b.Depot!.Libelle, b.TotalHt, b.TotalTtc, b.GenereAutomatiquement,
            Avancement = b.Lignes.Sum(l => l.Quantite) == 0 ? 0 : Math.Round(b.Lignes.Sum(l => l.QuantiteRecue) / b.Lignes.Sum(l => l.Quantite) * 100, 0)
        }).ToListAsync();
    }

    [HttpGet("commandes/{id:int}")]
    public async Task<ActionResult<object>> Commande(int id)
    {
        var b = await db.BonsCommande.AsNoTracking().Include(x => x.Fournisseur).Include(x => x.Depot)
            .Include(x => x.Lignes.OrderBy(l => l.Ordre)).ThenInclude(l => l.Article).FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        await acces.Verifier(b.DepotId);
        var receptions = await db.Receptions.AsNoTracking().Where(r => r.BonCommandeId == id)
            .Select(r => new { r.Id, r.Numero, r.Date, r.ReferenceBl, r.TotalHt, r.Annulee }).ToListAsync();
        var demandePrix = b.DemandePrixId == null ? null : await db.BonsCommande.AsNoTracking().Where(x => x.Id == b.DemandePrixId).Select(x => new { x.Id, x.Numero }).FirstOrDefaultAsync();
        var commandes = b.EstDemandePrix ? await db.BonsCommande.AsNoTracking().Where(x => x.DemandePrixId == id).Select(x => new { x.Id, x.Numero, x.Statut }).ToListAsync() : null;
        return new { commande = b, receptions, demandePrix, commandes };
    }

    [HttpPost("commandes")]
    public async Task<BonCommande> Creer(BonCommandeSaisie s) => await service.Creer(s);

    [HttpPut("commandes/{id:int}")]
    public async Task<BonCommande> Modifier(int id, BonCommandeSaisie s) => await service.Modifier(id, s);

    [HttpDelete("commandes/{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    /// <summary>Demande de prix envoyée → bon de commande brouillon.</summary>
    [HttpPost("commandes/{id:int}/commander")]
    public async Task<BonCommande> Commander(int id) => await service.Commander(id);

    /// <summary>Soldé ou annulé → de nouveau en attente ; validé sans réception → brouillon (droit « supprimer »).</summary>
    [Droit(ActionDroit.Supprimer), HttpPost("commandes/{id:int}/rouvrir")]
    public async Task<BonCommande> Rouvrir(int id) => await service.Rouvrir(id);

    [HttpPost("commandes/{id:int}/statut")]
    public async Task<BonCommande> Statut(int id, StatutBcSaisie s) => await service.ChangerStatut(id, s.Statut);

    /// <summary>Prix d'achat proposé (dernier prix pratiqué par ce fournisseur).</summary>
    [LectureLibre, HttpGet("prix")]
    public async Task<PrixAchatPropose> Prix(int articleId, int? fournisseurId) => await AchatPrix.Dernier(db, articleId, fournisseurId);

    [HttpGet("proposition")]
    public Task<List<LigneProposition>> Proposition(int? depotId, int? fournisseurId, bool tout = false) => service.Proposition(depotId, fournisseurId, tout);

    [HttpPost("proposition/generer")]
    public async Task<object> Generer(GenerationBc g)
    {
        var bcs = await service.GenererDepuisProposition(g);
        return bcs.Select(b => new { b.Id }).ToList();
    }

    [Module(Modules.Receptions), HttpGet("receptions")]
    public async Task<object> Receptions(int? fournisseurId, DateOnly? du = null, DateOnly? au = null, int? depotId = null, string? numero = null,
        string? q = null, bool? nonFacturees = null)
    {
        var autorises = await acces.Depots();
        var r = db.Receptions.AsNoTracking().Where(r => (autorises == null || autorises.Contains(r.DepotId)) && (fournisseurId == null || r.FournisseurId == fournisseurId));
        if (du != null) r = r.Where(x => x.Date >= du);
        if (au != null) r = r.Where(x => x.Date <= au);
        if (depotId != null) r = r.Where(x => x.DepotId == depotId);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(x => x.Numero.ToLower().Contains(n)); }
        if (nonFacturees == true) r = r.Where(x => x.FactureAchatId == null && !x.Annulee);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(x => (x.ReferenceBl ?? "").ToLower().Contains(s) || x.Fournisseur!.RaisonSociale.ToLower().Contains(s)
                             || (x.BonCommande != null && (x.BonCommande.Numero ?? "").ToLower().Contains(s)));
        }
        return await r
            .OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).Take(500)
            .Select(r => new
            {
                r.Id, r.Numero, r.Date, r.ReferenceBl, Fournisseur = r.Fournisseur!.RaisonSociale, Depot = r.Depot!.Libelle,
                Commande = r.BonCommande != null ? r.BonCommande.Numero : null, r.BonCommandeId, r.TotalHt, NbLignes = r.Lignes.Count,
                r.FactureAchatId, r.Annulee, r.RemplaceeParId, Facture = db.FacturesAchat.Where(f => f.Id == r.FactureAchatId).Select(f => f.NumeroFournisseur).FirstOrDefault()
            }).ToListAsync();
    }

    [Module(Modules.Receptions), HttpGet("receptions/{id:int}")]
    public async Task<ActionResult<Reception>> Reception(int id)
    {
        var r = await db.Receptions.AsNoTracking().Include(x => x.Fournisseur).Include(x => x.Depot).Include(x => x.BonCommande)
            .Include(x => x.Lignes).ThenInclude(l => l.Article).FirstOrDefaultAsync(x => x.Id == id);
        if (r == null) return NotFound();
        await acces.Verifier(r.DepotId);
        return r;
    }

    [Module(Modules.Receptions), HttpPost("receptions")]
    public async Task<object> Receptionner(ReceptionSaisie s)
    {
        if (s.RemplaceId != null && !await droits.Peut(Modules.Receptions, ActionDroit.Modifier))
            throw new ErreurDroit("Modifier une réception demande le droit « modification » sur les réceptions.");
        return new { (await service.Receptionner(s)).Id };
    }

    public record AnnulationReception(string? Motif);

    [Module(Modules.Receptions), Droit(ActionDroit.Supprimer), HttpPost("receptions/{id:int}/annuler")]
    public async Task<object> AnnulerReception(int id, AnnulationReception s) { var r = await service.Annuler(id, s.Motif); return new { r.Id, r.Annulee }; }

    /// <summary>Réception non facturée : annulée si besoin puis supprimée avec ses mouvements.</summary>
    [Module(Modules.Receptions), Droit(ActionDroit.Supprimer), HttpDelete("receptions/{id:int}")]
    public async Task<IActionResult> SupprimerReception(int id) { await service.SupprimerReception(id); return NoContent(); }
}
