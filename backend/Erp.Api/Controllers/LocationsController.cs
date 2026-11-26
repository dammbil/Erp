using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record ClotureContrat(DateOnly? RestitutionCaution);

/// <summary>Module Location : contrats, bons de sortie / retour, facturation par période.</summary>
[ApiController]
[Route("api/locations")]
[Module(Modules.Location)]
public class LocationsController(ErpDbContext db, LocationService service, AccesDepots acces) : ControllerBase
{
    [HttpGet]
    public async Task<object> Liste(StatutContratLocation? statut, int? tierId, string? q)
    {
        await service.VerifierActif();
        var autorises = await acces.Depots();
        var r = db.ContratsLocation.AsNoTracking().Where(c => autorises == null || autorises.Contains(c.DepotId));
        if (statut != null) r = r.Where(c => c.Statut == statut);
        if (tierId != null) r = r.Where(c => c.TierId == tierId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(c => (c.Numero ?? "").ToLower().Contains(s) || (c.Reference ?? "").ToLower().Contains(s) || c.Tier!.RaisonSociale.ToLower().Contains(s)
                || (c.AdresseChantier ?? "").ToLower().Contains(s));
        }
        return await r.OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).Take(500).Select(c => new
        {
            c.Id, c.Numero, c.Statut, c.Date, c.TierId, Client = c.Tier!.RaisonSociale, Depot = c.Depot!.Libelle, c.DateDebut, c.DateFin,
            c.Periodicite, c.FactureJusquau, c.Reference, c.Caution, NbLignes = c.Lignes.Count,
            MontantPeriode = c.Lignes.Where(l => !l.NonRecuperable).Sum(l => l.Quantite * l.PrixUnitaireHt * (1 - l.RemisePct / 100))
        }).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var c = await service.Charger(id);
        if (c == null) return NotFound();
        await acces.Verifier(c.DepotId);
        return new
        {
            contrat = new
            {
                c.Id, c.Numero, c.Statut, c.Date, c.TierId, c.DepotId, Depot = c.Depot?.Libelle, c.DateDebut, c.DateFin, c.Periodicite, c.FactureJusquau,
                c.AdresseChantier, c.Reference, c.Caution, c.CautionRecueLe, c.CautionMode, c.CautionRestitueeLe, c.RemisePct, c.ModePaiementId,
                c.Conditions, c.Notes, c.CreePar, c.CreeLe, c.ClotureLe,
                Tier = new { c.Tier!.Id, c.Tier.Code, Nom = c.Tier.NomComplet, c.Tier.MatriculeFiscal, Adresse = c.Tier.AdresseComplete, c.Tier.Telephone },
                Lignes = c.Lignes.Select(l => new
                {
                    l.Id, l.Ordre, l.ArticleId, l.CodeArticle, l.Designation, l.Quantite, l.Unite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId,
                    l.NonRecuperable, l.NumerosSerie, Suivi = l.Article?.Suivi
                })
            },
            suivi = await service.Suivi(c)
        };
    }

    [HttpPost]
    public async Task<object> Creer(ContratSaisie s) => new { (await service.Creer(s)).Id };

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, ContratSaisie s) => new { (await service.Modifier(id, s)).Id };

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    [HttpPost("{id:int}/valider")]
    public async Task<object> Valider(int id) { var c = await service.Valider(id); return new { c.Id, c.Numero }; }

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id) => new { (await service.Annuler(id)).Statut };

    [HttpPost("{id:int}/cloturer")]
    public async Task<object> Cloturer(int id, ClotureContrat c) => new { (await service.Cloturer(id, c.RestitutionCaution)).Statut };

    [HttpPost("{id:int}/bon-sortie")]
    public async Task<object> BonSortie(int id) => new { (await service.BonSortie(id)).Id };

    [HttpPost("{id:int}/bon-retour")]
    public async Task<object> BonRetour(int id) => new { (await service.BonRetour(id)).Id };

    [HttpGet("{id:int}/apercu-facture")]
    public Task<object> Apercu(int id, DateOnly? du, DateOnly? au) => service.Apercu(id, du, au);

    [HttpPost("{id:int}/facturer")]
    public async Task<object> Facturer(int id, FacturationLocation f) => new { (await service.Facturer(id, f)).Id };

    [HttpGet("a-facturer")]
    public async Task<object> AFacturer(DateOnly? date) { await service.VerifierActif(); return await service.AFacturer(date ?? DateOnly.FromDateTime(DateTime.Today)); }

    /// <summary>Facturation groupée des contrats échus : un brouillon de facture par contrat.</summary>
    [HttpPost("facturer-echus")]
    public async Task<object> FacturerEchus(List<int> ids)
    {
        var faites = new List<object>(); var erreurs = new List<string>();
        foreach (var id in ids)
        {
            try { faites.Add(new { contratId = id, factureId = (await service.Facturer(id, new FacturationLocation(null, null))).Id }); }
            catch (ErreurMetier e) { erreurs.Add($"Contrat #{id} : {e.Message}"); db.ChangeTracker.Clear(); }
        }
        return new { faites, erreurs };
    }

    /// <summary>Matériel chez les clients (tous contrats en cours).</summary>
    [HttpGet("chez-clients")]
    public async Task<object> ChezClients()
    {
        await service.VerifierActif();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (p.LocationDepotClientsId == null) return Array.Empty<object>();
        return await db.Stocks.AsNoTracking().Where(s => s.DepotId == p.LocationDepotClientsId && s.Quantite != 0)
            .GroupBy(s => new { s.ArticleId, s.Article!.Code, s.Article.Designation })
            .Select(g => new { g.Key.ArticleId, g.Key.Code, g.Key.Designation, Quantite = g.Sum(s => s.Quantite) }).OrderBy(x => x.Code).ToListAsync();
    }
}
