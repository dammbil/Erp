using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record ConstatJo(bool Acceptee, string? Qr);

/// <summary>Facture électronique jordanienne JoFotara : liste, contrôle, génération UBL, envoi, constat, téléchargement du XML.</summary>
[ApiController]
[Route("api/jofotara")]
[Module(Modules.JoFotara)]
public class JoFotaraController(ErpDbContext db, JoFotaraService service) : ControllerBase
{
    /// <summary>Factures et avoirs validés de la période avec leur état JoFotara.</summary>
    [HttpGet]
    public async Task<object> Liste(DateOnly? du, DateOnly? au, string? etat, string? q)
    {
        var comptables = new[] { StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye };
        var r = db.Documents.AsNoTracking().Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && comptables.Contains(d.Statut));
        if (du != null) r = r.Where(d => d.Date >= du);
        if (au != null) r = r.Where(d => d.Date <= au);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(d => (d.Numero ?? "").ToLower().Contains(s) || d.Tier!.RaisonSociale.ToLower().Contains(s));
        }
        var items = await r.OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(500).Select(d => new
        {
            d.Id, d.Type, d.Numero, d.Date, Tier = d.Tier!.RaisonSociale, d.TotalHt, d.TotalTva, d.TotalTtc,
            Ef = db.FacturesElectroniques.Where(e => e.DocumentId == d.Id && e.Plateforme == JoFotaraService.Plateforme)
                .Select(e => new { e.Statut, e.Icv, e.Uuid, e.Message, e.EnvoyeLe, Qr = e.QrContenu != null }).FirstOrDefault()
        }).ToListAsync();
        var filtres = etat switch
        {
            "aucun" => items.Where(i => i.Ef == null).ToList(),
            null or "" => items,
            _ => items.Where(i => i.Ef != null && i.Ef.Statut.ToString() == etat).ToList()
        };
        return new
        {
            items = filtres,
            compteurs = new
            {
                aucun = items.Count(i => i.Ef == null),
                genere = items.Count(i => i.Ef?.Statut == StatutEfacture.Genere),
                envoye = items.Count(i => i.Ef?.Statut == StatutEfacture.Envoye),
                accepte = items.Count(i => i.Ef?.Statut == StatutEfacture.Accepte),
                rejete = items.Count(i => i.Ef?.Statut is StatutEfacture.Rejete or StatutEfacture.Erreur),
            }
        };
    }

    [HttpGet("{documentId:int}")]
    public async Task<object?> Lire(int documentId) => await db.FacturesElectroniques.AsNoTracking()
        .Where(e => e.DocumentId == documentId && e.Plateforme == JoFotaraService.Plateforme)
        .Select(e => new { e.Id, e.Statut, e.Uuid, e.Icv, e.Message, e.QrContenu, e.DerniereReponse, e.GenereLe, e.EnvoyeLe, e.ValideLe }).FirstOrDefaultAsync();

    [HttpGet("{documentId:int}/controle")]
    public Task<Erp.Core.Services.ResultatJo> Controler(int documentId) => service.Controler(documentId);

    [Droit(ActionDroit.Modifier), HttpPost("{documentId:int}/generer")]
    public async Task<object> Generer(int documentId) { var e = await service.Generer(documentId); return new { e.Statut, e.Icv, e.Uuid, e.Message }; }

    [Droit(ActionDroit.Modifier), HttpPost("{documentId:int}/envoyer")]
    public async Task<object> Envoyer(int documentId) { var e = await service.Envoyer(documentId); return new { e.Statut, e.Icv, e.Uuid, e.Message, e.QrContenu }; }

    [Droit(ActionDroit.Modifier), HttpPost("{documentId:int}/constater")]
    public async Task<object> Constater(int documentId, ConstatJo c) { var e = await service.Constater(documentId, c.Acceptee, c.Qr); return new { e.Statut, e.Message }; }

    [Droit(ActionDroit.Modifier), HttpPost("lot")]
    public async Task<object> Lot(LotSaisie s)
    {
        int ok = 0; var erreurs = new List<string>();
        foreach (var id in s.Ids.Distinct())
        {
            try
            {
                var e = s.Action == "generer" ? await service.Generer(id) : await service.Envoyer(id);
                if (e.Statut is StatutEfacture.Accepte or StatutEfacture.Genere) ok++;
                else erreurs.Add($"{id} : {e.Message}");
            }
            catch (ErreurMetier e) { erreurs.Add($"{id} : {e.Message}"); }
        }
        return new ResultatLot(s.Ids.Count, ok, erreurs);
    }

    [HttpGet("{documentId:int}/xml")]
    public async Task<IActionResult> Telecharger(int documentId)
    {
        var e = await db.FacturesElectroniques.AsNoTracking().Include(x => x.Document)
            .FirstOrDefaultAsync(x => x.DocumentId == documentId && x.Plateforme == JoFotaraService.Plateforme);
        if (string.IsNullOrEmpty(e?.Xml)) return NotFound();
        return File(Encoding.UTF8.GetBytes(e.Xml), "application/xml", $"{e.Document!.Numero}_jofotara.xml".Replace('/', '-'));
    }
}
