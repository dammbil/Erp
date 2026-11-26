using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Point de vente : catalogue en TTC, tickets, annulation, rapport journalier.</summary>
[ApiController]
[Route("api/pos")]
[Module(Modules.Pos)]
public class PosController(ErpDbContext db, PosService service, CaisseService caisses) : ControllerBase
{
    /// <summary>Contexte de l'écran de vente : dépôt, caisse, client comptant, réglages, modes de paiement.</summary>
    [HttpGet("contexte")]
    public async Task<object> Contexte()
    {
        var p = await service.VerifierActif();
        var depot = await service.Depot(p);
        var caisseActive = await caisses.Active();
        return new
        {
            DepotId = depot, Depots = (await service.DepotsVente()).Select(d => new { d.Id, d.Code, d.Libelle }),
            ClientId = p.PosClientId, Client = p.PosClientId == null ? "Client comptant" : await db.Tiers.Where(t => t.Id == p.PosClientId).Select(t => t.RaisonSociale).FirstOrDefaultAsync(),
            CaisseActive = caisseActive,
            Caisses = caisseActive ? await (await caisses.Filtrer(db.Caisses.AsNoTracking())).Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Libelle }).ToListAsync() : null,
            CaisseDefaut = caisseActive ? await caisses.ParDefaut() : null,
            p.PosModifierPrix, p.PosRemise, p.PosTuiles, p.RemiseMaxLigne, p.TicketImpressionAuto,
            Modes = await db.ModesPaiement.AsNoTracking().Where(m => m.Actif && !m.GenereTraite).OrderByDescending(m => m.Especes).ThenBy(m => m.Id)
                .Select(m => new { m.Id, m.Code, m.Libelle, m.Especes, m.NecessiteReference }).ToListAsync(),
            Familles = await db.Familles.AsNoTracking().Where(f => f.Actif && db.Articles.Any(a => a.FamilleId == f.Id && a.Actif && !a.EstModele))
                .OrderBy(f => f.Libelle).Select(f => new { f.Id, f.Libelle }).ToListAsync(),
        };
    }

    /// <summary>Articles vendables avec prix TTC et stock du dépôt du POS ; <paramref name="code"/> = code-barres ou code exact (douchette).</summary>
    [HttpGet("articles")]
    public async Task<object> Articles(string? q, int? familleId, string? code, int? depotId, int taille = 60)
    {
        var p = await service.VerifierActif();
        var depot = await service.Depot(p, depotId);
        var r = db.Articles.AsNoTracking().Where(a => a.Actif && !a.EstModele);
        if (!string.IsNullOrWhiteSpace(code)) { var c = code.Trim(); r = r.Where(a => a.CodeBarre == c || a.Code == c); }
        else if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(a => a.Code.ToLower().Contains(s) || a.Designation.ToLower().Contains(s) || a.CodeBarre == q.Trim());
        }
        if (familleId != null) r = r.Where(a => a.FamilleId == familleId);
        var liste = await r.Include(a => a.TauxTva).OrderBy(a => a.Designation).Take(Math.Clamp(taille, 1, 200)).ToListAsync();
        var idsArt = liste.Select(a => a.Id).ToList();
        var stocks = await db.Stocks.AsNoTracking().Where(s => idsArt.Contains(s.ArticleId) && s.DepotId == depot)
            .GroupBy(s => s.ArticleId).Select(g => new { g.Key, Q = g.Sum(s => s.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        return liste.Select(a => new
        {
            a.Id, a.Code, a.Designation, a.CodeBarre, a.Suivi, Stockable = a.Stockable, Tva = a.TauxTva?.Taux ?? 0,
            PrixTtc = PosCalculs.PrixTtc(a, a.TauxTva?.Taux ?? 0), Stock = stocks.GetValueOrDefault(a.Id)
        });
    }

    [HttpPost("tickets")]
    public async Task<object> Valider(TicketSaisie s) { var t = await service.Valider(s); return new { t.Id, t.Numero, t.TotalTtc, t.MontantRendu }; }

    [HttpGet("tickets")]
    public async Task<object> Tickets(DateOnly? du, DateOnly? au, string? q, StatutTicket? statut)
    {
        await service.VerifierActif();
        var d1 = du ?? DateOnly.FromDateTime(DateTime.Today);
        var d2 = au ?? d1;
        var r = db.TicketsPos.AsNoTracking().Where(t => t.Date >= d1 && t.Date <= d2 && (statut == null || t.Statut == statut));
        if (!string.IsNullOrWhiteSpace(q)) r = r.Where(t => t.Numero.Contains(q) || t.ClientNom.ToLower().Contains(q.ToLower()));
        return await r.OrderByDescending(t => t.Id).Take(500).Select(t => new
        {
            t.Id, t.Numero, t.Date, t.DateHeure, t.ClientNom, t.TotalTtc, t.Statut, t.Utilisateur, Caisse = t.Caisse == null ? null : t.Caisse.Libelle,
            Articles = t.Lignes.Count, Paiements = t.Paiements.Select(x => x.ModePaiement!.Libelle).ToList()
        }).ToListAsync();
    }

    /// <summary>Ticket complet (affichage et impression du reçu, avec les réglages d'impression).</summary>
    [HttpGet("tickets/{id:int}")]
    public async Task<ActionResult<object>> Ticket(int id)
    {
        var t = await db.TicketsPos.AsNoTracking().Include(x => x.Lignes).Include(x => x.Paiements).ThenInclude(x => x.ModePaiement)
            .Include(x => x.Caisse).Include(x => x.Tier).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        var caissier = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == t.Utilisateur).Select(u => u.NomComplet).FirstOrDefaultAsync();
        return new
        {
            t.Id, t.Numero, t.Date, t.DateHeure, t.ClientNom, ClientMf = t.Tier?.MatriculeFiscal, t.Statut, t.TotalHt, t.TotalTva, t.TotalRemise, t.TotalTtc,
            t.MontantRecu, t.MontantRendu, t.Notes, t.MotifAnnulation, Caisse = t.Caisse?.Libelle, Caissier = caissier ?? t.Utilisateur,
            Lignes = t.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.Code, l.Designation, l.Quantite, l.PrixUnitaireTtc, l.RemisePct, l.TauxTva, l.MontantRemise, l.MontantTtc, l.NumerosSerie }),
            Paiements = t.Paiements.Select(x => new { Mode = x.ModePaiement!.Libelle, x.Montant, x.Reference, Especes = x.ModePaiement.Especes }),
            Tva = PosCalculs.RecapTva(t.Lignes).Select(x => new { x.Taux, x.Ht, x.Tva, x.Ttc }),
        };
    }

    public record AnnulationSaisie(string? Motif);

    [Droit(ActionDroit.Modifier), HttpPost("tickets/{id:int}/annuler")]
    public async Task<object> Annuler(int id, AnnulationSaisie s) { var t = await service.Annuler(id, s.Motif); return new { t.Id, t.Statut }; }

    [HttpGet("rapport")]
    public async Task<object> Rapport(DateOnly? date, int? caisseId, string? utilisateur)
    {
        await service.VerifierActif();
        return await service.Rapport(date ?? DateOnly.FromDateTime(DateTime.Today), caisseId, utilisateur);
    }
}

/// <summary>Étiquettes articles : données à imprimer selon un modèle.</summary>
[ApiController]
[Route("api/etiquettes")]
[Module(Modules.Etiquettes)]
public class EtiquettesController(ErpDbContext db) : ControllerBase
{
    [LectureLibre, HttpGet("modeles")]
    public async Task<List<ModeleEtiquette>> Modeles() =>
        await db.ModelesEtiquette.AsNoTracking().Where(m => m.Actif).OrderByDescending(m => m.ParDefaut).ThenBy(m => m.Nom).ToListAsync();

    /// <summary>
    /// <paramref name="articles"/> : « id:quantité,id:quantité » ; ou <paramref name="receptionId"/> : une étiquette par unité reçue.
    /// </summary>
    [HttpGet]
    public async Task<object> Donnees(string? articles, int? receptionId, int? modeleId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EtiquettesActive) throw new ErreurMetier("L'impression d'étiquettes est désactivée (Administration › Modules).");
        var quantites = new List<(int Id, int Qte)>();
        if (receptionId != null)
            quantites = (await db.Receptions.AsNoTracking().Where(r => r.Id == receptionId).SelectMany(r => r.Lignes)
                    .Select(l => new { l.ArticleId, l.Quantite }).ToListAsync())
                .Select(l => (l.ArticleId, (int)Math.Ceiling(l.Quantite))).ToList();
        else
            foreach (var part in (articles ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var x = part.Split(':');
                if (int.TryParse(x[0], out var id)) quantites.Add((id, x.Length > 1 && int.TryParse(x[1], out var n) ? n : 1));
            }
        if (quantites.Sum(x => x.Qte) > 2000) throw new ErreurMetier("2 000 étiquettes au plus par impression.");
        var ids = quantites.Select(x => x.Id).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Include(a => a.Famille).Include(a => a.Unite)
            .Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var modele = await db.ModelesEtiquette.AsNoTracking().Where(m => modeleId == null ? m.ParDefaut : m.Id == modeleId).FirstOrDefaultAsync()
                     ?? await db.ModelesEtiquette.AsNoTracking().FirstOrDefaultAsync()
                     ?? throw new ErreurMetier("Aucun modèle d'étiquette (Administration › Modules › Étiquettes).");
        var societe = await db.Societes.AsNoTracking().Select(s => s.RaisonSociale).FirstOrDefaultAsync();
        return new
        {
            Modele = modele, Societe = societe,
            Etiquettes = quantites.Where(x => arts.ContainsKey(x.Id) && x.Qte > 0).Select(x =>
            {
                var a = arts[x.Id];
                var taux = a.TauxTva?.Taux ?? 0;
                return new
                {
                    a.Id, a.Code, a.Designation, a.CodeBarre, Famille = a.Famille?.Libelle, Unite = a.Unite?.Code,
                    PrixHt = StockCalculs.PrixVente(a), PrixTtc = PosCalculs.PrixTtc(a, taux), Quantite = x.Qte
                };
            })
        };
    }
}

[Route("api/param/modeles-etiquettes")] public class ModelesEtiquetteController(ErpDbContext db) : CrudController<ModeleEtiquette>(db);
