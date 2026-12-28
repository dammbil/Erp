using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/analytique")]
[Module(Modules.Analytique)]
public class AnalytiqueController(AnalytiqueService service) : ControllerBase
{
    [ModuleDynamique, HttpGet("contexte")]
    public Task<object> Contexte() => service.Contexte();

    [Module(Modules.AnalytiqueParametrage), HttpPost("axes")]
    public Task<object> CreerAxe(ReferenceAnalytiqueSaisie s) => service.EnregistrerAxe(null, s);
    [Module(Modules.AnalytiqueParametrage), HttpPut("axes/{id:int}")]
    public Task<object> ModifierAxe(int id, ReferenceAnalytiqueSaisie s) => service.EnregistrerAxe(id, s);
    [Module(Modules.AnalytiqueParametrage), HttpPost("centres")]
    public Task<object> CreerCentre(CentreAnalytiqueSaisie s) => service.EnregistrerCentre(null, s);
    [Module(Modules.AnalytiqueParametrage), HttpPut("centres/{id:int}")]
    public Task<object> ModifierCentre(int id, CentreAnalytiqueSaisie s) => service.EnregistrerCentre(id, s);
    [Module(Modules.AnalytiqueParametrage), HttpPost("comptes")]
    public Task<object> CreerCompte(CompteAnalytiqueSaisie s) => service.EnregistrerCompte(null, s);
    [Module(Modules.AnalytiqueParametrage), HttpPut("comptes/{id:int}")]
    public Task<object> ModifierCompte(int id, CompteAnalytiqueSaisie s) => service.EnregistrerCompte(id, s);
    [Module(Modules.AnalytiqueParametrage), HttpPost("cles")]
    public Task<object> CreerCle(CleAnalytiqueSaisie s) => service.EnregistrerCle(null, s);
    [Module(Modules.AnalytiqueParametrage), HttpPut("cles/{id:int}")]
    public Task<object> ModifierCle(int id, CleAnalytiqueSaisie s) => service.EnregistrerCle(id, s);
    [Module(Modules.AnalytiqueParametrage), HttpPost("periodes")]
    public Task<object> CreerPeriode(PeriodeAnalytiqueSaisie s) => service.EnregistrerPeriode(null, s);
    [Module(Modules.AnalytiqueParametrage), HttpPut("periodes/{id:int}")]
    public Task<object> ModifierPeriode(int id, PeriodeAnalytiqueSaisie s) => service.EnregistrerPeriode(id, s);
    [Module(Modules.AnalytiqueParametrage), Droit(ActionDroit.Modifier), HttpPost("periodes/{id:int}/cloturer")]
    public Task<object> Cloturer(int id, VersionAnalytique s) => service.Cloturer(id, s);

    [HttpGet("pieces")]
    public Task<object> Pieces(int? axeId, int? periodeId, int? depotId, StatutPieceAnalytique? statut, string? q,
        DateOnly? du = null, DateOnly? au = null, TypeSourceAnalytique? source = null, NatureAnalytique? nature = null, string? compte = null,
        decimal? montantMin = null, decimal? montantMax = null) =>
        service.Pieces(axeId, periodeId, depotId, statut, q, du, au, source, nature, compte, montantMin, montantMax);
    [HttpGet("pieces/{id:int}")]
    public Task<object> Detail(int id) => service.Detail(id);
    [HttpPost("pieces")]
    public Task<object> CreerPiece(PieceAnalytiqueSaisie s) => service.EnregistrerPiece(null, s);
    [HttpPut("pieces/{id:int}")]
    public Task<object> ModifierPiece(int id, PieceAnalytiqueSaisie s) => service.EnregistrerPiece(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("pieces/{id:int}/valider")]
    public Task<object> Valider(int id, VersionAnalytique s) => service.Valider(id, s);
    [HttpDelete("pieces/{id:int}")]
    public Task<object> SupprimerPiece(int id, int version) => service.SupprimerPiece(id, version);
    [Droit(ActionDroit.Supprimer), HttpPost("pieces/{id:int}/extourner")]
    public Task<object> Extourner(int id, ExtourneAnalytiqueSaisie s) => service.Extourner(id, s);
    [HttpGet("sources")]
    public Task<object> Sources(TypeSourceAnalytique type, int axeId, int? depotId, string? q) => service.Sources(type, axeId, depotId, q);
    [Droit(ActionDroit.Creer), HttpPost("importer")]
    public Task<object> Importer(ImportAnalytiqueSaisie s) => service.Importer(s);

    [HttpGet("budgets")]
    public Task<object> Budgets(int? axeId, int? periodeId, int? depotId) => service.Budgets(axeId, periodeId, depotId);
    [HttpPost("budgets")]
    public Task<object> CreerBudget(BudgetAnalytiqueSaisie s) => service.EnregistrerBudget(null, s);
    [HttpPut("budgets/{id:int}")]
    public Task<object> ModifierBudget(int id, BudgetAnalytiqueSaisie s) => service.EnregistrerBudget(id, s);
    [HttpDelete("budgets/{id:int}")]
    public Task<object> SupprimerBudget(int id, int version) => service.SupprimerBudget(id, version);

    [HttpGet("rapport")]
    [HttpGet("tableau-de-bord")]
    public Task<RapportAnalytique> Rapport(int axeId, int periodeId, int? depotId) => service.Rapport(axeId, periodeId, depotId);
    [HttpGet("rapport.csv")]
    public async Task<FileContentResult> RapportCsv(int axeId, int periodeId, int? depotId) =>
        File(await service.RapportCsv(axeId, periodeId, depotId), "text/csv; charset=utf-8", $"analytique-{axeId}-{periodeId}.csv");
}
