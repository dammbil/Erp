using Erp.Core.Domain;
using Erp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

public record ConnexionDolibarr(string Url, string Cle);

/// <summary>Reprise des données d'un Dolibarr existant (lecture seule par son API REST).</summary>
[ApiController]
[Route("api/reprise/dolibarr")]
[Module(Modules.Reprise)]
public class RepriseController(RepriseDolibarr reprise, EtatReprise etat) : ControllerBase
{
    [Droit(ActionDroit.Lire), HttpPost("tester")]
    public Task<object> Tester(ConnexionDolibarr c) => reprise.Tester(c.Url, c.Cle);

    [HttpPost("lancer")]
    public object Lancer(ReprisDolibarr p) { reprise.Lancer(p, User.Identity?.Name); return new { lance = true }; }

    [HttpGet("etat")]
    public object Etat() => new
    {
        etat.EnCours, etat.Etape, etat.Debut, etat.Fin, etat.Erreur,
        Compteurs = etat.Compteurs.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value),
        Journal = etat.Journal.Reverse().Take(300).ToList()
    };
}
