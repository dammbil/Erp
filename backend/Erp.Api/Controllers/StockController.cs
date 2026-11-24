using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Ajustement de stock : quantité signée (+ entrée, − sortie). StockInitial = entrée avec coût.</summary>
public record AjustementSaisie(int ArticleId, int DepotId, int? ZoneId, decimal Quantite, decimal? CoutUnitaire, int? LotId,
    string? NumeroLot, DateOnly? DateExpiration, string? NumerosSerie, string? Motif, bool StockInitial = false);

public record TransfertLigne(int ArticleId, decimal Quantite, int? LotId, int? ZoneSourceId, string? NumerosSerie);
public record TransfertSaisie(int DepotSourceId, int DepotCibleId, int? ZoneCibleId, string? Motif, List<TransfertLigne> Lignes);

[ApiController]
[Route("api/stock")]
public class StockController(ErpDbContext db, StockService stock, AccesDepots acces, SequenceService sequences) : ControllerBase
{
    /// <param name="alerte">sousMin | surMax | negatif | rupture</param>
    [HttpGet("etat")]
    public async Task<object> Etat(int? depotId, int? zoneId, int? familleId, string? q, string? alerte)
    {
        var autorises = await acces.Depots();
        var depots = await (await acces.FiltrerDepots(db.Depots.AsNoTracking())).Where(d => depotId == null || d.Id == depotId).ToListAsync();
        var depotIds = depots.Select(d => d.Id).ToList();
        var lignes = db.Stocks.AsNoTracking().Where(s => depotIds.Contains(s.DepotId) && (zoneId == null || s.ZoneId == zoneId));
        if (familleId != null) lignes = lignes.Where(s => s.Article!.FamilleId == familleId || db.Familles.Any(f => f.Id == s.Article!.FamilleId && f.ParentId == familleId));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            lignes = lignes.Where(x => x.Article!.Code.ToLower().Contains(s) || x.Article.Designation.ToLower().Contains(s) || x.Article.CodeBarre == q);
        }
        var agg = await lignes.GroupBy(s => new { s.ArticleId, s.DepotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, Q = g.Sum(x => x.Quantite) }).ToListAsync();
        // Articles paramétrés dans le dépôt mais sans stock (ruptures)
        var seuils = await db.ArticleDepots.AsNoTracking().Where(x => depotIds.Contains(x.DepotId)).ToListAsync();
        var ids = agg.Select(x => x.ArticleId).Union(seuils.Select(x => x.ArticleId)).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.Famille).Include(a => a.Unite).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var cles = agg.Select(x => (x.ArticleId, x.DepotId)).Union(seuils.Select(x => (x.ArticleId, x.DepotId))).Distinct();
        var defaut = depots.FirstOrDefault(d => d.ParDefaut)?.Id;
        var lotsValeur = await db.Stocks.AsNoTracking().Where(s => depotIds.Contains(s.DepotId) && s.LotId != null && s.Quantite != 0)
            .Select(s => new { s.ArticleId, s.DepotId, V = s.Quantite * s.Lot!.CoutUnitaire })
            .GroupBy(s => new { s.ArticleId, s.DepotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, V = g.Sum(x => x.V) }).ToListAsync();

        var res = cles.Where(k => arts.ContainsKey(k.ArticleId)).Select(k =>
        {
            var a = arts[k.ArticleId];
            if (!string.IsNullOrWhiteSpace(q) && !(a.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Designation.Contains(q, StringComparison.OrdinalIgnoreCase) || a.CodeBarre == q))
                return null;
            if (familleId != null && a.FamilleId != familleId && a.Famille?.ParentId != familleId) return null;
            var qte = agg.FirstOrDefault(x => x.ArticleId == k.ArticleId && x.DepotId == k.DepotId)?.Q ?? 0;
            var s = seuils.FirstOrDefault(x => x.ArticleId == k.ArticleId && x.DepotId == k.DepotId);
            var min = s?.StockMin ?? (k.DepotId == defaut ? a.StockMin : 0);
            var max = s?.StockMax ?? (k.DepotId == defaut ? a.StockMax : 0);
            var valeur = a.Valorisation == ModeValorisation.PrixLot && a.Suivi == TypeSuivi.Lot
                ? lotsValeur.FirstOrDefault(x => x.ArticleId == k.ArticleId && x.DepotId == k.DepotId)?.V ?? 0
                : qte * StockCalculs.CoutReference(a);
            return new
            {
                a.Id, a.Code, a.Designation, Famille = a.Famille?.Libelle, Unite = a.Unite?.Code, a.Suivi,
                DepotId = k.DepotId, Depot = depots.First(d => d.Id == k.DepotId).Libelle,
                Quantite = qte, Min = min, Max = max, Cout = StockCalculs.CoutReference(a), Valeur = Montant.A3(valeur),
                SousMin = min > 0 && qte <= min, SurMax = max > 0 && qte > max, Negatif = qte < 0, Rupture = qte <= 0
            };
        }).Where(x => x != null).Select(x => x!)
          .Where(x => alerte switch { "sousMin" => x.SousMin, "surMax" => x.SurMax, "negatif" => x.Negatif, "rupture" => x.Rupture, _ => true })
          .OrderBy(x => x.Code).ThenBy(x => x.Depot).ToList();
        return new { items = res, valeurTotale = res.Sum(x => x.Valeur) };
    }

    /// <summary>Lots disponibles d'un article dans un dépôt, dans l'ordre de sortie (FEFO/FIFO).</summary>
    [HttpGet("lots-disponibles")]
    public async Task<object> LotsDisponibles(int articleId, int depotId)
    {
        await acces.Verifier(depotId);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var lignes = await db.Stocks.AsNoTracking().Where(s => s.ArticleId == articleId && s.DepotId == depotId && s.LotId != null && s.Quantite > 0)
            .Select(s => new { s.LotId, s.Lot!.Numero, s.Lot.DateExpiration, s.Lot.DateReception, s.Lot.Bloque, s.Lot.CoutUnitaire, s.Lot.PrixVenteHt, s.Quantite })
            .ToListAsync();
        var l = lignes.GroupBy(s => s.LotId).Select(g => new
        {
            Id = g.Key, g.First().Numero, g.First().DateExpiration, g.First().DateReception, g.First().Bloque, g.First().CoutUnitaire,
            g.First().PrixVenteHt, Quantite = g.Sum(x => x.Quantite)
        }).ToList();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        return (p.SortieFefo ? l.OrderBy(x => x.DateExpiration ?? DateOnly.MaxValue) : l.OrderBy(x => x.DateReception))
            .Select(x => new { x.Id, x.Numero, x.DateExpiration, x.Bloque, x.CoutUnitaire, x.PrixVenteHt, x.Quantite, Expire = x.DateExpiration < auj });
    }

    [HttpGet("series-disponibles")]
    public async Task<object> SeriesDisponibles(int articleId, int depotId)
    {
        await acces.Verifier(depotId);
        return await db.NumerosSerie.AsNoTracking().Where(n => n.ArticleId == articleId && n.DepotId == depotId && n.Statut == StatutSerie.EnStock)
            .OrderBy(n => n.Numero).Select(n => new { n.Id, n.Numero, n.ZoneId, n.DateExpiration }).ToListAsync();
    }

    [HttpGet("mouvements")]
    public async Task<object> Mouvements(int? articleId, int? depotId, TypeMouvement? type, DateOnly? du, DateOnly? au, string? q, int page = 1, int taille = 100)
    {
        var autorises = await acces.Depots();
        var r = db.Mouvements.AsNoTracking().Where(m => autorises == null || autorises.Contains(m.DepotId));
        if (articleId != null) r = r.Where(m => m.ArticleId == articleId);
        if (depotId != null) r = r.Where(m => m.DepotId == depotId);
        if (type != null) r = r.Where(m => m.Type == type);
        if (du != null) { var d = du.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); r = r.Where(m => m.Date >= d); }
        if (au != null) { var d = au.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); r = r.Where(m => m.Date < d); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(m => m.Article!.Code.ToLower().Contains(s) || m.Article.Designation.ToLower().Contains(s) || (m.Reference ?? "").ToLower().Contains(s));
        }
        var total = await r.CountAsync();
        var items = await r.OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).Skip((page - 1) * taille).Take(taille).Select(m => new
        {
            m.Id, m.Date, m.Type, m.ArticleId, Article = m.Article!.Code, Designation = m.Article.Designation, Depot = m.Depot!.Code,
            Zone = db.Zones.Where(z => z.Id == m.ZoneId).Select(z => z.Code).FirstOrDefault(),
            Lot = m.Lot != null ? m.Lot.Numero : null, Serie = m.NumeroSerie != null ? m.NumeroSerie.Numero : null,
            m.Quantite, m.CoutUnitaire, m.CoutMoyenApres, m.Reference, m.Motif, m.Utilisateur, m.DocumentId
        }).ToListAsync();
        return new { total, items };
    }

    [HttpPost("ajustement")]
    public async Task<IActionResult> Ajuster(AjustementSaisie s)
    {
        if (s.Quantite == 0) throw new ErreurMetier("Quantité nulle.");
        if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Le motif de l'ajustement est obligatoire.");
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId) ?? throw new ErreurMetier("Article introuvable.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var reference = await sequences.Suivant("STK", DateOnly.FromDateTime(DateTime.Today));
        var series = StockCalculs.DecouperSeries(s.NumerosSerie).ToList();
        if (s.Quantite > 0)
        {
            var cout = s.CoutUnitaire ?? (s.LotId != null ? (await db.Lots.FindAsync(s.LotId))?.CoutUnitaire ?? 0 : StockCalculs.CoutReference(a));
            await stock.Entrer(new EntreeStock(a.Id, s.DepotId, s.ZoneId, s.Quantite, cout, s.LotId, s.NumeroLot, s.DateExpiration, Series: series),
                new Contexte(s.StockInitial ? TypeMouvement.StockInitial : TypeMouvement.AjustementEntree, reference, s.Motif,
                    MajCoutMoyen: s.StockInitial || s.CoutUnitaire != null));
        }
        else
            await stock.Sortir(new SortieStock(a.Id, s.DepotId, -s.Quantite, s.LotId, s.ZoneId, series),
                new Contexte(TypeMouvement.AjustementSortie, reference, s.Motif));
        await tx.CommitAsync();
        return Ok(new { reference });
    }

    [HttpPost("transfert")]
    public async Task<IActionResult> Transferer(TransfertSaisie s)
    {
        if (s.Lignes.Count == 0) throw new ErreurMetier("Aucune ligne à transférer.");
        await acces.Verifier(s.DepotSourceId);
        await acces.Verifier(s.DepotCibleId);
        await using var tx = await db.Database.BeginTransactionAsync();
        var reference = await sequences.Suivant("STK", DateOnly.FromDateTime(DateTime.Today));
        foreach (var l in s.Lignes.Where(x => x.Quantite > 0))
            await stock.Transferer(l.ArticleId, s.DepotSourceId, l.ZoneSourceId, s.DepotCibleId, s.ZoneCibleId, l.Quantite, l.LotId,
                StockCalculs.DecouperSeries(l.NumerosSerie), reference, s.Motif);
        await tx.CommitAsync();
        return Ok(new { reference });
    }

    [HttpGet("expirations")]
    public async Task<object> Expirations(int? jours, int? depotId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var limite = DateOnly.FromDateTime(DateTime.Today.AddDays(jours ?? p.AlerteExpirationJours));
        var autorises = await acces.Depots();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        return await db.Stocks.AsNoTracking()
            .Where(s => s.Quantite > 0 && s.LotId != null && s.Lot!.DateExpiration != null && s.Lot.DateExpiration <= limite
                        && (autorises == null || autorises.Contains(s.DepotId)) && (depotId == null || s.DepotId == depotId))
            .OrderBy(s => s.Lot!.DateExpiration)
            .Select(s => new
            {
                s.ArticleId, Article = s.Article!.Code, s.Article.Designation, Depot = s.Depot!.Libelle, s.DepotId, s.LotId,
                Lot = s.Lot!.Numero, s.Lot.DateExpiration, s.Quantite, Valeur = s.Quantite * s.Lot.CoutUnitaire,
                Expire = s.Lot.DateExpiration < auj
            }).ToListAsync();
    }

    [HttpGet("~/api/marges/articles")]
    public async Task<object> MargesArticles(int? familleId, string? q)
    {
        var r = await acces.FiltrerArticles(db.Articles.AsNoTracking().Where(a => a.Actif && !a.EstModele));
        if (familleId != null) r = r.Where(a => a.FamilleId == familleId);
        if (!string.IsNullOrWhiteSpace(q)) r = r.Where(a => a.Code.ToLower().Contains(q.ToLower()) || a.Designation.ToLower().Contains(q.ToLower()));
        var arts = await r.Include(a => a.Famille).OrderBy(a => a.Code).Take(1000).ToListAsync();
        return arts.Select(a =>
        {
            var pv = StockCalculs.PrixVente(a);
            var c = StockCalculs.CoutReference(a);
            var m = StockCalculs.Marge(pv, c);
            return new { a.Id, a.Code, a.Designation, Famille = a.Famille?.Libelle, a.ModePrix, a.Valorisation, PrixVente = pv, Cout = c,
                a.CoutMoyen, a.DernierPrixAchat, a.PrixAchatHt, m.Marge, m.TauxMarge, m.TauxMarque, TauxMargeCible = a.TauxMarge, a.PrixVenteMinHt };
        });
    }

    /// <summary>Marges réalisées sur les ventes validées (factures − avoirs), par article, famille ou client.</summary>
    [HttpGet("~/api/marges/ventes")]
    public async Task<object> MargesVentes(DateOnly? du, DateOnly? au, string axe = "article")
    {
        var docs = db.Documents.AsNoTracking().Where(d => d.Type != TypeDocument.Devis
            && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel || d.Statut == StatutDocument.Paye));
        if (du != null) docs = docs.Where(d => d.Date >= du);
        if (au != null) docs = docs.Where(d => d.Date <= au);
        var lignes = await docs.SelectMany(d => d.Lignes.Select(l => new
        {
            Signe = d.Type == TypeDocument.Avoir ? -1 : 1, d.RemiseGlobalePct, l.Quantite, l.MontantHt, l.CoutUnitaire,
            Cle = axe == "client" ? d.TierId : axe == "famille" ? (l.Article != null ? l.Article.FamilleId ?? 0 : 0) : l.ArticleId ?? 0,
            Libelle = axe == "client" ? d.Tier!.RaisonSociale
                : axe == "famille" ? (l.Article != null && l.Article.Famille != null ? l.Article.Famille.Libelle : "(sans famille)")
                : (l.CodeArticle ?? "") + " " + l.Designation
        })).ToListAsync();
        var res = lignes.GroupBy(x => new { x.Cle, Libelle = axe == "article" && x.Cle == 0 ? "(lignes libres)" : x.Libelle }).Select(g =>
        {
            var ca = g.Sum(x => x.Signe * Montant.A3(x.MontantHt * (1 - x.RemiseGlobalePct / 100)));
            var cout = g.Sum(x => x.Signe * Montant.A3(x.Quantite * x.CoutUnitaire));
            var m = StockCalculs.Marge(ca, cout);
            return new { g.Key.Cle, g.Key.Libelle, Quantite = g.Sum(x => x.Signe * x.Quantite), ChiffreAffaires = ca, Cout = cout, m.Marge, m.TauxMarge, m.TauxMarque };
        }).OrderByDescending(x => x.Marge).ToList();
        var tCa = res.Sum(x => x.ChiffreAffaires); var tC = res.Sum(x => x.Cout);
        return new { items = res, total = new { chiffreAffaires = tCa, cout = tC, marge = StockCalculs.Marge(tCa, tC) } };
    }
}
