using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/depots")]
public class DepotsController(ErpDbContext db, AccesDepots acces) : ControllerBase
{
    /// <summary>Dépôts accessibles à l'utilisateur connecté.</summary>
    [HttpGet]
    public async Task<List<Depot>> Liste(bool? actif) =>
        await (await acces.FiltrerDepots(db.Depots.AsNoTracking().Include(d => d.Zones.OrderBy(z => z.Code))))
            .Where(d => actif == null || d.Actif == actif).OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Code).ToListAsync();

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<Depot> Creer(Depot d)
    {
        d.Id = 0;
        foreach (var z in d.Zones) z.Id = 0;
        if (d.ParDefaut) await db.Depots.ExecuteUpdateAsync(x => x.SetProperty(p => p.ParDefaut, false));
        db.Depots.Add(d);
        await db.SaveChangesAsync();
        return d;
    }

    [HttpPut("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<ActionResult<Depot>> Modifier(int id, Depot saisie)
    {
        var d = await db.Depots.Include(x => x.Zones).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (saisie.ParDefaut && !d.ParDefaut) await db.Depots.ExecuteUpdateAsync(x => x.SetProperty(p => p.ParDefaut, false));
        saisie.Id = id;
        db.Entry(d).CurrentValues.SetValues(saisie);
        foreach (var z in d.Zones.Where(z => saisie.Zones.All(s => s.Id != z.Id)).ToList())
        {
            if (await db.Stocks.AnyAsync(s => s.ZoneId == z.Id && s.Quantite != 0))
                throw new ErreurMetier($"La zone {z.Code} contient du stock : désactivez-la plutôt.");
            db.Zones.Remove(z);
        }
        foreach (var s in saisie.Zones)
        {
            var z = d.Zones.FirstOrDefault(x => x.Id == s.Id && s.Id != 0);
            s.DepotId = id;
            if (z != null) db.Entry(z).CurrentValues.SetValues(s); else { s.Id = 0; d.Zones.Add(s); }
        }
        await db.SaveChangesAsync();
        return d;
    }

    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var d = await db.Depots.Include(x => x.Zones).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (await db.Mouvements.AnyAsync(m => m.DepotId == id) || await db.Documents.AnyAsync(x => x.DepotId == id))
        {
            d.Actif = false;
            await db.SaveChangesAsync();
            return Ok(new { message = "Dépôt utilisé : il a été désactivé." });
        }
        db.Depots.Remove(d);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController]
[Route("api/attributs")]
public class AttributsController(ErpDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<Attribut>> Liste() =>
        db.Attributs.AsNoTracking().Include(a => a.Valeurs.OrderBy(v => v.Ordre)).OrderBy(a => a.Ordre).ToListAsync();

    [HttpPost]
    public async Task<Attribut> Creer(Attribut a)
    {
        a.Id = 0;
        foreach (var v in a.Valeurs) v.Id = 0;
        db.Attributs.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Attribut>> Modifier(int id, Attribut saisie)
    {
        var a = await db.Attributs.Include(x => x.Valeurs).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        saisie.Id = id;
        db.Entry(a).CurrentValues.SetValues(saisie);
        foreach (var v in a.Valeurs.Where(v => saisie.Valeurs.All(s => s.Id != v.Id)).ToList())
        {
            if (await db.ArticleVarianteValeurs.AnyAsync(x => x.AttributValeurId == v.Id))
                throw new ErreurMetier($"La valeur « {v.Libelle} » est utilisée par des variantes.");
            db.AttributValeurs.Remove(v);
        }
        foreach (var s in saisie.Valeurs)
        {
            var v = a.Valeurs.FirstOrDefault(x => x.Id == s.Id && s.Id != 0);
            s.AttributId = id;
            if (v != null) db.Entry(v).CurrentValues.SetValues(s); else { s.Id = 0; a.Valeurs.Add(s); }
        }
        await db.SaveChangesAsync();
        return a;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        if (await db.ArticleAttributs.AnyAsync(x => x.AttributId == id)) throw new ErreurMetier("Attribut utilisé par des articles.");
        await db.Attributs.Where(x => x.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}

public record UtilisateurSaisie(string Login, string NomComplet, RoleUtilisateur Role, bool Actif, bool TousDepots, List<int> DepotIds, string? MotDePasse);

[ApiController]
[Route("api/utilisateurs")]
[Authorize(Roles = "Admin")]
public class UtilisateursController(ErpDbContext db) : ControllerBase
{
    static readonly Microsoft.AspNetCore.Identity.PasswordHasher<Utilisateur> Hasher = new();

    [HttpGet]
    public async Task<object> Liste() => await db.Utilisateurs.AsNoTracking().OrderBy(u => u.Login).Select(u => new
    {
        u.Id, u.Login, u.NomComplet, u.Role, u.Actif, u.TousDepots, DepotIds = u.Depots.Select(d => d.DepotId).ToList()
    }).ToListAsync();

    async Task Appliquer(Utilisateur u, UtilisateurSaisie s)
    {
        if (string.IsNullOrWhiteSpace(s.Login)) throw new ErreurMetier("Identifiant obligatoire.");
        if (await db.Utilisateurs.AnyAsync(x => x.Login == s.Login && x.Id != u.Id)) throw new ErreurMetier("Cet identifiant existe déjà.");
        u.Login = s.Login.Trim(); u.NomComplet = s.NomComplet; u.Role = s.Role; u.Actif = s.Actif;
        u.TousDepots = s.Role == RoleUtilisateur.Admin || s.TousDepots;
        if (!u.TousDepots && s.DepotIds.Count == 0) throw new ErreurMetier("Affectez au moins un dépôt (ou cochez « tous les dépôts »).");
        db.UtilisateurDepots.RemoveRange(u.Depots);
        u.Depots = u.TousDepots ? new() : s.DepotIds.Distinct().Select(d => new UtilisateurDepot { DepotId = d }).ToList();
        if (!string.IsNullOrEmpty(s.MotDePasse))
        {
            if (s.MotDePasse.Length < 8) throw new ErreurMetier("Mot de passe : 8 caractères minimum.");
            u.PasswordHash = Hasher.HashPassword(u, s.MotDePasse);
        }
        else if (u.Id == 0) throw new ErreurMetier("Mot de passe obligatoire.");
    }

    [HttpPost]
    public async Task<object> Creer(UtilisateurSaisie s)
    {
        var u = new Utilisateur();
        await Appliquer(u, s);
        db.Utilisateurs.Add(u);
        await db.SaveChangesAsync();
        return new { u.Id };
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modifier(int id, UtilisateurSaisie s)
    {
        var u = await db.Utilisateurs.Include(x => x.Depots).FirstOrDefaultAsync(x => x.Id == id);
        if (u == null) return NotFound();
        if (u.Login == User.Identity?.Name && (s.Role != RoleUtilisateur.Admin || !s.Actif))
            throw new ErreurMetier("Vous ne pouvez pas retirer vos propres droits d'administrateur.");
        await Appliquer(u, s);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
