using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneBonSaisie(int? ArticleId, string? CodeArticle, string Designation, string? Unite, decimal Quantite, int Sens,
    int? ZoneId, int? LotId, string? NumeroLot, DateOnly? DateExpiration, string? NumerosSerie, decimal? CoutUnitaire,
    decimal PrixUnitaireHt, decimal RemisePct, int? TauxTvaId, string? Motif);

public record BonStockSaisie(TypeBonStock Type, DateOnly Date, int DepotId, int? ZoneId, int? DepotCibleId, int? ZoneCibleId, int? TierId,
    string? AdresseLivraison, string? Motif, bool StockInitial, string? Reference, string? Notes, List<LigneBonSaisie> Lignes);

/// <summary>
/// Bons de transfert, de livraison, de retour client et de correction : le stock n'est mouvementé qu'à la validation.
/// Un bon validé ne se modifie plus ; son annulation passe des contre-mouvements identiques (mêmes dépôts, zones, lots, séries, coûts).
/// </summary>
public class BonStockService(ErpDbContext db, StockService stock, SequenceService sequences, AccesDepots acces, DocumentService documents)
{
    public static string CodeSequence(TypeBonStock t) => t switch
    {
        TypeBonStock.Transfert => "BT", TypeBonStock.Livraison => "BL", TypeBonStock.RetourClient => "BRC", _ => "BCS"
    };

    public async Task<BonStock?> Charger(int id)
    {
        var b = await db.BonsStock
            .Include(x => x.Lignes).ThenInclude(l => l.Article)
            .Include(x => x.Lignes).ThenInclude(l => l.Lot)
            .Include(x => x.Depot).Include(x => x.DepotCible).Include(x => x.Tier)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (b != null) b.Lignes = b.Lignes.OrderBy(l => l.Ordre).ToList();
        return b;
    }

    async Task Appliquer(BonStock b, BonStockSaisie s)
    {
        await acces.Verifier(s.DepotId);
        b.Type = s.Type; b.Date = s.Date; b.DepotId = s.DepotId; b.ZoneId = s.ZoneId; b.Reference = s.Reference; b.Notes = s.Notes;
        b.Motif = string.IsNullOrWhiteSpace(s.Motif) ? null : s.Motif.Trim();
        b.DepotCibleId = null; b.ZoneCibleId = null; b.TierId = null; b.AdresseLivraison = null; b.StockInitial = false;
        switch (s.Type)
        {
            case TypeBonStock.Transfert:
                if (s.DepotCibleId == null) throw new ErreurMetier("Choisissez le dépôt de destination.");
                if (s.DepotCibleId == s.DepotId && s.ZoneCibleId == s.ZoneId) throw new ErreurMetier("Source et destination identiques.");
                await acces.Verifier(s.DepotCibleId);
                b.DepotCibleId = s.DepotCibleId; b.ZoneCibleId = s.ZoneCibleId;
                break;
            case TypeBonStock.Livraison:
            case TypeBonStock.RetourClient:
                var t = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.TierId) ?? throw new ErreurMetier("Choisissez le client.");
                b.TierId = t.Id;
                b.AdresseLivraison = string.IsNullOrWhiteSpace(s.AdresseLivraison) ? t.AdresseComplete : s.AdresseLivraison;
                break;
            case TypeBonStock.Correction:
                b.StockInitial = s.StockInitial;
                break;
        }
        var ids = s.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.Unite).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        db.LignesBonStock.RemoveRange(b.Lignes);
        b.Lignes = s.Lignes.Where(l => l.Quantite != 0 && (l.ArticleId != null || !string.IsNullOrWhiteSpace(l.Designation))).Select((l, i) =>
        {
            Article? a = l.ArticleId != null ? arts.GetValueOrDefault(l.ArticleId.Value) ?? throw new ErreurMetier("Article introuvable.") : null;
            if (a != null && a.EstModele) throw new ErreurMetier($"{a.Code} est un modèle : choisissez une variante.");
            if (s.Type != TypeBonStock.Livraison && (a == null || !a.Stockable))
                throw new ErreurMetier($"Ligne {i + 1} : article géré en stock obligatoire.");
            if (l.Quantite < 0) throw new ErreurMetier($"Ligne {i + 1} : quantité négative (utilisez le sens « diminution »).");
            return new LigneBonStock
            {
                Ordre = i + 1, ArticleId = a?.Id, CodeArticle = a?.Code ?? l.CodeArticle, Designation = string.IsNullOrWhiteSpace(l.Designation) ? a!.Designation : l.Designation,
                Unite = l.Unite ?? a?.Unite?.Code, Quantite = l.Quantite, Sens = s.Type == TypeBonStock.Correction ? (l.Sens < 0 ? -1 : 1) : 1,
                ZoneId = l.ZoneId, LotId = l.LotId, NumeroLot = string.IsNullOrWhiteSpace(l.NumeroLot) ? null : l.NumeroLot.Trim(), DateExpiration = l.DateExpiration,
                NumerosSerie = string.IsNullOrWhiteSpace(l.NumerosSerie) ? null : string.Join(",", StockCalculs.DecouperSeries(l.NumerosSerie)),
                CoutUnitaire = l.CoutUnitaire, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaId = l.TauxTvaId ?? a?.TauxTvaId,
                Motif = l.Motif
            };
        }).ToList();
    }

    public async Task<BonStock> Creer(BonStockSaisie s)
    {
        var b = new BonStock { CreePar = acces.Login };
        await Appliquer(b, s);
        db.BonsStock.Add(b);
        await db.SaveChangesAsync();
        return b;
    }

    public async Task<BonStock> Modifier(int id, BonStockSaisie s)
    {
        var b = await db.BonsStock.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bon introuvable.");
        await acces.Verifier(b.DepotId);
        if (b.Statut != StatutBonStock.Brouillon) throw new ErreurMetier("Un bon validé ne se modifie plus.");
        await Appliquer(b, s with { Type = b.Type });
        await db.SaveChangesAsync();
        return b;
    }

    public async Task Supprimer(int id)
    {
        var b = await db.BonsStock.FindAsync(id) ?? throw new ErreurMetier("Bon introuvable.");
        await acces.Verifier(b.DepotId);
        if (b.Statut != StatutBonStock.Brouillon) throw new ErreurMetier("Seul un brouillon se supprime (sinon : annuler le bon).");
        db.BonsStock.Remove(b);
        await db.SaveChangesAsync();
    }

    public async Task<BonStock> Valider(int id)
    {
        var b = await Charger(id) ?? throw new ErreurMetier("Bon introuvable.");
        await acces.Verifier(b.DepotId);
        if (b.Statut != StatutBonStock.Brouillon) throw new ErreurMetier("Ce bon est déjà validé.");
        if (b.Lignes.Count == 0) throw new ErreurMetier("Le bon ne contient aucune ligne.");
        if (b.Type == TypeBonStock.Correction && string.IsNullOrWhiteSpace(b.Motif) && b.Lignes.Any(l => string.IsNullOrWhiteSpace(l.Motif)))
            throw new ErreurMetier("Le motif de la correction est obligatoire.");
        if (b.Type == TypeBonStock.Livraison && b.Tier?.Bloque == true) throw new ErreurMetier("Ce client est bloqué.");

        await using var tx = await db.Database.BeginTransactionAsync();
        b.Numero = await sequences.Suivant(CodeSequence(b.Type), b.Date);
        var refClient = b.Tier?.NomComplet;
        foreach (var l in b.Lignes.Where(l => l.ArticleId != null && l.Article!.Stockable))
        {
            var a = l.Article!;
            var series = StockCalculs.DecouperSeries(l.NumerosSerie).ToList();
            var motif = l.Motif ?? b.Motif;
            switch (b.Type)
            {
                case TypeBonStock.Transfert:
                    await stock.Transferer(a.Id, b.DepotId, l.ZoneId ?? b.ZoneId, b.DepotCibleId!.Value, b.ZoneCibleId, l.Quantite, l.LotId, series,
                        b.Numero, motif, b.Id);
                    break;
                case TypeBonStock.Livraison:
                    l.CoutUnitaire = await stock.Sortir(new SortieStock(a.Id, b.DepotId, l.Quantite, l.LotId, l.ZoneId ?? b.ZoneId, series),
                        new Contexte(TypeMouvement.Vente, b.Numero, $"Livraison {refClient}", BonStockId: b.Id));
                    break;
                case TypeBonStock.RetourClient:
                    var coutRetour = l.CoutUnitaire ?? StockCalculs.CoutReference(a);
                    await stock.Entrer(new EntreeStock(a.Id, b.DepotId, l.ZoneId ?? b.ZoneId, l.Quantite, coutRetour, l.LotId, l.NumeroLot, l.DateExpiration, Series: series),
                        new Contexte(TypeMouvement.RetourClient, b.Numero, $"Retour {refClient}", BonStockId: b.Id, MajCoutMoyen: true));
                    l.CoutUnitaire = coutRetour;
                    break;
                case TypeBonStock.Correction when l.Sens > 0:
                    var cout = l.CoutUnitaire ?? (l.LotId != null ? (await db.Lots.FindAsync(l.LotId))?.CoutUnitaire ?? 0 : StockCalculs.CoutReference(a));
                    await stock.Entrer(new EntreeStock(a.Id, b.DepotId, l.ZoneId ?? b.ZoneId, l.Quantite, cout, l.LotId, l.NumeroLot, l.DateExpiration, Series: series),
                        new Contexte(b.StockInitial ? TypeMouvement.StockInitial : TypeMouvement.AjustementEntree, b.Numero, motif, BonStockId: b.Id,
                            MajCoutMoyen: b.StockInitial || l.CoutUnitaire != null));
                    l.CoutUnitaire = cout;
                    break;
                case TypeBonStock.Correction:
                    l.CoutUnitaire = await stock.Sortir(new SortieStock(a.Id, b.DepotId, l.Quantite, l.LotId, l.ZoneId ?? b.ZoneId, series),
                        new Contexte(TypeMouvement.AjustementSortie, b.Numero, motif, BonStockId: b.Id));
                    break;
            }
        }
        b.Statut = StatutBonStock.Valide;
        b.ValidePar = acces.Login;
        b.ValideLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return b;
    }

    /// <summary>Annulation d'un bon validé : contre-mouvement de chaque mouvement passé par le bon (dans l'ordre inverse).</summary>
    public async Task<BonStock> Annuler(int id, string? motif)
    {
        var b = await db.BonsStock.FindAsync(id) ?? throw new ErreurMetier("Bon introuvable.");
        await acces.Verifier(b.DepotId);
        if (b.Statut == StatutBonStock.Brouillon) throw new ErreurMetier("Un brouillon se supprime.");
        if (b.Statut == StatutBonStock.Annule) throw new ErreurMetier("Bon déjà annulé.");
        if (b.FactureId != null) throw new ErreurMetier("Ce bon de livraison est repris sur une facture : supprimez le brouillon de facture ou établissez un avoir et un bon de retour.");
        var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.BonStockId == id)
            .OrderByDescending(m => m.Id).ToListAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var reference = $"ANN {b.Numero}";
        var lib = $"Annulation {b.Numero}" + (string.IsNullOrWhiteSpace(motif) ? "" : $" : {motif}");
        foreach (var m in mvts)
        {
            var series = m.NumeroSerie != null ? new[] { m.NumeroSerie.Numero } : null;
            var q = Math.Abs(m.Quantite);
            if (m.Quantite < 0)
                await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, q, m.CoutUnitaire, m.LotId, Series: series),
                    new Contexte(m.Type switch { TypeMouvement.Vente => TypeMouvement.RetourClient, TypeMouvement.TransfertSortie => TypeMouvement.TransfertEntree, _ => TypeMouvement.AjustementEntree },
                        reference, lib, BonStockId: b.Id, MajCoutMoyen: m.Type != TypeMouvement.TransfertSortie));
            else
                await stock.Sortir(new SortieStock(m.ArticleId, m.DepotId, q, m.LotId, m.ZoneId, series),
                    new Contexte(m.Type == TypeMouvement.TransfertEntree ? TypeMouvement.TransfertSortie : TypeMouvement.AjustementSortie, reference, lib,
                        BonStockId: b.Id, MajCoutMoyen: m.Type != TypeMouvement.TransfertEntree));
        }
        b.Statut = StatutBonStock.Annule;
        b.Notes = string.Join("\n", new[] { b.Notes, lib }.Where(x => !string.IsNullOrWhiteSpace(x)));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return b;
    }

    /// <summary>Bon de livraison brouillon reprenant un devis validé.</summary>
    public async Task<BonStock> DepuisDevis(int devisId)
    {
        var d = await documents.Charger(devisId) ?? throw new ErreurMetier("Devis introuvable.");
        if (d.Type != TypeDocument.Devis || d.Statut != StatutDocument.Valide) throw new ErreurMetier("Seul un devis validé peut être livré.");
        var depot = d.DepotId ?? (await acces.Depots())?.FirstOrDefault()
                    ?? await db.Depots.Where(x => x.Actif).OrderByDescending(x => x.ParDefaut).Select(x => x.Id).FirstAsync();
        var bl = await Creer(new BonStockSaisie(TypeBonStock.Livraison, DateOnly.FromDateTime(DateTime.Today), depot, null, null, null, d.TierId,
            null, null, false, d.ReferenceClient ?? d.Numero, $"Devis {d.Numero}",
            d.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneBonSaisie(l.ArticleId, l.CodeArticle, l.Designation, l.Unite, l.Quantite, 1,
                null, l.LotId, null, null, null, null, Montant.A3(l.PrixUnitaireHt * (1 - d.RemiseGlobalePct / 100)), l.RemisePct, l.TauxTvaId, null)).ToList()));
        bl.DocumentOrigineId = d.Id;
        await db.SaveChangesAsync();
        return bl;
    }

    /// <summary>Bon de retour client brouillon reprenant un bon de livraison validé (mêmes lots, séries et coûts).</summary>
    public async Task<BonStock> RetourDepuisLivraison(int blId)
    {
        var bl = await Charger(blId) ?? throw new ErreurMetier("Bon introuvable.");
        if (bl.Type != TypeBonStock.Livraison || bl.Statut is StatutBonStock.Brouillon or StatutBonStock.Annule) throw new ErreurMetier("Bon de livraison validé attendu.");
        var lots = await db.Mouvements.AsNoTracking().Where(m => m.BonStockId == blId && m.LotId != null)
            .GroupBy(m => m.ArticleId).Select(g => new { g.Key, Lot = g.OrderBy(m => m.Id).Select(m => m.LotId).First() }).ToDictionaryAsync(x => x.Key, x => x.Lot);
        var r = await Creer(new BonStockSaisie(TypeBonStock.RetourClient, DateOnly.FromDateTime(DateTime.Today), bl.DepotId, bl.ZoneId, null, null, bl.TierId,
            null, null, false, bl.Numero, $"Retour sur {bl.Numero}",
            bl.Lignes.Where(l => l.ArticleId != null && l.Article!.Stockable).Select(l => new LigneBonSaisie(l.ArticleId, l.CodeArticle, l.Designation, l.Unite,
                l.Quantite, 1, l.ZoneId, l.LotId ?? lots.GetValueOrDefault(l.ArticleId!.Value), null, null, l.NumerosSerie, l.CoutUnitaire,
                l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId, null)).ToList()));
        r.BonOrigineId = bl.Id;
        await db.SaveChangesAsync();
        return r;
    }

    /// <summary>Facture brouillon regroupant des bons de livraison validés d'un même client (le stock est déjà sorti par les bons).</summary>
    public async Task<Document> Facturer(List<int> blIds, string? utilisateur)
    {
        var bls = await db.BonsStock.Include(b => b.Lignes.OrderBy(l => l.Ordre)).Where(b => blIds.Contains(b.Id)).OrderBy(b => b.Date).ThenBy(b => b.Id).ToListAsync();
        if (bls.Count == 0) throw new ErreurMetier("Aucun bon sélectionné.");
        if (bls.Any(b => b.Type != TypeBonStock.Livraison || b.Statut != StatutBonStock.Valide || b.FactureId != null))
            throw new ErreurMetier("Seuls des bons de livraison validés et non facturés peuvent être facturés.");
        if (bls.Select(b => b.TierId).Distinct().Count() > 1) throw new ErreurMetier("Les bons doivent concerner le même client.");
        foreach (var b in bls) await acces.Verifier(b.DepotId);
        var lignes = bls.SelectMany(b => b.Lignes.Select(l => new LigneSaisie(l.ArticleId, l.CodeArticle,
            bls.Count > 1 ? $"{l.Designation} (BL {b.Numero})" : l.Designation, l.Unite, l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId,
            l.LotId, l.NumerosSerie, l.CoutUnitaire ?? 0, l.Id))).ToList();
        var f = await documents.Creer(new DocumentSaisie(TypeDocument.Facture, bls[0].TierId!.Value, DateOnly.FromDateTime(DateTime.Today), null, null, null,
            string.Join(", ", bls.Select(b => b.Reference).Where(r => !string.IsNullOrWhiteSpace(r)).Distinct()), "Livraisons " + string.Join(", ", bls.Select(b => b.Numero)),
            0, true, null, bls[0].DocumentOrigineId, lignes, bls[0].DepotId), utilisateur);
        foreach (var b in bls) b.FactureId = f.Id;
        await db.SaveChangesAsync();
        return f;
    }
}
