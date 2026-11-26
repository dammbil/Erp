using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/tej")]
[Module(Modules.Tej)]
public class TejController(ErpDbContext db, TejService service) : ControllerBase
{
    /// <summary>Certificats d'un mois avec leur statut TEJ.</summary>
    [HttpGet("certificats")]
    public async Task<object> Certificats(int annee, int mois)
    {
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        return await db.CertificatsRetenue.AsNoTracking().Where(c => c.Date >= du && c.Date <= au).OrderBy(c => c.Numero)
            .Select(c => new
            {
                c.Id, c.Numero, c.Date, c.BeneficiaireNom, c.BeneficiaireIdentifiant, c.MontantBrut, c.MontantRetenue, c.Annule,
                c.TejStatut, c.TejDepotId, c.TejMessage, CodesManquants = c.Lignes.Any(l => l.CodeTej == null || l.CodeTej == "")
            }).ToListAsync();
    }

    [HttpGet("depots")]
    public async Task<object> Depots() => await db.DepotsTej.AsNoTracking().OrderByDescending(d => d.GenereLe)
        .Select(d => new { d.Id, d.Annee, d.Mois, d.ActeDepot, d.Statut, d.NbCertificats, d.TotalRetenue, d.Message, d.GenereLe, d.CreePar }).ToListAsync();

    [HttpPost("depots")]
    public async Task<object> Generer(GenerationTej g)
    {
        var (d, alertes) = await service.Generer(g);
        return new { d.Id, alertes };
    }

    [HttpPost("depots/{id:int}/statut")]
    public async Task<IActionResult> Statut(int id, MajDepotTej m) { await service.MajStatut(id, m); return NoContent(); }

    [HttpGet("depots/{id:int}/xml")]
    public async Task<IActionResult> Xml(int id)
    {
        var d = await db.DepotsTej.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        return File(Encoding.UTF8.GetBytes(d.Xml), "application/xml", $"TEJ_RS_{d.Annee}{d.Mois:00}_{d.ActeDepot}_{d.Id}.xml");
    }
}
