using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>Immobilisations : registre, acquisitions, mise en service, affectations, amortissements, dépréciations, sorties, inventaires, états.</summary>
[ApiController]
[Route("api/immobilisations")]
[Module(Modules.Immobilisations)]
public class ImmobilisationsController(ImmobilisationService service) : ControllerBase
{
    [HttpGet("contexte")] public Task<object> Contexte() => service.Contexte();
    [HttpGet("tableau-de-bord")] public Task<object> TableauDeBord() => service.TableauDeBord();

    [HttpGet] public Task<object> Registre(string? q, int? categorieId, StatutImmobilisation? statut, int? depotId, int? serviceId, bool? totalementAmorties, int page = 1) =>
        service.Registre(q, categorieId, statut, depotId, serviceId, totalementAmorties, page);
    [HttpGet("{id:int}")] public Task<object> Detail(int id) => service.Detail(id);
    [HttpPost] public Task<object> Creer(ImmobilisationSaisie s) => service.Enregistrer(null, s);
    [HttpPut("{id:int}")] public Task<object> Modifier(int id, ImmobilisationSaisie s) => service.Enregistrer(id, s);
    [HttpDelete("{id:int}")] public Task<object> Supprimer(int id) => service.Supprimer(id);

    [HttpPost("{id:int}/mise-en-service")] public Task<object> MiseEnService(int id, MiseEnServiceSaisie s) => service.MettreEnService(id, s);
    [HttpPost("{id:int}/annuler-mise-en-service")] public Task<object> AnnulerMiseEnService(int id) => service.AnnulerMiseEnService(id);
    [HttpPost("{id:int}/affectation")] public Task<object> Affecter(int id, AffectationImmoSaisie s) => service.Affecter(id, s);
    [HttpPost("{id:int}/depreciation")] public Task<object> Deprecier(int id, DepreciationSaisie s) => service.Deprecier(id, s);
    [HttpPost("{id:int}/revision")] public Task<object> Reviser(int id, RevisionPlanSaisie s) => service.Reviser(id, s);
    [HttpPost("{id:int}/couts")] public Task<object> AjouterCout(int id, AjoutCoutSaisie s) => service.AjouterCout(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("{id:int}/sortie")] public Task<object> Sortir(int id, SortieImmoSaisie s) => service.Sortir(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("{id:int}/annuler-sortie")] public Task<object> AnnulerSortie(int id) => service.AnnulerSortie(id);

    // Achats et GMAO
    [HttpPost("depuis-stock")] public Task<object> DepuisStock(StockImmoSaisie s) => service.DepuisStock(s);
    [HttpGet("a-immobiliser")] public Task<object> AImmobiliser(int jours = 365, bool tout = false) => service.AImmobiliser(jours, tout);
    [HttpPost("depuis-achat")] public Task<object> DepuisAchat(AcquisitionAchatSaisie s) => service.DepuisAchat(s);
    [Droit(ActionDroit.Creer), HttpGet("modele-equipement/{equipementId:int}")] public Task<object> ModeleEquipement(int equipementId) => service.ModeleDepuisEquipement(equipementId);
    /// <summary>Lu par la fiche équipement GMAO : vide sans droit sur les immobilisations.</summary>
    [LectureLibre, HttpGet("par-equipement/{equipementId:int}")] public Task<object> ParEquipement(int equipementId) => service.ParEquipement(equipementId);

    // Catégories
    [HttpPost("categories")] public Task<object> CreerCategorie(CategorieImmoSaisie s) => service.EnregistrerCategorie(null, s);
    [HttpPut("categories/{id:int}")] public Task<object> ModifierCategorie(int id, CategorieImmoSaisie s) => service.EnregistrerCategorie(id, s);

    // Dotations
    [HttpGet("dotations")] public Task<object> Dotations() => service.Dotations();
    [HttpGet("dotations/apercu")] public Task<object> Apercu(DateOnly au) => service.ApercuDotations(au);
    [HttpPost("dotations")] public Task<object> Generer(GenerationDotationsSaisie s) => service.GenererDotations(s);
    [HttpDelete("dotations/{id:int}")] public Task<object> AnnulerDotations(int id) => service.AnnulerDotations(id);

    // Inventaire physique
    [HttpGet("inventaires")] public Task<object> Inventaires() => service.Inventaires();
    [HttpGet("inventaires/{id:int}")] public Task<object> Inventaire(int id) => service.Inventaire(id);
    [HttpPost("inventaires")] public Task<object> CreerInventaire(InventaireImmoSaisie s) => service.CreerInventaire(s);
    [HttpPost("inventaires/{id:int}/constats")] public Task<object> Constater(int id, ConstatSaisie s) => service.Constater(id, s);
    [HttpPost("inventaires/{id:int}/cloture")] public Task<object> Cloturer(int id, bool appliquerDeplacements = true) => service.CloturerInventaire(id, appliquerDeplacements);

    // Import / export Excel (registre des immobilisations)
    [Droit(ActionDroit.Lire), HttpGet("excel/modele")]
    public IActionResult ModeleExcel([FromServices] ExcelGestion excel) =>
        File(Erp.Core.Services.Xlsx.Ecrire(excel.ModeleImmo()), ExcelGestion.TypeXlsx, "modele-immobilisations.xlsx");
    [Droit(ActionDroit.Lire), HttpGet("excel/export")]
    public async Task<IActionResult> ExportExcel([FromServices] ExcelGestion excel, bool sorties = false) =>
        File(await excel.ExporterImmo(sorties), ExcelGestion.TypeXlsx, $"immobilisations-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    /// <summary>Import d'un classeur : simulation = vérification sans rien enregistrer.</summary>
    [Droit(ActionDroit.Creer), HttpPost("excel/import"), RequestSizeLimit(20_000_000)]
    public async Task<ResultatImportExcel> ImportExcel([FromServices] ExcelGestion excel, IFormFile fichier, [FromForm] bool mettreAJour = true, [FromForm] bool simulation = true)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Choisissez un fichier Excel (.xlsx).");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        ms.Position = 0;
        return await excel.ImporterImmo(ms, mettreAJour, simulation);
    }

    // États
    [HttpGet("tableau")] public Task<object> Tableau(DateOnly du, DateOnly au) => service.Tableau(du, au);
    [HttpGet("etiquettes")] public Task<object> Etiquettes([FromQuery] List<int> ids) => service.Etiquettes(ids);
}
