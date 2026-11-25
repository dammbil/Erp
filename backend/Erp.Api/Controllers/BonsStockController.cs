using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record AnnulationBon(string? Motif);
public record FacturationBons(List<int> Ids);

/// <summary>Bons de transfert, livraison, retour client et correction de stock.</summary>
[ApiController]
[Route("api/bons-stock")]
public class BonsStockController(ErpDbContext db, BonStockService service, AccesDepots acces) : ControllerBase
{
    [HttpGet]
    public async Task<object> Liste(TypeBonStock? type, StatutBonStock? statut, int? depotId, int? tierId, string? q, bool? nonFactures)
    {
        var autorises = await acces.Depots();
        var r = db.BonsStock.AsNoTracking().Where(b => autorises == null || autorises.Contains(b.DepotId)
            || (b.DepotCibleId != null && autorises.Contains(b.DepotCibleId.Value)));
        if (type != null) r = r.Where(b => b.Type == type);
        if (statut != null) r = r.Where(b => b.Statut == statut);
        if (depotId != null) r = r.Where(b => b.DepotId == depotId || b.DepotCibleId == depotId);
        if (tierId != null) r = r.Where(b => b.TierId == tierId);
        if (nonFactures == true) r = r.Where(b => b.FactureId == null);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(b => (b.Numero ?? "").ToLower().Contains(s) || (b.Reference ?? "").ToLower().Contains(s) || (b.Motif ?? "").ToLower().Contains(s)
                || (b.Tier != null && b.Tier.RaisonSociale.ToLower().Contains(s)));
        }
        return await r.OrderByDescending(b => b.Date).ThenByDescending(b => b.Id).Take(500).Select(b => new
        {
            b.Id, b.Type, b.Numero, b.Statut, b.Date, b.DepotId, Depot = b.Depot!.Libelle, DepotCible = b.DepotCible != null ? b.DepotCible.Libelle : null,
            b.TierId, Tier = b.Tier != null ? b.Tier.RaisonSociale : null, b.Motif, b.Reference, b.FactureId, b.ContratLocationId,
            Facture = db.Documents.Where(d => d.Id == b.FactureId).Select(d => d.Numero).FirstOrDefault(),
            NbLignes = b.Lignes.Count, Quantite = b.Lignes.Sum(l => l.Quantite),
            MontantHt = b.Lignes.Sum(l => l.Quantite * l.PrixUnitaireHt * (1 - l.RemisePct / 100)), b.CreePar, b.ValidePar
        }).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var b = await service.Charger(id);
        if (b == null) return NotFound();
        await acces.Verifier(b.DepotId);
        var zones = await db.Zones.AsNoTracking().Where(z => z.DepotId == b.DepotId || z.DepotId == b.DepotCibleId).ToDictionaryAsync(z => z.Id, z => z.Code);
        var mouvements = await db.Mouvements.AsNoTracking().Where(m => m.BonStockId == id).OrderBy(m => m.Id).Select(m => new
        {
            m.Id, m.Date, m.Type, Article = m.Article!.Code, Depot = m.Depot!.Code, m.ZoneId, Lot = m.Lot != null ? m.Lot.Numero : null,
            Serie = m.NumeroSerie != null ? m.NumeroSerie.Numero : null, m.Quantite, m.CoutUnitaire, m.Reference, m.Motif, m.Utilisateur
        }).ToListAsync();
        return new
        {
            b.Id, b.Type, b.Numero, b.Statut, b.Date, b.DepotId, Depot = b.Depot?.Libelle, b.ZoneId, Zone = b.ZoneId != null ? zones.GetValueOrDefault(b.ZoneId.Value) : null,
            b.DepotCibleId, DepotCible = b.DepotCible?.Libelle, b.ZoneCibleId, ZoneCible = b.ZoneCibleId != null ? zones.GetValueOrDefault(b.ZoneCibleId.Value) : null,
            b.TierId, Tier = b.Tier == null ? null : new { b.Tier.Id, b.Tier.Code, Nom = b.Tier.NomComplet, b.Tier.MatriculeFiscal, Adresse = b.Tier.AdresseComplete, b.Tier.Telephone },
            b.AdresseLivraison, b.Motif, b.StockInitial, b.Reference, b.Notes, b.DocumentOrigineId, b.BonOrigineId, b.FactureId, b.ContratLocationId,
            Contrat = await db.ContratsLocation.Where(c => c.Id == b.ContratLocationId).Select(c => c.Numero).FirstOrDefaultAsync(),
            Facture = await db.Documents.Where(d => d.Id == b.FactureId).Select(d => d.Numero).FirstOrDefaultAsync(),
            Origine = await db.Documents.Where(d => d.Id == b.DocumentOrigineId).Select(d => d.Numero).FirstOrDefaultAsync(),
            b.CreePar, b.CreeLe, b.ValidePar, b.ValideLe,
            Lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => new
            {
                l.Id, l.Ordre, l.ArticleId, l.CodeArticle, l.Designation, l.Unite, l.Quantite, l.Sens, l.ZoneId,
                Zone = l.ZoneId != null ? zones.GetValueOrDefault(l.ZoneId.Value) : null, l.LotId, Lot = l.Lot?.Numero ?? l.NumeroLot,
                l.NumeroLot, DateExpiration = l.Lot?.DateExpiration ?? l.DateExpiration, l.NumerosSerie, l.CoutUnitaire, l.PrixUnitaireHt,
                l.RemisePct, l.TauxTvaId, l.Motif, Suivi = l.Article?.Suivi, Stockable = l.Article?.Stockable ?? false,
                l.NonRecuperable, l.LigneContratId, l.FactureId
            }),
            Mouvements = mouvements
        };
    }

    [HttpPost]
    public async Task<object> Creer(BonStockSaisie s) => new { (await service.Creer(s)).Id };

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, BonStockSaisie s) => new { (await service.Modifier(id, s)).Id };

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    [HttpPost("{id:int}/valider")]
    public async Task<object> Valider(int id) { var b = await service.Valider(id); return new { b.Id, b.Numero }; }

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id, AnnulationBon a) { var b = await service.Annuler(id, a.Motif); return new { b.Id, b.Statut }; }

    [HttpPost("{id:int}/retour")]
    public async Task<object> Retour(int id) => new { (await service.RetourDepuisLivraison(id)).Id };

    [HttpPost("depuis-devis/{devisId:int}")]
    public async Task<object> DepuisDevis(int devisId) => new { (await service.DepuisDevis(devisId)).Id };

    [HttpPost("facturer")]
    public async Task<object> Facturer(FacturationBons f) => new { (await service.Facturer(f.Ids, User.Identity?.Name)).Id };
}
