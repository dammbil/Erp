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
    public async Task<object> Liste(int? tierId, DateOnly? du, DateOnly? au, string? q, int page = 1, int taille = 50,
        string? numero = null, int? modePaiementId = null, decimal? montantMin = null, decimal? montantMax = null)
    {
        var r = db.Reglements.AsNoTracking();
        if (tierId != null) r = r.Where(x => x.TierId == tierId);
        if (du != null) r = r.Where(x => x.Date >= du);
        if (au != null) r = r.Where(x => x.Date <= au);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(x => x.Numero.ToLower().Contains(n)); }
        if (modePaiementId != null) r = r.Where(x => x.ModePaiementId == modePaiementId);
        if (montantMin != null) r = r.Where(x => x.Montant >= montantMin);
        if (montantMax != null) r = r.Where(x => x.Montant <= montantMax);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(x => x.Numero.ToLower().Contains(s) || x.Tier!.RaisonSociale.ToLower().Contains(s) || (x.Reference ?? "").ToLower().Contains(s)
                             || x.Imputations.Any(i => (i.Facture!.Numero ?? "").ToLower().Contains(s)));
        }
        var total = await r.CountAsync();
        var items = await r.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Skip((page - 1) * taille).Take(taille)
            .Select(x => new
            {
                x.Id, x.Numero, x.Date, x.TierId, Tier = x.Tier!.RaisonSociale, Mode = x.ModePaiement!.Libelle,
                x.Montant, x.MontantRetenue, x.NumeroCertificat, x.Reference, x.DateEcheance,
                FactureIds = x.Imputations.Select(i => i.FactureId).ToList(),
                Factures = x.Imputations.Select(i => i.Facture!.Numero).ToList()
            }).ToListAsync();
        return new { total, items };
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var r = await db.Reglements.AsNoTracking().Include(r => r.Imputations).ThenInclude(i => i.Facture)
            .Include(r => r.Tier).Include(r => r.ModePaiement).Include(r => r.TauxRetenue).Include(r => r.Banque)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (r == null) return NotFound();
        var bordereau = await db.LignesBordereau.AsNoTracking().Where(l => l.ReglementId == id)
            .Join(db.Bordereaux.Where(x => x.Statut != StatutBordereau.Annule), l => l.BordereauId, x => x.Id, (l, x) => x.Numero).FirstOrDefaultAsync();
        var traite = await db.Traites.AsNoTracking().Where(t => t.ReglementId == id).Select(t => t.Numero).FirstOrDefaultAsync();
        var caisse = await db.MouvementsCaisse.AsNoTracking().Where(m => m.ReglementId == id).Select(m => (int?)m.CaisseId).FirstOrDefaultAsync();
        return new
        {
            r.Id, r.Numero, r.TierId, r.Date, r.ModePaiementId, r.Montant, r.MontantRetenue, r.TauxRetenueId, r.NumeroCertificat, r.Reference, r.BanqueId, r.CompteBanqueId,
            r.DateEcheance, r.Notes, CaisseId = caisse, Tier = new { r.Tier!.Id, r.Tier.Code, r.Tier.RaisonSociale }, Mode = r.ModePaiement?.Libelle,
            Imputations = r.Imputations.Select(i => new { i.FactureId, i.Montant, i.MontantRetenue, Facture = i.Facture!.Numero, i.Facture.Date, i.Facture.DateEcheance,
                i.Facture.TotalTtc, i.Facture.MontantRegle }),
            Bordereau = bordereau, Traite = traite, Verrou = r.Impaye ? $"Chèque impayé le {r.DateImpaye:dd/MM/yyyy} (bordereau {bordereau}) — à représenter ou régulariser dans le suivi des impayés"
                : bordereau != null ? $"Remis en banque sur le bordereau {bordereau}" : traite != null ? $"Paiement de la traite {traite}" : null,
            r.Impaye, r.DateImpaye
        };
    }

    [HttpPost]
    public async Task<Reglement> Creer(ReglementSaisie s) => await service.Creer(s);

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, ReglementSaisie s) { var r = await service.Modifier(id, s); return new { r.Id, r.Numero }; }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    /// <summary>Encaissement par traites : échéancier (et retenue à la source éventuelle) en une opération.</summary>
    [HttpPost("traites")]
    public async Task<object> ParTraites(EncaissementTraites s)
    {
        var (reg, traites) = await service.EncaisserParTraites(s.Retenue, s.Emission);
        return new { Reglement = reg == null ? null : new { reg.Id, reg.Numero }, Traites = traites.Select(t => new { t.Id, t.Numero }) };
    }

    /// <summary>Retenue à la source suggérée pour une facture (selon le taux du client).</summary>
    [HttpGet("retenue")]
    public async Task<ActionResult<object>> Retenue(int factureId, int? tauxRetenueId, decimal? totalPaiement, decimal? part, decimal? reste)
    {
        var f = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == factureId);
        if (f == null) return NotFound();
        var tId = tauxRetenueId ?? f.TauxRetenueId;
        if (tId == null) return new { montant = 0m, taux = (TauxRetenue?)null };
        var t = await db.TauxRetenue.FindAsync(tId);
        // part : montant encaissé sur la facture (règlement partiel) ; la retenue porte sur ce montant, pas sur toute la facture
        // Facture déjà réglée en partie et cochée pour son solde : retenue sur l'encaissé du solde, pas sur toute la facture
        // (reste : celui de l'écran, qui en modification d'un règlement réintègre la part de ce règlement)
        var r = reste ?? f.TotalTtc - f.MontantRegle;
        var montant = t == null ? 0 : part != null
            ? CalculDocument.CalculerRetenuePart(t, f.TotalHt, f.TotalTva, f.TotalTtc, part.Value, totalPaiement)
            : r > 0 && r < f.TotalTtc - 0.0005m
                ? CalculDocument.CalculerRetenueSolde(t, f.TotalHt, f.TotalTva, f.TotalTtc, r, totalPaiement)
                : CalculDocument.CalculerRetenue(t, f.TotalHt, f.TotalTva, f.TotalTtc, totalPaiement);
        return new { montant, taux = t };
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
            x.Id, x.Numero, x.Date, Tier = x.Tier!.RaisonSociale, Mf = x.Tier.MatriculeFiscal, x.MontantRetenue,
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
    public async Task<List<Traite>> Liste(StatutTraite? statut, int? tierId, DateOnly? echeanceAu, string? ids,
        DateOnly? echeanceDu = null, DateOnly? du = null, DateOnly? au = null, string? numero = null, string? facture = null,
        int? banqueId = null, decimal? montantMin = null, decimal? montantMax = null, bool echues = false, string? q = null)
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
        if (echeanceDu != null) r = r.Where(t => t.DateEcheance >= echeanceDu);
        if (du != null) r = r.Where(t => t.DateCreation >= du);
        if (au != null) r = r.Where(t => t.DateCreation <= au);
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(t => t.Numero.ToLower().Contains(n)); }
        if (!string.IsNullOrWhiteSpace(facture)) { var n = facture.Trim().ToLower(); r = r.Where(t => t.Document != null && (t.Document.Numero ?? "").ToLower().Contains(n)); }
        if (banqueId != null) r = r.Where(t => t.BanqueId == banqueId);
        if (montantMin != null) r = r.Where(t => t.Montant >= montantMin);
        if (montantMax != null) r = r.Where(t => t.Montant <= montantMax);
        if (echues) { var auj = DateOnly.FromDateTime(DateTime.Today); r = r.Where(t => t.DateEcheance < auj && t.Statut != StatutTraite.Payee && t.Statut != StatutTraite.Annulee); }
        if (!string.IsNullOrWhiteSpace(q)) { var x = q.Trim().ToLower(); r = r.Where(t => t.NomTire.ToLower().Contains(x) || (t.RibTire ?? "").ToLower().Contains(x) || (t.Notes ?? "").ToLower().Contains(x) || t.Numero.ToLower().Contains(x)); }
        return await r.OrderBy(t => t.DateEcheance).Take(500).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Traite>> Lire(int id) =>
        await db.Traites.AsNoTracking().Include(t => t.Banque).Include(t => t.Document).FirstOrDefaultAsync(t => t.Id == id) is { } t ? t : NotFound();

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modifier(int id, TraiteSaisie s) { await service.ModifierTraite(id, s); return NoContent(); }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.SupprimerTraite(id); return NoContent(); }

    /// <summary>Émission d'un échéancier de traites (dates et montants libres).</summary>
    [HttpPost("emettre")]
    public async Task<object> Emettre(EmissionTraites e) => (await service.EmettreTraites(e)).Select(t => new { t.Id, t.Numero }).ToList();

    [HttpPost("{id:int}/statut")]
    public async Task<Traite> Statut(int id, StatutTraiteSaisie s) => await service.ChangerStatutTraite(id, s.Statut);
}
