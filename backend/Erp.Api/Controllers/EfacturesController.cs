using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record XmlSaisie(string Xml);
public record ReferenceSaisie(string Reference, string? Cev);
public record LotSaisie(List<int> Ids, string Action);
public record ImportLotSaisie(List<FichierSigne> Fichiers);

[ApiController]
[Route("api/efactures")]
[Module(Modules.Efacture)]
public class EfacturesController(ErpDbContext db, EfactureService service) : ControllerBase
{
    /// <summary>Factures et avoirs validés de la période avec leur état El Fatoora, et compteurs par état.</summary>
    [HttpGet]
    public async Task<object> Liste(DateOnly? du, DateOnly? au, string? etat, string? q)
    {
        var comptables = new[] { StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye };
        var r = db.Documents.AsNoTracking().Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && comptables.Contains(d.Statut));
        if (du != null) r = r.Where(d => d.Date >= du);
        if (au != null) r = r.Where(d => d.Date <= au);
        if (!string.IsNullOrWhiteSpace(q)) r = r.Where(d => (d.Numero ?? "").ToLower().Contains(q.ToLower()) || d.Tier!.RaisonSociale.ToLower().Contains(q.ToLower()));
        var items = await r.OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(1000).Select(d => new
        {
            DocumentId = d.Id, d.Numero, d.Type, d.Date, Tier = d.Tier!.RaisonSociale, d.TotalTtc,
            Ef = db.FacturesElectroniques.Where(e => e.DocumentId == d.Id)
                .Select(e => new { e.Statut, e.ReferenceTtn, e.Message, e.EnvoyeLe, e.ValideLe, Signe = e.XmlSigne != null }).FirstOrDefault()
        }).ToListAsync();
        var lignes = items.Select(x => new
        {
            x.DocumentId, x.Numero, x.Type, x.Date, x.Tier, x.TotalTtc,
            Etat = x.Ef == null ? "NonGeneree" : x.Ef.Statut.ToString(), x.Ef?.ReferenceTtn, x.Ef?.Message, Signe = x.Ef?.Signe ?? false
        }).ToList();
        var compteurs = lignes.GroupBy(x => x.Etat).ToDictionary(g => g.Key, g => g.Count());
        return new { compteurs, items = string.IsNullOrEmpty(etat) ? lignes : lignes.Where(x => x.Etat == etat).ToList() };
    }

    [LectureLibre, HttpGet("{documentId:int}")]
    public async Task<object> Lire(int documentId) => new
    {
        efacture = await db.FacturesElectroniques.AsNoTracking().Where(e => e.DocumentId == documentId).Select(e => new
        {
            e.Id, e.Statut, e.ReferenceTtn, e.QrContenu, e.TtnDate, e.Message, e.GenereLe, e.SigneLe, e.Signataire, e.EnvoyeLe, e.ValideLe,
            e.NumeroDepot, e.TtnRetour, e.DerniereConsultation, e.Empreinte, Signe = e.XmlSigne != null, RetourTtn = e.XmlTtn != null, AXml = e.Xml != ""
        }).FirstOrDefaultAsync(),
        journal = await db.JournalEfacture.AsNoTracking().Where(j => j.DocumentId == documentId).OrderByDescending(j => j.Date).ThenByDescending(j => j.Id)
            .Take(100).ToListAsync()
    };

    [HttpGet("{documentId:int}/controle")]
    public async Task<object> Controle(int documentId)
    {
        var r = await service.Controler(documentId);
        return new { r.Erreurs, r.Avertissements, r.Ht, r.Tva, r.Timbre, r.Ttc, r.Client, r.Matricule };
    }

    [HttpPost("{documentId:int}/generer")] public async Task<object> Generer(int documentId) { await service.Generer(documentId); return Ok(); }
    [HttpPost("{documentId:int}/signer")] public async Task<object> Signer(int documentId) { await service.Signer(documentId); return Ok(); }
    [HttpPost("{documentId:int}/envoyer")] public async Task<object> Envoyer(int documentId) { await service.Envoyer(documentId); return Ok(); }
    [HttpPost("{documentId:int}/actualiser")] public async Task<object> Actualiser(int documentId) { await service.Actualiser(documentId); return Ok(); }
    [HttpPost("{documentId:int}/traiter")] public async Task<object> Traiter(int documentId) { await service.Traiter(documentId); return Ok(); }
    [HttpPost("{documentId:int}/importer-signe")] public async Task<object> ImporterSigne(int documentId, XmlSaisie s) { await service.ImporterSigne(documentId, s.Xml); return Ok(); }
    [HttpPost("{documentId:int}/importer-ttn")] public async Task<object> ImporterTtn(int documentId, XmlSaisie s) { await service.ImporterRetourTtn(documentId, s.Xml); return Ok(); }
    [HttpPost("{documentId:int}/reference")] public async Task<object> Reference(int documentId, ReferenceSaisie s) { await service.SaisirReference(documentId, s.Reference, s.Cev); return Ok(); }

    [Droit(ActionDroit.Modifier), HttpPost("lot")] public Task<ResultatLot> Lot(LotSaisie s) => service.Lot(s.Ids, s.Action);
    [Droit(ActionDroit.Modifier), HttpPost("importer-lot")] public Task<ResultatLot> ImporterLot(ImportLotSaisie s) => service.ImporterLot(s.Fichiers);

    [HttpGet("a-signer.zip")]
    public async Task<IActionResult> ASigner(string ids) =>
        File(await service.ZipASigner(ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList()), "application/zip", "teif_a_signer.zip");

    [Module(Modules.Parametrage), Droit(ActionDroit.Modifier), HttpPost("tester-connexion")]
    public async Task<object> Tester() => new { message = await service.TesterConnexion() };

    /// <summary>XML : type = teif | signe | ttn.</summary>
    [HttpGet("{documentId:int}/xml")]
    public async Task<IActionResult> Telecharger(int documentId, string type = "teif")
    {
        var e = await db.FacturesElectroniques.AsNoTracking().Include(x => x.Document).FirstOrDefaultAsync(x => x.DocumentId == documentId);
        var xml = type switch { "signe" => e?.XmlSigne, "ttn" => e?.XmlTtn, _ => e?.Xml };
        if (string.IsNullOrEmpty(xml)) return NotFound();
        var suffixe = type switch { "signe" => "_teif_signe", "ttn" => "_teif_ttn", _ => "_teif" };
        return File(Encoding.UTF8.GetBytes(xml), "application/xml", $"{e!.Document!.Numero}{suffixe}.xml".Replace('/', '-'));
    }
}
