using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>CRUD générique pour les tables de paramétrage.</summary>
[ApiController]
[Module(Modules.Parametrage)]
public abstract class CrudController<T>(ErpDbContext db) : ControllerBase where T : Entity
{
    protected readonly ErpDbContext Db = db;
    protected virtual IQueryable<T> Requete => Db.Set<T>().AsNoTracking();

    [LectureLibre, HttpGet]
    public virtual async Task<List<T>> Liste() => await Requete.OrderBy(x => x.Id).ToListAsync();

    [LectureLibre, HttpGet("{id:int}")]
    public async Task<ActionResult<T>> Lire(int id) =>
        await Requete.FirstOrDefaultAsync(x => x.Id == id) is { } e ? e : NotFound();

    static readonly System.Reflection.PropertyInfo? ProprieteCode = typeof(T).GetProperty("Code");
    static string? Sequence => SequenceService.SequencesReferentiels.GetValueOrDefault(typeof(T));
    SequenceService Sequences => HttpContext.RequestServices.GetRequiredService<SequenceService>();

    Task<bool> CodeExiste(string code, int id) =>
        Db.Set<T>().AnyAsync(x => EF.Property<string>(x, "Code") == code && x.Id != id);

    [HttpPost]
    public async Task<ActionResult<T>> Creer(T e)
    {
        e.Id = 0;
        if (Sequence != null && ProprieteCode != null)
        {
            var jetons = e is Famille f ? await Sequences.Jetons(f.ParentId) : null;
            ProprieteCode.SetValue(e, await Sequences.Code(Sequence, ProprieteCode.GetValue(e) as string, c => CodeExiste(c, 0), jetons));
        }
        Db.Set<T>().Add(e);
        await Db.SaveChangesAsync();
        return e;
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<T>> Modifier(int id, T e)
    {
        var ex = await Db.Set<T>().FindAsync(id);
        if (ex == null) return NotFound();
        e.Id = id;
        if (Sequence != null && ProprieteCode != null)
        {
            var saisi = (ProprieteCode.GetValue(e) as string)?.Trim();
            if (string.IsNullOrEmpty(saisi) || await Sequences.Mode(Sequence) == ModeCodification.Automatique) ProprieteCode.SetValue(e, ProprieteCode.GetValue(ex));
            else if (await CodeExiste(saisi, id)) throw new ErreurMetier($"Le code {saisi} existe déjà.");
        }
        Db.Entry(ex).CurrentValues.SetValues(e);
        await Db.SaveChangesAsync();
        return ex;
    }

    [HttpDelete("{id:int}")]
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
[Route("api/param/familles"), Module(Modules.Articles)] public class FamillesController(ErpDbContext db) : CrudController<Famille>(db);
[Route("api/param/comptes-banque")] public class ComptesBanqueController(ErpDbContext db) : CrudController<CompteBanque>(db);
[Route("api/param/categories-charges")] public class CategoriesChargeController(ErpDbContext db) : CrudController<CategorieCharge>(db);
[Route("api/param/sequences")]
public class SequencesController(ErpDbContext db, SequenceService sequences) : CrudController<Sequence>(db)
{
    protected override IQueryable<Sequence> Requete => Db.Sequences.AsNoTracking().Where(s => s.Groupe != GroupeSequence.Interne);
    public override async Task<List<Sequence>> Liste() => await Requete.OrderBy(s => s.Groupe).ThenBy(s => s.Id).ToListAsync();

    /// <summary>Prochain code proposé et mode de saisie (formulaires) : ?familleId= pour {FAM}, ?depotId= pour {DEP}.</summary>
    [LectureLibre, HttpGet("apercu/{code}")]
    public async Task<object> Apercu(string code, int? familleId, int? depotId) =>
        await sequences.Apercu(code, await sequences.Jetons(familleId, depotId));

    /// <summary>Remet à zéro les compteurs propres à chaque famille / dépôt d'une séquence.</summary>
    [HttpPost("{id:int}/raz-groupes")]
    public async Task<object> RazGroupes(int id)
    {
        var s = await Db.Sequences.FindAsync(id) ?? throw new ErreurMetier("Séquence introuvable.");
        var n = await Db.Sequences.Where(x => x.Code.StartsWith(s.Code + "#")).ExecuteDeleteAsync();
        return new { supprimes = n };
    }
}
[Route("api/param/motifs-ajustement")] public class MotifsAjustementController(ErpDbContext db) : CrudController<MotifAjustement>(db);
