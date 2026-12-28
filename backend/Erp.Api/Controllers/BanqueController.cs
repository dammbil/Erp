using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record PointageSaisie(bool Pointe);

/// <summary>Comptes bancaires de la société : soldes, relevé des écritures, écritures diverses et pointage.</summary>
[ApiController]
[Route("api/banque")]
[Module(Modules.Banque)]
public class BanqueController(ErpDbContext db, BanqueService service) : ControllerBase
{
    [HttpGet("comptes")]
    public async Task<object> Comptes()
    {
        var cs = await db.ComptesBanque.AsNoTracking().OrderByDescending(c => c.Actif).ThenBy(c => c.Code).Select(c => new
        {
            c.Id, c.Code, c.Libelle, c.Rib, c.Iban, c.Agence, c.Actif, c.SoldeOuverture, c.DateOuverture, c.Decouvert,
            Banque = c.Banque == null ? null : c.Banque.Nom,
            Mouvements = db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0,
            Pointes = db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Pointe).Sum(m => (decimal?)m.Montant) ?? 0,
            NonPointes = db.MouvementsBanque.Count(m => m.CompteBanqueId == c.Id && !m.Pointe),
            Derniere = db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id).Max(m => (DateOnly?)m.Date),
        }).ToListAsync();
        return cs.Select(c => new
        {
            c.Id, c.Code, c.Libelle, c.Rib, c.Iban, c.Agence, c.Actif, c.Banque, c.SoldeOuverture, c.DateOuverture, c.Decouvert,
            Solde = c.SoldeOuverture + c.Mouvements, SoldePointe = c.SoldeOuverture + c.Pointes, c.NonPointes, c.Derniere,
            Alerte = c.SoldeOuverture + c.Mouvements < -c.Decouvert
        });
    }

    /// <summary>Relevé d'un compte : report à la date de début, écritures avec solde progressif.</summary>
    [HttpGet("releve")]
    public async Task<object> Releve(int compteBanqueId, DateOnly? du, DateOnly? au, TypeMouvementBanque? type, bool? pointe,
        string? numero = null, string? q = null, string? sens = null, decimal? montantMin = null, decimal? montantMax = null, string? utilisateur = null)
    {
        var c = await db.ComptesBanque.AsNoTracking().Include(x => x.Banque).FirstOrDefaultAsync(x => x.Id == compteBanqueId)
                ?? throw new ErreurMetier("Compte bancaire introuvable.");
        var debut = du ?? new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var fin = au ?? DateOnly.FromDateTime(DateTime.Today);
        var report = c.SoldeOuverture + (await db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date < debut).SumAsync(m => (decimal?)m.Montant) ?? 0);
        var lignes = await db.MouvementsBanque.AsNoTracking().Where(m => m.CompteBanqueId == c.Id && m.Date >= debut && m.Date <= fin)
            .OrderBy(m => m.Date).ThenBy(m => m.Id).ToListAsync();
        var solde = report;
        var res = new List<object>();
        var n = numero?.Trim().ToLower(); var t = q?.Trim().ToLower(); var u = utilisateur?.Trim().ToLower();
        int nb = 0; decimal credits = 0, debits = 0;
        // Filtres appliqués après le calcul du solde progressif : chaque ligne garde le solde réel du compte
        foreach (var m in lignes)
        {
            solde += m.Montant;
            if ((type == null || m.Type == type) && (pointe == null || m.Pointe == pointe)
                && (string.IsNullOrEmpty(n) || m.Numero.ToLower().Contains(n))
                && (string.IsNullOrEmpty(t) || m.Libelle.ToLower().Contains(t) || (m.Reference ?? "").ToLower().Contains(t))
                && (sens != "credits" || m.Montant > 0) && (sens != "debits" || m.Montant < 0)
                && (montantMin == null || Math.Abs(m.Montant) >= montantMin) && (montantMax == null || Math.Abs(m.Montant) <= montantMax)
                && (string.IsNullOrEmpty(u) || (m.Utilisateur ?? "").ToLower().Contains(u)))
            {
                nb++; if (m.Montant > 0) credits += m.Montant; else debits -= m.Montant;
                res.Add(new { m.Id, m.Numero, m.Date, m.Type, m.Montant, m.Libelle, m.Reference, m.TransfertId, m.BordereauId, m.PaiementFournisseurId, m.ReglementId, m.OrdrePaiementId, m.Pointe, m.Utilisateur, Solde = solde });
            }
        }
        return new
        {
            Compte = new { c.Id, c.Code, c.Libelle, c.Rib, Banque = c.Banque?.Nom, c.SoldeOuverture, c.DateOuverture },
            Du = debut, Au = fin, Report = report,
            Credits = lignes.Where(l => l.Montant > 0).Sum(l => l.Montant), Debits = -lignes.Where(l => l.Montant < 0).Sum(l => l.Montant),
            SoldeFin = solde, Lignes = res, Selection = new { Nombre = nb, Entrees = credits, Sorties = debits }
        };
    }

    [HttpPost("mouvements")]
    public async Task<object> Saisir(MouvementBanqueSaisie s) { var m = await service.Saisir(s); return new { m.Id, m.Numero }; }

    [HttpDelete("mouvements/{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("mouvements/{id:int}/pointer")]
    public async Task<IActionResult> Pointer(int id, PointageSaisie s) { await service.Pointer(id, s.Pointe); return NoContent(); }
}
