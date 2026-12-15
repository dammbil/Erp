using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>GMAO : équipements, plans préventifs, demandes d'intervention, ordres de travail, planning et indicateurs.</summary>
[ApiController]
[Route("api/gmao")]
[Module(Modules.Gmao)]
public class GmaoController(GmaoService service, SupervisionService supervision) : ControllerBase
{
    // Contexte : lu par les écrans GMAO et par le formulaire de demande d'intervention (droits vérifiés par écran)
    [ModuleDynamique, HttpGet("contexte")]
    public Task<object> Contexte() => service.Contexte();
    [HttpGet("tableau-de-bord")]
    public Task<object> TableauDeBord(int? depotId) => service.TableauDeBord(depotId);

    // Équipements
    [ModuleDynamique, HttpGet("equipements")]
    public Task<object> Equipements(int? depotId, StatutEquipement? statut, int? familleId, CriticiteEquipement? criticite, string? q, bool reformes = false) =>
        service.Equipements(depotId, statut, familleId, criticite, q, reformes);
    [HttpGet("equipements/{id:int}")]
    public Task<object> Equipement(int id) => service.Equipement(id);
    [HttpPost("equipements")]
    public Task<object> CreerEquipement(EquipementSaisie s) => service.EnregistrerEquipement(null, s);
    [HttpPut("equipements/{id:int}")]
    public Task<object> ModifierEquipement(int id, EquipementSaisie s) => service.EnregistrerEquipement(id, s);
    [HttpPost("equipements/{id:int}/statut")]
    public Task<object> StatutEquipement(int id, StatutEquipementSaisie s) => service.ChangerStatutEquipement(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("equipements/{id:int}/reformer")]
    public Task<object> Reformer(int id, ReformeSaisie s) => service.Reformer(id, s);
    [HttpPost("equipements/{id:int}/releves")]
    public Task<object> Releve(int id, ReleveSaisie s) => service.Releve(id, s);

    // Référentiels
    [Droit(ActionDroit.Creer), HttpPost("familles")]
    public Task<object> CreerFamille(FamilleEquipementSaisie s) => service.EnregistrerFamille(null, s);
    [HttpPut("familles/{id:int}")]
    public Task<object> ModifierFamille(int id, FamilleEquipementSaisie s) => service.EnregistrerFamille(id, s);
    [Droit(ActionDroit.Creer), HttpPost("codes")]
    public Task<object> CreerCode(CodeDefaillanceSaisie s) => service.EnregistrerCode(null, s);
    [HttpPut("codes/{id:int}")]
    public Task<object> ModifierCode(int id, CodeDefaillanceSaisie s) => service.EnregistrerCode(id, s);

    // Plans préventifs
    [HttpGet("plans")]
    public Task<object> Plans(int? equipementId, bool? actif, bool echus = false) => service.Plans(equipementId, actif, echus);
    [HttpGet("plans/{id:int}")]
    public Task<object> Plan(int id) => service.Plan(id);
    [HttpPost("plans")]
    public Task<object> CreerPlan(PlanSaisie s) => service.EnregistrerPlan(null, s);
    [HttpPut("plans/{id:int}")]
    public Task<object> ModifierPlan(int id, PlanSaisie s) => service.EnregistrerPlan(id, s);
    [HttpDelete("plans/{id:int}")]
    public Task<object> SupprimerPlan(int id) => service.SupprimerPlan(id);
    [Droit(ActionDroit.Creer), HttpPost("plans/generer")]
    public Task<object> Generer() => service.GenererOrdres();
    [Droit(ActionDroit.Creer), HttpPost("plans/{id:int}/generer")]
    public Task<object> GenererPlan(int id) => service.GenererOrdres(id);

    // Demandes d'intervention : module propre, ouvert à tout demandeur autorisé
    [Module(Modules.GmaoDemandes), HttpGet("demandes")]
    public Task<object> Demandes(StatutDemandeIntervention? statut, int? equipementId, bool? aValider) => service.Demandes(statut, equipementId, aValider);
    [Module(Modules.GmaoDemandes), HttpPost("demandes")]
    public Task<object> CreerDemande(DemandeInterventionSaisie s) => service.CreerDemande(s);
    [Module(Modules.GmaoDemandes), HttpPost("demandes/{id:int}/decision")]
    public Task<object> Decider(int id, DecisionDemandeSaisie s) => service.DeciderDemande(id, s);
    // Réception des travaux : le demandeur valide ou refuse, même avec la seule consultation des demandes (vérifié par le service)
    [Module(Modules.GmaoDemandes), Droit(ActionDroit.Lire), HttpPost("demandes/{id:int}/validation")]
    public Task<object> Validation(int id, ValidationTravauxSaisie s) => service.ValiderTravaux(id, s);

    // Ordres de travail
    [HttpGet("ordres")]
    public Task<object> Ordres(StatutOrdreTravail? statut, bool? ouverts, int? equipementId, int? technicienId, TypeMaintenance? type,
        DateOnly? du, DateOnly? au, string? q, int page = 1, int taille = 100) =>
        service.Ordres(statut, ouverts, equipementId, technicienId, type, du, au, q, page, taille);
    [HttpGet("ordres/{id:int}")]
    public Task<object> Ordre(int id) => service.OrdreDetail(id);
    [HttpPost("ordres")]
    public Task<object> CreerOrdre(OrdreTravailSaisie s) => service.EnregistrerOrdre(null, s);
    [HttpPut("ordres/{id:int}")]
    public Task<object> ModifierOrdre(int id, OrdreTravailSaisie s) => service.EnregistrerOrdre(id, s);
    [HttpPut("ordres/{id:int}/realisation")]
    public Task<object> Realisation(int id, RealisationSaisie s) => service.Realisation(id, s);
    // Droit vérifié par le service : annuler = suppression, autres états = modification
    [Droit(ActionDroit.Lire), HttpPost("ordres/{id:int}/etat")]
    public Task<object> Etat(int id, EtatOrdreSaisie s) => service.Etat(id, s);
    [HttpPut("ordres/{id:int}/taches/{tacheId:int}")]
    public Task<object> Tache(int id, int tacheId, TacheOtSaisie s) => service.CocherTache(id, tacheId, s);
    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/main-oeuvre")]
    public Task<object> MainOeuvre(int id, MainOeuvreSaisie s) => service.AjouterMainOeuvre(id, s);
    [Droit(ActionDroit.Modifier), HttpDelete("ordres/{id:int}/main-oeuvre/{ligneId:int}")]
    public Task<object> SupprimerMainOeuvre(int id, int ligneId) => service.SupprimerMainOeuvre(id, ligneId);
    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/pieces")]
    public Task<object> Piece(int id, PieceOtSaisie s) => service.AjouterPiece(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/pieces/{pieceId:int}/consommer")]
    public Task<object> Consommer(int id, int pieceId) => service.ConsommerPiece(id, pieceId);
    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/pieces/{pieceId:int}/retourner")]
    public Task<object> Retourner(int id, int pieceId) => service.RetournerPiece(id, pieceId);
    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/couts")]
    public Task<object> CoutExterne(int id, CoutExterneSaisie s) => service.AjouterCoutExterne(id, s);
    [Droit(ActionDroit.Modifier), HttpDelete("ordres/{id:int}/couts/{ligneId:int}")]
    public Task<object> SupprimerCoutExterne(int id, int ligneId) => service.SupprimerCoutExterne(id, ligneId);

    [HttpGet("planning")]
    public Task<object> Planning(DateOnly du, DateOnly au, int? depotId, int? technicienId) => service.Planning(du, au, depotId, technicienId);
    [HttpGet("indicateurs")]
    public Task<object> Indicateurs(DateOnly du, DateOnly au, int? depotId, int? familleId) => service.Indicateurs(du, au, depotId, familleId);

    // Supervision des équipements connectés
    [HttpGet("supervision")]
    public Task<object> Supervision(bool? actives, NiveauAlarme? niveau, int? equipementId, int jours = 7) => supervision.VueEnsemble(actives, niveau, equipementId, jours);
    [HttpGet("equipements/{id:int}/connexions")]
    public Task<object> Connexions(int id) => supervision.Connexions(id);
    [Droit(ActionDroit.Creer), HttpPost("equipements/{id:int}/connexions")]
    public Task<object> CreerConnexion(int id, ConnexionSaisie s) => supervision.EnregistrerConnexion(null, id, s);
    [HttpPut("connexions/{id:int}")]
    public Task<object> ModifierConnexion(int id, ConnexionSaisie s) => supervision.EnregistrerConnexion(id, 0, s);
    [HttpDelete("connexions/{id:int}")]
    public Task<object> SupprimerConnexion(int id) => supervision.SupprimerConnexion(id);
    [HttpPost("connexions/{id:int}/jeton")]
    public Task<object> NouveauJeton(int id) => supervision.NouveauJeton(id);
    [HttpPost("connexions/{id:int}/tester")]
    public Task<object> Tester(int id) => supervision.Tester(id);
    [Droit(ActionDroit.Lire), HttpPost("connexions/{id:int}/simuler")]
    public Task<object> Simuler(int id, SimulationSaisie s) => supervision.Simuler(id, s);
    [HttpPost("alarmes/{id:int}/acquitter")]
    public Task<object> Acquitter(int id) => supervision.Acquitter(id);
    [HttpPost("alarmes/{id:int}/clore")]
    public Task<object> Clore(int id) => supervision.Clore(id);

    // Import / export Excel (équipements, ordres de travail et plans préventifs)
    [Droit(ActionDroit.Lire), HttpGet("excel/modele")]
    public IActionResult ModeleExcel([FromServices] ExcelGestion excel) =>
        File(Erp.Core.Services.Xlsx.Ecrire(excel.ModeleEquipements()), ExcelGestion.TypeXlsx, "modele-equipements.xlsx");
    [Droit(ActionDroit.Lire), HttpGet("excel/export")]
    public async Task<IActionResult> ExportExcel([FromServices] ExcelGestion excel, bool reformes = false, DateOnly? du = null, DateOnly? au = null) =>
        File(await excel.ExporterGmao(reformes, du, au), ExcelGestion.TypeXlsx, $"equipements-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    /// <summary>Import d'un classeur : simulation = vérification sans rien enregistrer.</summary>
    [Droit(ActionDroit.Creer), HttpPost("excel/import"), RequestSizeLimit(20_000_000)]
    public async Task<ResultatImportExcel> ImportExcel([FromServices] ExcelGestion excel, IFormFile fichier, [FromForm] bool mettreAJour = true, [FromForm] bool simulation = true)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Choisissez un fichier Excel (.xlsx).");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        ms.Position = 0;
        return await excel.ImporterEquipements(ms, mettreAJour, simulation);
    }
}
