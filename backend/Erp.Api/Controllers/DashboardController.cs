using Erp.Api.Services;
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Module(Modules.TableauDeBord)]
public class DashboardController(ErpDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<object> Get()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var debutMois = new DateOnly(today.Year, today.Month, 1);
        var debutAnnee = new DateOnly(today.Year, 1, 1);
        var comptables = new[] { StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye };
        // les factures de tickets de caisse sont déjà comptées par le point de vente
        var ventes = db.Documents.Where(d => comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null);

        async Task<decimal> Ca(DateOnly du) =>
            await ventes.Where(d => d.Date >= du && d.Type == TypeDocument.Facture).SumAsync(d => d.TotalHt)
            - await ventes.Where(d => d.Date >= du && d.Type == TypeDocument.Avoir).SumAsync(d => d.TotalHt);

        var ouvertes = db.Documents.Where(d => d.Type == TypeDocument.Facture
            && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel));

        var mois = Enumerable.Range(0, 12).Select(i => debutMois.AddMonths(-11 + i)).ToList();
        var parMois = await ventes.Where(d => d.Date >= mois[0])
            .GroupBy(d => new { d.Date.Year, d.Date.Month })
            .Select(g => new
            {
                g.Key.Year, g.Key.Month,
                Ht = g.Sum(d => d.Type == TypeDocument.Facture ? d.TotalHt : -d.TotalHt)
            }).ToListAsync();

        return new
        {
            caMois = await Ca(debutMois),
            caAnnee = await Ca(debutAnnee),
            encoursClients = await ouvertes.SumAsync(d => d.TotalTtc - d.MontantRegle),
            facturesEchues = await ouvertes.CountAsync(d => d.DateEcheance < today),
            montantEchu = await ouvertes.Where(d => d.DateEcheance < today).SumAsync(d => d.TotalTtc - d.MontantRegle),
            brouillons = await db.Documents.CountAsync(d => d.Statut == StatutDocument.Brouillon),
            devisEnCours = await db.Documents.CountAsync(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide),
            traitesAEcheance = await db.Traites.Where(t => (t.Statut == StatutTraite.Acceptee || t.Statut == StatutTraite.Emise)
                && t.DateEcheance <= today.AddDays(30)).SumAsync(t => t.Montant),
            clients = await db.Tiers.CountAsync(t => t.EstClient && t.Actif),
            lotsAExpirer = await db.Stocks.CountAsync(s => s.Quantite > 0 && s.Lot != null && s.Lot.DateExpiration != null
                && s.Lot.DateExpiration <= today.AddDays(30)),
            dettesFournisseurs = await db.FacturesAchat.Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel))
                .SumAsync(f => f.TotalTtc - f.MontantRegle),
            receptionsAFacturer = await db.Receptions.CountAsync(r => r.FactureAchatId == null && !r.Annulee),
            commandesEnAttente = await db.BonsCommande.CountAsync(b => b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu),
            caParMois = mois.Select(m => new
            {
                mois = $"{m.Month:00}/{m.Year}",
                ht = parMois.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Ht ?? 0
            }),
            impayees = await ouvertes.OrderBy(d => d.DateEcheance).Take(8)
                .Select(d => new { d.Id, d.Numero, Tier = d.Tier!.RaisonSociale, d.DateEcheance, Reste = d.TotalTtc - d.MontantRegle })
                .ToListAsync()
        };
    }
}
