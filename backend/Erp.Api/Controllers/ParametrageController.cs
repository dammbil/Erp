using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/param")]
public class ParametrageController(ErpDbContext db, Erp.Api.Services.AccesDepots acces) : ControllerBase
{
    [HttpGet("societe")]
    public Task<Societe> Societe() => db.Societes.AsNoTracking().FirstAsync();

    [HttpPut("societe"), Microsoft.AspNetCore.Authorization.Authorize(Roles = "Admin")]
    public async Task<ActionResult<Societe>> MajSociete(Societe s)
    {
        if (!string.IsNullOrWhiteSpace(s.MatriculeFiscal))
        {
            if (!Validateurs.MatriculeFiscalValide(s.MatriculeFiscal))
                return BadRequest(new { message = "Matricule fiscal invalide (format 1234567A/A/M/000)." });
            s.MatriculeFiscal = Validateurs.NormaliserMatriculeFiscal(s.MatriculeFiscal);
        }
        if (!string.IsNullOrWhiteSpace(s.Iban) && !Validateurs.IbanValide(s.Iban))
            return BadRequest(new { message = "IBAN invalide." });
        var ex = await db.Societes.FirstAsync();
        s.Id = ex.Id;
        db.Entry(ex).CurrentValues.SetValues(s);
        await db.SaveChangesAsync();
        return ex;
    }

    const string Masque = "********";

    [HttpGet("generaux")]
    public async Task<Parametres> Generaux()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        // Les secrets ne quittent jamais le serveur
        if (!string.IsNullOrEmpty(p.EfactureMotDePasse)) p.EfactureMotDePasse = Masque;
        if (!string.IsNullOrEmpty(p.EfactureP12MotDePasse)) p.EfactureP12MotDePasse = Masque;
        return p;
    }

    [HttpPut("generaux"), Microsoft.AspNetCore.Authorization.Authorize(Roles = "Admin")]
    public async Task<Parametres> MajGeneraux(Parametres p)
    {
        var ex = await db.Parametres.FirstAsync();
        p.Id = ex.Id;
        if (p.EfactureMotDePasse == Masque) p.EfactureMotDePasse = ex.EfactureMotDePasse;
        if (p.EfactureP12MotDePasse == Masque) p.EfactureP12MotDePasse = ex.EfactureP12MotDePasse;
        db.Entry(ex).CurrentValues.SetValues(p);
        await db.SaveChangesAsync();
        return await Generaux();
    }

    /// <summary>Toutes les listes de référence en un appel (formulaires du frontend).</summary>
    [HttpGet("listes")]
    public async Task<object> Listes() => new
    {
        tva = await db.TauxTva.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Taux).ToListAsync(),
        modesPaiement = await db.ModesPaiement.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        retenues = await db.TauxRetenue.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        formesJuridiques = await db.FormesJuridiques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Libelle).ToListAsync(),
        regimesFiscaux = await db.RegimesFiscaux.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        banques = await db.Banques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Nom).ToListAsync(),
        conditionsPaiement = await db.ConditionsPaiement.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Jours).ToListAsync(),
        unites = await db.Unites.AsNoTracking().OrderBy(x => x.Code).ToListAsync(),
        familles = await db.Familles.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Libelle).ToListAsync(),
        depots = await (await acces.FiltrerDepots(db.Depots.AsNoTracking().Include(d => d.Zones)))
            .Where(d => d.Actif).OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Code).ToListAsync(),
        motifs = await db.MotifsAjustement.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        attributs = await db.Attributs.AsNoTracking().Include(a => a.Valeurs).Where(a => a.Actif).OrderBy(a => a.Ordre).ToListAsync(),
        parametres = await Generaux(),
    };
}
