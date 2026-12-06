using Erp.Core.Domain;
using Erp.Api.Services;
using Erp.Api.Services.Reprise;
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

public record RepriseOdoo(ConnexionOdoo Connexion, OptionsReprise Options);
public record RepriseSage(ConnexionSage Connexion, OptionsReprise Options);
public record RepriseAsm(ConnexionAsm Connexion, OptionsReprise Options);

/// <summary>Reprise d'Odoo (API JSON-RPC) et de Sage 100 (base SQL Server), en lecture seule, même logique que Dolibarr.</summary>
[ApiController]
[Route("api/reprise")]
[Module(Modules.Reprise)]
public class RepriseExterneController(MoteurReprise moteur, EtatReprise etat, IServiceProvider sp) : ControllerBase
{
    [HttpGet("etat")]
    public object Etat() => new
    {
        etat.EnCours, etat.Etape, etat.Debut, etat.Fin, etat.Erreur,
        Compteurs = etat.Compteurs.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value),
        Journal = etat.Journal.Reverse().Take(300).ToList()
    };

    [Droit(ActionDroit.Lire), HttpPost("odoo/tester")]
    public Task<object> TesterOdoo(ConnexionOdoo c) => new SourceOdoo(sp.GetRequiredService<OdooClient>(), c).Tester();

    [HttpPost("odoo/lancer")]
    public object LancerOdoo(RepriseOdoo r)
    {
        moteur.Lancer(s => new SourceOdoo(s.GetRequiredService<OdooClient>(), r.Connexion), r.Options, User.Identity?.Name);
        return new { lance = true };
    }

    [Droit(ActionDroit.Lire), HttpPost("sage/tester")]
    public Task<object> TesterSage(ConnexionSage c) => new SourceSage(c).Tester();

    [HttpPost("sage/lancer")]
    public object LancerSage(RepriseSage r)
    {
        moteur.Lancer(_ => new SourceSage(r.Connexion), r.Options, User.Identity?.Name);
        return new { lance = true };
    }

    [Droit(ActionDroit.Lire), HttpPost("asm/tester")]
    public Task<object> TesterAsm(ConnexionAsm c) => new SourceAsm(c).Tester();

    [HttpPost("asm/lancer")]
    public object LancerAsm(RepriseAsm r)
    {
        moteur.Lancer(_ => new SourceAsm(r.Connexion), r.Options, User.Identity?.Name);
        return new { lance = true };
    }
}
