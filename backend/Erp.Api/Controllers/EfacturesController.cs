using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record StatutEfactureSaisie(StatutEfacture Statut, string? ReferenceTtn, string? Message, string? Qr = null);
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

    [HttpPost("{documentId:int}/envoyer")]
    public async Task<FactureElectronique> Envoyer(int documentId) => await service.Envoyer(documentId);

    [HttpPost("{documentId:int}/consulter")]
    public async Task<FactureElectronique> Consulter(int documentId) => await service.Consulter(documentId);

    /// <summary>Génère, signe et envoie en une fois (selon le paramétrage).</summary>
    [HttpPost("{documentId:int}/traiter")]
    public async Task<object> Traiter(int documentId)
    {
        await service.Generer(documentId);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (p.EfactureSignature != ModeSignatureEfacture.ImportManuel) await service.Signer(documentId);
        if (p.EfactureMode == ModeEfacture.Api && p.EfactureSignature != ModeSignatureEfacture.ImportManuel) await service.Envoyer(documentId);
        return new { ok = true };
    }

    /// <summary>Consulte immédiatement tous les dépôts en attente de réponse TTN.</summary>
    [HttpPost("consulter-en-attente")]
    public async Task<object> ConsulterEnAttente()
    {
        var ids = await db.FacturesElectroniques.AsNoTracking().Where(e => e.Statut == StatutEfacture.Envoye && e.NumeroDepot != null)
            .Select(e => e.DocumentId).ToListAsync();
        var erreurs = new List<string>();
        foreach (var id in ids)
            try { await service.Consulter(id); } catch (Exception e) { erreurs.Add($"#{id} : {e.Message}"); }
        return new { consultees = ids.Count, erreurs };
    }

    [HttpPost("{documentId:int}/signer")]
    public async Task<FactureElectronique> Signer(int documentId) => await service.Signer(documentId);

    [HttpPost("{documentId:int}/importer-signe")]
    public async Task<FactureElectronique> ImporterSigne(int documentId, XmlSigneSaisie s) => await service.ImporterSigne(documentId, s.Xml);

    [HttpPost("{documentId:int}/statut")]
    public async Task<FactureElectronique> Statut(int documentId, StatutEfactureSaisie s) =>
        await service.MajStatut(documentId, s.Statut, s.ReferenceTtn, s.Message, s.Qr);

    [HttpGet("{documentId:int}/xml")]
    public async Task<IActionResult> Telecharger(int documentId, bool signe = false, bool ttn = false)
    {
        var e = await db.FacturesElectroniques.AsNoTracking().Include(x => x.Document).FirstOrDefaultAsync(x => x.DocumentId == documentId);
        if (e == null) return NotFound();
        var xml = ttn ? e.XmlTtn : signe ? e.XmlSigne : e.Xml;
        if (xml == null) return NotFound();
        var nom = $"{e.Document!.Numero}{(ttn ? "_ttn" : signe ? "_signe" : "")}.xml".Replace('/', '-');
        return File(Encoding.UTF8.GetBytes(xml), "application/xml", nom);
    }
}
