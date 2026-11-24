using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/articles")]
public class ArticlesController(ErpDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<Article>> Liste(string? q, TypeArticle? type, bool? actif)
    {
        var r = db.Articles.AsNoTracking().Include(a => a.TauxTva).Include(a => a.Famille).Include(a => a.Unite).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(a => a.Code.ToLower().Contains(s) || a.Designation.ToLower().Contains(s));
        }
        if (type != null) r = r.Where(a => a.Type == type);
        if (actif != null) r = r.Where(a => a.Actif == actif);
        return await r.OrderBy(a => a.Code).Take(500).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Article>> Lire(int id) =>
        await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id) is { } a ? a : NotFound();

    [HttpPost]
    public async Task<ActionResult<Article>> Creer(Article a)
    {
        a.Id = 0; a.Famille = null; a.Unite = null; a.TauxTva = null;
        if (await db.Articles.AnyAsync(x => x.Code == a.Code)) return BadRequest(new { message = "Ce code article existe déjà." });
        db.Articles.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Article>> Modifier(int id, Article a)
    {
        var ex = await db.Articles.FindAsync(id);
        if (ex == null) return NotFound();
        a.Id = id;
        db.Entry(ex).CurrentValues.SetValues(a);
        await db.SaveChangesAsync();
        return ex;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var a = await db.Articles.FindAsync(id);
        if (a == null) return NotFound();
        if (await db.LignesDocument.AnyAsync(l => l.ArticleId == id))
        {
            a.Actif = false;
            await db.SaveChangesAsync();
            return Ok(new { message = "Article utilisé dans des documents : il a été désactivé." });
        }
        db.Articles.Remove(a);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Prix, remise et TVA applicables pour un client donné.</summary>
    [HttpGet("~/api/tarif")]
    public async Task<ActionResult<ResultatTarif>> Tarif(int articleId, int? tierId, decimal quantite = 1, DateOnly? date = null)
    {
        var a = await db.Articles.AsNoTracking().Include(x => x.TauxTva).FirstOrDefaultAsync(x => x.Id == articleId);
        if (a == null) return NotFound();
        var t = tierId == null ? null : await db.Tiers.AsNoTracking().Include(x => x.RegimeFiscal).FirstOrDefaultAsync(x => x.Id == tierId);
        var prix = tierId == null ? new List<PrixTier>() : await db.PrixTiers.AsNoTracking().Where(p => p.TierId == tierId && p.ArticleId == articleId).ToListAsync();
        var regles = await db.ReglesRemise.AsNoTracking().Where(r => r.Actif).ToListAsync();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var exo = await db.TauxTva.AsNoTracking().FirstOrDefaultAsync(x => x.Taux == 0 && x.Actif);
        return Tarification.Determiner(a, t, prix, regles, p, date ?? DateOnly.FromDateTime(DateTime.Today), quantite, exo);
    }
}
