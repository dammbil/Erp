using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record CorrectionCoutMoyen(decimal CoutMoyen, string? Motif);
public record SeuilDepot(int DepotId, decimal StockMin, decimal StockMax, int? ZoneParDefautId);

[ApiController]
[Route("api/articles")]
[Module(Modules.Articles)]
public class ArticlesController(ErpDbContext db, ArticleService service, AccesDepots acces) : ControllerBase
{
    async Task<List<int>> FamilleEtSousFamilles(int id)
    {
        var toutes = await db.Familles.AsNoTracking().Select(f => new { f.Id, f.ParentId }).ToListAsync();
        var res = new List<int> { id };
        for (var i = 0; i < res.Count; i++) res.AddRange(toutes.Where(f => f.ParentId == res[i]).Select(f => f.Id));
        return res;
    }

    /// <param name="vue">« catalogue » (modèles + articles simples, défaut), « vente » (articles vendables : simples + variantes), « tout »</param>
    [LectureLibre, HttpGet]
    public async Task<object> Liste(string? q, TypeArticle? type, bool? actif, int? familleId, TypeSuivi? suivi, int? depotId,
        string vue = "catalogue", int? modeleId = null, int page = 1, int taille = 200, bool? louable = null, bool? stockable = null,
        string? usage = null)
    {
        // Achats et demandes de transfert : tout le catalogue (un article jamais stocké dans les dépôts de l'utilisateur doit pouvoir être commandé)
        var r = vue == "achat" ? db.Articles.AsNoTracking() : await acces.FiltrerArticles(db.Articles.AsNoTracking());
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(a => a.Code.ToLower().Contains(s) || a.Designation.ToLower().Contains(s) || a.CodeBarre == q.Trim()
                             || (a.ReferenceFournisseur ?? "").ToLower().Contains(s));
        }
        if (type != null) r = r.Where(a => a.Type == type);
        if (suivi != null) r = r.Where(a => a.Suivi == suivi);
        if (louable != null) r = r.Where(a => a.Louable == louable);
        // Articles gérés en stock (réceptions, bons, transferts) : filtré ici et non après la page, sinon la liste paraît vide ou réduite
        if (stockable == true) r = r.Where(a => a.GereStock && a.Type == TypeArticle.Article);
        // Circuit de la recherche : un article « achat seulement » n'est pas proposé dans les ventes, un « vente seulement » pas dans les achats
        if (usage == "vente") r = r.Where(a => a.Usage != UsageArticle.Achat);
        else if (usage == "achat") r = r.Where(a => a.Usage != UsageArticle.Vente);
        if (familleId != null)
        {
            var f = await FamilleEtSousFamilles(familleId.Value);
            r = r.Where(a => a.FamilleId != null && f.Contains(a.FamilleId.Value));
        }
        if (modeleId != null) r = r.Where(a => a.ModeleId == modeleId);
        else if (vue == "catalogue") r = r.Where(a => a.ModeleId == null);
        else if (vue is "vente" or "achat") r = r.Where(a => !a.EstModele);

        // Compteurs des onglets Actifs / Inactifs (mêmes filtres, hors statut), puis filtre de statut
        var statuts = await r.GroupBy(a => a.Actif).Select(g => new { Actif = g.Key, N = g.Count() }).ToListAsync();
        var compteurs = new { Actifs = statuts.Where(x => x.Actif).Sum(x => x.N), Inactifs = statuts.Where(x => !x.Actif).Sum(x => x.N) };
        if (actif != null) r = r.Where(a => a.Actif == actif);
        var autorises = await acces.Depots();
        var total = await r.CountAsync();
        var items = await r.OrderBy(a => a.Code).Skip((page - 1) * taille).Take(taille).Select(a => new
        {
            a.Id, a.Code, a.Designation, a.Type, a.CodeBarre, a.EstModele, a.ModeleId, a.Suivi, a.GereExpiration, a.GereStock,
            a.PrixVenteHt, a.PrixAchatHt, a.CoutMoyen, a.DernierPrixAchat, a.TauxMarge, a.ModePrix, a.Valorisation, a.Actif,
            a.StockMin, a.StockMax, a.TauxTvaId, a.UniteId, a.Usage,
            AImage = a.Image != null || (a.ModeleId != null && a.Modele!.Image != null),
            a.Louable, a.UniteLocation, a.PrixLocationJour, a.PrixLocationSemaine, a.PrixLocationMois, a.CautionLocation,
            Famille = a.Famille != null ? a.Famille.Libelle : null,
            Unite = a.Unite != null ? a.Unite.Code : null,
            Tva = a.TauxTva != null ? a.TauxTva.Taux : 0,
            NbVariantes = db.Articles.Count(v => v.ModeleId == a.Id),
            Stock = db.Stocks.Where(s => (s.ArticleId == a.Id || db.Articles.Any(v => v.ModeleId == a.Id && v.Id == s.ArticleId))
                                         && (autorises == null || autorises.Contains(s.DepotId)) && (depotId == null || s.DepotId == depotId))
                .Sum(s => (decimal?)s.Quantite) ?? 0
        }).ToListAsync();
        return new { total, items, compteurs };
    }

    /// <summary>Image de l'article (celle du modèle pour une variante qui n'en a pas) ; 404 sans image.</summary>
    [LectureLibre, HttpGet("{id:int}/image")]
    public async Task<IActionResult> Image(int id)
    {
        var img = await db.Articles.AsNoTracking().Where(a => a.Id == id)
            .Select(a => a.Image ?? (a.Modele != null ? a.Modele.Image : null)).FirstOrDefaultAsync();
        if (img == null || ImageArticle.Lire(img) is not { } r) return NotFound();
        Response.Headers.CacheControl = "private, no-cache";
        return File(r.Octets, r.Type, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue("\"" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(r.Octets), 0, 8) + "\""), lastModified: null);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id, string? vue = null)
    {
        // Achats (réceptions) : tout le catalogue, comme la recherche ; sinon les articles des dépôts de l'utilisateur
        var a = await (vue == "achat" ? db.Articles.AsNoTracking() : await acces.FiltrerArticles(db.Articles.AsNoTracking()))
            .Include(x => x.Attributs).ThenInclude(x => x.Attribut)
            .Include(x => x.ValeursVariante).ThenInclude(x => x.AttributValeur)
            .Include(x => x.Modele).Include(x => x.FournisseurPrincipal).Include(x => x.TauxTva).Include(x => x.Unite)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        var autorises = await acces.Depots();
        var stock = await db.Stocks.AsNoTracking().Where(s => s.ArticleId == id && s.Quantite != 0 && (autorises == null || autorises.Contains(s.DepotId)))
            .Select(s => new
            {
                s.Id, s.DepotId, Depot = s.Depot!.Libelle, s.ZoneId, Zone = s.Zone != null ? s.Zone.Code : null, s.LotId,
                Lot = s.Lot != null ? s.Lot.Numero : null, Expiration = s.Lot != null ? s.Lot.DateExpiration : null, s.Quantite
            }).ToListAsync();
        return new
        {
            article = a,
            stock,
            seuils = await db.ArticleDepots.AsNoTracking().Where(x => x.ArticleId == id).ToListAsync(),
            variantes = a.EstModele
                ? await db.Articles.AsNoTracking().Where(v => v.ModeleId == id).OrderBy(v => v.Code).Select(v => new
                {
                    v.Id, v.Code, v.Designation, v.PrixVenteHt, v.CoutMoyen, v.CodeBarre, v.Actif,
                    Valeurs = v.ValeursVariante.Select(x => new { x.AttributId, x.AttributValeurId, x.AttributValeur!.Libelle }).ToList(),
                    Stock = db.Stocks.Where(s => s.ArticleId == v.Id && (autorises == null || autorises.Contains(s.DepotId))).Sum(s => (decimal?)s.Quantite) ?? 0
                }).ToListAsync()
                : null,
            prixVente = StockCalculs.PrixVente(a),
            coutReference = StockCalculs.CoutReference(a),
            marge = StockCalculs.Marge(StockCalculs.PrixVente(a), StockCalculs.CoutReference(a)),
            aDesMouvements = await db.Mouvements.AnyAsync(m => m.ArticleId == id)
        };
    }

    [HttpPost]
    public async Task<Article> Creer(Article a) => await service.Creer(a);

    [HttpPut("{id:int}")]
    public async Task<Article> Modifier(int id, Article a) => await service.Modifier(id, a);

    /// <summary>
    /// Active ou désactive des articles (et les variantes des modèles choisis). Un article inactif n'est plus proposé dans les pièces ;
    /// sa fiche, son stock et son historique restent consultables, et il se réactive ici ou depuis sa fiche.
    /// </summary>
    [Droit(ActionDroit.Modifier), HttpPost("statut")]
    public async Task<object> ChangerStatut(StatutArticles s)
    {
        var ids = (s.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new ErreurMetier("Choisissez au moins un article.");
        if (ids.Count > 1000) throw new ErreurMetier("1 000 articles au plus par opération.");
        var cibles = await db.Articles.Where(a => ids.Contains(a.Id) || (a.ModeleId != null && ids.Contains(a.ModeleId.Value))).Select(a => a.Id).ToListAsync();
        var n = await db.Articles.Where(a => cibles.Contains(a.Id) && a.Actif != s.Actif).ExecuteUpdateAsync(x => x.SetProperty(a => a.Actif, s.Actif));
        return new { Modifies = n };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var msg = await service.Supprimer(id);
        return msg == null ? NoContent() : Ok(new { message = msg });
    }

    [HttpPost("{id:int}/variantes")]
    public async Task<object> GenererVariantes(int id, GenerationVariantes g)
    {
        var crees = await service.GenererVariantes(id, g);
        return new { crees = crees.Count };
    }

    [HttpPost("{id:int}/propager")]
    public async Task<object> Propager(int id) => new { variantes = await service.PropagerModele(id) };

    /// <summary>
    /// Correction manuelle du coût moyen pondéré (écart d'arrondi, valorisation erronée). Tracée dans le journal des mouvements
    /// (mouvement sans quantité, ancien et nouveau coût dans le motif).
    /// </summary>
    [Droit(ActionDroit.Modifier), HttpPost("{id:int}/cout-moyen")]
    public async Task<object> CorrigerCoutMoyen(int id, CorrectionCoutMoyen s)
    {
        if (s.CoutMoyen < 0) throw new ErreurMetier("Le coût moyen ne peut pas être négatif.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var a = (await db.Articles.FromSqlInterpolated($"SELECT * FROM \"Articles\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync()).FirstOrDefault()
                ?? throw new ErreurMetier("Article introuvable.");
        var nouveau = Montant.Cout(s.CoutMoyen);
        var ancien = a.CoutMoyen;
        if (nouveau == ancien) return new { a.Id, a.CoutMoyen };
        var depot = await db.Stocks.Where(x => x.ArticleId == id && x.Quantite != 0).Select(x => (int?)x.DepotId).FirstOrDefaultAsync()
                    ?? await db.Depots.OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Id).Select(d => (int?)d.Id).FirstOrDefaultAsync()
                    ?? throw new ErreurMetier("Aucun dépôt : correction impossible.");
        a.CoutMoyen = nouveau;
        db.Mouvements.Add(new MouvementStock
        {
            Type = TypeMouvement.AjustementEntree, ArticleId = id, DepotId = depot, Quantite = 0, CoutUnitaire = nouveau, CoutMoyenApres = nouveau,
            Reference = "Correction CMUP", Motif = $"Coût moyen corrigé : {ancien:0.000###} → {nouveau:0.000###}" + (string.IsNullOrWhiteSpace(s.Motif) ? "" : $" — {s.Motif.Trim()}"),
            Utilisateur = acces.Login,
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { a.Id, a.CoutMoyen };
    }

    [HttpPut("{id:int}/seuils")]
    public async Task<IActionResult> Seuils(int id, List<SeuilDepot> seuils)
    {
        foreach (var s in seuils)
        {
            await acces.Verifier(s.DepotId);
            if (s.StockMax > 0 && s.StockMin > s.StockMax) throw new ErreurMetier("Stock minimum supérieur au maximum.");
        }
        var autorises = await acces.Depots();
        var existants = await db.ArticleDepots.Where(x => x.ArticleId == id && (autorises == null || autorises.Contains(x.DepotId))).ToListAsync();
        db.ArticleDepots.RemoveRange(existants.Where(e => seuils.All(s => s.DepotId != e.DepotId)));
        foreach (var s in seuils)
        {
            var e = existants.FirstOrDefault(x => x.DepotId == s.DepotId);
            if (e == null) { e = new ArticleDepot { ArticleId = id, DepotId = s.DepotId }; db.ArticleDepots.Add(e); }
            e.StockMin = s.StockMin; e.StockMax = s.StockMax; e.ZoneParDefautId = s.ZoneParDefautId;
        }
        await db.SaveChangesAsync();
        return NoContent();
    }

    public record FournisseurArticleSaisie(int FournisseurId, string? Reference, decimal PrixAchatHt, decimal RemisePct, int DelaiJours, decimal QuantiteMinimum, bool Favori);

    /// <summary>Fournisseurs de l'article, avec le dernier prix d'achat constaté chez chacun.</summary>
    [LectureLibre, HttpGet("{id:int}/fournisseurs")]
    public async Task<object> Fournisseurs(int id)
    {
        var liste = await db.ArticleFournisseurs.AsNoTracking().Where(x => x.ArticleId == id).OrderByDescending(x => x.Favori).ThenBy(x => x.Id)
            .Select(x => new { x.FournisseurId, Fournisseur = x.Fournisseur!.Code + " — " + x.Fournisseur.RaisonSociale, x.Reference, x.PrixAchatHt, x.RemisePct,
                x.DelaiJours, x.QuantiteMinimum, x.Favori }).ToListAsync();
        if (liste.Count == 0)
        {
            // Article antérieur à la gestion multi-fournisseurs : son fournisseur principal
            var a = await db.Articles.AsNoTracking().Include(x => x.FournisseurPrincipal).FirstOrDefaultAsync(x => x.Id == id);
            if (a?.FournisseurPrincipal != null)
                liste.Add(new { FournisseurId = a.FournisseurPrincipal.Id, Fournisseur = a.FournisseurPrincipal.Code + " — " + a.FournisseurPrincipal.RaisonSociale,
                    Reference = a.ReferenceFournisseur, PrixAchatHt = a.PrixAchatHt, RemisePct = 0m, DelaiJours = a.DelaiApproJours, QuantiteMinimum = a.QuantiteMinCommande, Favori = true });
        }
        var res = new List<object>();
        foreach (var x in liste)
            res.Add(new { x.FournisseurId, x.Fournisseur, x.Reference, x.PrixAchatHt, x.RemisePct, x.DelaiJours, x.QuantiteMinimum, x.Favori,
                Dernier = await AchatPrix.Dernier(db, id, x.FournisseurId) });
        return res;
    }

    [HttpPut("{id:int}/fournisseurs")]
    public async Task<IActionResult> EnregistrerFournisseurs(int id, List<FournisseurArticleSaisie> liste)
    {
        var a = await db.Articles.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Article introuvable.");
        if (liste.GroupBy(x => x.FournisseurId).Any(g => g.Count() > 1)) throw new ErreurMetier("Un fournisseur figure deux fois.");
        var ids = liste.Select(x => x.FournisseurId).ToList();
        if (await db.Tiers.CountAsync(t => ids.Contains(t.Id) && t.EstFournisseur) != ids.Count) throw new ErreurMetier("Tiers non fournisseur dans la liste.");
        if (liste.Count(x => x.Favori) > 1) throw new ErreurMetier("Un seul fournisseur favori.");
        var existants = await db.ArticleFournisseurs.Where(x => x.ArticleId == id).ToListAsync();
        db.ArticleFournisseurs.RemoveRange(existants.Where(e => !ids.Contains(e.FournisseurId)));
        var favori = liste.FirstOrDefault(x => x.Favori) ?? liste.FirstOrDefault();
        foreach (var s in liste)
        {
            var e = existants.FirstOrDefault(x => x.FournisseurId == s.FournisseurId);
            if (e == null) { e = new ArticleFournisseur { ArticleId = id, FournisseurId = s.FournisseurId }; db.ArticleFournisseurs.Add(e); }
            e.Reference = s.Reference; e.PrixAchatHt = s.PrixAchatHt; e.RemisePct = s.RemisePct; e.DelaiJours = s.DelaiJours;
            e.QuantiteMinimum = s.QuantiteMinimum; e.Favori = s == favori;
        }
        // Le favori reste le fournisseur principal (propositions de commande, reprise des anciens écrans)
        a.FournisseurPrincipalId = favori?.FournisseurId;
        if (favori != null)
        {
            a.ReferenceFournisseur = favori.Reference ?? a.ReferenceFournisseur;
            if (favori.DelaiJours > 0) a.DelaiApproJours = favori.DelaiJours;
            if (favori.QuantiteMinimum > 0) a.QuantiteMinCommande = favori.QuantiteMinimum;
        }
        await db.SaveChangesAsync();
        return NoContent();
    }

    [LectureLibre, HttpGet("{id:int}/lots")]
    public async Task<object> Lots(int id)
    {
        var autorises = await acces.Depots();
        return await db.Lots.AsNoTracking().Where(l => l.ArticleId == id).OrderByDescending(l => l.DateReception).Select(l => new
        {
            l.Id, l.Numero, l.DateFabrication, l.DateExpiration, l.DateReception, l.CoutUnitaire, l.PrixVenteHt, l.Bloque, l.Notes,
            Fournisseur = db.Tiers.Where(t => t.Id == l.FournisseurId).Select(t => t.RaisonSociale).FirstOrDefault(),
            Quantite = db.Stocks.Where(s => s.LotId == l.Id && (autorises == null || autorises.Contains(s.DepotId))).Sum(s => (decimal?)s.Quantite) ?? 0
        }).ToListAsync();
    }

    [HttpPut("{id:int}/lots/{lotId:int}")]
    public async Task<ActionResult<Lot>> ModifierLot(int id, int lotId, Lot saisie)
    {
        var l = await db.Lots.FirstOrDefaultAsync(x => x.Id == lotId && x.ArticleId == id);
        if (l == null) return NotFound();
        l.DateExpiration = saisie.DateExpiration;
        l.DateFabrication = saisie.DateFabrication;
        l.PrixVenteHt = saisie.PrixVenteHt;
        l.Bloque = saisie.Bloque;
        l.Notes = saisie.Notes;
        await db.SaveChangesAsync();
        return l;
    }

    [LectureLibre, HttpGet("{id:int}/series")]
    public async Task<object> Series(int id, StatutSerie? statut)
    {
        var autorises = await acces.Depots();
        return await db.NumerosSerie.AsNoTracking().Where(n => n.ArticleId == id && (statut == null || n.Statut == statut)
                && (autorises == null || n.DepotId == null || autorises.Contains(n.DepotId.Value)))
            .OrderBy(n => n.Numero).Select(n => new
            {
                n.Id, n.Numero, n.Statut, n.DepotId, Depot = db.Depots.Where(d => d.Id == n.DepotId).Select(d => d.Code).FirstOrDefault(),
                n.CoutUnitaire, n.DateExpiration, n.DocumentVenteId,
                Facture = db.Documents.Where(d => d.Id == n.DocumentVenteId).Select(d => d.Numero).FirstOrDefault()
            }).Take(2000).ToListAsync();
    }

    /// <summary>Prix, remise, TVA et marge applicables pour un client (et un lot éventuel).</summary>
    [LectureLibre, HttpGet("~/api/tarif")]
    public async Task<ActionResult<ResultatTarif>> Tarif(int articleId, int? tierId, decimal quantite = 1, DateOnly? date = null, int? lotId = null)
    {
        var a = await db.Articles.AsNoTracking().Include(x => x.TauxTva).FirstOrDefaultAsync(x => x.Id == articleId);
        if (a == null) return NotFound();
        var t = tierId == null ? null : await db.Tiers.AsNoTracking().Include(x => x.RegimeFiscal).FirstOrDefaultAsync(x => x.Id == tierId);
        var prix = tierId == null ? new List<PrixTier>() : await db.PrixTiers.AsNoTracking().Where(p => p.TierId == tierId && p.ArticleId == articleId).ToListAsync();
        var regles = await db.ReglesRemise.AsNoTracking().Where(r => r.Actif).ToListAsync();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var exo = await db.TauxTva.AsNoTracking().FirstOrDefaultAsync(x => x.Taux == 0 && x.Actif);
        var lot = lotId == null ? null : await db.Lots.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lotId && l.ArticleId == articleId);
        return Tarification.Determiner(a, t, prix, regles, p, date ?? DateOnly.FromDateTime(DateTime.Today), quantite, exo, lot);
    }
}

public record StatutArticles(List<int>? Ids, bool Actif);
