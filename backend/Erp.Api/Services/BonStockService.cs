using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneBonSaisie(int? ArticleId, string? CodeArticle, string Designation, string? Unite, decimal Quantite, int Sens,
    int? ZoneId, int? LotId, string? NumeroLot, DateOnly? DateExpiration, string? NumerosSerie, decimal? CoutUnitaire,
    decimal PrixUnitaireHt, decimal RemisePct, int? TauxTvaId, string? Motif, bool NonRecuperable = false, int? LigneContratId = null,
    int? DepotId = null);

public record BonStockSaisie(TypeBonStock Type, DateOnly Date, int DepotId, int? ZoneId, int? DepotCibleId, int? ZoneCibleId, int? TierId,
    string? AdresseLivraison, string? Motif, bool StockInitial, string? Reference, string? Notes, List<LigneBonSaisie> Lignes, int? ContratLocationId = null,
    int? DemandeTransfertId = null);

/// <summary>
/// Bons de transfert, de livraison, de retour client et de correction : le stock n'est mouvementé qu'à la validation.
/// Un bon validé ne se modifie plus ; son annulation passe des contre-mouvements identiques (mêmes dépôts, zones, lots, séries, coûts).
/// </summary>
public class BonStockService(ErpDbContext db, StockService stock, SequenceService sequences, AccesDepots acces, DocumentService documents)
{
    public static string CodeSequence(TypeBonStock t) => t switch
    {
        TypeBonStock.Transfert => "BT", TypeBonStock.Livraison => "BL", TypeBonStock.RetourClient => "BRC",
        TypeBonStock.LocationSortie => "BLO", TypeBonStock.LocationRetour => "BRL", _ => "BCS"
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

    public static bool EstLocation(TypeBonStock t) => t is TypeBonStock.LocationSortie or TypeBonStock.LocationRetour;
    /// <summary>Types de bons dont les lignes peuvent sortir (ou rentrer) dans des dépôts différents.</summary>
    public static bool DepotsParLigne(TypeBonStock t) => t is TypeBonStock.Livraison or TypeBonStock.RetourClient;

    /// <summary>Dépôt effectif d'une ligne et sa zone (la zone du bon ne vaut que pour le dépôt du bon).</summary>
    static (int Depot, int? Zone) Emplacement(BonStock b, LigneBonStock l) =>
        l.DepotId != null && l.DepotId != b.DepotId ? (l.DepotId.Value, l.ZoneId) : (b.DepotId, l.ZoneId ?? b.ZoneId);

    /// <summary>Dépôt virtuel « Matériel chez les clients » (créé au premier besoin).</summary>
    public async Task<int> DepotClients()
    {
        var p = await db.Parametres.FirstAsync();
        if (p.LocationDepotClientsId != null && await db.Depots.AnyAsync(d => d.Id == p.LocationDepotClientsId)) return p.LocationDepotClientsId.Value;
        var d = await db.Depots.FirstOrDefaultAsync(x => x.Virtuel);
        if (d == null)
        {
            d = new Depot { Code = "LOC-CLIENTS", Libelle = "Matériel en location chez les clients", Virtuel = true, AutoriserStockNegatif = false };
            db.Depots.Add(d);
            await db.SaveChangesAsync();
        }
        p.LocationDepotClientsId = d.Id;
        await db.SaveChangesAsync();
        return d.Id;
    }

    /// <summary>Quantités chez le client par article pour un contrat (hors bon <paramref name="sauf"/>).</summary>
    public async Task<Dictionary<int, decimal>> ChezClient(int contratId, int? sauf = null)
    {
        var virtuel = await DepotClients();
        var bons = db.BonsStock.Where(b => b.ContratLocationId == contratId && b.Id != sauf).Select(b => b.Id);
        return await db.Mouvements.AsNoTracking().Where(m => m.DepotId == virtuel && m.BonStockId != null && bons.Contains(m.BonStockId.Value))
            .GroupBy(m => m.ArticleId).Select(g => new { g.Key, Q = g.Sum(m => m.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
    }

    async Task Appliquer(BonStock b, BonStockSaisie s)
    {
        if (EstLocation(s.Type))
        {
            var c = await db.ContratsLocation.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ContratLocationId)
                    ?? throw new ErreurMetier("Un bon de location se rattache à un contrat de location.");
            if (c.Statut != StatutContratLocation.EnCours) throw new ErreurMetier("Le contrat de location doit être validé (en cours).");
            s = s with { TierId = c.TierId, AdresseLivraison = string.IsNullOrWhiteSpace(s.AdresseLivraison) ? c.AdresseChantier : s.AdresseLivraison };
            if (s.Type == TypeBonStock.LocationRetour && s.Lignes.Any(l => l.NonRecuperable))
                throw new ErreurMetier("Les articles non récupérables ne se retournent pas.");
        }
        await acces.Verifier(s.DepotId);
        b.Type = s.Type; b.Date = s.Date; b.DepotId = s.DepotId; b.ZoneId = s.ZoneId; b.Reference = s.Reference; b.Notes = s.Notes;
        b.Motif = string.IsNullOrWhiteSpace(s.Motif) ? null : s.Motif.Trim();
        var ancienTier = b.TierId;
        b.DepotCibleId = null; b.ZoneCibleId = null; b.TierId = null; b.AdresseLivraison = null; b.StockInitial = false;
        switch (s.Type)
        {
            case TypeBonStock.Transfert:
                if (s.DepotCibleId == null) throw new ErreurMetier("Choisissez le dépôt de destination.");
                if (s.DepotCibleId == s.DepotId && s.ZoneCibleId == s.ZoneId) throw new ErreurMetier("Source et destination identiques.");
                var demandeId = s.DemandeTransfertId ?? b.DemandeTransfertId;
                if (demandeId != null && await db.DemandesTransfert.AnyAsync(d => d.Id == demandeId && d.DepotSourceId == s.DepotId
                        && d.DepotDemandeurId == s.DepotCibleId && d.Statut == StatutDemandeTransfert.Acceptee))
                {
                    acces.AutoriserTemporairement(s.DepotCibleId.Value);
                    b.DemandeTransfertId = demandeId;
                }
                await acces.Verifier(s.DepotCibleId);
                b.DepotCibleId = s.DepotCibleId; b.ZoneCibleId = s.ZoneCibleId;
                break;
            case TypeBonStock.LocationSortie:
            case TypeBonStock.LocationRetour:
            case TypeBonStock.Livraison:
            case TypeBonStock.RetourClient:
                var t = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.TierId) ?? throw new ErreurMetier("Choisissez le client.");
                if (s.Type is TypeBonStock.Livraison or TypeBonStock.LocationSortie && (b.Id == 0 || ancienTier != t.Id))
                    RegleTiers.ExigerUtilisable(t, "un bon de livraison");
                b.TierId = t.Id;
                b.AdresseLivraison = string.IsNullOrWhiteSpace(s.AdresseLivraison) ? t.AdresseComplete : s.AdresseLivraison;
                break;
            case TypeBonStock.Correction:
                b.StockInitial = s.StockInitial;
                break;
        }
        var ids = s.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.Unite).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        // Livraison / retour client : chaque ligne peut venir d'un autre dépôt, parmi ceux auxquels l'utilisateur a accès
        var multiDepots = DepotsParLigne(s.Type);
        int? DepotLigne(LigneBonSaisie l) => multiDepots && l.DepotId != null && l.DepotId != s.DepotId ? l.DepotId : null;
        foreach (var d in s.Lignes.Select(DepotLigne).Where(d => d != null).Distinct())
        {
            if (!await db.Depots.AnyAsync(x => x.Id == d && x.Actif && !x.Virtuel)) throw new ErreurMetier("Dépôt de ligne introuvable ou inactif.");
            await acces.Verifier(d);
        }
        b.ContratLocationId = EstLocation(s.Type) ? s.ContratLocationId : null;
        db.LignesBonStock.RemoveRange(b.Lignes);
        b.Lignes = s.Lignes.Where(l => l.Quantite != 0 && (l.ArticleId != null || !string.IsNullOrWhiteSpace(l.Designation))).Select((l, i) =>
        {
            Article? a = l.ArticleId != null ? arts.GetValueOrDefault(l.ArticleId.Value) ?? throw new ErreurMetier("Article introuvable.") : null;
            if (a != null && a.EstModele) throw new ErreurMetier($"{a.Code} est un modèle : choisissez une variante.");
            if (s.Type != TypeBonStock.Livraison && !(s.Type == TypeBonStock.LocationSortie && l.NonRecuperable) && (a == null || !a.Stockable))
                throw new ErreurMetier($"Ligne {i + 1} : article géré en stock obligatoire.");
            if (l.Quantite < 0) throw new ErreurMetier($"Ligne {i + 1} : quantité négative (utilisez le sens « diminution »).");
            return new LigneBonStock
            {
                Ordre = i + 1, ArticleId = a?.Id, CodeArticle = a?.Code ?? l.CodeArticle, Designation = string.IsNullOrWhiteSpace(l.Designation) ? a!.Designation : l.Designation,
                Unite = l.Unite ?? a?.Unite?.Code, Quantite = l.Quantite, Sens = s.Type == TypeBonStock.Correction ? (l.Sens < 0 ? -1 : 1) : 1,
                DepotId = DepotLigne(l), ZoneId = l.ZoneId, LotId = l.LotId, NumeroLot = string.IsNullOrWhiteSpace(l.NumeroLot) ? null : l.NumeroLot.Trim(), DateExpiration = l.DateExpiration,
                NumerosSerie = string.IsNullOrWhiteSpace(l.NumerosSerie) ? null : string.Join(",", StockCalculs.DecouperSeries(l.NumerosSerie)),
                CoutUnitaire = l.CoutUnitaire, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaId = l.TauxTvaId ?? a?.TauxTvaId,
                Motif = l.Motif, NonRecuperable = s.Type == TypeBonStock.LocationSortie && l.NonRecuperable, LigneContratId = l.LigneContratId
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
        if (b.DemandeTransfertId != null && b.DepotCibleId != null) acces.AutoriserTemporairement(b.DepotCibleId.Value);
        if (b.Lignes.Count == 0) throw new ErreurMetier("Le bon ne contient aucune ligne.");
        foreach (var d in b.Lignes.Where(l => l.DepotId != null).Select(l => l.DepotId).Distinct()) await acces.Verifier(d);
        if (b.Type == TypeBonStock.Correction && string.IsNullOrWhiteSpace(b.Motif) && b.Lignes.Any(l => string.IsNullOrWhiteSpace(l.Motif)))
            throw new ErreurMetier("Le motif de la correction est obligatoire.");
        if (b.Type is TypeBonStock.Livraison or TypeBonStock.LocationSortie && b.Tier?.Bloque == true) throw new ErreurMetier("Ce client est bloqué.");
        int? virtuel = null;
        if (EstLocation(b.Type))
        {
            var c = await db.ContratsLocation.AsNoTracking().FirstAsync(x => x.Id == b.ContratLocationId);
            if (c.Statut != StatutContratLocation.EnCours) throw new ErreurMetier("Le contrat de location n'est pas en cours.");
            if (b.Date < c.DateDebut) throw new ErreurMetier($"La date du bon précède le début du contrat ({c.DateDebut:dd/MM/yyyy}).");
            if (c.FactureJusquau != null && b.Date <= c.FactureJusquau)
                throw new ErreurMetier($"La location est déjà facturée jusqu'au {c.FactureJusquau:dd/MM/yyyy} : la date du bon doit être postérieure.");
            virtuel = await DepotClients();
            var articlesContrat = await db.LignesContratLocation.Where(x => x.ContratLocationId == c.Id && !x.NonRecuperable && x.ArticleId != null)
                .Select(x => x.ArticleId!.Value).ToListAsync();
            var horsContrat = b.Lignes.FirstOrDefault(l => !l.NonRecuperable && l.ArticleId != null && !articlesContrat.Contains(l.ArticleId.Value));
            if (horsContrat != null)
                throw new ErreurMetier($"{horsContrat.CodeArticle} n'est pas au contrat : ajoutez-le au contrat (avec son tarif) ou cochez « non récupérable ».");
            if (b.Type == TypeBonStock.LocationRetour)
            {
                var chez = await ChezClient(c.Id, b.Id);
                foreach (var g in b.Lignes.Where(l => l.ArticleId != null).GroupBy(l => l.ArticleId!.Value))
                    if (g.Sum(l => l.Quantite) > chez.GetValueOrDefault(g.Key))
                        throw new ErreurMetier($"{g.First().CodeArticle} : retour supérieur à la quantité chez le client ({chez.GetValueOrDefault(g.Key):0.###}).");
            }
        }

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
                case TypeBonStock.LocationSortie when l.NonRecuperable:
                    l.CoutUnitaire = await stock.Sortir(new SortieStock(a.Id, b.DepotId, l.Quantite, l.LotId, l.ZoneId ?? b.ZoneId, series),
                        new Contexte(TypeMouvement.Vente, b.Numero, $"Location {refClient} (non récupérable)", BonStockId: b.Id));
                    break;
                case TypeBonStock.LocationSortie:
                    l.CoutUnitaire = (l.LotId != null ? (await db.Lots.FindAsync(l.LotId))?.CoutUnitaire : null) ?? StockCalculs.CoutReference(a);
                    await stock.Transferer(a.Id, b.DepotId, l.ZoneId ?? b.ZoneId, virtuel!.Value, null, l.Quantite, l.LotId, series,
                        b.Numero, $"Location {refClient}", b.Id, TypeMouvement.LocationSortie, TypeMouvement.LocationSortie);
                    break;
                case TypeBonStock.LocationRetour:
                    await stock.Transferer(a.Id, virtuel!.Value, null, b.DepotId, l.ZoneId ?? b.ZoneId, l.Quantite, l.LotId, series,
                        b.Numero, $"Retour location {refClient}", b.Id, TypeMouvement.LocationRetour, TypeMouvement.LocationRetour);
                    break;
                case TypeBonStock.Transfert:
                    await stock.Transferer(a.Id, b.DepotId, l.ZoneId ?? b.ZoneId, b.DepotCibleId!.Value, b.ZoneCibleId, l.Quantite, l.LotId, series,
                        b.Numero, motif, b.Id);
                    break;
                case TypeBonStock.Livraison:
                    var (depotSortie, zoneSortie) = Emplacement(b, l);
                    l.CoutUnitaire = await stock.Sortir(new SortieStock(a.Id, depotSortie, l.Quantite, l.LotId, zoneSortie, series),
                        new Contexte(TypeMouvement.Vente, b.Numero, $"Livraison {refClient}", BonStockId: b.Id));
                    break;
                case TypeBonStock.RetourClient:
                    var coutRetour = l.CoutUnitaire ?? StockCalculs.CoutReference(a);
                    var (depotRetour, zoneRetour) = Emplacement(b, l);
                    await stock.Entrer(new EntreeStock(a.Id, depotRetour, zoneRetour, l.Quantite, coutRetour, l.LotId, l.NumeroLot, l.DateExpiration, Series: series),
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
        if (b.DemandeTransfertId != null && await db.DemandesTransfert.FindAsync(b.DemandeTransfertId) is { Statut: StatutDemandeTransfert.Acceptee } dem)
            dem.Statut = StatutDemandeTransfert.Transferee;
        await db.SaveChangesAsync();
        if (b.Type == TypeBonStock.Livraison && b.DocumentOrigineId != null) await documents.MajLivraisonsCommande(b.DocumentOrigineId.Value);
        await tx.CommitAsync();
        return b;
    }

    static bool SansCout(TypeMouvement t) => t is TypeMouvement.TransfertSortie or TypeMouvement.TransfertEntree or TypeMouvement.LocationSortie or TypeMouvement.LocationRetour;

    /// <summary>
    /// Modification d'une correction de stock validée : elle est annulée (mouvements contre-passés) puis recopiée en brouillon,
    /// à modifier et revalider. Une correction déjà annulée est simplement recopiée.
    /// </summary>
    public async Task<BonStock> RouvrirCorrection(int id)
    {
        var b = await db.BonsStock.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bon introuvable.");
        if (b.Type != TypeBonStock.Correction) throw new ErreurMetier("Seule une correction de stock se rouvre ainsi.");
        if (b.Statut == StatutBonStock.Brouillon) return b;
        if (b.Statut == StatutBonStock.Valide) await Annuler(id, "rouverte pour modification");
        var copie = new BonStock
        {
            Type = b.Type, Date = b.Date, DepotId = b.DepotId, ZoneId = b.ZoneId, Motif = b.Motif, StockInitial = b.StockInitial, Reference = b.Reference,
            Notes = $"Reprend la correction {b.Numero}", BonOrigineId = b.Id, CreePar = acces.Login,
            Lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneBonStock
            {
                Ordre = l.Ordre, ArticleId = l.ArticleId, CodeArticle = l.CodeArticle, Designation = l.Designation, Unite = l.Unite, Quantite = l.Quantite, Sens = l.Sens,
                DepotId = l.DepotId, ZoneId = l.ZoneId, LotId = l.LotId, NumeroLot = l.NumeroLot, DateExpiration = l.DateExpiration, NumerosSerie = l.NumerosSerie,
                CoutUnitaire = l.CoutUnitaire, Motif = l.Motif,
            }).ToList(),
        };
        db.BonsStock.Add(copie);
        await db.SaveChangesAsync();
        return copie;
    }

    /// <summary>
    /// Suppression d'une correction de stock validée ou annulée : une correction validée est d'abord annulée (le stock revient à son
    /// état d'avant), puis la correction et ses mouvements (aller et retour, sans effet sur les quantités) sont supprimés.
    /// </summary>
    public async Task SupprimerCorrection(int id)
    {
        var b = await db.BonsStock.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bon introuvable.");
        if (b.Type is not (TypeBonStock.Correction or TypeBonStock.Livraison or TypeBonStock.RetourClient))
            throw new ErreurMetier("Seuls une correction de stock, un bon de livraison ou un retour client se suppriment ainsi (sinon : annuler le bon).");
        if (b.Statut == StatutBonStock.Brouillon) { await Supprimer(id); return; }
        if (b.FactureId != null || b.Statut == StatutBonStock.Facture)
            throw new ErreurMetier("Ce bon est repris sur une facture : supprimez ou rouvrez d'abord la facture (ou établissez un avoir et un bon de retour).");
        if (b.Type == TypeBonStock.Livraison && await db.BonsStock.AnyAsync(x => x.BonOrigineId == id && x.Type == TypeBonStock.RetourClient && x.Statut != StatutBonStock.Annule))
            throw new ErreurMetier("Un bon de retour client reprend cette livraison : supprimez-le ou annulez-le d'abord.");
        if (await db.LignesDocument.AnyAsync(l => l.LigneBonStockId != null && db.LignesBonStock.Any(x => x.Id == l.LigneBonStockId && x.BonStockId == id)))
            throw new ErreurMetier("Ce bon est repris sur un brouillon de facture : retirez-le d'abord de la facture.");
        if (b.Statut == StatutBonStock.Valide) await Annuler(id, "supprimée");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Mouvements.Where(m => m.BonStockId == id).ExecuteDeleteAsync();
        foreach (var copie in await db.BonsStock.Where(x => x.BonOrigineId == id).ToListAsync()) copie.BonOrigineId = null;
        var bon = await db.BonsStock.Include(x => x.Lignes).FirstAsync(x => x.Id == id);
        db.BonsStock.Remove(bon);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Annulation d'un bon validé : contre-mouvement de chaque mouvement passé par le bon (dans l'ordre inverse).</summary>
    public async Task<BonStock> Annuler(int id, string? motif)
    {
        var b = await db.BonsStock.FindAsync(id) ?? throw new ErreurMetier("Bon introuvable.");
        await acces.Verifier(b.DepotId);
        if (b.Statut == StatutBonStock.Brouillon) throw new ErreurMetier("Un brouillon se supprime.");
        if (b.Statut == StatutBonStock.Annule) throw new ErreurMetier("Bon déjà annulé.");
        if (EstLocation(b.Type))
        {
            var c = await db.ContratsLocation.AsNoTracking().FirstAsync(x => x.Id == b.ContratLocationId);
            if (c.FactureJusquau != null && b.Date <= c.FactureJusquau)
                throw new ErreurMetier($"La location est facturée jusqu'au {c.FactureJusquau:dd/MM/yyyy} : supprimez d'abord le brouillon de facture de la période ou établissez un avoir.");
            if (await db.LignesBonStock.AnyAsync(l => l.BonStockId == id && l.FactureId != null))
                throw new ErreurMetier("Des articles non récupérables de ce bon sont déjà facturés.");
            if (b.Type == TypeBonStock.LocationSortie)
            {
                var chez = await ChezClient(c.Id, b.Id);
                var sortis = await db.Mouvements.AsNoTracking().Where(m => m.BonStockId == id && m.Quantite > 0 && m.Type == TypeMouvement.LocationSortie)
                    .GroupBy(m => m.ArticleId).Select(g => new { g.Key, Q = g.Sum(m => m.Quantite) }).ToListAsync();
                if (sortis.Any(x => chez.GetValueOrDefault(x.Key) < 0))
                    throw new ErreurMetier("Du matériel de ce bon a déjà été retourné : annulez d'abord le bon de retour.");
            }
        }
        if (b.FactureId != null) throw new ErreurMetier("Ce bon de livraison est repris sur une facture : supprimez le brouillon de facture ou établissez un avoir et un bon de retour.");
        var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.BonStockId == id)
            .OrderByDescending(m => m.Id).ToListAsync();
        if (DepotsParLigne(b.Type)) foreach (var d in mvts.Select(m => m.DepotId).Distinct().Where(d => d != b.DepotId)) await acces.Verifier(d);
        await using var tx = await db.Database.BeginTransactionAsync();
        var reference = $"ANN {b.Numero}";
        var lib = $"Annulation {b.Numero}" + (string.IsNullOrWhiteSpace(motif) ? "" : $" : {motif}");
        foreach (var m in mvts)
        {
            var series = m.NumeroSerie != null ? new[] { m.NumeroSerie.Numero } : null;
            var q = Math.Abs(m.Quantite);
            if (m.Quantite < 0)
                await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, q, m.CoutUnitaire, m.LotId, Series: series),
                    new Contexte(m.Type switch
                        {
                            TypeMouvement.Vente => TypeMouvement.RetourClient, TypeMouvement.TransfertSortie => TypeMouvement.TransfertEntree,
                            TypeMouvement.LocationSortie => TypeMouvement.LocationRetour, TypeMouvement.LocationRetour => TypeMouvement.LocationSortie,
                            _ => TypeMouvement.AjustementEntree
                        }, reference, lib, BonStockId: b.Id, MajCoutMoyen: !SansCout(m.Type)));
            else
                await stock.Sortir(new SortieStock(m.ArticleId, m.DepotId, q, m.LotId, m.ZoneId, series),
                    new Contexte(m.Type switch
                        {
                            TypeMouvement.TransfertEntree => TypeMouvement.TransfertSortie,
                            TypeMouvement.LocationSortie => TypeMouvement.LocationRetour, TypeMouvement.LocationRetour => TypeMouvement.LocationSortie,
                            _ => TypeMouvement.AjustementSortie
                        }, reference, lib, BonStockId: b.Id, MajCoutMoyen: !SansCout(m.Type)));
        }
        b.Statut = StatutBonStock.Annule;
        b.Notes = string.Join("\n", new[] { b.Notes, lib }.Where(x => !string.IsNullOrWhiteSpace(x)));
        await db.SaveChangesAsync();
        if (b.Type == TypeBonStock.Livraison && b.DocumentOrigineId != null) await documents.MajLivraisonsCommande(b.DocumentOrigineId.Value);
        await tx.CommitAsync();
        return b;
    }

    /// <summary>
    /// Bon de livraison brouillon reprenant un devis validé ou une commande client validée / partiellement livrée.
    /// Pour une commande, seul le reliquat (quantité commandée − déjà livrée) est repris ; un brouillon déjà ouvert est rendu tel quel.
    /// </summary>
    public async Task<BonStock> DepuisDevis(int devisId)
    {
        var d = await documents.Charger(devisId) ?? throw new ErreurMetier("Document introuvable.");
        var commande = d.Type == TypeDocument.Commande;
        if (commande)
        {
            if (d.Statut is not (StatutDocument.Valide or StatutDocument.PartiellementLivre))
                throw new ErreurMetier(d.Statut == StatutDocument.Livre ? "Cette commande est entièrement livrée." : "Seule une commande validée peut être livrée.");
            var brouillon = await db.BonsStock.Where(b => b.DocumentOrigineId == d.Id && b.Type == TypeBonStock.Livraison && b.Statut == StatutBonStock.Brouillon)
                .Select(b => (int?)b.Id).FirstOrDefaultAsync();
            if (brouillon != null) return (await Charger(brouillon.Value))!;
        }
        else if (d.Type != TypeDocument.Devis || d.Statut != StatutDocument.Valide) throw new ErreurMetier("Seul un devis ou une commande validé peut être livré.");
        var aLivrer = d.Lignes.OrderBy(l => l.Ordre).Select(l => (l, q: commande ? l.Quantite - l.QuantiteLivree : l.Quantite)).Where(x => x.q > 0).ToList();
        if (aLivrer.Count == 0) throw new ErreurMetier("Plus rien à livrer sur ce document.");
        var depot = d.DepotId ?? (await acces.Depots())?.FirstOrDefault()
                    ?? await db.Depots.Where(x => x.Actif).OrderByDescending(x => x.ParDefaut).Select(x => x.Id).FirstAsync();
        var bl = await Creer(new BonStockSaisie(TypeBonStock.Livraison, DateOnly.FromDateTime(DateTime.Today), depot, null, null, null, d.TierId,
            null, null, false, d.ReferenceClient ?? d.Numero, (commande ? "Commande " : "Devis ") + d.Numero,
            aLivrer.Select(x => (l: x.l, x.q)).Select(x => new LigneBonSaisie(x.l.ArticleId, x.l.CodeArticle, x.l.Designation, x.l.Unite, x.q, 1,
                null, x.l.LotId, null, null, null, null, Montant.A3(x.l.PrixUnitaireHt * (1 - d.RemiseGlobalePct / 100)), x.l.RemisePct, x.l.TauxTvaId, null)).ToList()));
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
                l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId, null, DepotId: l.DepotId)).ToList()));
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
