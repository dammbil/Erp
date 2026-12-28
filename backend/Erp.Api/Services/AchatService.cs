using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneBcSaisie(int ArticleId, string? Designation, decimal Quantite, decimal PrixUnitaireHt, decimal RemisePct, int? Id = null);
public record BonCommandeSaisie(int FournisseurId, int DepotId, DateOnly Date, DateOnly? DateLivraisonPrevue, string? Notes, List<LigneBcSaisie> Lignes,
    bool EstDemandePrix = false);

public record LigneProposition(int ArticleId, string Code, string Designation, int DepotId, string Depot, decimal Stock, decimal EnCommande,
    decimal Min, decimal Max, decimal Proposee, int? FournisseurId, string? Fournisseur, decimal PrixAchat);
public record GenerationBc(List<ChoixProposition> Lignes);
public record ChoixProposition(int ArticleId, int DepotId, decimal Quantite, int FournisseurId);

public record LigneReceptionSaisie(int ArticleId, int? LigneBonCommandeId, int? ZoneId, decimal Quantite, decimal CoutUnitaire,
    string? NumeroLot, DateOnly? DateExpiration, DateOnly? DateFabrication, decimal? PrixVenteLot, string? NumerosSerie);
public record ReceptionSaisie(int? BonCommandeId, int FournisseurId, int DepotId, DateOnly Date, string? ReferenceBl, string? Notes,
    List<LigneReceptionSaisie> Lignes, bool SolderBonCommande = false, int? RemplaceId = null);

public class AchatService(ErpDbContext db, AccesDepots acces, StockService stock, SequenceService sequences)
{
    static readonly StatutBonCommande[] Ouverts = { StatutBonCommande.Valide, StatutBonCommande.PartiellementRecu };

    async Task Appliquer(BonCommande bc, BonCommandeSaisie s)
    {
        await acces.Verifier(s.DepotId);
        var f = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.FournisseurId) ?? throw new ErreurMetier("Fournisseur introuvable.");
        if (!f.EstFournisseur) throw new ErreurMetier($"{f.RaisonSociale} n'est pas déclaré comme fournisseur.");
        if (bc.Id == 0 || bc.FournisseurId != f.Id) RegleTiers.ExigerUtilisable(f, s.EstDemandePrix ? "une demande de prix" : "un bon de commande");
        bc.FournisseurId = f.Id; bc.DepotId = s.DepotId; bc.Date = s.Date; bc.DateLivraisonPrevue = s.DateLivraisonPrevue; bc.Notes = s.Notes;
        var ids = s.Lignes.Select(l => l.ArticleId).ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        db.LignesBonCommande.RemoveRange(bc.Lignes);
        bc.Lignes = s.Lignes.Where(l => l.Quantite > 0).Select((l, i) =>
        {
            var a = arts.GetValueOrDefault(l.ArticleId) ?? throw new ErreurMetier("Article introuvable.");
            if (a.EstModele) throw new ErreurMetier($"{a.Code} est un modèle : commandez ses variantes.");
            if (!a.Achetable) throw new ErreurMetier($"{a.Code} est un article de vente seulement : il ne peut pas être acheté.");
            var ht = Montant.A3(l.Quantite * l.PrixUnitaireHt * (1 - l.RemisePct / 100));
            return new LigneBonCommande
            {
                Ordre = i + 1, ArticleId = a.Id, Designation = string.IsNullOrWhiteSpace(l.Designation) ? a.Designation : l.Designation!,
                Quantite = l.Quantite, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaValeur = a.TauxTva?.Taux ?? 0, MontantHt = ht
            };
        }).ToList();
        Totaliser(bc);
    }

    static void Totaliser(BonCommande bc)
    {
        bc.TotalHt = bc.Lignes.Sum(l => l.MontantHt);
        bc.TotalTva = bc.Lignes.GroupBy(l => l.TauxTvaValeur).Sum(g => Montant.A3(g.Sum(l => l.MontantHt) * g.Key / 100));
        bc.TotalTtc = bc.TotalHt + bc.TotalTva;
    }

    public async Task<BonCommande> Creer(BonCommandeSaisie s)
    {
        var bc = new BonCommande { CreePar = acces.Login, EstDemandePrix = s.EstDemandePrix };
        await Appliquer(bc, s);
        db.BonsCommande.Add(bc);
        await db.SaveChangesAsync();
        return bc;
    }

    public async Task<BonCommande> Modifier(int id, BonCommandeSaisie s)
    {
        var bc = await db.BonsCommande.Include(b => b.Lignes).FirstOrDefaultAsync(b => b.Id == id) ?? throw new ErreurMetier("Bon de commande introuvable.");
        await acces.Verifier(bc.DepotId);
        if (bc.Statut == StatutBonCommande.Brouillon) await Appliquer(bc, s);
        else if (!bc.EstDemandePrix && bc.Statut is StatutBonCommande.Valide or StatutBonCommande.PartiellementRecu or StatutBonCommande.Recu)
            await ModifierEnCours(bc, s);
        else throw new ErreurMetier(bc.EstDemandePrix ? "Seule une demande de prix brouillon est modifiable."
            : "Un bon de commande soldé ou annulé ne se modifie pas : rouvrez-le d'abord.");
        await db.SaveChangesAsync();
        return bc;
    }

    /// <summary>
    /// Bon de commande validé, éventuellement reçu en partie : lignes mises à jour en place (quantités reçues conservées).
    /// Une ligne reçue ne descend pas sous sa quantité reçue, ne change pas d'article et ne se supprime pas ;
    /// fournisseur et dépôt ne changent plus après une réception. Le numéro est conservé, le statut suit les quantités.
    /// </summary>
    async Task ModifierEnCours(BonCommande bc, BonCommandeSaisie s)
    {
        var ligneIds = bc.Lignes.Select(x => x.Id).ToList();
        var lignesRecues = await db.LignesReception.Where(l => l.LigneBonCommandeId != null && ligneIds.Contains(l.LigneBonCommandeId.Value))
            .Select(l => l.LigneBonCommandeId!.Value).Distinct().ToListAsync();
        var receptions = await db.Receptions.AnyAsync(r => r.BonCommandeId == bc.Id);
        if (receptions && (s.FournisseurId != bc.FournisseurId || s.DepotId != bc.DepotId))
            throw new ErreurMetier("Des réceptions ont été faites sur ce bon de commande : son fournisseur et son dépôt ne se changent plus.");
        await acces.Verifier(s.DepotId);
        var f = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.FournisseurId) ?? throw new ErreurMetier("Fournisseur introuvable.");
        if (!f.EstFournisseur) throw new ErreurMetier($"{f.RaisonSociale} n'est pas déclaré comme fournisseur.");
        var saisies = s.Lignes.Where(l => l.Quantite > 0 || l.Id != null).ToList();
        if (saisies.Count == 0) throw new ErreurMetier("Le bon de commande doit garder au moins une ligne (sinon : annulez-le).");
        var ids = saisies.Select(l => l.ArticleId).ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);

        foreach (var l in bc.Lignes.Where(x => !saisies.Any(y => y.Id == x.Id)).ToList())
        {
            if (lignesRecues.Contains(l.Id))
                throw new ErreurMetier($"{l.Designation} : ligne déjà reprise par une réception, elle ne se supprime pas (ramenez sa quantité à la quantité reçue).");
            bc.Lignes.Remove(l);
            db.LignesBonCommande.Remove(l);
        }
        var ordre = 0;
        foreach (var x in saisies)
        {
            var a = arts.GetValueOrDefault(x.ArticleId) ?? throw new ErreurMetier("Article introuvable.");
            var l = x.Id == null ? null : bc.Lignes.FirstOrDefault(y => y.Id == x.Id) ?? throw new ErreurMetier("Ligne de commande introuvable.");
            if (l == null || l.ArticleId != a.Id)
            {
                if (a.EstModele) throw new ErreurMetier($"{a.Code} est un modèle : commandez ses variantes.");
                if (!a.Achetable) throw new ErreurMetier($"{a.Code} est un article de vente seulement : il ne peut pas être acheté.");
            }
            if (l == null) { l = new LigneBonCommande(); bc.Lignes.Add(l); }
            else if (l.ArticleId != a.Id && lignesRecues.Contains(l.Id))
                throw new ErreurMetier($"{l.Designation} : ligne déjà reçue, son article ne se change pas.");
            if (x.Quantite < l.QuantiteRecue)
                throw new ErreurMetier($"{a.Code} : la quantité commandée ne peut pas être inférieure à la quantité déjà reçue ({l.QuantiteRecue:0.###}).");
            l.Ordre = ++ordre; l.ArticleId = a.Id; l.Designation = string.IsNullOrWhiteSpace(x.Designation) ? a.Designation : x.Designation!;
            l.Quantite = x.Quantite; l.PrixUnitaireHt = x.PrixUnitaireHt; l.RemisePct = x.RemisePct; l.TauxTvaValeur = a.TauxTva?.Taux ?? 0;
            l.MontantHt = Montant.A3(x.Quantite * x.PrixUnitaireHt * (1 - x.RemisePct / 100));
        }
        bc.FournisseurId = f.Id; bc.DepotId = s.DepotId; bc.Date = s.Date; bc.DateLivraisonPrevue = s.DateLivraisonPrevue; bc.Notes = s.Notes;
        Totaliser(bc);
        bc.Statut = bc.Lignes.All(l => l.QuantiteRecue >= l.Quantite) && bc.Lignes.Any(l => l.QuantiteRecue > 0) ? StatutBonCommande.Recu
            : bc.Lignes.Any(l => l.QuantiteRecue > 0) ? StatutBonCommande.PartiellementRecu : StatutBonCommande.Valide;
    }

    public async Task<BonCommande> ChangerStatut(int id, StatutBonCommande cible)
    {
        var bc = await db.BonsCommande.Include(b => b.Lignes).FirstOrDefaultAsync(b => b.Id == id) ?? throw new ErreurMetier("Bon de commande introuvable.");
        await acces.Verifier(bc.DepotId);
        if (bc.EstDemandePrix)
        {
            switch (cible)
            {
                case StatutBonCommande.Envoyee when bc.Statut == StatutBonCommande.Brouillon:
                    if (bc.Lignes.Count == 0) throw new ErreurMetier("La demande de prix est vide.");
                    await using (var tx = await db.Database.BeginTransactionAsync())
                    {
                        bc.Numero = await sequences.Suivant("DPX", bc.Date);
                        bc.Statut = StatutBonCommande.Envoyee;
                        await db.SaveChangesAsync();
                        await tx.CommitAsync();
                    }
                    return bc;
                case StatutBonCommande.Annule when bc.Statut is StatutBonCommande.Brouillon or StatutBonCommande.Envoyee:
                    bc.Statut = cible;
                    await db.SaveChangesAsync();
                    return bc;
                default:
                    throw new ErreurMetier($"Passage de « {bc.Statut} » à « {cible} » impossible pour une demande de prix.");
            }
        }
        switch (cible)
        {
            case StatutBonCommande.Valide when bc.Statut == StatutBonCommande.Brouillon:
                if (bc.Lignes.Count == 0) throw new ErreurMetier("Le bon de commande est vide.");
                await using (var tx = await db.Database.BeginTransactionAsync())
                {
                    bc.Numero ??= await sequences.Suivant("BC", bc.Date);   // bon rouvert : il garde son numéro
                    bc.Statut = StatutBonCommande.Valide;
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                }
                return bc;
            case StatutBonCommande.Annule when bc.Statut is StatutBonCommande.Brouillon or StatutBonCommande.Valide:
            case StatutBonCommande.Cloture when bc.Statut is StatutBonCommande.PartiellementRecu or StatutBonCommande.Valide:
                bc.Statut = cible;
                await db.SaveChangesAsync();
                return bc;
            default:
                throw new ErreurMetier($"Passage de « {bc.Statut} » à « {cible} » impossible.");
        }
    }

    /// <summary>
    /// Demande de prix envoyée → bon de commande brouillon (mêmes lignes, prix à ajuster selon la réponse du fournisseur) ;
    /// la demande passe « transformée ».
    /// </summary>
    public async Task<BonCommande> Commander(int demandeId)
    {
        var dp = await db.BonsCommande.Include(b => b.Lignes.OrderBy(l => l.Ordre)).FirstOrDefaultAsync(b => b.Id == demandeId) ?? throw new ErreurMetier("Demande de prix introuvable.");
        await acces.Verifier(dp.DepotId);
        if (!dp.EstDemandePrix) throw new ErreurMetier("Ce document est déjà un bon de commande.");
        if (dp.Statut != StatutBonCommande.Envoyee) throw new ErreurMetier("Seule une demande de prix envoyée (ni brouillon, ni annulée, ni transformée) se transforme en commande.");
        var bc = await Creer(new BonCommandeSaisie(dp.FournisseurId, dp.DepotId, DateOnly.FromDateTime(DateTime.Today), dp.DateLivraisonPrevue,
            string.Join("\n", new[] { $"Suite à la demande de prix {dp.Numero}", dp.Notes }.Where(x => !string.IsNullOrWhiteSpace(x))),
            dp.Lignes.Select(l => new LigneBcSaisie(l.ArticleId, l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePct)).ToList()));
        bc.DemandePrixId = dp.Id;
        dp.Statut = StatutBonCommande.Transformee;
        await db.SaveChangesAsync();
        return bc;
    }

    /// <summary>
    /// Réouverture d'un bon de commande : soldé ou annulé → de nouveau en attente de réception (selon les quantités déjà reçues) ;
    /// validé sans réception → brouillon modifiable (il garde son numéro). Une demande de prix annulée redevient brouillon ou envoyée.
    /// </summary>
    public async Task<BonCommande> Rouvrir(int id)
    {
        var bc = await db.BonsCommande.Include(b => b.Lignes).FirstOrDefaultAsync(b => b.Id == id) ?? throw new ErreurMetier("Bon de commande introuvable.");
        await acces.Verifier(bc.DepotId);
        if (bc.EstDemandePrix)
        {
            if (bc.Statut is not (StatutBonCommande.Annule or StatutBonCommande.Envoyee))
                throw new ErreurMetier("Seule une demande de prix envoyée ou annulée se rouvre (une demande transformée : supprimez d'abord le bon de commande).");
            if (bc.Statut == StatutBonCommande.Envoyee && await db.BonsCommande.AnyAsync(b => b.DemandePrixId == id))
                throw new ErreurMetier("Un bon de commande reprend cette demande de prix : supprimez-le d'abord.");
            bc.Statut = bc.Statut == StatutBonCommande.Annule && bc.Numero != null ? StatutBonCommande.Envoyee : StatutBonCommande.Brouillon;
            await db.SaveChangesAsync();
            return bc;
        }
        var receptions = await db.Receptions.AnyAsync(r => r.BonCommandeId == id && !r.Annulee);
        StatutBonCommande Selon() => bc.Lignes.Count > 0 && bc.Lignes.All(l => l.QuantiteRecue >= l.Quantite) ? StatutBonCommande.Recu
            : bc.Lignes.Any(l => l.QuantiteRecue > 0) ? StatutBonCommande.PartiellementRecu : StatutBonCommande.Valide;
        switch (bc.Statut)
        {
            case StatutBonCommande.Brouillon:
                throw new ErreurMetier("Ce bon de commande est déjà en brouillon.");
            case StatutBonCommande.Cloture:
            case StatutBonCommande.Annule:
                if (bc.Numero == null) { bc.Statut = StatutBonCommande.Brouillon; break; }
                bc.Statut = Selon();
                if (bc.Statut == StatutBonCommande.Recu) throw new ErreurMetier("Toutes les quantités sont déjà reçues : rien à rouvrir. Supprimez d'abord une réception.");
                bc.Notes = string.Join("\n", new[] { bc.Notes, $"Rouvert le {DateTime.Today:dd/MM/yyyy}." }.Where(x => !string.IsNullOrWhiteSpace(x)));
                break;
            case StatutBonCommande.Valide when !receptions:
                bc.Statut = StatutBonCommande.Brouillon;
                break;
            case StatutBonCommande.PartiellementRecu:
                throw new ErreurMetier("Ce bon de commande est déjà ouvert (reçu en partie) : le reliquat peut être réceptionné. Pour le modifier, supprimez d'abord ses réceptions.");
            default:
                throw new ErreurMetier("Des réceptions ont été faites sur ce bon de commande : supprimez-les d'abord pour le rouvrir.");
        }
        await db.SaveChangesAsync();
        return bc;
    }

    /// <summary>
    /// Suppression d'une réception non facturée : annulée d'abord si besoin (la marchandise ressort du stock, le reliquat de la
    /// commande revient), puis supprimée avec ses mouvements (aller et retour, sans effet sur les quantités).
    /// </summary>
    public async Task SupprimerReception(int id)
    {
        var rec = await db.Receptions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id) ?? throw new ErreurMetier("Réception introuvable.");
        await acces.Verifier(rec.DepotId);
        await ExigerNonFacturee(id);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (!rec.Annulee) await Annuler(id, "supprimée", transaction: false);
        await db.Mouvements.Where(m => m.ReceptionId == id).ExecuteDeleteAsync();
        foreach (var r in await db.Receptions.Where(x => x.RemplaceeParId == id).ToListAsync()) r.RemplaceeParId = null;
        var suppr = await db.Receptions.Include(r => r.Lignes).FirstAsync(r => r.Id == id);
        db.Receptions.Remove(suppr);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Suppression d'un bon de commande (ou d'une demande de prix) sans réception, quel que soit son statut ; une demande de prix
    /// transformée en commande redevient envoyée quand sa commande est supprimée.
    /// </summary>
    public async Task Supprimer(int id)
    {
        var bc = await db.BonsCommande.FindAsync(id) ?? throw new ErreurMetier("Bon de commande introuvable.");
        await acces.Verifier(bc.DepotId);
        if (await db.Receptions.Where(r => r.BonCommandeId == id).Select(r => r.Numero).FirstOrDefaultAsync() is { } rec)
            throw new ErreurMetier($"La réception {rec} a été faite sur ce bon de commande : supprimez d'abord ses réceptions (ou soldez-le).");
        if (bc.EstDemandePrix && await db.BonsCommande.Where(b => b.DemandePrixId == id).Select(b => b.Numero ?? "brouillon").FirstOrDefaultAsync() is { } cmd)
            throw new ErreurMetier($"Le bon de commande {cmd} reprend cette demande de prix : supprimez-le d'abord.");
        if (bc.DemandePrixId != null && await db.BonsCommande.FindAsync(bc.DemandePrixId) is { Statut: StatutBonCommande.Transformee } dp)
            dp.Statut = StatutBonCommande.Envoyee;
        db.BonsCommande.Remove(bc);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Proposition de commande : articles dont le stock projeté (stock + reliquats de commandes en cours) est au plus au minimum.
    /// Seuils par dépôt (fiche article › dépôts) ; à défaut, seuils généraux de l'article appliqués au dépôt par défaut.
    /// </summary>
    public async Task<List<LigneProposition>> Proposition(int? depotId, int? fournisseurId, bool toutAfficher = false)
    {
        var autorises = await acces.Depots();
        var depots = await db.Depots.AsNoTracking().Where(d => d.Actif && (depotId == null || d.Id == depotId)
                                                             && (autorises == null || autorises.Contains(d.Id))).ToListAsync();
        var articles = await db.Articles.AsNoTracking().Include(a => a.FournisseurPrincipal)
            .Where(a => a.Actif && a.GereStock && a.Type == TypeArticle.Article && !a.EstModele && a.Usage != UsageArticle.Vente
                        && (fournisseurId == null || a.FournisseurPrincipalId == fournisseurId)).ToListAsync();
        var seuils = await db.ArticleDepots.AsNoTracking().ToListAsync();
        var stocks = await db.Stocks.AsNoTracking().GroupBy(s => new { s.ArticleId, s.DepotId })
            .Select(g => new { g.Key.ArticleId, g.Key.DepotId, Q = g.Sum(x => x.Quantite) }).ToListAsync();
        var enCours = await db.LignesBonCommande.AsNoTracking()
            .Join(db.BonsCommande.Where(b => Ouverts.Contains(b.Statut)), l => l.BonCommandeId, b => b.Id, (l, b) => new { l.ArticleId, b.DepotId, R = l.Quantite - l.QuantiteRecue })
            .GroupBy(x => new { x.ArticleId, x.DepotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, Q = g.Sum(x => x.R) }).ToListAsync();

        var res = new List<LigneProposition>();
        foreach (var d in depots)
            foreach (var a in articles)
            {
                var s = seuils.FirstOrDefault(x => x.ArticleId == a.Id && x.DepotId == d.Id);
                decimal min, max;
                if (s != null) { min = s.StockMin; max = s.StockMax; }
                else if (d.ParDefaut) { min = a.StockMin; max = a.StockMax; }
                else continue;
                if (min <= 0 && max <= 0) continue;
                var q = stocks.FirstOrDefault(x => x.ArticleId == a.Id && x.DepotId == d.Id)?.Q ?? 0;
                var c = enCours.FirstOrDefault(x => x.ArticleId == a.Id && x.DepotId == d.Id)?.Q ?? 0;
                var r = StockCalculs.Reappro(q, c, min, max, a.QuantiteMinCommande, a.MultipleCommande);
                if (r.AQuantiteCommander <= 0 && !toutAfficher) continue;
                res.Add(new LigneProposition(a.Id, a.Code, a.Designation, d.Id, d.Libelle, q, c, min, max, r.AQuantiteCommander,
                    a.FournisseurPrincipalId, a.FournisseurPrincipal?.RaisonSociale, a.DernierPrixAchat > 0 ? a.DernierPrixAchat : a.PrixAchatHt));
            }
        return res.OrderBy(x => x.Fournisseur).ThenBy(x => x.Code).ToList();
    }

    /// <summary>Crée un bon de commande brouillon par couple fournisseur / dépôt à partir des lignes retenues.</summary>
    public async Task<List<BonCommande>> GenererDepuisProposition(GenerationBc g)
    {
        var res = new List<BonCommande>();
        foreach (var grp in g.Lignes.Where(l => l.Quantite > 0).GroupBy(l => new { l.FournisseurId, l.DepotId }))
        {
            var ids = grp.Select(x => x.ArticleId).ToList();
            var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
            var delai = arts.Values.Max(a => a.DelaiApproJours);
            var lignes = new List<LigneBcSaisie>();
            foreach (var x in grp)
            {
                var prix = await AchatPrix.Dernier(db, x.ArticleId, grp.Key.FournisseurId);
                lignes.Add(new LigneBcSaisie(x.ArticleId, null, x.Quantite, prix.PrixUnitaireHt, prix.RemisePct));
            }
            var bc = await Creer(new BonCommandeSaisie(grp.Key.FournisseurId, grp.Key.DepotId, DateOnly.FromDateTime(DateTime.Today),
                delai > 0 ? DateOnly.FromDateTime(DateTime.Today.AddDays(delai)) : null, "Généré depuis la proposition de réapprovisionnement", lignes));
            bc.GenereAutomatiquement = true;
            res.Add(bc);
        }
        await db.SaveChangesAsync();
        return res;
    }

    /// <summary>Réception (avec ou sans bon de commande) : entrée en stock, création des lots / n° de série, mise à jour des coûts.</summary>
    public async Task<Reception> Receptionner(ReceptionSaisie s)
    {
        await acces.Verifier(s.DepotId);
        if (s.Lignes.All(l => l.Quantite <= 0)) throw new ErreurMetier("Aucune quantité reçue.");
        BonCommande? bc = null;
        if (s.BonCommandeId != null)
        {
            bc = await db.BonsCommande.Include(b => b.Lignes).FirstOrDefaultAsync(b => b.Id == s.BonCommandeId) ?? throw new ErreurMetier("Bon de commande introuvable.");
            if (s.RemplaceId == null && !Ouverts.Contains(bc.Statut)) throw new ErreurMetier("Ce bon de commande n'est pas en attente de réception.");
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        // Modification : la réception d'origine est annulée dans la même transaction
        Reception? ancienne = null;
        if (s.RemplaceId != null)
        {
            ancienne = await Annuler(s.RemplaceId.Value, "Corrigée", transaction: false);
            if (bc != null && !Ouverts.Contains(bc.Statut)) throw new ErreurMetier("Ce bon de commande n'est pas en attente de réception.");
        }
        var rec = new Reception
        {
            Numero = await sequences.Suivant("REC", s.Date), BonCommandeId = bc?.Id, FournisseurId = bc?.FournisseurId ?? s.FournisseurId,
            DepotId = s.DepotId, Date = s.Date, ReferenceBl = s.ReferenceBl, Notes = s.Notes, CreePar = acces.Login
        };
        db.Receptions.Add(rec);
        await db.SaveChangesAsync();

        // Réceptions successives d'une commande : chaque réception prend sur le reliquat, sans dépasser la quantité commandée
        if (bc != null)
            foreach (var g in s.Lignes.Where(x => x.Quantite > 0 && x.LigneBonCommandeId != null).GroupBy(x => x.LigneBonCommandeId!.Value))
            {
                var lc = bc.Lignes.FirstOrDefault(x => x.Id == g.Key) ?? throw new ErreurMetier("Ligne de commande introuvable.");
                var reste = Math.Max(0, lc.Quantite - lc.QuantiteRecue);
                var recu = g.Sum(x => x.Quantite);
                if (recu > reste + 0.000001m)
                    throw new ErreurMetier(reste <= 0
                        ? $"{lc.Designation} : la quantité commandée ({lc.Quantite:0.###}) est déjà entièrement reçue."
                        : $"{lc.Designation} : {recu:0.###} reçu(s) pour un reliquat de {reste:0.###} (commandé {lc.Quantite:0.###}, déjà reçu {lc.QuantiteRecue:0.###}). Réduisez la quantité ; le reste peut faire l'objet d'une autre réception.");
            }

        // Réception hors commande : article achetable seulement (une ligne de commande a déjà été contrôlée à la commande)
        var horsCommande = s.Lignes.Where(x => x.Quantite > 0 && x.LigneBonCommandeId == null).Select(x => x.ArticleId).Distinct().ToList();
        if (await db.Articles.Where(a => horsCommande.Contains(a.Id) && a.Usage == UsageArticle.Vente).Select(a => a.Code).FirstOrDefaultAsync() is { } venteSeule)
            throw new ErreurMetier($"{venteSeule} est un article de vente seulement : il ne peut pas être acheté.");
        foreach (var l in s.Lignes.Where(x => x.Quantite > 0))
        {
            LigneBonCommande? lbc = null;
            if (l.LigneBonCommandeId != null)
            {
                lbc = bc?.Lignes.FirstOrDefault(x => x.Id == l.LigneBonCommandeId) ?? throw new ErreurMetier("Ligne de commande introuvable.");
                lbc.QuantiteRecue += l.Quantite;
            }
            var series = StockCalculs.DecouperSeries(l.NumerosSerie).ToList();
            await stock.Entrer(new EntreeStock(l.ArticleId, s.DepotId, l.ZoneId, l.Quantite, l.CoutUnitaire, null, l.NumeroLot,
                    l.DateExpiration, l.DateFabrication, l.PrixVenteLot, series, rec.FournisseurId),
                new Contexte(TypeMouvement.Reception, rec.Numero, s.ReferenceBl != null ? $"BL {s.ReferenceBl}" : null, ReceptionId: rec.Id));
            var lotId = string.IsNullOrWhiteSpace(l.NumeroLot) ? null
                : await db.Lots.Where(x => x.ArticleId == l.ArticleId && x.Numero == l.NumeroLot.Trim()).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            rec.Lignes.Add(new LigneReception
            {
                ArticleId = l.ArticleId, LigneBonCommandeId = l.LigneBonCommandeId, ZoneId = l.ZoneId, Quantite = l.Quantite,
                CoutUnitaire = l.CoutUnitaire, NumeroLot = l.NumeroLot, DateExpiration = l.DateExpiration, DateFabrication = l.DateFabrication,
                PrixVenteLot = l.PrixVenteLot, NumerosSerie = series.Count > 0 ? string.Join(",", series) : null, LotId = lotId
            });
        }
        rec.TotalHt = Montant.A3(rec.Lignes.Sum(x => x.Quantite * x.CoutUnitaire));
        if (bc != null)
        {
            var tout = bc.Lignes.All(x => x.QuantiteRecue >= x.Quantite);
            bc.Statut = tout ? StatutBonCommande.Recu : s.SolderBonCommande ? StatutBonCommande.Cloture : StatutBonCommande.PartiellementRecu;
        }
        if (ancienne != null) ancienne.RemplaceeParId = rec.Id;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return rec;
    }

    /// <summary>
    /// Annulation d'une réception non facturée : le stock reçu ressort (mêmes lots et n° de série), les quantités reçues
    /// du bon de commande sont rétablies. Refusée si la marchandise a déjà été vendue ou transférée.
    /// </summary>
    /// <summary>Réception reprise sur une facture fournisseur (validée ou brouillon) : refus avec le numéro de la facture et la marche à suivre.</summary>
    async Task ExigerNonFacturee(int receptionId)
    {
        var facture = await db.FacturesAchat.AsNoTracking()
            .Where(f => f.Statut != StatutFactureAchat.Annulee && (db.Receptions.Any(r => r.Id == receptionId && r.FactureAchatId == f.Id)
                        || f.Lignes.Any(l => l.LigneReceptionId != null && db.LignesReception.Any(r => r.Id == l.LigneReceptionId && r.ReceptionId == receptionId))))
            .Select(f => new { f.Numero, f.Id, f.Statut, f.NumeroFournisseur }).FirstOrDefaultAsync();
        if (facture == null) return;
        var nom = facture.Numero ?? $"brouillon #{facture.Id}";
        throw new ErreurMetier(facture.Statut == StatutFactureAchat.Brouillon
            ? $"Cette réception est reprise sur la facture fournisseur {nom} (n° {facture.NumeroFournisseur}) : retirez-en ses lignes ou supprimez ce brouillon d'abord."
            : $"Cette réception est facturée par la facture fournisseur {nom} (n° {facture.NumeroFournisseur}) : modifiez (remise en brouillon) ou supprimez d'abord la facture, ou faites un retour fournisseur.");
    }

    public async Task<Reception> Annuler(int id, string? motif, bool transaction = true)
    {
        var rec = await db.Receptions.Include(r => r.Lignes).FirstOrDefaultAsync(r => r.Id == id) ?? throw new ErreurMetier("Réception introuvable.");
        if (rec.Annulee) throw new ErreurMetier("Réception déjà annulée.");
        await ExigerNonFacturee(id);
        await acces.Verifier(rec.DepotId);
        var tx = transaction ? await db.Database.BeginTransactionAsync() : null;
        try
        {
            var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Include(m => m.Article)
                .Where(m => m.ReceptionId == id && m.Quantite > 0).OrderByDescending(m => m.Id).ToListAsync();
            foreach (var m in mvts)
            {
                try
                {
                    await stock.Sortir(new SortieStock(m.ArticleId, m.DepotId, m.Quantite, m.LotId, m.ZoneId, m.NumeroSerie != null ? new[] { m.NumeroSerie.Numero } : null),
                        new Contexte(TypeMouvement.RetourFournisseur, $"ANN {rec.Numero}", $"Annulation de la réception {rec.Numero}" + (string.IsNullOrWhiteSpace(motif) ? "" : $" : {motif}"),
                            ReceptionId: rec.Id, MajCoutMoyen: false));
                }
                catch (ErreurMetier ex)
                {
                    throw new ErreurMetier($"{m.Article?.Code} : la marchandise reçue n'est plus en stock ({ex.Message}). Faites une correction ou un retour fournisseur.");
                }
            }
            if (rec.BonCommandeId != null)
            {
                var bc = await db.BonsCommande.Include(b => b.Lignes).FirstAsync(b => b.Id == rec.BonCommandeId);
                foreach (var l in rec.Lignes.Where(l => l.LigneBonCommandeId != null))
                    if (bc.Lignes.FirstOrDefault(x => x.Id == l.LigneBonCommandeId) is { } lbc) lbc.QuantiteRecue = Math.Max(0, lbc.QuantiteRecue - l.Quantite);
                if (bc.Statut is StatutBonCommande.Recu or StatutBonCommande.PartiellementRecu or StatutBonCommande.Cloture)
                    bc.Statut = bc.Lignes.Any(x => x.QuantiteRecue > 0) ? StatutBonCommande.PartiellementRecu : StatutBonCommande.Valide;
            }
            rec.Annulee = true;
            rec.AnnuleeLe = DateTime.UtcNow;
            rec.MotifAnnulation = motif;
            await db.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return rec;
        }
        finally { if (tx != null) await tx.DisposeAsync(); }
    }
}
