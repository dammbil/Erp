using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record PaysSaisie(string? Code, string? Nom, bool Actif = true);
public record LieuSaisie(string? Nom, string? CodePostal, bool Actif = true);

/// <summary>
/// Paramétrage › Pays, gouvernorats et villes : listes proposées à la saisie des adresses (tiers…).
/// Un renommage est reporté sur les fiches qui portaient l'ancien nom ; une suppression n'efface rien sur les fiches.
/// </summary>
[ApiController]
[Route("api/param/geographie")]
[Module(Modules.Parametrage)]
public class GeographieController(ErpDbContext db) : ControllerBase
{
    [LectureLibre, HttpGet]
    public async Task<object> Arbre()
    {
        var pays = await db.PaysReferences.AsNoTracking().OrderBy(p => p.Nom).ToListAsync();
        var gouv = await db.GouvernoratsReference.AsNoTracking().OrderBy(g => g.Nom).ToListAsync();
        var villes = await db.VillesReference.AsNoTracking().OrderBy(v => v.Nom).ToListAsync();
        var usages = await db.Tiers.AsNoTracking().GroupBy(t => t.Pays).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return pays.Select(p => new
        {
            p.Id, p.Code, p.Nom, p.Actif, Tiers = usages.GetValueOrDefault(p.Code),
            Gouvernorats = gouv.Where(g => g.PaysId == p.Id).Select(g => new
            {
                g.Id, g.Nom, g.Actif,
                Villes = villes.Where(v => v.GouvernoratId == g.Id).Select(v => new { v.Id, v.Nom, v.CodePostal, v.Actif }),
            }),
        });
    }

    static string Nom(string? nom, string quoi)
    {
        var n = System.Text.RegularExpressions.Regex.Replace((nom ?? "").Trim(), @"\s+", " ");
        if (n.Length == 0) throw new ErreurMetier($"Le nom du {quoi} est obligatoire.");
        if (n.Length > 100) throw new ErreurMetier($"Nom du {quoi} trop long (100 caractères au plus).");
        return n;
    }

    // ------------------------------------------------------------------ Pays
    async Task<string> CodePays(string? code, int id)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(c, "^[A-Z]{2}$")) throw new ErreurMetier("Code pays : 2 lettres du code ISO (TN, JO, FR…).");
        if (await db.PaysReferences.AnyAsync(p => p.Code == c && p.Id != id)) throw new ErreurMetier($"Le pays {c} existe déjà.");
        return c;
    }

    [HttpPost("pays")]
    public async Task<PaysReference> CreerPays(PaysSaisie s)
    {
        var p = new PaysReference { Code = await CodePays(s.Code, 0), Nom = Nom(s.Nom, "pays"), Actif = s.Actif };
        db.PaysReferences.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    [HttpPut("pays/{id:int}")]
    public async Task<PaysReference> ModifierPays(int id, PaysSaisie s)
    {
        var p = await db.PaysReferences.FindAsync(id) ?? throw new ErreurMetier("Pays introuvable.");
        var code = await CodePays(s.Code, id);
        if (code != p.Code && await db.Tiers.AnyAsync(t => t.Pays == p.Code))
            throw new ErreurMetier($"Le code {p.Code} est porté par des fiches tiers : il ne se change plus (le nom, oui).");
        p.Code = code; p.Nom = Nom(s.Nom, "pays"); p.Actif = s.Actif;
        await db.SaveChangesAsync();
        return p;
    }

    [HttpDelete("pays/{id:int}")]
    public async Task<IActionResult> SupprimerPays(int id)
    {
        var p = await db.PaysReferences.FindAsync(id) ?? throw new ErreurMetier("Pays introuvable.");
        if (await db.Tiers.AnyAsync(t => t.Pays == p.Code))
            throw new ErreurMetier($"Des fiches tiers sont situées en {p.Nom} : désactivez plutôt ce pays (il ne sera plus proposé).");
        var gouv = await db.GouvernoratsReference.Where(g => g.PaysId == id).Select(g => g.Id).ToListAsync();
        await db.VillesReference.Where(v => gouv.Contains(v.GouvernoratId)).ExecuteDeleteAsync();
        await db.GouvernoratsReference.Where(g => g.PaysId == id).ExecuteDeleteAsync();
        db.PaysReferences.Remove(p);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Gouvernorats
    async Task<string> NomGouvernorat(int paysId, string? nom, int id)
    {
        var n = Nom(nom, "gouvernorat");
        var existants = await db.GouvernoratsReference.Where(g => g.PaysId == paysId && g.Id != id).Select(g => g.Nom).ToListAsync();
        if (existants.Any(x => Coordonnees.Egal(x, n))) throw new ErreurMetier($"Le gouvernorat « {n} » existe déjà dans ce pays.");
        return n;
    }

    [Droit(ActionDroit.Creer), HttpPost("pays/{paysId:int}/gouvernorats")]
    public async Task<GouvernoratReference> CreerGouvernorat(int paysId, LieuSaisie s)
    {
        if (!await db.PaysReferences.AnyAsync(p => p.Id == paysId)) throw new ErreurMetier("Pays introuvable.");
        var g = new GouvernoratReference { PaysId = paysId, Nom = await NomGouvernorat(paysId, s.Nom, 0), Actif = s.Actif };
        db.GouvernoratsReference.Add(g);
        await db.SaveChangesAsync();
        return g;
    }

    [HttpPut("gouvernorats/{id:int}")]
    public async Task<object> ModifierGouvernorat(int id, LieuSaisie s)
    {
        var g = await db.GouvernoratsReference.FindAsync(id) ?? throw new ErreurMetier("Gouvernorat introuvable.");
        var nom = await NomGouvernorat(g.PaysId, s.Nom, id);
        var reportes = 0;
        if (nom != g.Nom)
        {
            var pays = await db.PaysReferences.Where(p => p.Id == g.PaysId).Select(p => p.Code).FirstAsync();
            var ancien = g.Nom;
            reportes = await db.Tiers.Where(t => t.Pays == pays && t.Gouvernorat == ancien).ExecuteUpdateAsync(x => x.SetProperty(t => t.Gouvernorat, nom));
        }
        g.Nom = nom; g.Actif = s.Actif;
        await db.SaveChangesAsync();
        return new { g.Id, g.Nom, g.Actif, FichesMisesAJour = reportes };
    }

    [HttpDelete("gouvernorats/{id:int}")]
    public async Task<IActionResult> SupprimerGouvernorat(int id)
    {
        var g = await db.GouvernoratsReference.FindAsync(id) ?? throw new ErreurMetier("Gouvernorat introuvable.");
        await db.VillesReference.Where(v => v.GouvernoratId == id).ExecuteDeleteAsync();
        db.GouvernoratsReference.Remove(g);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Villes
    async Task<(string Nom, string? CodePostal)> Ville(int gouvernoratId, LieuSaisie s, int id)
    {
        var n = Nom(s.Nom, "ville");
        if (await db.VillesReference.Where(v => v.GouvernoratId == gouvernoratId && v.Id != id).Select(v => v.Nom).ToListAsync() is var ex && ex.Any(x => Coordonnees.Egal(x, n)))
            throw new ErreurMetier($"La ville « {n} » existe déjà dans ce gouvernorat.");
        var cp = string.IsNullOrWhiteSpace(s.CodePostal) ? null : s.CodePostal.Trim().ToUpperInvariant();
        var pays = await db.GouvernoratsReference.Where(g => g.Id == gouvernoratId).Select(g => db.PaysReferences.Where(p => p.Id == g.PaysId).Select(p => p.Code).First()).FirstAsync();
        if (Coordonnees.ErreurCodePostal(cp, pays) is { } e) throw new ErreurMetier(e);
        return (n, cp);
    }

    [Droit(ActionDroit.Creer), HttpPost("gouvernorats/{gouvernoratId:int}/villes")]
    public async Task<VilleReference> CreerVille(int gouvernoratId, LieuSaisie s)
    {
        if (!await db.GouvernoratsReference.AnyAsync(g => g.Id == gouvernoratId)) throw new ErreurMetier("Gouvernorat introuvable.");
        var (nom, cp) = await Ville(gouvernoratId, s, 0);
        var v = new VilleReference { GouvernoratId = gouvernoratId, Nom = nom, CodePostal = cp, Actif = s.Actif };
        db.VillesReference.Add(v);
        await db.SaveChangesAsync();
        return v;
    }

    [HttpPut("villes/{id:int}")]
    public async Task<object> ModifierVille(int id, LieuSaisie s)
    {
        var v = await db.VillesReference.FindAsync(id) ?? throw new ErreurMetier("Ville introuvable.");
        var (nom, cp) = await Ville(v.GouvernoratId, s, id);
        var reportes = 0;
        if (nom != v.Nom)
        {
            var g = await db.GouvernoratsReference.AsNoTracking().FirstAsync(x => x.Id == v.GouvernoratId);
            var pays = await db.PaysReferences.Where(p => p.Id == g.PaysId).Select(p => p.Code).FirstAsync();
            var ancien = v.Nom;
            reportes = await db.Tiers.Where(t => t.Pays == pays && t.Gouvernorat == g.Nom && t.Ville == ancien).ExecuteUpdateAsync(x => x.SetProperty(t => t.Ville, nom));
        }
        v.Nom = nom; v.CodePostal = cp; v.Actif = s.Actif;
        await db.SaveChangesAsync();
        return new { v.Id, v.Nom, v.CodePostal, v.Actif, FichesMisesAJour = reportes };
    }

    [HttpDelete("villes/{id:int}")]
    public async Task<IActionResult> SupprimerVille(int id)
    {
        var v = await db.VillesReference.FindAsync(id) ?? throw new ErreurMetier("Ville introuvable.");
        db.VillesReference.Remove(v);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
