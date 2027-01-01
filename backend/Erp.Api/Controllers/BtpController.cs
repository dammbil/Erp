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

    // Marché, situations, réception, réserves et cautions
    [HttpGet("chantiers/{id:int}/marche")]
    public Task<object> Marche(int id) => service.Marche(id);
    [Droit(ActionDroit.Modifier), HttpPut("chantiers/{id:int}/conditions")]
    public Task<object> Conditions(int id, ConditionsMarcheSaisie s) => service.Conditions(id, s);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/postes")]
    public Task<object> CreerPoste(int id, PosteMarcheSaisie s) => service.EnregistrerPoste(id, null, s);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/postes/import")]
    public Task<object> ImporterPostes(int id, List<PosteMarcheSaisie> s) => service.ImporterPostes(id, s);
    [HttpPut("chantiers/{id:int}/postes/{posteId:int}")]
    public Task<object> ModifierPoste(int id, int posteId, PosteMarcheSaisie s) => service.EnregistrerPoste(id, posteId, s);
    [HttpDelete("chantiers/{id:int}/postes/{posteId:int}")]
    public Task<object> SupprimerPoste(int id, int posteId, int version) => service.SupprimerPoste(id, posteId, version);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/avenants")]
    public Task<object> CreerAvenant(int id, AvenantSaisie s) => service.EnregistrerAvenant(id, null, s);
    [HttpPut("chantiers/{id:int}/avenants/{avenantId:int}")]
    public Task<object> ModifierAvenant(int id, int avenantId, AvenantSaisie s) => service.EnregistrerAvenant(id, avenantId, s);
    [HttpDelete("chantiers/{id:int}/avenants/{avenantId:int}")]
    public Task<object> SupprimerAvenant(int id, int avenantId, int version) => service.SupprimerAvenant(id, avenantId, version);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/avance/facturer")]
    public Task<object> FacturerAvance(int id) => service.FacturerAvance(id);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/situations")]
    public Task<object> CreerSituation(int id, SituationSaisie s) => service.CreerSituation(id, s);
    [HttpPut("chantiers/{id:int}/situations/{situationId:int}")]
    public Task<object> ModifierSituation(int id, int situationId, SituationSaisie s) => service.ModifierSituation(id, situationId, s);
    [HttpDelete("chantiers/{id:int}/situations/{situationId:int}")]
    public Task<object> SupprimerSituation(int id, int situationId, int version) => service.SupprimerSituation(id, situationId, version);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/situations/{situationId:int}/valider")]
    public Task<object> ValiderSituation(int id, int situationId, VersionBtp s) => service.ValiderSituation(id, situationId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/situations/{situationId:int}/facturer")]
    public Task<object> FacturerSituation(int id, int situationId) => service.FacturerSituation(id, situationId);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/situations/{situationId:int}/annuler")]
    public Task<object> AnnulerSituation(int id, int situationId, AnnulationBtp s) => service.AnnulerSituation(id, situationId, s);
    [HttpGet("chantiers/{id:int}/situations/{situationId:int}/decompte")]
    public Task<object> Decompte(int id, int situationId) => service.Decompte(id, situationId);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/reception-provisoire")]
    public Task<object> ReceptionProvisoire(int id, ReceptionChantierSaisie s) => service.ReceptionProvisoire(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/reception-definitive")]
    public Task<object> ReceptionDefinitive(int id, ReceptionChantierSaisie s) => service.ReceptionDefinitive(id, s);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/reserves")]
    public Task<object> CreerReserve(int id, ReserveSaisie s) => service.EnregistrerReserve(id, null, s);
    [HttpPut("chantiers/{id:int}/reserves/{reserveId:int}")]
    public Task<object> ModifierReserve(int id, int reserveId, ReserveSaisie s) => service.EnregistrerReserve(id, reserveId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/reserves/{reserveId:int}/lever")]
    public Task<object> LeverReserve(int id, int reserveId, LeveeReserveSaisie s) => service.LeverReserve(id, reserveId, s);
    [HttpDelete("chantiers/{id:int}/reserves/{reserveId:int}")]
    public Task<object> SupprimerReserve(int id, int reserveId, int version) => service.SupprimerReserve(id, reserveId, version);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/cautions")]
    public Task<object> CreerCaution(int id, CautionSaisie s) => service.EnregistrerCaution(id, null, s);
    [HttpPut("chantiers/{id:int}/cautions/{cautionId:int}")]
    public Task<object> ModifierCaution(int id, int cautionId, CautionSaisie s) => service.EnregistrerCaution(id, cautionId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/cautions/{cautionId:int}/restituer")]
    public Task<object> RestituerCaution(int id, int cautionId, RestitutionCautionSaisie s) => service.RestituerCaution(id, cautionId, s);
    [HttpDelete("chantiers/{id:int}/cautions/{cautionId:int}")]
    public Task<object> SupprimerCaution(int id, int cautionId, int version) => service.SupprimerCaution(id, cautionId, version);

    // Exécution du marché : délais, ordres de service, révision des prix, index
    [HttpGet("chantiers/{id:int}/execution")]
    public Task<object> Execution(int id) => service.Execution(id);
    [HttpPut("chantiers/{id:int}/delai")]
    public Task<object> Delai(int id, DelaiChantierSaisie s) => service.EnregistrerDelai(id, s);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/ordres-service")]
    public Task<object> CreerOrdreService(int id, OrdreServiceSaisie s) => service.CreerOrdreService(id, s);
    [HttpDelete("chantiers/{id:int}/ordres-service/{ordreId:int}")]
    public Task<object> SupprimerOrdreService(int id, int ordreId) => service.SupprimerOrdreService(id, ordreId);
    [HttpPut("chantiers/{id:int}/revision")]
    public Task<object> Revision(int id, RevisionChantierSaisie s) => service.EnregistrerRevision(id, s);
    [HttpGet("index")]
    public Task<object> Indices() => service.Indices();
    [Droit(ActionDroit.Creer), HttpPost("index")]
    public Task<object> CreerIndex(IndexPrixSaisie s) => service.EnregistrerIndex(null, s);
    [HttpPut("index/{indexId:int}")]
    public Task<object> ModifierIndex(int indexId, IndexPrixSaisie s) => service.EnregistrerIndex(indexId, s);
    [Droit(ActionDroit.Modifier), HttpPost("index/{indexId:int}/valeurs")]
    public Task<object> ValeurIndex(int indexId, ValeurIndexSaisie s) => service.EnregistrerValeurIndex(indexId, s);
    [HttpDelete("index/{indexId:int}/valeurs/{valeurId:int}")]
    public Task<object> SupprimerValeurIndex(int indexId, int valeurId) => service.SupprimerValeurIndex(indexId, valeurId);


    // Étude de prix : bibliothèque d'ouvrages, budget et terminaison, pointages
    [HttpGet("ouvrages")]
    public Task<object> Ouvrages(string? q, bool tous = false) => service.Ouvrages(q, tous);
    [Droit(ActionDroit.Creer), HttpPost("ouvrages")]
    public Task<object> CreerOuvrage(OuvrageSaisie s) => service.EnregistrerOuvrage(null, s);
    [HttpPut("ouvrages/{ouvrageId:int}")]
    public Task<object> ModifierOuvrage(int ouvrageId, OuvrageSaisie s) => service.EnregistrerOuvrage(ouvrageId, s);
    [HttpDelete("ouvrages/{ouvrageId:int}")]
    public Task<object> SupprimerOuvrage(int ouvrageId) => service.SupprimerOuvrage(ouvrageId);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/postes/depuis-ouvrage")]
    public Task<object> PosteDepuisOuvrage(int id, PosteDepuisOuvrageSaisie s) => service.PosteDepuisOuvrage(id, s);
    [HttpGet("chantiers/{id:int}/budget")]
    public Task<object> Budget(int id) => service.Budget(id);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/budget/depuis-etude")]
    public Task<object> BudgetDepuisEtude(int id, VersionBtp s) => service.BudgetDepuisEtude(id, s);
    [HttpGet("chantiers/{id:int}/pointages")]
    public Task<object> Pointages(int id, DateOnly? du, DateOnly? au) => service.Pointages(id, du, au);
    [HttpGet("chantiers/{id:int}/pointages/ressources")]
    public Task<object> RessourcesPointage(int id) => service.RessourcesPointage(id);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/pointages")]
    public Task<object> CreerPointage(int id, PointageChantierSaisie s) => service.EnregistrerPointage(id, null, s);
    [HttpPut("chantiers/{id:int}/pointages/{pointageId:int}")]
    public Task<object> ModifierPointage(int id, int pointageId, PointageChantierSaisie s) => service.EnregistrerPointage(id, pointageId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/pointages/{pointageId:int}/valider")]
    public Task<object> ValiderPointage(int id, int pointageId, VersionBtp s) => service.ValiderPointage(id, pointageId, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/pointages/{pointageId:int}/annuler")]
    public Task<object> AnnulerPointage(int id, int pointageId, AnnulationBtp s) => service.AnnulerPointage(id, pointageId, s);

    // Planning ordonnancé : dépendances, chemin critique, recalage
    [HttpGet("chantiers/{id:int}/ordonnancement")]
    public Task<object> Ordonnancement(int id) => service.Ordonnancement(id);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/dependances")]
    public Task<object> AjouterDependance(int id, DependanceSaisie s) => service.AjouterDependance(id, s);
    [Droit(ActionDroit.Modifier), HttpDelete("chantiers/{id:int}/dependances/{dependanceId:int}")]
    public Task<object> SupprimerDependance(int id, int dependanceId) => service.SupprimerDependance(id, dependanceId);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/planning/recaler")]
    public Task<object> RecalerPlanning(int id, VersionBtp s) => service.RecalerPlanning(id, s);

    // Sous-traitance
    [HttpGet("chantiers/{id:int}/sous-traitance")]
    public Task<object> SousTraitance(int id) => service.SousTraitance(id);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/sous-traitance")]
    public Task<object> CreerContrat(int id, ContratSousTraitanceSaisie s) => service.EnregistrerContrat(id, null, s);
    [HttpPut("chantiers/{id:int}/sous-traitance/{contratId:int}")]
    public Task<object> ModifierContrat(int id, int contratId, ContratSousTraitanceSaisie s) => service.EnregistrerContrat(id, contratId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/sous-traitance/{contratId:int}/etat")]
    public Task<object> EtatContrat(int id, int contratId, EtatContratSaisie s) => service.EtatContrat(id, contratId, s);
    [HttpDelete("chantiers/{id:int}/sous-traitance/{contratId:int}")]
    public Task<object> SupprimerContrat(int id, int contratId, int version) => service.SupprimerContrat(id, contratId, version);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/sous-traitance/{contratId:int}/situations")]
    public Task<object> CreerSituationSt(int id, int contratId, SituationSousTraitanceSaisie s) => service.EnregistrerSituationSt(id, contratId, null, s);
    [HttpPut("chantiers/{id:int}/sous-traitance/{contratId:int}/situations/{situationId:int}")]
    public Task<object> ModifierSituationSt(int id, int contratId, int situationId, SituationSousTraitanceSaisie s) => service.EnregistrerSituationSt(id, contratId, situationId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/sous-traitance/{contratId:int}/situations/{situationId:int}/valider")]
    public Task<object> ValiderSituationSt(int id, int contratId, int situationId, VersionBtp s) => service.ValiderSituationSt(id, contratId, situationId, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/sous-traitance/{contratId:int}/situations/{situationId:int}/annuler")]
    public Task<object> AnnulerSituationSt(int id, int contratId, int situationId, AnnulationBtp s) => service.AnnulerSituationSt(id, contratId, situationId, s);

    // Attachements, métrés et photothèque
    [HttpGet("chantiers/{id:int}/attachements")]
    public Task<object> Attachements(int id) => service.Attachements(id);
    [HttpGet("chantiers/{id:int}/attachements/cumuls")]
    public Task<object> CumulsMetres(int id, DateOnly? au) => service.CumulsMetres(id, au);
    [Droit(ActionDroit.Creer), HttpPost("chantiers/{id:int}/attachements")]
    public Task<object> CreerAttachement(int id, AttachementSaisie s) => service.EnregistrerAttachement(id, null, s);
    [HttpPut("chantiers/{id:int}/attachements/{attachementId:int}")]
    public Task<object> ModifierAttachement(int id, int attachementId, AttachementSaisie s) => service.EnregistrerAttachement(id, attachementId, s);
    [Droit(ActionDroit.Modifier), HttpPost("chantiers/{id:int}/attachements/{attachementId:int}/valider")]
    public Task<object> ValiderAttachement(int id, int attachementId, VersionBtp s) => service.ValiderAttachement(id, attachementId, s);
    [Droit(ActionDroit.Supprimer), HttpPost("chantiers/{id:int}/attachements/{attachementId:int}/annuler")]
    public Task<object> AnnulerAttachement(int id, int attachementId, AnnulationBtp s) => service.AnnulerAttachement(id, attachementId, s);
    [HttpGet("chantiers/{id:int}/photos")]
    public Task<object> Photos(int id) => service.Photos(id);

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
