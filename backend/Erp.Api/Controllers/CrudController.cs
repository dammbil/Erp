using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>CRUD générique pour les tables de paramétrage.</summary>
[ApiController]
public abstract class CrudController<T>(ErpDbContext db) : ControllerBase where T : Entity
{
    protected readonly ErpDbContext Db = db;
    protected virtual IQueryable<T> Requete => Db.Set<T>().AsNoTracking();

    [HttpGet]
    public virtual async Task<List<T>> Liste() => await Requete.OrderBy(x => x.Id).ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<ActionResult<T>> Lire(int id) =>
        await Requete.FirstOrDefaultAsync(x => x.Id == id) is { } e ? e : NotFound();

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<ActionResult<T>> Creer(T e)
    {
        e.Id = 0;
        Db.Set<T>().Add(e);
        await Db.SaveChangesAsync();
        return e;
    }

    [HttpPut("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<ActionResult<T>> Modifier(int id, T e)
    {
        var ex = await Db.Set<T>().FindAsync(id);
        if (ex == null) return NotFound();
        e.Id = id;
        Db.Entry(ex).CurrentValues.SetValues(e);
        await Db.SaveChangesAsync();
        return ex;
    }

    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var ex = await Db.Set<T>().FindAsync(id);
        if (ex == null) return NotFound();
        Db.Remove(ex);
        await Db.SaveChangesAsync();
        return NoContent();
    }
}

[Route("api/param/tva")] public class TvaController(ErpDbContext db) : CrudController<TauxTva>(db);
[Route("api/param/modes-paiement")] public class ModesPaiementController(ErpDbContext db) : CrudController<ModePaiement>(db);
[Route("api/param/retenues")] public class RetenuesController(ErpDbContext db) : CrudController<TauxRetenue>(db);
[Route("api/param/regles-remise")] public class ReglesRemiseController(ErpDbContext db) : CrudController<RegleRemise>(db);
[Route("api/param/formes-juridiques")] public class FormesJuridiquesController(ErpDbContext db) : CrudController<FormeJuridique>(db);
[Route("api/param/regimes-fiscaux")] public class RegimesFiscauxController(ErpDbContext db) : CrudController<RegimeFiscal>(db);
[Route("api/param/banques")] public class BanquesController(ErpDbContext db) : CrudController<Banque>(db);
[Route("api/param/conditions-paiement")] public class ConditionsPaiementController(ErpDbContext db) : CrudController<ConditionPaiement>(db);
[Route("api/param/unites")] public class UnitesController(ErpDbContext db) : CrudController<Unite>(db);
[Route("api/param/familles")] public class FamillesController(ErpDbContext db) : CrudController<Famille>(db);
[Route("api/param/sequences")] public class SequencesController(ErpDbContext db) : CrudController<Sequence>(db);
[Route("api/param/motifs-ajustement")] public class MotifsAjustementController(ErpDbContext db) : CrudController<MotifAjustement>(db);
