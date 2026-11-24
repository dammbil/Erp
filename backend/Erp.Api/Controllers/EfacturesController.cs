using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record StatutEfactureSaisie(StatutEfacture Statut, string? ReferenceTtn, string? Message);
public record XmlSigneSaisie(string Xml);

[ApiController]
[Route("api/efactures")]
public class EfacturesController(ErpDbContext db, EfactureService service) : ControllerBase
{
    [HttpGet]
    public async Task<object> Liste(StatutEfacture? statut) =>
        await db.FacturesElectroniques.AsNoTracking().Where(e => statut == null || e.Statut == statut)
            .OrderByDescending(e => e.GenereLe)
            .Select(e => new
            {
                e.Id, e.DocumentId, e.Document!.Numero, e.Document.Type, e.Document.Date, Tier = e.Document.Tier!.RaisonSociale,
                e.Document.TotalTtc, e.Statut, e.ReferenceTtn, e.GenereLe, e.EnvoyeLe, e.Message, Signe = e.XmlSigne != null
            }).Take(500).ToListAsync();

    [HttpPost("{documentId:int}/generer")]
    public async Task<FactureElectronique> Generer(int documentId) => await service.Generer(documentId);

    [HttpPost("{documentId:int}/signer")]
    public async Task<FactureElectronique> Signer(int documentId) => await service.Signer(documentId);

    [HttpPost("{documentId:int}/importer-signe")]
    public async Task<FactureElectronique> ImporterSigne(int documentId, XmlSigneSaisie s) => await service.ImporterSigne(documentId, s.Xml);

    [HttpPost("{documentId:int}/statut")]
    public async Task<FactureElectronique> Statut(int documentId, StatutEfactureSaisie s) =>
        await service.MajStatut(documentId, s.Statut, s.ReferenceTtn, s.Message);

    [HttpGet("{documentId:int}/xml")]
    public async Task<IActionResult> Telecharger(int documentId, bool signe = false)
    {
        var e = await db.FacturesElectroniques.AsNoTracking().Include(x => x.Document).FirstOrDefaultAsync(x => x.DocumentId == documentId);
        if (e == null) return NotFound();
        var xml = signe ? e.XmlSigne : e.Xml;
        if (xml == null) return NotFound();
        var nom = $"{e.Document!.Numero}{(signe ? "_signe" : "")}.xml".Replace('/', '-');
        return File(Encoding.UTF8.GetBytes(xml), "application/xml", nom);
    }
}
