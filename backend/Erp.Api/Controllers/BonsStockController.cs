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
[ModuleDynamique]
public class BonsStockController(ErpDbContext db, BonStockService service, AccesDepots acces, Droits droits) : ControllerBase
{
    static string ModuleDe(TypeBonStock t) => t switch
    {
        TypeBonStock.Livraison or TypeBonStock.RetourClient => Modules.Livraisons,
        TypeBonStock.LocationSortie or TypeBonStock.LocationRetour => Modules.Location,
        _ => Modules.Stock,
    };

    async Task Exiger(int id, ActionDroit a)
    {
        var t = await db.BonsStock.Where(b => b.Id == id).Select(b => (TypeBonStock?)b.Type).FirstOrDefaultAsync();
        await droits.Exiger(ModuleDe(t ?? TypeBonStock.Correction), a);
    }

    [HttpGet]
    public async Task<object> Liste(TypeBonStock? type, StatutBonStock? statut, int? depotId, int? tierId, string? q, bool? nonFactures,
        DateOnly? du = null, DateOnly? au = null, string? numero = null)
    {
        var autorises = await acces.Depots();
        var r = db.BonsStock.AsNoTracking().Where(b => autorises == null || autorises.Contains(b.DepotId)
            || (b.DepotCibleId != null && autorises.Contains(b.DepotCibleId.Value))
            || b.Lignes.Any(l => l.DepotId != null && autorises.Contains(l.DepotId.Value)));
        if (type != null) { await droits.Exiger(ModuleDe(type.Value), ActionDroit.Lire); r = r.Where(b => b.Type == type); }
        else
        {
            var visibles = new List<TypeBonStock>();
            foreach (var t in Enum.GetValues<TypeBonStock>()) if (await droits.Peut(ModuleDe(t), ActionDroit.Lire)) visibles.Add(t);
            if (visibles.Count == 0) await droits.Exiger(Modules.Stock, ActionDroit.Lire);
            r = r.Where(b => visibles.Contains(b.Type));
        }
        if (statut != null) r = r.Where(b => b.Statut == statut);
        if (depotId != null) r = r.Where(b => b.DepotId == depotId || b.DepotCibleId == depotId || b.Lignes.Any(l => l.DepotId == depotId));
        if (tierId != null) r = r.Where(b => b.TierId == tierId);
        if (nonFactures == true) r = r.Where(b => b.FactureId == null);
        if (du != null) r = r.Where(b => b.Date >= du);
        if (au != null) r = r.Where(b => b.Date <= au);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(b => (b.Numero ?? "").ToLower().Contains(n)); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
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
        await droits.Exiger(ModuleDe(b.Type), ActionDroit.Lire);
        var depotsLignes = b.Lignes.Where(l => l.DepotId != null).Select(l => l.DepotId!.Value).Distinct().ToList();
        var autorises = await acces.Depots();
        if (autorises != null && !autorises.Contains(b.DepotId) && !depotsLignes.Any(autorises.Contains)) await acces.Verifier(b.DepotId);
        var zones = await db.Zones.AsNoTracking().Where(z => z.DepotId == b.DepotId || z.DepotId == b.DepotCibleId || depotsLignes.Contains(z.DepotId))
            .ToDictionaryAsync(z => z.Id, z => z.Code);
        var libDepots = await db.Depots.AsNoTracking().Where(d => depotsLignes.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Libelle);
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
                l.Id, l.Ordre, l.ArticleId, l.CodeArticle, l.Designation, l.Unite, l.Quantite, l.Sens, l.DepotId,
                Depot = l.DepotId != null ? libDepots.GetValueOrDefault(l.DepotId.Value) : null, l.ZoneId,
                Zone = l.ZoneId != null ? zones.GetValueOrDefault(l.ZoneId.Value) : null, l.LotId, Lot = l.Lot?.Numero ?? l.NumeroLot,
                l.NumeroLot, DateExpiration = l.Lot?.DateExpiration ?? l.DateExpiration, l.NumerosSerie, l.CoutUnitaire, l.PrixUnitaireHt,
                l.RemisePct, l.TauxTvaId, l.Motif, Suivi = l.Article?.Suivi, Stockable = l.Article?.Stockable ?? false,
                l.NonRecuperable, l.LigneContratId, l.FactureId
            }),
            Mouvements = mouvements
        };
    }

    [HttpPost]
    public async Task<object> Creer(BonStockSaisie s) { await droits.Exiger(ModuleDe(s.Type), ActionDroit.Creer); return new { (await service.Creer(s)).Id }; }

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, BonStockSaisie s) { await Exiger(id, ActionDroit.Modifier); return new { (await service.Modifier(id, s)).Id }; }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await Exiger(id, ActionDroit.Supprimer); await service.Supprimer(id); return NoContent(); }

    [HttpPost("{id:int}/valider")]
    public async Task<object> Valider(int id) { await Exiger(id, ActionDroit.Modifier); var b = await service.Valider(id); return new { b.Id, b.Numero }; }

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id, AnnulationBon a) { await Exiger(id, ActionDroit.Modifier); var b = await service.Annuler(id, a.Motif); return new { b.Id, b.Statut }; }

    /// <summary>Correction validée : annulation puis copie en brouillon pour la modifier.</summary>
    [HttpPost("{id:int}/rouvrir")]
    public async Task<object> Rouvrir(int id) { await Exiger(id, ActionDroit.Modifier); return new { (await service.RouvrirCorrection(id)).Id }; }

    /// <summary>Correction validée ou annulée : annulation (si besoin) puis suppression avec ses mouvements.</summary>
    [HttpDelete("{id:int}/correction")]
    public async Task<IActionResult> SupprimerCorrection(int id) { await Exiger(id, ActionDroit.Supprimer); await service.SupprimerCorrection(id); return NoContent(); }

    [HttpPost("{id:int}/retour")]
    public async Task<object> Retour(int id) { await droits.Exiger(Modules.Livraisons, ActionDroit.Creer); return new { (await service.RetourDepuisLivraison(id)).Id }; }

    [HttpPost("depuis-devis/{devisId:int}")]
    public async Task<object> DepuisDevis(int devisId) { await droits.Exiger(Modules.Livraisons, ActionDroit.Creer); return new { (await service.DepuisDevis(devisId)).Id }; }

    [HttpPost("facturer")]
    public async Task<object> Facturer(FacturationBons f) { await droits.Exiger(Modules.Factures, ActionDroit.Creer); return new { (await service.Facturer(f.Ids, User.Identity?.Name)).Id }; }
}
