using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneTicketSaisie(int ArticleId, decimal Quantite, decimal? PrixUnitaireTtc, decimal RemisePct, string? NumerosSerie);
public record PaiementTicketSaisie(int ModePaiementId, decimal Montant, string? Reference);
public record TicketSaisie(int? TierId, int? CaisseId, string? Notes, List<LigneTicketSaisie> Lignes, List<PaiementTicketSaisie> Paiements, int? DepotId = null);

/// <summary>
/// Point de vente : validation d'un ticket en une transaction (numéro, sortie de stock du dépôt du POS, espèces en caisse),
/// annulation (retour en stock et retrait de caisse), rapport journalier.
/// </summary>
public class PosService(ErpDbContext db, SequenceService sequences, StockService stock, CaisseService caisses, AccesDepots acces)
{
    public async Task<Parametres> VerifierActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.PosActive) throw new ErreurMetier("Le point de vente est désactivé (Administration › Modules).");
        return p;
    }

    /// <summary>Dépôts où l'utilisateur peut vendre : ses dépôts affectés (tous pour un administrateur ou « tous les dépôts »).</summary>
    public async Task<List<Depot>> DepotsVente() =>
        await (await acces.FiltrerDepots(db.Depots.AsNoTracking())).Where(d => d.Actif && !d.Virtuel)
            .OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Code).ToListAsync();

    /// <summary>
    /// Dépôt de la vente : celui choisi par le caissier parmi ses dépôts affectés ; à défaut le dépôt du paramétrage POS
    /// s'il lui est affecté, sinon son premier dépôt.
    /// </summary>
    public async Task<int> Depot(Parametres p, int? choisi = null)
    {
        var depots = await DepotsVente();
        if (depots.Count == 0) throw new ErreurMetier("Aucun dépôt ne vous est affecté : demandez à l'administrateur (Utilisateurs › dépôts affectés).");
        if (choisi != null)
            return depots.Any(d => d.Id == choisi) ? choisi.Value : throw new ErreurDroit("Ce dépôt ne vous est pas affecté.");
        return depots.FirstOrDefault(d => d.Id == p.PosDepotId)?.Id ?? depots[0].Id;
    }

    public async Task<TicketPos> Valider(TicketSaisie s)
    {
        var p = await VerifierActif();
        var lignes = s.Lignes.Where(l => l.Quantite != 0).ToList();
        if (lignes.Count == 0) throw new ErreurMetier("Le ticket est vide.");
        if (lignes.Any(l => l.Quantite < 0)) throw new ErreurMetier("Quantité négative : annulez le ticket d'origine pour un retour.");
        var depot = await Depot(p, s.DepotId);
        var ids = lignes.Select(l => l.ArticleId).Distinct().ToList();
        var articles = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);

        // Client : fiche choisie, client comptant du paramétrage, ou « Client comptant »
        var tierId = s.TierId ?? p.PosClientId;
        var client = tierId == null ? null : await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tierId);

        var t = new TicketPos
        {
            DepotId = depot, TierId = client?.Id, ClientNom = client?.RaisonSociale ?? "Client comptant", Notes = s.Notes,
            Utilisateur = acces.Login, DateHeure = DateTime.UtcNow, Date = DateOnly.FromDateTime(DateTime.Now)
        };
        var ordre = 0;
        foreach (var l in lignes)
        {
            if (!articles.TryGetValue(l.ArticleId, out var a) || !a.Actif || a.EstModele) throw new ErreurMetier("Article introuvable ou inactif.");
            var taux = a.TauxTva?.Taux ?? 0;
            var catalogue = PosCalculs.PrixTtc(a, taux);
            var pu = l.PrixUnitaireTtc ?? catalogue;
            if (Math.Abs(pu - catalogue) > 0.0005m && !p.PosModifierPrix)
                throw new ErreurMetier($"{a.Code} : le prix de vente ne se modifie pas au point de vente ({catalogue:0.000}).");
            if (pu < 0) throw new ErreurMetier("Prix négatif.");
            if (l.RemisePct < 0 || l.RemisePct > 100) throw new ErreurMetier("Remise invalide.");
            if (l.RemisePct > 0 && !p.PosRemise) throw new ErreurMetier("Les remises ne sont pas autorisées au point de vente.");
            if (l.RemisePct > p.RemiseMaxLigne) throw new ErreurMetier($"{a.Code} : remise supérieure au maximum autorisé ({p.RemiseMaxLigne:0.##} %).");
            if (a.Suivi == TypeSuivi.Serie && StockCalculs.DecouperSeries(l.NumerosSerie).Count() != l.Quantite)
                throw new ErreurMetier($"{a.Code} : saisissez {l.Quantite:0.###} n° de série.");
            t.Lignes.Add(new LigneTicket
            {
                Ordre = ++ordre, ArticleId = a.Id, Code = a.Code, Designation = a.Designation, Quantite = l.Quantite, PrixUnitaireTtc = Montant.A3(pu),
                RemisePct = l.RemisePct, TauxTva = taux, NumerosSerie = string.IsNullOrWhiteSpace(l.NumerosSerie) ? null : string.Join(",", StockCalculs.DecouperSeries(l.NumerosSerie))
            });
        }
        PosCalculs.Totaliser(t);

        // Paiements
        var modes = await db.ModesPaiement.AsNoTracking().ToDictionaryAsync(m => m.Id);
        var pays = s.Paiements.Where(x => x.Montant > 0).ToList();
        if (pays.Count == 0 && t.TotalTtc > 0) throw new ErreurMetier("Indiquez le paiement.");
        if (pays.Any(x => !modes.ContainsKey(x.ModePaiementId))) throw new ErreurMetier("Mode de paiement inconnu.");
        var especes = pays.Where(x => modes[x.ModePaiementId].Especes).Sum(x => x.Montant);
        var autres = pays.Where(x => !modes[x.ModePaiementId].Especes).Sum(x => x.Montant);
        if (PosCalculs.ControlerPaiement(t.TotalTtc, especes, autres, out var rendu) is { } err) throw new ErreurMetier(err);
        t.MontantRecu = Montant.A3(especes + autres);
        t.MontantRendu = rendu;
        var resteRendu = rendu;
        foreach (var x in pays)
        {
            var m = Montant.A3(x.Montant);
            if (modes[x.ModePaiementId].Especes && resteRendu > 0) { var d = Math.Min(m, resteRendu); m -= d; resteRendu -= d; }
            if (m > 0) t.Paiements.Add(new PaiementTicket { ModePaiementId = x.ModePaiementId, Montant = m, Reference = x.Reference });
        }
        var modeEspeces = pays.Select(x => modes[x.ModePaiementId]).FirstOrDefault(m => m.Especes);
        var caisse = modeEspeces != null && especes - rendu > 0 ? await caisses.PourPaiement(modeEspeces, s.CaisseId) : null;
        t.CaisseId = caisse?.Id;

        await using var tx = await db.Database.BeginTransactionAsync();
        t.Numero = await sequences.Suivant("TCK", t.Date);
        db.TicketsPos.Add(t);
        await db.SaveChangesAsync();
        foreach (var l in t.Lignes)
        {
            var a = articles[l.ArticleId];
            if (!a.Stockable) continue;
            l.CoutUnitaire = await stock.Sortir(new SortieStock(a.Id, depot, l.Quantite, Series: StockCalculs.DecouperSeries(l.NumerosSerie).ToList()),
                new Contexte(TypeMouvement.Vente, t.Numero, "Vente au comptoir (POS)", TicketPosId: t.Id));
        }
        if (caisse != null) await caisses.EncaisserTicket(caisse, t, especes - rendu);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return t;
    }

    public async Task<TicketPos> Annuler(int id, string? motif)
    {
        await VerifierActif();
        var t = await db.TicketsPos.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ticket introuvable.");
        if (t.Statut == StatutTicket.Annule) throw new ErreurMetier("Ticket déjà annulé.");
        var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.TicketPosId == id).OrderByDescending(m => m.Id).ToListAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var lib = $"Annulation du ticket {t.Numero}" + (string.IsNullOrWhiteSpace(motif) ? "" : $" : {motif}");
        foreach (var m in mvts.Where(m => m.Quantite < 0))
            await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, -m.Quantite, m.CoutUnitaire, m.LotId,
                    Series: m.NumeroSerie != null ? new[] { m.NumeroSerie.Numero } : null),
                new Contexte(TypeMouvement.RetourClient, $"ANN {t.Numero}", lib, TicketPosId: t.Id));
        await caisses.AnnulerPaiement(null, null, t.Numero, t.Id);
        t.Statut = StatutTicket.Annule;
        t.AnnuleLe = DateTime.UtcNow;
        t.MotifAnnulation = motif;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return t;
    }

    /// <summary>Rapport journalier (« Z ») : tickets, totaux, TVA, paiements, annulations, meilleures ventes.</summary>
    public async Task<object> Rapport(DateOnly date, int? caisseId, string? utilisateur)
    {
        var q = db.TicketsPos.AsNoTracking().Where(t => t.Date == date && (caisseId == null || t.CaisseId == caisseId)
                                                       && (utilisateur == null || t.Utilisateur == utilisateur));
        var valides = q.Where(t => t.Statut == StatutTicket.Valide);
        var lignes = await db.LignesTicket.AsNoTracking().Where(l => valides.Any(t => t.Id == l.TicketId)).ToListAsync();
        var paiements = await db.PaiementsTicket.AsNoTracking().Where(x => valides.Any(t => t.Id == x.TicketId))
            .GroupBy(x => x.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Montant = g.Sum(x => x.Montant), Nombre = g.Count() }).ToListAsync();
        var annules = await q.Where(t => t.Statut == StatutTicket.Annule).Select(t => new { t.Numero, t.TotalTtc, t.MotifAnnulation }).ToListAsync();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        return new
        {
            Date = date, Caisse = caisseId == null ? null : await db.Caisses.Where(c => c.Id == caisseId).Select(c => c.Libelle).FirstOrDefaultAsync(),
            Utilisateur = utilisateur, Nombre = await valides.CountAsync(),
            Premier = await valides.OrderBy(t => t.Id).Select(t => t.Numero).FirstOrDefaultAsync(),
            Dernier = await valides.OrderByDescending(t => t.Id).Select(t => t.Numero).FirstOrDefaultAsync(),
            TotalTtc = lignes.Sum(l => l.MontantTtc), TotalHt = lignes.Sum(l => l.MontantHt), TotalTva = lignes.Sum(l => l.MontantTva),
            TotalRemise = lignes.Sum(l => l.MontantRemise),
            Tva = PosCalculs.RecapTva(lignes).Select(x => new { x.Taux, x.Ht, x.Tva, x.Ttc }),
            Paiements = paiements, Annules = annules,
            Articles = lignes.GroupBy(l => new { l.Code, l.Designation }).Select(g => new { g.Key.Code, g.Key.Designation, Quantite = g.Sum(l => l.Quantite), Ttc = g.Sum(l => l.MontantTtc) })
                .OrderByDescending(x => x.Ttc).Take(20),
            Largeur = p.TicketLargeurMm
        };
    }
}
