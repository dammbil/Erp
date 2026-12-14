using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Entrée en stock : lot existant (LotId) ou nouveau lot (NumeroLot), n° de série éventuels.</summary>
public record EntreeStock(int ArticleId, int DepotId, int? ZoneId, decimal Quantite, decimal CoutUnitaire,
    int? LotId = null, string? NumeroLot = null, DateOnly? DateExpiration = null, DateOnly? DateFabrication = null,
    decimal? PrixVenteLot = null, IEnumerable<string>? Series = null, int? FournisseurId = null);

/// <summary>Sortie de stock : lot/zone imposés ou répartition automatique (FEFO/FIFO), n° de série obligatoires si suivis.</summary>
public record SortieStock(int ArticleId, int DepotId, decimal Quantite, int? LotId = null, int? ZoneId = null,
    IEnumerable<string>? Series = null);

public record Contexte(TypeMouvement Type, string? Reference, string? Motif = null, int? DocumentId = null,
    int? ReceptionId = null, int? InventaireId = null, bool MajCoutMoyen = true, DateTime? Date = null, int? BonStockId = null, int? TicketPosId = null, int? OrdreFabricationId = null, int? ConsommationChantierId = null, int? OrdreTravailId = null, int? ImmobilisationId = null);

/// <summary>
/// Moteur des mouvements de stock. Toute variation passe par <see cref="Entrer"/> ou <see cref="Sortir"/> :
/// mise à jour des soldes par dépôt/zone/lot, des n° de série, du coût moyen (CMUP) et du journal des mouvements.
/// Les appels doivent être faits dans une transaction ; l'article est verrouillé (FOR UPDATE) pour sérialiser les mises à jour.
/// </summary>
public class StockService(ErpDbContext db, AccesDepots acces)
{
    async Task<Article> Verrouiller(int articleId)
    {
        var a = (await db.Articles.FromSqlInterpolated($"SELECT * FROM \"Articles\" WHERE \"Id\" = {articleId} FOR UPDATE").ToListAsync())
                .FirstOrDefault() ?? throw new ErreurMetier("Article introuvable.");
        if (!a.Stockable) throw new ErreurMetier($"L'article {a.Code} n'est pas géré en stock.");
        return a;
    }

    async Task<StockLigne> Ligne(int articleId, int depotId, int? zoneId, int? lotId)
    {
        var l = await db.Stocks.FirstOrDefaultAsync(s => s.ArticleId == articleId && s.DepotId == depotId && s.ZoneId == zoneId && s.LotId == lotId)
                ?? db.Stocks.Local.FirstOrDefault(s => s.ArticleId == articleId && s.DepotId == depotId && s.ZoneId == zoneId && s.LotId == lotId);
        if (l == null)
        {
            l = new StockLigne { ArticleId = articleId, DepotId = depotId, ZoneId = zoneId, LotId = lotId };
            db.Stocks.Add(l);
        }
        return l;
    }

    /// <summary>Articles disponibles dans le stock d'un dépôt (quantité positive), pour une immobilisation ou une pièce de maintenance.</summary>
    public async Task<object> Disponible(int depotId, string? q, int page, int taille = 50)
    {
        await acces.Verifier(depotId);
        var r = db.Stocks.AsNoTracking().Where(s => s.DepotId == depotId && s.Article!.GereStock && s.Article.Type == TypeArticle.Article);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            r = r.Where(x => x.Article!.Code.ToLower().Contains(t) || x.Article.Designation.ToLower().Contains(t) || x.Article.CodeBarre == q.Trim()
                || db.NumerosSerie.Any(n => n.ArticleId == x.ArticleId && n.DepotId == depotId && n.Statut == StatutSerie.EnStock && n.Numero == q.Trim()));
        }
        var groupes = r.GroupBy(s => s.ArticleId).Select(g => new { ArticleId = g.Key, Quantite = g.Sum(x => x.Quantite) }).Where(g => g.Quantite > 0);
        var total = await groupes.CountAsync();
        taille = Math.Clamp(taille, 1, 200);
        var lignes = await groupes.Join(db.Articles, g => g.ArticleId, a => a.Id, (g, a) => new { g.Quantite, A = a })
            .OrderBy(x => x.A.Code).Skip((Math.Max(page, 1) - 1) * taille).Take(taille)
            .Select(x => new { x.A.Id, x.A.Code, x.A.Designation, x.A.CodeBarre, Famille = x.A.Famille!.Libelle, Unite = x.A.Unite!.Code, Suivi = x.A.Suivi.ToString(),
                x.Quantite, Cout = x.A.CoutMoyen > 0 ? x.A.CoutMoyen : x.A.PrixAchatHt })
            .ToListAsync();
        return new { Total = total, Page = page, Items = lignes };
    }

    async Task<decimal> QuantiteTotale(int articleId) =>
        await db.Stocks.Where(s => s.ArticleId == articleId).SumAsync(s => s.Quantite);

    void Journal(Article a, Contexte c, int depotId, int? zoneId, int? lotId, int? serieId, decimal qte, decimal cout) =>
        db.Mouvements.Add(new MouvementStock
        {
            Date = c.Date ?? DateTime.UtcNow, Type = c.Type, ArticleId = a.Id, DepotId = depotId, ZoneId = zoneId, LotId = lotId,
            NumeroSerieId = serieId, Quantite = qte, CoutUnitaire = cout, CoutMoyenApres = a.CoutMoyen, Reference = c.Reference,
            Motif = c.Motif, DocumentId = c.DocumentId, ReceptionId = c.ReceptionId, InventaireId = c.InventaireId, BonStockId = c.BonStockId, TicketPosId = c.TicketPosId, OrdreFabricationId = c.OrdreFabricationId,
            ConsommationChantierId = c.ConsommationChantierId, OrdreTravailId = c.OrdreTravailId, ImmobilisationId = c.ImmobilisationId, Utilisateur = acces.Login
        });

    async Task<Lot?> ResoudreLot(Article a, EntreeStock e)
    {
        if (a.Suivi != TypeSuivi.Lot) return null;
        if (e.LotId != null) return await db.Lots.FirstOrDefaultAsync(l => l.Id == e.LotId && l.ArticleId == a.Id)
                                    ?? throw new ErreurMetier("Lot introuvable.");
        if (string.IsNullOrWhiteSpace(e.NumeroLot)) throw new ErreurMetier($"Numéro de lot obligatoire pour {a.Code}.");
        if (a.GereExpiration && e.DateExpiration == null) throw new ErreurMetier($"Date d'expiration obligatoire pour {a.Code} (lot {e.NumeroLot}).");
        var num = e.NumeroLot.Trim();
        var lot = await db.Lots.FirstOrDefaultAsync(l => l.ArticleId == a.Id && l.Numero == num)
                  ?? db.Lots.Local.FirstOrDefault(l => l.ArticleId == a.Id && l.Numero == num);
        if (lot == null)
        {
            lot = new Lot
            {
                ArticleId = a.Id, Numero = num, DateExpiration = e.DateExpiration, DateFabrication = e.DateFabrication,
                CoutUnitaire = Montant.Cout(e.CoutUnitaire), PrixVenteHt = e.PrixVenteLot, FournisseurId = e.FournisseurId,
                DateReception = DateOnly.FromDateTime(DateTime.Today)
            };
            db.Lots.Add(lot);
            await db.SaveChangesAsync();
        }
        else
        {
            if (e.DateExpiration != null && lot.DateExpiration != null && lot.DateExpiration != e.DateExpiration)
                throw new ErreurMetier($"Le lot {num} existe déjà avec une autre date d'expiration ({lot.DateExpiration:dd/MM/yyyy}).");
            lot.DateExpiration ??= e.DateExpiration;
            if (e.PrixVenteLot != null) lot.PrixVenteHt = e.PrixVenteLot;
            // Coût moyen du lot en cas de complément de réception
            var qLot = await db.Stocks.Where(s => s.LotId == lot.Id).SumAsync(s => s.Quantite);
            lot.CoutUnitaire = StockCalculs.NouveauCmup(qLot, lot.CoutUnitaire, e.Quantite, e.CoutUnitaire);
        }
        return lot;
    }

    public async Task Entrer(EntreeStock e, Contexte c)
    {
        if (e.Quantite <= 0) throw new ErreurMetier("La quantité d'entrée doit être positive.");
        await acces.Verifier(e.DepotId);
        var a = await Verrouiller(e.ArticleId);
        var lot = await ResoudreLot(a, e);
        var cout = Montant.Cout(e.CoutUnitaire);

        if (c.MajCoutMoyen)
        {
            // Les entrées précédentes de la même opération (non encore enregistrées) comptent dans la quantité en stock
            await db.SaveChangesAsync();
            a.CoutMoyen = StockCalculs.NouveauCmup(await QuantiteTotale(a.Id), a.CoutMoyen, e.Quantite, cout);
            if (c.Type == TypeMouvement.Reception) a.DernierPrixAchat = cout;
        }

        if (a.Suivi == TypeSuivi.Serie)
        {
            var series = (e.Series ?? Enumerable.Empty<string>()).ToList();
            if (series.Count != e.Quantite)
                throw new ErreurMetier($"{a.Code} : saisir exactement {e.Quantite:0.###} numéro(s) de série ({series.Count} saisi(s)).");
            foreach (var num in series)
            {
                var sn = await db.NumerosSerie.FirstOrDefaultAsync(x => x.ArticleId == a.Id && x.Numero == num);
                if (sn is { Statut: StatutSerie.EnStock, DepotId: not null }) throw new ErreurMetier($"Le n° de série {num} est déjà en stock.");
                if (sn == null) { sn = new NumeroSerie { ArticleId = a.Id, Numero = num }; db.NumerosSerie.Add(sn); }
                sn.Statut = StatutSerie.EnStock;
                sn.DepotId = e.DepotId;
                sn.ZoneId = e.ZoneId;
                sn.CoutUnitaire = cout;
                sn.DateExpiration = e.DateExpiration ?? sn.DateExpiration;
                sn.DocumentVenteId = null;
                await db.SaveChangesAsync();
                (await Ligne(a.Id, e.DepotId, e.ZoneId, null)).Quantite += 1;
                Journal(a, c, e.DepotId, e.ZoneId, null, sn.Id, 1, cout);
            }
        }
        else
        {
            (await Ligne(a.Id, e.DepotId, e.ZoneId, lot?.Id)).Quantite += e.Quantite;
            Journal(a, c, e.DepotId, e.ZoneId, lot?.Id, null, e.Quantite, cout);
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Sort la quantité du stock et retourne le coût unitaire moyen de la sortie (valorisation).</summary>
    public async Task<decimal> Sortir(SortieStock s, Contexte c)
    {
        if (s.Quantite <= 0) throw new ErreurMetier("La quantité de sortie doit être positive.");
        await acces.Verifier(s.DepotId);
        var a = await Verrouiller(s.ArticleId);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var depot = await db.Depots.AsNoTracking().FirstAsync(d => d.Id == s.DepotId);
        var negatifOk = p.StockAutoriserNegatif || depot.AutoriserStockNegatif;
        decimal valeur = 0;

        if (a.Suivi == TypeSuivi.Serie)
        {
            var series = (s.Series ?? Enumerable.Empty<string>()).ToList();
            if (series.Count != s.Quantite)
                throw new ErreurMetier($"{a.Code} : indiquer exactement {s.Quantite:0.###} numéro(s) de série ({series.Count} indiqué(s)).");
            foreach (var num in series)
            {
                var sn = await db.NumerosSerie.FirstOrDefaultAsync(x => x.ArticleId == a.Id && x.Numero == num)
                         ?? throw new ErreurMetier($"N° de série {num} inconnu pour {a.Code}.");
                if (sn.Statut != StatutSerie.EnStock || sn.DepotId != s.DepotId)
                    throw new ErreurMetier($"Le n° de série {num} n'est pas disponible dans ce dépôt.");
                (await Ligne(a.Id, s.DepotId, sn.ZoneId, null)).Quantite -= 1;
                sn.Statut = c.Type == TypeMouvement.RetourFournisseur ? StatutSerie.RetourneFournisseur
                    : c.Type is TypeMouvement.AjustementSortie or TypeMouvement.Inventaire ? StatutSerie.Rebut
                    : c.Type == TypeMouvement.TransfertSortie ? StatutSerie.EnStock : StatutSerie.Vendu;
                if (c.Type == TypeMouvement.Vente) sn.DocumentVenteId = c.DocumentId;
                var cout = a.Valorisation == ModeValorisation.PrixLot && sn.CoutUnitaire > 0 ? sn.CoutUnitaire : StockCalculs.CoutReference(a);
                valeur += cout;
                Journal(a, c, s.DepotId, sn.ZoneId, null, sn.Id, -1, cout);
                if (c.Type == TypeMouvement.TransfertSortie) sn.DepotId = null; // repositionné par l'entrée du transfert
            }
            await db.SaveChangesAsync();
            return Montant.Cout(valeur / s.Quantite);
        }

        var lignes = await db.Stocks.Include(x => x.Lot)
            .Where(x => x.ArticleId == a.Id && x.DepotId == s.DepotId && x.Quantite > 0
                        && (s.LotId == null || x.LotId == s.LotId) && (s.ZoneId == null || x.ZoneId == s.ZoneId))
            .ToListAsync();
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        // Lot imposé : on accepte un lot expiré (retour fournisseur, destruction) ; sinon lots bloqués et expirés exclus.
        var eligibles = lignes.Where(l => s.LotId != null || l.Lot == null
            || (!l.Lot.Bloque && (l.Lot.DateExpiration == null || l.Lot.DateExpiration >= aujourdhui))).ToList();
        var dispo = eligibles.Sum(l => l.Quantite);
        if (dispo < s.Quantite && !negatifOk)
            throw new ErreurMetier($"Stock insuffisant pour {a.Code} dans le dépôt {depot.Code} : disponible {dispo:0.###}, demandé {s.Quantite:0.###}"
                                   + (a.Suivi == TypeSuivi.Lot ? " (lots bloqués ou expirés exclus)." : "."));
        var allocations = StockCalculs.Allouer(
            eligibles.Select(l => new LotDisponible(l.LotId, l.ZoneId, l.Quantite, l.Lot?.DateExpiration, l.Lot?.DateReception ?? DateOnly.MinValue)),
            Math.Min(s.Quantite, dispo), p.SortieFefo, aujourdhui, exclureExpires: false)
            .Where(x => x.Quantite > 0).ToList();
        var manque = s.Quantite - dispo;
        if (manque > 0)
        {
            // Stock négatif autorisé : le manquant est imputé sur le lot imposé, ou le dernier lot reçu.
            int? lotNeg = null;
            if (a.Suivi == TypeSuivi.Lot)
                lotNeg = s.LotId ?? await db.Lots.Where(l => l.ArticleId == a.Id).OrderByDescending(l => l.Id).Select(l => (int?)l.Id).FirstOrDefaultAsync()
                         ?? throw new ErreurMetier($"Aucun lot pour {a.Code} : sortie impossible.");
            allocations.Add(new Allocation(lotNeg, s.ZoneId, manque));
        }

        foreach (var al in allocations)
        {
            var lot = al.LotId == null ? null : await db.Lots.FindAsync(al.LotId);
            (await Ligne(a.Id, s.DepotId, al.ZoneId ?? s.ZoneId, al.LotId)).Quantite -= al.Quantite;
            var cout = StockCalculs.CoutReference(a, lot);
            valeur += cout * al.Quantite;
            Journal(a, c, s.DepotId, al.ZoneId ?? s.ZoneId, al.LotId, null, -al.Quantite, cout);
        }
        await db.SaveChangesAsync();
        return Montant.Cout(valeur / s.Quantite);
    }

    /// <summary>Transfert entre dépôts (ou entre zones d'un même dépôt) en conservant lot, série et coût.</summary>
    public async Task Transferer(int articleId, int depotSource, int? zoneSource, int depotCible, int? zoneCible,
        decimal quantite, int? lotId, IEnumerable<string>? series, string reference, string? motif, int? bonStockId = null,
        TypeMouvement typeSortie = TypeMouvement.TransfertSortie, TypeMouvement typeEntree = TypeMouvement.TransfertEntree)
    {
        if (depotSource == depotCible && zoneSource == zoneCible) throw new ErreurMetier("Source et destination identiques.");
        await acces.Verifier(depotCible);
        var a = await db.Articles.AsNoTracking().FirstAsync(x => x.Id == articleId);
        var liste = series?.ToList();
        if (a.Suivi == TypeSuivi.Serie)
        {
            foreach (var num in liste ?? new())
            {
                var sn = await db.NumerosSerie.AsNoTracking().FirstOrDefaultAsync(x => x.ArticleId == articleId && x.Numero == num);
                var cout = sn?.CoutUnitaire ?? 0;
                await Sortir(new SortieStock(articleId, depotSource, 1, null, zoneSource, new[] { num }),
                    new Contexte(typeSortie, reference, motif, MajCoutMoyen: false, BonStockId: bonStockId));
                await Entrer(new EntreeStock(articleId, depotCible, zoneCible, 1, cout, Series: new[] { num }, DateExpiration: sn?.DateExpiration),
                    new Contexte(typeEntree, reference, motif, MajCoutMoyen: false, BonStockId: bonStockId));
            }
            return;
        }
        var lignes = await db.Stocks.AsNoTracking().Where(x => x.ArticleId == articleId && x.DepotId == depotSource && x.Quantite > 0
            && (lotId == null || x.LotId == lotId) && (zoneSource == null || x.ZoneId == zoneSource)).ToListAsync();
        // Sortie ligne par ligne pour reporter chaque lot à l'identique
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var lots = await db.Lots.AsNoTracking().Where(l => l.ArticleId == articleId).ToDictionaryAsync(l => l.Id);
        var alloc = StockCalculs.Allouer(lignes.Select(l => new LotDisponible(l.LotId, l.ZoneId, l.Quantite,
            l.LotId != null ? lots[l.LotId.Value].DateExpiration : null, l.LotId != null ? lots[l.LotId.Value].DateReception : DateOnly.MinValue)),
            quantite, p.SortieFefo, DateOnly.FromDateTime(DateTime.Today), exclureExpires: false);
        if (lignes.Sum(l => l.Quantite) < quantite)
            throw new ErreurMetier($"Stock insuffisant à transférer pour {a.Code} : disponible {lignes.Sum(l => l.Quantite):0.###}.");
        foreach (var al in alloc)
        {
            var cout = await Sortir(new SortieStock(articleId, depotSource, al.Quantite, al.LotId, al.ZoneId ?? zoneSource),
                new Contexte(typeSortie, reference, motif, MajCoutMoyen: false, BonStockId: bonStockId));
            await Entrer(new EntreeStock(articleId, depotCible, zoneCible, al.Quantite, cout, LotId: al.LotId),
                new Contexte(typeEntree, reference, motif, MajCoutMoyen: false, BonStockId: bonStockId));
        }
    }
}
