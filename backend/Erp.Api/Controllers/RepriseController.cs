using Erp.Core.Domain;
using Erp.Api.Services;
using Erp.Api.Services.Reprise;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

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

public record LancementExcel(string Jeton, List<string> Feuilles, bool MettreAJour, DateOnly? FacturesDepuis);

/// <summary>
/// Migration par fichiers Excel : modèle à remplir, export des données au même format, analyse d'un classeur puis import
/// (tiers, dépôts, familles, articles, stocks, factures clients et fournisseurs, règlements, plan comptable, employés).
/// </summary>
[ApiController]
[Route("api/reprise/excel")]
[Module(Modules.Reprise)]
public class RepriseExcelController(MoteurReprise moteur, ExcelDonnees donnees, IMemoryCache cache) : ControllerBase
{
    const string TypeXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Droit(ActionDroit.Lire), HttpGet("modele")]
    public IActionResult Modele() =>
        File(Erp.Core.Services.Xlsx.Ecrire(ModeleExcel.Toutes.Select(ModeleExcel.Vide).Append(ModeleExcel.Notice())), TypeXlsx, "modele-import-erp.xlsx");

    [Droit(ActionDroit.Lire), HttpGet("feuilles")]
    public object Feuilles() => ModeleExcel.Toutes.Select(f => new { f.Cle, f.Nom, f.Description, Colonnes = f.Colonnes.Select(c => new { c.Entete, c.Obligatoire, c.Aide }) });

    [Droit(ActionDroit.Lire), HttpGet("export")]
    public async Task<IActionResult> Export(string? feuilles, DateOnly? du, DateOnly? au)
    {
        var liste = (feuilles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return File(await donnees.Exporter(liste, du, au), TypeXlsx, $"export-erp-{DateTime.Now:yyyyMMdd-HHmm}.xlsx");
    }

    /// <summary>Lit le classeur envoyé et rend, par feuille reconnue, le nombre de lignes, les colonnes reconnues ou manquantes et les anomalies.</summary>
    [Droit(ActionDroit.Lire), HttpPost("analyser"), RequestSizeLimit(60_000_000)]
    public async Task<object> Analyser(IFormFile fichier)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Choisissez un fichier Excel (.xlsx).");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        ms.Position = 0;
        var classeur = ClasseurReprise.Lire(ms);
        if (classeur.Feuilles.Count == 0)
            throw new ErreurMetier("Aucune feuille reconnue : nommez les feuilles comme dans le modèle (Tiers, Articles, Stocks, Factures, Plan comptable, Employés…).");
        var jeton = Guid.NewGuid().ToString("N");
        cache.Set("excel:" + jeton, classeur, TimeSpan.FromHours(2));
        return new { Jeton = jeton, Fichier = fichier.FileName, classeur.Analyse, classeur.Ignorees };
    }

    /// <summary>
    /// Importe les feuilles choisies : plan comptable et employés tout de suite, le reste (tiers, articles, stocks, factures…)
    /// par le moteur de reprise en arrière-plan (suivi par /api/reprise/etat). Relançable sans doublon.
    /// </summary>
    [HttpPost("lancer")]
    public async Task<object> Lancer(LancementExcel l)
    {
        if (!cache.TryGetValue("excel:" + l.Jeton, out ClasseurReprise? classeur) || classeur == null)
            throw new ErreurMetier("Fichier expiré : renvoyez-le pour une nouvelle analyse.");
        var f = l.Feuilles.ToHashSet();
        var resultats = new List<ResultatImport>();
        if (f.Contains(ModeleExcel.PlanComptable.Cle)) resultats.Add(await donnees.PlanComptable(classeur.Lignes(ModeleExcel.PlanComptable), l.MettreAJour));
        if (f.Contains(ModeleExcel.Employes.Cle)) resultats.Add(await donnees.Employes(classeur.Lignes(ModeleExcel.Employes), l.MettreAJour));
        var o = new OptionsReprise(Tiers: f.Contains("tiers"), Articles: f.Contains("articles"), Depots: f.Contains("depots") || f.Contains("stocks"), Stocks: f.Contains("stocks"),
            Factures: f.Contains("factures"), Paiements: f.Contains("reglements"), DepotId: null, FacturesDepuis: l.FacturesDepuis, MettreAJour: l.MettreAJour,
            Familles: f.Contains("familles"), FacturesAchat: f.Contains("facturesachat"));
        var moteurUtile = o.Tiers || o.Articles || o.Depots || o.Stocks || o.Factures || o.Familles || o.FacturesAchat;
        if (moteurUtile) moteur.Lancer(_ => new SourceExcel(classeur), o, User.Identity?.Name);
        return new { Resultats = resultats, Lance = moteurUtile };
    }
}
