using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>Parc automobile : véhicules (équipements GMAO), affectations, carburant, échéances, assurances, sinistres, dépenses, réservations, coûts.</summary>
[ApiController]
[Route("api/parc")]
[Module(Modules.Parc)]
public class ParcController(ParcService service) : ControllerBase
{
    // Lu par les gestionnaires du parc et par les demandeurs de véhicules : droit contrôlé par le service
    [LectureLibre, HttpGet("contexte")] public Task<object> Contexte() => service.Contexte();
    [HttpGet("tableau-de-bord")] public Task<object> TableauDeBord(int? depotId) => service.TableauDeBord(depotId);

    // Véhicules
    [HttpGet("vehicules")] public Task<object> Vehicules(string? q, StatutVehicule? statut, CategorieVehicule? categorie, int? depotId, string? disponibilite) =>
        service.Vehicules(q, statut, categorie, depotId, disponibilite);
    [HttpGet("vehicules/{id:int}")] public Task<object> Vehicule(int id) => service.Vehicule(id);
    [HttpPost("vehicules")] public Task<object> Creer(VehiculeSaisie s) => service.Enregistrer(null, s);
    [HttpPut("vehicules/{id:int}")] public Task<object> Modifier(int id, VehiculeSaisie s) => service.Enregistrer(id, s);
    [HttpDelete("vehicules/{id:int}")] public Task<object> Supprimer(int id) => service.Supprimer(id);
    [HttpPost("vehicules/{id:int}/kilometrage")] public Task<object> Releve(int id, KmSaisie s) => service.Releve(id, s);
    [HttpPost("vehicules/{id:int}/affectation")] public Task<object> Affecter(int id, AffectationVehiculeSaisie s) => service.Affecter(id, s);
    [HttpPost("vehicules/{id:int}/fin-affectation")] public Task<object> FinAffectation(int id, FinAffectationSaisie s) => service.FinAffectation(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("vehicules/{id:int}/reforme")] public Task<object> Reformer(int id, ReformeVehiculeSaisie s) => service.Reformer(id, s);
    [HttpGet("vehicules/{id:int}/carnet")] public Task<object> Carnet(int id) => service.Carnet(id);

    // Conducteurs
    [HttpGet("conducteurs")] public Task<object> Conducteurs() => service.Conducteurs();
    [Droit(ActionDroit.Modifier), HttpPost("permis")] public Task<object> Permis(PermisSaisie s) => service.EnregistrerPermis(s);

    // Carburant
    [HttpGet("pleins")] public Task<object> Pleins(int? vehiculeId, DateOnly? du, DateOnly? au, bool anomalies = false) => service.Pleins(vehiculeId, du, au, anomalies);
    [HttpPost("pleins")] public Task<object> AjouterPlein(PleinSaisie s) => service.AjouterPlein(s);
    [HttpDelete("pleins/{id:int}")] public Task<object> SupprimerPlein(int id) => service.SupprimerPlein(id);
    [Droit(ActionDroit.Creer), HttpPost("pleins/import")] public Task<object> Importer(ImportCarburantSaisie s) => service.ImporterPleins(s);
    [HttpGet("cartes")] public Task<object> Cartes() => service.Cartes();
    [HttpPost("cartes")] public Task<object> CreerCarte(CarteCarburantSaisie s) => service.EnregistrerCarte(null, s);
    [HttpPut("cartes/{id:int}")] public Task<object> ModifierCarte(int id, CarteCarburantSaisie s) => service.EnregistrerCarte(id, s);

    // Échéances et assurances
    [HttpGet("echeances")] public Task<object> Echeances(string? etat, int? vehiculeId) => service.Echeances(etat, vehiculeId);
    [HttpPost("echeances")] public Task<object> CreerEcheance(EcheanceVehiculeSaisie s) => service.EnregistrerEcheance(null, s);
    [HttpPut("echeances/{id:int}")] public Task<object> ModifierEcheance(int id, EcheanceVehiculeSaisie s) => service.EnregistrerEcheance(id, s);
    [HttpDelete("echeances/{id:int}")] public Task<object> SupprimerEcheance(int id) => service.SupprimerEcheance(id);
    [HttpPost("assurances")] public Task<object> CreerAssurance(AssuranceSaisie s) => service.EnregistrerAssurance(null, s);
    [HttpPut("assurances/{id:int}")] public Task<object> ModifierAssurance(int id, AssuranceSaisie s) => service.EnregistrerAssurance(id, s);
    [HttpDelete("assurances/{id:int}")] public Task<object> SupprimerAssurance(int id) => service.SupprimerAssurance(id);

    // Sinistres
    [HttpGet("sinistres")] public Task<object> Sinistres(StatutSinistre? statut, int? vehiculeId, bool ouverts = false) => service.Sinistres(statut, vehiculeId, ouverts);
    [HttpGet("sinistres/{id:int}")] public Task<object> Sinistre(int id) => service.Sinistre(id);
    [HttpPost("sinistres")] public Task<object> CreerSinistre(SinistreSaisie s) => service.EnregistrerSinistre(null, s);
    [HttpPut("sinistres/{id:int}")] public Task<object> ModifierSinistre(int id, SinistreSaisie s) => service.EnregistrerSinistre(id, s);
    [HttpPost("sinistres/{id:int}/reparation")] public Task<object> Reparation(int id) => service.DemanderReparation(id);

    // Dépenses
    [HttpGet("depenses")] public Task<object> Depenses(int? vehiculeId, TypeDepenseVehicule? type, DateOnly? du, DateOnly? au) => service.Depenses(vehiculeId, type, du, au);
    [HttpPost("depenses")] public Task<object> CreerDepense(DepenseVehiculeSaisie s) => service.EnregistrerDepense(null, s);
    [HttpPut("depenses/{id:int}")] public Task<object> ModifierDepense(int id, DepenseVehiculeSaisie s) => service.EnregistrerDepense(id, s);
    [HttpDelete("depenses/{id:int}")] public Task<object> SupprimerDepense(int id) => service.SupprimerDepense(id);

    // Coûts
    [HttpGet("couts")] public Task<object> Couts(DateOnly du, DateOnly au, int? depotId, CategorieVehicule? categorie) => service.CoutsParc(du, au, depotId, categorie);

    // Réservations (module « parc-reservations » : demandeurs et gestionnaires)
    [Module(Modules.ParcReservations), HttpGet("reservations")]
    public Task<object> Reservations(StatutReservationVehicule? statut, bool miennes = false, DateTime? du = null, DateTime? au = null) => service.Reservations(statut, miennes, du, au);
    [Module(Modules.ParcReservations), HttpGet("reservations/disponibles")]
    public Task<object> Disponibles(DateTime debut, DateTime fin, int? sauf) => service.Disponibles(debut, fin, sauf);
    [Module(Modules.ParcReservations), HttpPost("reservations")] public Task<object> Reserver(ReservationSaisie s) => service.Reserver(s);
    [Module(Modules.ParcReservations), HttpPost("reservations/{id:int}/decision")] public Task<object> Decider(int id, DecisionReservationSaisie s) => service.Decider(id, s);
    [Module(Modules.ParcReservations), HttpPost("reservations/{id:int}/sortie")] public Task<object> Sortie(int id, MouvementReservationSaisie s) => service.Sortie(id, s);
    [Module(Modules.ParcReservations), HttpPost("reservations/{id:int}/retour")] public Task<object> Retour(int id, MouvementReservationSaisie s) => service.Retour(id, s);
    // Le demandeur annule sa propre demande : contrôle fin dans le service
    [Module(Modules.ParcReservations), Droit(ActionDroit.Lire), HttpPost("reservations/{id:int}/annulation")] public Task<object> Annuler(int id) => service.AnnulerReservation(id);

    /// <summary>Lu par la fiche équipement GMAO : véhicule lié (vide sans le module).</summary>
    [LectureLibre, HttpGet("par-equipement/{equipementId:int}")] public Task<object> ParEquipement(int equipementId) => service.ParEquipement(equipementId);

    // Import / export Excel (véhicules, pleins, échéances, assurances, dépenses et sinistres)
    [Droit(ActionDroit.Lire), HttpGet("excel/modele")]
    public IActionResult ModeleExcel([FromServices] ExcelGestion excel) =>
        File(Erp.Core.Services.Xlsx.Ecrire(excel.ModeleVehicules()), ExcelGestion.TypeXlsx, "modele-vehicules.xlsx");
    [Droit(ActionDroit.Lire), HttpGet("excel/export")]
    public async Task<IActionResult> ExportExcel([FromServices] ExcelGestion excel, bool reformes = false, DateOnly? du = null, DateOnly? au = null) =>
        File(await excel.ExporterParc(reformes, du, au), ExcelGestion.TypeXlsx, $"vehicules-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    /// <summary>Import d'un classeur : simulation = vérification sans rien enregistrer.</summary>
    [Droit(ActionDroit.Creer), HttpPost("excel/import"), RequestSizeLimit(20_000_000)]
    public async Task<ResultatImportExcel> ImportExcel([FromServices] ExcelGestion excel, IFormFile fichier, [FromForm] bool mettreAJour = true, [FromForm] bool simulation = true)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Choisissez un fichier Excel (.xlsx).");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        ms.Position = 0;
        return await excel.ImporterVehicules(ms, mettreAJour, simulation);
    }
}
