using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record StatutTraiteSaisie(StatutTraite Statut);

[ApiController]
[Route("api/reglements")]
[Module(Modules.Reglements)]
public class ReglementsController(ErpDbContext db, ReglementService service) : ControllerBase
{
    [HttpGet]
    public async Task<object> Liste(int? tierId, DateOnly? du, DateOnly? au, string? q, int page = 1, int taille = 50)
    {
        var r = db.Reglements.AsNoTracking();
        if (tierId != null) r = r.Where(x => x.TierId == tierId);
        if (du != null) r = r.Where(x => x.Date >= du);
        if (au != null) r = r.Where(x => x.Date <= au);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(x => x.Numero.ToLower().Contains(s) || x.Tier!.RaisonSociale.ToLower().Contains(s) || (x.Reference ?? "").ToLower().Contains(s));
        }
        var total = await r.CountAsync();
        var items = await r.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Skip((page - 1) * taille).Take(taille)
            .Select(x => new
            {
                x.Id, x.Numero, x.Date, x.TierId, Tier = x.Tier!.RaisonSociale, Mode = x.ModePaiement!.Libelle,
                x.Montant, x.MontantRetenue, x.NumeroCertificat, x.Reference, x.DateEcheance,
                Factures = x.Imputations.Select(i => i.Facture!.Numero).ToList()
            }).ToListAsync();
        return new { total, items };
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Reglement>> Lire(int id) =>
        await db.Reglements.AsNoTracking().Include(r => r.Imputations).ThenInclude(i => i.Facture)
            .Include(r => r.Tier).Include(r => r.ModePaiement).Include(r => r.TauxRetenue).Include(r => r.Banque)
            .FirstOrDefaultAsync(r => r.Id == id) is { } r ? r : NotFound();

    [HttpPost]
    public async Task<Reglement> Creer(ReglementSaisie s) => await service.Creer(s);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    /// <summary>Retenue à la source suggérée pour une facture (selon le taux du client).</summary>
    [HttpGet("retenue")]
    public async Task<ActionResult<object>> Retenue(int factureId, int? tauxRetenueId, decimal? totalPaiement)
    {
        var f = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == factureId);
        if (f == null) return NotFound();
        var tId = tauxRetenueId ?? f.TauxRetenueId;
        if (tId == null) return new { montant = 0m, taux = (TauxRetenue?)null };
        var t = await db.TauxRetenue.FindAsync(tId);
        return new { montant = t == null ? 0 : CalculDocument.CalculerRetenue(t, f.TotalHt, f.TotalTva, f.TotalTtc, totalPaiement), taux = t };
    }

    /// <summary>État des retenues à la source subies (rapprochement des certificats).</summary>
    [HttpGet("etat-retenues")]
    public async Task<object> EtatRetenues(DateOnly? du, DateOnly? au)
    {
        var r = db.Reglements.AsNoTracking().Where(x => x.MontantRetenue > 0);
        if (du != null) r = r.Where(x => x.Date >= du);
        if (au != null) r = r.Where(x => x.Date <= au);
        return await r.OrderBy(x => x.Date).Select(x => new
        {
            x.Numero, x.Date, Tier = x.Tier!.RaisonSociale, Mf = x.Tier.MatriculeFiscal, x.MontantRetenue,
            Taux = x.TauxRetenue != null ? x.TauxRetenue.Libelle : null, x.NumeroCertificat,
            Factures = x.Imputations.Select(i => i.Facture!.Numero).ToList()
        }).ToListAsync();
    }
}

[ApiController]
[Route("api/traites")]
[Module(Modules.Reglements)]
public class TraitesController(ErpDbContext db, ReglementService service) : ControllerBase
{
    [HttpGet]
    public async Task<List<Traite>> Liste(StatutTraite? statut, int? tierId, DateOnly? echeanceAu, string? ids)
    {
        var r = db.Traites.AsNoTracking().Include(t => t.Banque).Include(t => t.Document).AsQueryable();
        if (!string.IsNullOrWhiteSpace(ids))
        {
            var l = ids.Split(',').Select(int.Parse).ToList();
            r = r.Where(t => l.Contains(t.Id));
        }
        if (statut != null) r = r.Where(t => t.Statut == statut);
        if (tierId != null) r = r.Where(t => t.TierId == tierId);
        if (echeanceAu != null) r = r.Where(t => t.DateEcheance <= echeanceAu);
        return await r.OrderBy(t => t.DateEcheance).Take(500).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Traite>> Lire(int id) =>
        await db.Traites.AsNoTracking().Include(t => t.Banque).Include(t => t.Document).FirstOrDefaultAsync(t => t.Id == id) is { } t ? t : NotFound();

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Traite>> Modifier(int id, Traite saisie)
    {
        var t = await db.Traites.FindAsync(id);
        if (t == null) return NotFound();
        if (t.Statut is StatutTraite.Payee or StatutTraite.RemiseEncaissement)
            return BadRequest(new { message = "Traite remise ou payée : modification impossible." });
        t.DateEcheance = saisie.DateEcheance;
        t.LieuCreation = saisie.LieuCreation;
        t.BanqueId = saisie.BanqueId;
        t.Agence = saisie.Agence;
        t.RibTire = saisie.RibTire;
        t.NomTire = saisie.NomTire;
        t.AdresseTire = saisie.AdresseTire;
        t.Notes = saisie.Notes;
        await db.SaveChangesAsync();
        return t;
    }

    [HttpPost("{id:int}/statut")]
    public async Task<Traite> Statut(int id, StatutTraiteSaisie s) => await service.ChangerStatutTraite(id, s.Statut);
}
