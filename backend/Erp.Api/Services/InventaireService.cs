using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record CreationInventaire(int DepotId, int? ZoneId, int? FamilleId, string? Libelle, DateOnly? Date, bool InclureArticlesSansStock = true);
public record ComptageLigne(int? Id, int ArticleId, int? ZoneId, int? LotId, string? NouveauLot, DateOnly? NouveauLotExpiration,
    int? NumeroSerieId, string? NouvelleSerie, decimal? QuantiteComptee);
public record ValidationInventaire(bool NonComptesAZero = false);

/// <summary>
/// Inventaire par dépôt (complet) ou par zone / famille (tournant) : photo du stock théorique,
/// saisie des quantités comptées, puis validation qui génère les mouvements d'écart.
/// </summary>
public class InventaireService(ErpDbContext db, AccesDepots acces, StockService stock, SequenceService sequences)
{
    async Task<List<int>> FamilleEtSousFamilles(int familleId)
    {
        var toutes = await db.Familles.AsNoTracking().Select(f => new { f.Id, f.ParentId }).ToListAsync();
        var res = new List<int> { familleId };
        for (var i = 0; i < res.Count; i++) res.AddRange(toutes.Where(f => f.ParentId == res[i]).Select(f => f.Id));
        return res;
    }

    public async Task<Inventaire> Creer(CreationInventaire c)
    {
        await acces.Verifier(c.DepotId);
        if (await db.Inventaires.AnyAsync(i => i.DepotId == c.DepotId && i.Statut == StatutInventaire.EnComptage
                                               && (i.ZoneId == null || c.ZoneId == null || i.ZoneId == c.ZoneId)))
            throw new ErreurMetier("Un inventaire est déjà en cours sur ce dépôt / cette zone.");
        var familles = c.FamilleId == null ? null : await FamilleEtSousFamilles(c.FamilleId.Value);
        var date = c.Date ?? DateOnly.FromDateTime(DateTime.Today);

        await using var tx = await db.Database.BeginTransactionAsync();
        var inv = new Inventaire
        {
            Numero = await sequences.Suivant("INV", date), DepotId = c.DepotId, ZoneId = c.ZoneId, FamilleId = c.FamilleId,
            Libelle = c.Libelle, Date = date
        };
        var articles = db.Articles.AsNoTracking().Where(a => a.GereStock && a.Type == TypeArticle.Article && !a.EstModele && a.Actif);
        if (familles != null) articles = articles.Where(a => a.FamilleId != null && familles.Contains(a.FamilleId.Value));
        var arts = await articles.ToDictionaryAsync(a => a.Id);

        var lignesStock = await db.Stocks.AsNoTracking()
            .Where(s => s.DepotId == c.DepotId && s.Quantite != 0 && (c.ZoneId == null || s.ZoneId == c.ZoneId)).ToListAsync();
        foreach (var s in lignesStock.Where(s => arts.ContainsKey(s.ArticleId) && arts[s.ArticleId].Suivi != TypeSuivi.Serie))
            inv.Lignes.Add(new InventaireLigne
            {
                ArticleId = s.ArticleId, ZoneId = s.ZoneId, LotId = s.LotId, QuantiteTheorique = s.Quantite,
                CoutUnitaire = StockCalculs.CoutReference(arts[s.ArticleId], s.LotId == null ? null : await db.Lots.FindAsync(s.LotId))
            });

        var series = await db.NumerosSerie.AsNoTracking()
            .Where(n => n.Statut == StatutSerie.EnStock && n.DepotId == c.DepotId && (c.ZoneId == null || n.ZoneId == c.ZoneId)).ToListAsync();
        foreach (var n in series.Where(n => arts.ContainsKey(n.ArticleId)))
            inv.Lignes.Add(new InventaireLigne
            {
                ArticleId = n.ArticleId, ZoneId = n.ZoneId, NumeroSerieId = n.Id, QuantiteTheorique = 1, CoutUnitaire = n.CoutUnitaire
            });

        if (c.InclureArticlesSansStock)
        {
            var parametres = await db.ArticleDepots.AsNoTracking().Where(x => x.DepotId == c.DepotId).ToListAsync();
            foreach (var ad in parametres.Where(x => arts.ContainsKey(x.ArticleId) && inv.Lignes.All(l => l.ArticleId != x.ArticleId)
                                                     && arts[x.ArticleId].Suivi == TypeSuivi.Aucun))
                inv.Lignes.Add(new InventaireLigne
                {
                    ArticleId = ad.ArticleId, ZoneId = c.ZoneId ?? ad.ZoneParDefautId, QuantiteTheorique = 0,
                    CoutUnitaire = StockCalculs.CoutReference(arts[ad.ArticleId])
                });
        }
        db.Inventaires.Add(inv);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return inv;
    }

    /// <summary>Enregistre les quantités comptées (et les lignes ajoutées : article, lot ou n° de série trouvés au comptage).</summary>
    public async Task Compter(int id, List<ComptageLigne> saisies)
    {
        var inv = await db.Inventaires.Include(i => i.Lignes).FirstOrDefaultAsync(i => i.Id == id) ?? throw new ErreurMetier("Inventaire introuvable.");
        await acces.Verifier(inv.DepotId);
        if (inv.Statut != StatutInventaire.EnComptage) throw new ErreurMetier("Cet inventaire est clôturé.");
        foreach (var s in saisies)
        {
            if (s.QuantiteComptee < 0) throw new ErreurMetier("Quantité comptée négative.");
            var l = s.Id is > 0 ? inv.Lignes.FirstOrDefault(x => x.Id == s.Id) : null;
            if (l == null)
            {
                var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId) ?? throw new ErreurMetier("Article introuvable.");
                if (!a.Stockable) throw new ErreurMetier($"{a.Code} n'est pas géré en stock.");
                if (a.Suivi == TypeSuivi.Lot && s.LotId == null && string.IsNullOrWhiteSpace(s.NouveauLot))
                    throw new ErreurMetier($"{a.Code} : indiquez le lot compté.");
                if (a.Suivi == TypeSuivi.Serie && s.NumeroSerieId == null && string.IsNullOrWhiteSpace(s.NouvelleSerie))
                    throw new ErreurMetier($"{a.Code} : indiquez le n° de série trouvé.");
                l = new InventaireLigne
                {
                    ArticleId = a.Id, ZoneId = s.ZoneId ?? inv.ZoneId, LotId = s.LotId, NouveauLot = s.NouveauLot?.Trim(),
                    NouveauLotExpiration = s.NouveauLotExpiration, NumeroSerieId = s.NumeroSerieId, NouvelleSerie = s.NouvelleSerie?.Trim(),
                    QuantiteTheorique = 0, CoutUnitaire = StockCalculs.CoutReference(a)
                };
                inv.Lignes.Add(l);
            }
            l.QuantiteComptee = s.QuantiteComptee;
        }
        await db.SaveChangesAsync();
    }

    public async Task<Inventaire> Valider(int id, ValidationInventaire v)
    {
        var inv = await db.Inventaires.Include(i => i.Lignes).FirstOrDefaultAsync(i => i.Id == id) ?? throw new ErreurMetier("Inventaire introuvable.");
        await acces.Verifier(inv.DepotId);
        if (inv.Statut != StatutInventaire.EnComptage) throw new ErreurMetier("Cet inventaire est déjà clôturé.");
        if (!v.NonComptesAZero && inv.Lignes.All(l => l.QuantiteComptee == null)) throw new ErreurMetier("Aucune quantité n'a été comptée.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var ctx = (TypeMouvement t) => new Contexte(t, inv.Numero, $"Inventaire {inv.Numero}", InventaireId: inv.Id, MajCoutMoyen: false);
        foreach (var l in inv.Lignes)
        {
            if (l.QuantiteComptee == null && v.NonComptesAZero) l.QuantiteComptee = 0;
            var ecart = l.Ecart;
            if (ecart == 0) continue;
            var serie = l.NumeroSerieId != null ? (await db.NumerosSerie.FindAsync(l.NumeroSerieId))?.Numero : l.NouvelleSerie;
            if (ecart > 0)
                await stock.Entrer(new EntreeStock(l.ArticleId, inv.DepotId, l.ZoneId, ecart, l.CoutUnitaire, l.LotId, l.NouveauLot,
                    l.NouveauLotExpiration, Series: serie != null ? new[] { serie } : null), ctx(TypeMouvement.Inventaire) with { MajCoutMoyen = true });
            else
                await stock.Sortir(new SortieStock(l.ArticleId, inv.DepotId, -ecart, l.LotId, l.ZoneId, serie != null ? new[] { serie } : null),
                    ctx(TypeMouvement.Inventaire));
        }
        inv.Statut = StatutInventaire.Valide;
        inv.ValideLe = DateTime.UtcNow;
        inv.ValidePar = acces.Login;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return inv;
    }
}
