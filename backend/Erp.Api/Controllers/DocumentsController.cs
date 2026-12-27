using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record ImputationAvoir(int FactureId, decimal Montant);

[ApiController]
[Route("api/documents")]
[ModuleDynamique]
public class DocumentsController(ErpDbContext db, DocumentService service, EfactureService efacture, JoFotaraService jofotara, Droits droits) : ControllerBase
{
    static string ModuleDe(TypeDocument t) => t switch { TypeDocument.Devis => Modules.Devis, TypeDocument.Commande => Modules.CommandesClients, _ => Modules.Factures };

    async Task Exiger(int id, ActionDroit a)
    {
        var t = await db.Documents.Where(d => d.Id == id).Select(d => (TypeDocument?)d.Type).FirstOrDefaultAsync();
        await droits.Exiger(ModuleDe(t ?? TypeDocument.Facture), a);
    }

    string? Utilisateur => User.Identity?.Name;

    [HttpGet]
    public async Task<object> Liste(TypeDocument? type, StatutDocument? statut, int? tierId, string? q,
        DateOnly? du, DateOnly? au, bool? nonSoldees, int page = 1, int taille = 50,
        string? numero = null, int? depotId = null, decimal? montantMin = null, decimal? montantMax = null,
        DateOnly? echeanceDu = null, DateOnly? echeanceAu = null, bool? enRetard = null)
    {
        var r = db.Documents.AsNoTracking();
        if (type != null) await droits.Exiger(ModuleDe(type.Value), ActionDroit.Lire);
        else
        {
            var visibles = new List<TypeDocument>();
            if (await droits.Peut(Modules.Devis, ActionDroit.Lire)) visibles.Add(TypeDocument.Devis);
            if (await droits.Peut(Modules.CommandesClients, ActionDroit.Lire)) visibles.Add(TypeDocument.Commande);
            if (await droits.Peut(Modules.Factures, ActionDroit.Lire)) visibles.AddRange([TypeDocument.Facture, TypeDocument.Avoir]);
            if (visibles.Count == 0) await droits.Exiger(Modules.Factures, ActionDroit.Lire);
            r = r.Where(d => visibles.Contains(d.Type));
        }
        if (type != null) r = r.Where(d => d.Type == type);
        if (statut != null) r = r.Where(d => d.Statut == statut);
        if (tierId != null) r = r.Where(d => d.TierId == tierId);
        if (du != null) r = r.Where(d => d.Date >= du);
        if (au != null) r = r.Where(d => d.Date <= au);
        if (nonSoldees == true) r = r.Where(d => d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(d => (d.Numero ?? "").ToLower().Contains(n)); }
        if (depotId != null) r = r.Where(d => d.DepotId == depotId);
        if (montantMin != null) r = r.Where(d => d.TotalTtc >= montantMin);
        if (montantMax != null) r = r.Where(d => d.TotalTtc <= montantMax);
        if (echeanceDu != null) r = r.Where(d => d.DateEcheance >= echeanceDu);
        if (echeanceAu != null) r = r.Where(d => d.DateEcheance <= echeanceAu);
        if (enRetard == true)
        {
            var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
            r = r.Where(d => (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel) && d.DateEcheance < aujourdhui);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(d => (d.Numero ?? "").ToLower().Contains(s) || d.Tier!.RaisonSociale.ToLower().Contains(s) || d.Tier!.Code.ToLower().Contains(s)
                             || (d.Objet ?? "").ToLower().Contains(s) || (d.ReferenceClient ?? "").ToLower().Contains(s));
        }
        var total = await r.CountAsync();
        var totaux = new { ht = await r.SumAsync(d => d.TotalHt), ttc = await r.SumAsync(d => d.TotalTtc) };
        var items = await r.OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Skip((page - 1) * taille).Take(taille)
            .Select(d => new
            {
                d.Id, d.Type, d.Numero, d.Statut, d.Date, d.DateEcheance, d.TierId,
                Tier = d.Tier!.RaisonSociale, d.TotalHt, d.TotalTva, d.TotalTtc, d.MontantRegle,
                ResteAPayer = d.TotalTtc - d.MontantRegle,
                Efacture = db.FacturesElectroniques.Where(e => e.DocumentId == d.Id).Select(e => (StatutEfacture?)e.Statut).FirstOrDefault()
            }).ToListAsync();
        return new { total, totaux, items };
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        await Exiger(id, ActionDroit.Lire);
        var d = await service.Charger(id);
        if (d == null) return NotFound();
        return new
        {
            document = d,
            recapTva = CalculDocument.RecapTva(d),
            montantEnLettres = MontantEnLettres.EnLettres(d.TotalTtc, await db.Societes.Select(x => x.Devise).FirstOrDefaultAsync()),
            imputations = await db.Imputations.AsNoTracking().Where(i => i.FactureId == id || i.AvoirId == id)
                .Select(i => new { i.Id, i.Date, i.Montant, i.MontantRetenue, i.ReglementId, i.AvoirId, i.FactureId,
                    Reglement = db.Reglements.Where(r => r.Id == i.ReglementId).Select(r => r.Numero + " · " + r.ModePaiement!.Libelle).FirstOrDefault(),
                    Facture = i.Facture!.Numero, Avoir = i.Avoir!.Numero }).ToListAsync(),
            traites = await db.Traites.AsNoTracking().Where(t => t.DocumentId == id).OrderBy(t => t.DateEcheance).ToListAsync(),
            efacture = await db.FacturesElectroniques.AsNoTracking().Where(e => e.DocumentId == id)
                .Select(e => new { e.Id, e.Statut, e.Plateforme, e.Uuid, e.Icv, e.DerniereReponse, e.ReferenceTtn, e.Message, e.GenereLe, e.EnvoyeLe, e.SigneLe, e.Empreinte, e.NumeroDepot, e.QrContenu,
                    e.DerniereConsultation, e.Signataire, e.TtnRetour, e.TtnDate, Signe = e.XmlSigne != null, RetourTtn = e.XmlTtn != null })
                .FirstOrDefaultAsync(),
            derives = await db.Documents.AsNoTracking().Where(x => x.DocumentOrigineId == id)
                .Select(x => new { x.Id, x.Type, x.Numero, x.Statut, x.TotalTtc }).ToListAsync(),
            ticket = await db.TicketsPos.AsNoTracking().Where(t => t.FactureId == id).Select(t => new { t.Id, t.Numero, t.Date, t.TotalTtc }).FirstOrDefaultAsync(),
            livraisons = await db.BonsStock.AsNoTracking().Where(b => b.DocumentOrigineId == id && b.Type == TypeBonStock.Livraison)
                .OrderBy(b => b.Date).Select(b => new { b.Id, b.Numero, b.Date, b.Statut, b.FactureId,
                    Facture = db.Documents.Where(f => f.Id == b.FactureId).Select(f => f.Numero).FirstOrDefault(),
                    Quantite = b.Lignes.Sum(l => l.Quantite) }).ToListAsync()
        };
    }

    [HttpPost]
    public async Task<Document> Creer(DocumentSaisie s) { await droits.Exiger(ModuleDe(s.Type), ActionDroit.Creer); return await service.Creer(s, Utilisateur); }

    [HttpPut("{id:int}")]
    public async Task<Document> Modifier(int id, DocumentSaisie s) { await Exiger(id, ActionDroit.Modifier); return await service.Modifier(id, s); }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await Exiger(id, ActionDroit.Supprimer); await service.Supprimer(id); return NoContent(); }

    [HttpPost("{id:int}/valider")]
    public async Task<object> Valider(int id)
    {
        await Exiger(id, ActionDroit.Modifier);
        var d = await service.Valider(id);
        // Facture électronique automatique (si activée) : l'échec n'annule pas la validation, il est signalé.
        var efactureMessage = await efacture.TraiterAutomatiquement(id) ?? await jofotara.TraiterAutomatiquement(id);
        return new { d.Id, d.Numero, d.Statut, efactureMessage };
    }

    /// <summary>Remet en brouillon la dernière pièce validée de sa série (droit « supprimer » du module).</summary>
    [HttpPost("{id:int}/rouvrir")]
    public async Task<Document> Rouvrir(int id) { await Exiger(id, ActionDroit.Supprimer); return await service.Rouvrir(id, Utilisateur); }

    [HttpPost("{id:int}/annuler")]
    public async Task<Document> Annuler(int id) { await Exiger(id, ActionDroit.Modifier); return await service.Annuler(id); }

    [HttpPost("{id:int}/transformer")]
    public async Task<Document> Transformer(int id) { await Exiger(id, ActionDroit.Modifier); await droits.Exiger(Modules.Factures, ActionDroit.Creer); return await service.TransformerEnFacture(id, Utilisateur); }

    /// <summary>Devis validé → bon de commande client (brouillon).</summary>
    [HttpPost("{id:int}/commander")]
    public async Task<Document> Commander(int id)
    {
        await Exiger(id, ActionDroit.Modifier);
        await droits.Exiger(Modules.CommandesClients, ActionDroit.Creer);
        return await service.TransformerEnCommande(id, Utilisateur);
    }

    /// <summary>Commande partiellement livrée : solde (reliquat abandonné).</summary>
    [HttpPost("{id:int}/solder")]
    public async Task<Document> Solder(int id) { await Exiger(id, ActionDroit.Modifier); return await service.SolderCommande(id); }

    [HttpPost("{id:int}/dupliquer")]
    public async Task<Document> Dupliquer(int id) { await Exiger(id, ActionDroit.Creer); return await service.Dupliquer(id, Utilisateur); }

    [HttpPost("{id:int}/avoir")]
    public async Task<Document> Avoir(int id) { await droits.Exiger(Modules.Factures, ActionDroit.Creer); return await service.CreerAvoir(id, Utilisateur); }

    [HttpPost("{id:int}/imputer-avoir")]
    public async Task<IActionResult> ImputerAvoir(int id, ImputationAvoir i)
    {
        await droits.Exiger(Modules.Factures, ActionDroit.Modifier);
        await service.ImputerAvoir(id, i.FactureId, i.Montant);
        return NoContent();
    }

    [HttpPost("{id:int}/traites")]
    public async Task<List<Traite>> Traites(int id, GenerationTraites g) { await droits.Exiger(Modules.Reglements, ActionDroit.Creer); return await service.GenererTraites(id, g); }
}
