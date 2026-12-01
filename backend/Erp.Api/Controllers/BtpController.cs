using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/btp")]
[Module(Modules.Btp)]
public class BtpController(BtpService service) : ControllerBase
{
    [ModuleDynamique, HttpGet("contexte")]
    public Task<object> Contexte() => service.Contexte();
    [HttpGet("tableau-de-bord")]
    public Task<object> TableauDeBord(int? depotId) => service.TableauDeBord(depotId);
    [HttpGet("chantiers")]
    public Task<object> Chantiers(int? depotId, StatutChantier? statut, string? q) => service.Chantiers(depotId, statut, q);
    [HttpGet("chantiers/{id:int}")]
    public Task<object> Dossier(int id) => service.Dossier(id);
    [HttpPost("chantiers")]
    public Task<object> CreerChantier(ChantierSaisie s) => service.EnregistrerChantier(null, s);
    [HttpPut("chantiers/{id:int}")]
    public Task<object> ModifierChantier(int id, ChantierSaisie s) => service.EnregistrerChantier(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/etat")]
    public Task<object> Etat(int id, EtatChantierSaisie s) => service.Etat(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/annuler")]
    public Task<object> AnnulerChantier(int id, AnnulationBtp s) => service.AnnulerChantier(id, s);
    [HttpGet("planning")]
    public Task<object> Planning(int? depotId, DateOnly? du, DateOnly? au) => service.Planning(depotId, du, au);

    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/lots")]
    public Task<object> CreerLot(int id, LotChantierSaisie s) => service.EnregistrerLot(id, null, s);
    [HttpPut("chantiers/{id:int}/lots/{lotId:int}")]
    public Task<object> ModifierLot(int id, int lotId, LotChantierSaisie s) => service.EnregistrerLot(id, lotId, s);
    [HttpDelete("chantiers/{id:int}/lots/{lotId:int}")]
    public Task<object> SupprimerLot(int id, int lotId, int version) => service.SupprimerLot(id, lotId, version);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/taches")]
    public Task<object> CreerTache(int id, TacheChantierSaisie s) => service.EnregistrerTache(id, null, s);
    [HttpPut("chantiers/{id:int}/taches/{tacheId:int}")]
    public Task<object> ModifierTache(int id, int tacheId, TacheChantierSaisie s) => service.EnregistrerTache(id, tacheId, s);
    [HttpDelete("chantiers/{id:int}/taches/{tacheId:int}")]
    public Task<object> SupprimerTache(int id, int tacheId, int version) => service.SupprimerTache(id, tacheId, version);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/journal")]
    public Task<object> CreerJournal(int id, JournalChantierSaisie s) => service.EnregistrerJournal(id, null, s);
    [HttpPut("chantiers/{id:int}/journal/{journalId:int}")]
    public Task<object> ModifierJournal(int id, int journalId, JournalChantierSaisie s) => service.EnregistrerJournal(id, journalId, s);

    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/depenses")]
    public Task<object> CreerDepense(int id, DepenseChantierSaisie s) => service.EnregistrerDepense(id, null, s);
    [HttpPut("chantiers/{id:int}/depenses/{depenseId:int}")]
    public Task<object> ModifierDepense(int id, int depenseId, DepenseChantierSaisie s) => service.EnregistrerDepense(id, depenseId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/depenses/{depenseId:int}/valider")]
    public Task<object> ValiderDepense(int id, int depenseId, VersionBtp s) => service.ValiderDepense(id, depenseId, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/depenses/{depenseId:int}/annuler")]
    public Task<object> AnnulerDepense(int id, int depenseId, AnnulationBtp s) => service.AnnulerDepense(id, depenseId, s);
    [HttpGet("chantiers/{id:int}/stock")]
    public Task<object> Stock(int id, int articleId) => service.StockDisponible(id, articleId);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/consommations")]
    public Task<object> CreerConsommation(int id, ConsommationChantierSaisie s) => service.EnregistrerConsommation(id, null, s);
    [HttpPut("chantiers/{id:int}/consommations/{consommationId:int}")]
    public Task<object> ModifierConsommation(int id, int consommationId, ConsommationChantierSaisie s) => service.EnregistrerConsommation(id, consommationId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/consommations/{consommationId:int}/valider")]
    public Task<object> ValiderConsommation(int id, int consommationId, VersionBtp s) => service.ValiderConsommation(id, consommationId, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/consommations/{consommationId:int}/annuler")]
    public Task<object> AnnulerConsommation(int id, int consommationId, AnnulationBtp s) => service.AnnulerConsommation(id, consommationId, s);

    [HttpGet("chantiers/{id:int}/pieces-disponibles")]
    public Task<object> PiecesDisponibles(int id, TypePieceChantier type, string? q) => service.PiecesDisponibles(id, type, q);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/pieces")]
    public Task<object> LierPiece(int id, PieceChantierSaisie s) => service.LierPiece(id, s);
    [HttpDelete("chantiers/{id:int}/pieces/{pieceId:int}")]
    public Task<object> DelierPiece(int id, int pieceId, int version) => service.DelierPiece(id, pieceId, version);

    [Module(Modules.BtpTerrain), HttpGet("terrain/chantiers")]
    public Task<object> Terrain(int? depotId, StatutChantier? statut, string? q) => service.Chantiers(depotId, statut, q, true);
    [Module(Modules.BtpTerrain), HttpGet("terrain/chantiers/{id:int}")]
    public Task<object> DossierTerrain(int id) => service.Dossier(id, true);
    [Module(Modules.BtpTerrain), HttpGet("terrain/planning")]
    public Task<object> PlanningTerrain(int? depotId, DateOnly? du, DateOnly? au) => service.Planning(depotId, du, au, true);
    [Module(Modules.BtpTerrain), Droit(ActionDroit.Creer), HttpPost("terrain/chantiers/{id:int}/journal")]
    public Task<object> CreerJournalTerrain(int id, JournalChantierSaisie s) => service.EnregistrerJournal(id, null, s, true);
    [Module(Modules.BtpTerrain), HttpPut("terrain/chantiers/{id:int}/journal/{journalId:int}")]
    public Task<object> ModifierJournalTerrain(int id, int journalId, JournalChantierSaisie s) => service.EnregistrerJournal(id, journalId, s, true);
    [Module(Modules.BtpTerrain), Droit(ActionDroit.Modifier), HttpPost("terrain/chantiers/{id:int}/lots/{lotId:int}/avancement")]
    public Task<object> AvancementLot(int id, int lotId, AvancementLotChantierSaisie s) => service.AvancementLot(id, lotId, s);
    [Module(Modules.BtpTerrain), Droit(ActionDroit.Modifier), HttpPost("terrain/chantiers/{id:int}/taches/{tacheId:int}/avancement")]
    public Task<object> AvancementTache(int id, int tacheId, AvancementTacheChantierSaisie s) => service.AvancementTache(id, tacheId, s);
}
