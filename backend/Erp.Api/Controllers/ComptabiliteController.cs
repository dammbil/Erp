using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

public record ValidationSaisie(List<int> Ids);
public record ContrePassationSaisie(DateOnly? Date);
public record VerrouillageSaisie(DateOnly Jusquau);
public record PeriodeSaisie(DateOnly Du, DateOnly Au);

[ApiController]
[Route("api/comptabilite")]
[Module(Modules.Comptabilite)]
public class ComptabiliteController(ComptabiliteService service) : ControllerBase
{
    static DateOnly Debut(DateOnly? d) => d ?? new DateOnly(DateTime.Today.Year, 1, 1);
    static DateOnly Fin(DateOnly? d) => d ?? DateOnly.FromDateTime(DateTime.Today);

    [HttpGet("plan")] public Task<object> Plan() => service.Plan();
    [LectureLibre, HttpGet("plan/choix")] public Task<object> Choix() => service.Choix();
    [HttpPost("plan")] public Task<CompteComptable> CreerCompte(CompteSaisie s) => service.EnregistrerCompte(null, s);
    [HttpPut("plan/{id:int}")] public Task<CompteComptable> ModifierCompte(int id, CompteSaisie s) => service.EnregistrerCompte(id, s);

    [HttpGet("journaux")] public Task<object> Journaux() => service.Journaux();
    [HttpGet("exercices")] public Task<object> Exercices() => service.Exercices();
    [HttpPost("exercices")] public Task<ExerciceComptable> CreerExercice(ExerciceSaisie s) => service.CreerExercice(s);
    [Droit(ActionDroit.Modifier), HttpPost("exercices/{id:int}/verrouiller")]
    public Task<ExerciceComptable> Verrouiller(int id, VerrouillageSaisie s) => service.Verrouiller(id, s.Jusquau);
    [Droit(ActionDroit.Modifier), HttpPost("exercices/{id:int}/cloturer")]
    public Task<object> Cloturer(int id) => service.Cloturer(id);

    [HttpGet("ecritures")]
    public Task<object> Ecritures(string? journal, DateOnly? du, DateOnly? au, string? compte, StatutEcriture? statut, string? q, int page = 1,
        string? numero = null, int? tierId = null, string? source = null, decimal? montantMin = null, decimal? montantMax = null) =>
        service.Ecritures(journal, du, au, compte, statut, q, page, numero, tierId, source, montantMin, montantMax);
    [HttpPost("ecritures")] public Task<EcritureComptable> Creer(EcritureSaisie s) => service.Saisir(null, s);
    [HttpPut("ecritures/{id:int}")] public Task<EcritureComptable> Modifier(int id, EcritureSaisie s) => service.Saisir(id, s);
    [HttpDelete("ecritures/{id:int}")] public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }
    [Droit(ActionDroit.Modifier), HttpPost("ecritures/valider-tout")]
    public Task<object> ValiderTout(FiltreEcritures f) => service.ValiderTout(f, f.DureeMaxSecondes);
    [Droit(ActionDroit.Modifier), HttpPost("ecritures/valider")]
    public async Task<object> Valider(ValidationSaisie s) => new { Validees = await service.Valider(s.Ids ?? []) };
    [Droit(ActionDroit.Modifier), HttpPost("ecritures/{id:int}/contre-passer")]
    public Task<EcritureComptable> ContrePasser(int id, ContrePassationSaisie s) => service.ContrePasser(id, s.Date);

    [Droit(ActionDroit.Modifier), HttpPost("lettrage")]
    public async Task<object> Lettrer(LettrageSaisie s) => new { Code = await service.Lettrer(s) };
    [Droit(ActionDroit.Modifier), HttpDelete("lettrage/{code}")]
    public async Task<IActionResult> Delettrer(string code) { await service.Delettrer(code); return NoContent(); }

    [HttpGet("a-comptabiliser")]
    public Task<object> AComptabiliser(DateOnly? du, DateOnly? au) => service.AComptabiliser(Debut(du), Fin(au));
    [Droit(ActionDroit.Creer), HttpPost("comptabiliser")]
    public Task<object> Comptabiliser(ComptabilisationSaisie s) => service.Comptabiliser(s);

    [HttpGet("grand-livre")]
    public Task<object> GrandLivre(string? compte, DateOnly? du, DateOnly? au, int? tierId, bool brouillard = false,
        string? journal = null, string? lettrage = null, string? q = null, decimal? montantMin = null, decimal? montantMax = null) =>
        service.GrandLivre(compte ?? "", Debut(du), Fin(au), brouillard, tierId, journal, lettrage, q, montantMin, montantMax);
    [HttpGet("balance-auxiliaire")]
    public Task<object> BalanceAuxiliaire(DateOnly? du, DateOnly? au, bool fournisseurs = false, bool brouillard = false, bool nonSoldes = false,
        int? tierId = null, string? q = null, string? collectif = null, string? sens = null, decimal? soldeMin = null, decimal? soldeMax = null) =>
        service.BalanceAuxiliaire(fournisseurs, Debut(du), Fin(au), brouillard, nonSoldes, tierId, q, collectif, sens, soldeMin, soldeMax);

    [HttpGet("affectations/familles")] public Task<object> AffectationsFamilles() => service.AffectationsFamilles();
    [Droit(ActionDroit.Modifier), HttpPut("affectations/familles/{id:int}")]
    public Task<object> AffecterFamille(int id, AffectationArticle s) => service.AffecterFamille(id, s);
    [HttpGet("affectations/articles")]
    public Task<object> AffectationsArticles(string? q, int? familleId, bool sansCompte = false, int page = 1) => service.AffectationsArticles(q, familleId, sansCompte, page);
    [Droit(ActionDroit.Modifier), HttpPost("affectations/articles")]
    public async Task<object> AffecterArticles(AffectationLot s) => new { Modifies = await service.AffecterArticles(s) };
    [HttpGet("affectations/tiers")]
    public Task<object> AffectationsTiers(string? q, bool fournisseurs = false, int page = 1) => service.AffectationsTiers(fournisseurs, q, page);
    [Droit(ActionDroit.Modifier), HttpPut("affectations/tiers/{id:int}")]
    public Task<object> AffecterTiers(int id, AffectationTiers s) => service.AffecterTiers(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("affectations/tiers/generer")]
    public async Task<object> GenererAuxiliaires(GenerationAuxiliaires s) => new { Modifies = await service.GenererAuxiliaires(s) };
    [HttpGet("balance")]
    public Task<object> Balance(DateOnly? du, DateOnly? au, int? niveau, bool brouillard = false) => service.Balance(Debut(du), Fin(au), niveau, brouillard);
    [HttpGet("bilan")]
    public Task<object> Bilan(DateOnly? au, bool brouillard = false) => service.Bilan(Fin(au), brouillard);
    [HttpGet("resultat")]
    public Task<object> Resultat(DateOnly? du, DateOnly? au, bool brouillard = false) => service.Resultat(Debut(du), Fin(au), brouillard);
    [HttpGet("tva")]
    public Task<object> Tva(DateOnly? du, DateOnly? au, bool brouillard = false) => service.Tva(Debut(du), Fin(au), brouillard);
    [Droit(ActionDroit.Creer), HttpPost("tva/liquider")]
    public Task<EcritureComptable> LiquiderTva(PeriodeSaisie s) => service.LiquiderTva(s.Du, s.Au);

    [HttpGet("export.csv")]
    public async Task<IActionResult> Export(DateOnly? du, DateOnly? au) =>
        File(await service.Export(Debut(du), Fin(au)), "text/csv; charset=utf-8", $"ecritures-{Debut(du):yyyyMMdd}-{Fin(au):yyyyMMdd}.csv");

    [HttpGet("parametres")] public Task<ParametresComptables> Parametres() => service.LireParametres();
    [Droit(ActionDroit.Modifier), HttpPut("parametres")] public Task<ParametresComptables> MajParametres(ParametresComptables s) => service.MajParametres(s);
}
