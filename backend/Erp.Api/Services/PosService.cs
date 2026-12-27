using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneTicketSaisie(int ArticleId, decimal Quantite, decimal? PrixUnitaireTtc, decimal RemisePct, string? NumerosSerie);
public record PaiementTicketSaisie(int ModePaiementId, decimal Montant, string? Reference, int? BanqueId = null, string? Tireur = null, DateOnly? DateEcheance = null,
    int? CompteBanqueId = null);
public record TicketSaisie(int? TierId, int? CaisseId, string? Notes, List<LigneTicketSaisie> Lignes, List<PaiementTicketSaisie> Paiements, int? DepotId = null,
    decimal RemiseGlobalePct = 0, int? RemplaceTicketId = null);
public record OuvertureSession(decimal FondInitial, int? CaisseFondId);
public record MontantMode(int ModePaiementId, decimal Montant);
public record ClotureSession(List<MontantMode> Comptes, string? Notes);
public record RemiseSession(int CaisseId);
/// <param name="PaiementsRecus">Chèques et talons (cartes, tickets…) effectivement reçus ; null = tous.</param>
/// <summary>Modification sur place d'un ticket : nouvelles lignes ; complément payé (session ouverte) ou caisse de règlement (session clôturée).</summary>
public record ModificationTicketSaisie(List<LigneTicketSaisie> Lignes, decimal RemiseGlobalePct, int? TierId, string? Notes,
    List<PaiementTicketSaisie>? Paiements, int? CaisseId, string? Motif);
/// <summary>Compte bancaire choisi (ou corrigé) à la réception pour un paiement par carte.</summary>
public record CompteCarte(int PaiementId, int CompteBanqueId);
public record ReceptionSession(bool Accepter, List<MontantMode>? Recus, string? Motif, string? Notes, List<int>? PaiementsRecus = null,
    List<CompteCarte>? ComptesCartes = null);

/// <summary>
/// Point de vente : validation d'un ticket en une transaction (numéro, sortie de stock du dépôt du POS, espèces en caisse),
/// annulation (retour en stock et retrait de caisse), rapport journalier.
/// </summary>
public class PosService(ErpDbContext db, SequenceService sequences, StockService stock, CaisseService caisses, AccesDepots acces, Droits droits,
    IHttpContextAccessor http, BanqueService banque)
{
    int UtilisateurId => int.TryParse(http.HttpContext?.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var v) ? v : 0;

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

    public Task<TicketPos> Valider(TicketSaisie s) => Valider(s, null);

    // Les instantanés sont fournis exclusivement par le service de restauration, jamais par le DTO HTTP du POS.
    internal async Task<TicketPos> Valider(TicketSaisie s, IReadOnlyList<LigneTicket>? lignesFigees)
    {
        var p = await VerifierActif();
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        TicketPos? ancien = null;
        if (s.RemplaceTicketId != null)
        {
            if (!await droits.Peut(Modules.Pos, ActionDroit.Modifier)) throw new ErreurDroit("Modifier un ticket demande le privilège « modification » du point de vente.");
            await RefuserModificationRestauration(s.RemplaceTicketId.Value);
            ancien = await db.TicketsPos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.RemplaceTicketId) ?? throw new ErreurMetier("Ticket à modifier introuvable.");
        }
        var session = (await db.SessionsPos.FromSqlInterpolated($"SELECT * FROM \"SessionsPos\" WHERE \"UtilisateurId\" = {UtilisateurId} AND \"Statut\" = {(int)StatutSessionPos.Ouverte} ORDER BY \"Id\" LIMIT 1 FOR UPDATE")
            .AsNoTracking().ToListAsync()).FirstOrDefault() ?? throw new ErreurMetier("Ouvrez votre session de caisse avant de vendre.");
        if (ancien?.SessionPosId != null && ancien.SessionPosId != session.Id)
            throw new ErreurDroit("Ce ticket se corrige depuis la session du caissier qui l'a encaissé.");
        if (ancien != null)
        {
            ancien = (await db.TicketsPos.FromSqlInterpolated($"SELECT * FROM \"TicketsPos\" WHERE \"Id\" = {ancien.Id} FOR UPDATE").AsNoTracking().ToListAsync()).Single();
            await ControlerCorrection(ancien);
        }
        var depot = await Depot(p, s.DepotId);
        var (lignesT, articles) = await ConstruireLignes(p, s.Lignes, s.RemiseGlobalePct, lignesFigees);

        // Client : fiche choisie, client comptant du paramétrage, ou « Client comptant »
        var tierId = s.TierId ?? p.PosClientId;
        var client = tierId == null ? null : await db.Tiers.AsNoTracking().Include(t => t.RegimeFiscal).FirstOrDefaultAsync(t => t.Id == tierId);

        var t = new TicketPos
        {
            DepotId = depot, TierId = client?.Id, ClientNom = client?.RaisonSociale ?? "Client comptant", Notes = s.Notes,
            Utilisateur = acces.Login, DateHeure = DateTime.UtcNow, Date = DateOnly.FromDateTime(DateTime.Now),
            SessionPosId = session.Id, RemiseGlobalePct = s.RemiseGlobalePct, RemplaceId = ancien?.Id, Lignes = lignesT
        };
        PosCalculs.Totaliser(t, p, client != null && !client.AppliqueTimbre);

        // Paiements
        var (paiements, recu, rendu) = await ConstruirePaiements(t.TotalTtc, s.Paiements);
        t.MontantRecu = recu;
        t.MontantRendu = rendu;
        t.Paiements = paiements;
        // Les espèces restent dans la session du caissier : elles entrent en caisse à la réception de la session

        if (ancien != null) await Annuler(ancien.Id, "Ticket modifié", transaction: false);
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
        if (ancien != null) await db.TicketsPos.Where(x => x.Id == ancien.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.RemplaceParId, t.Id));
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return t;
    }

    /// <summary>Lignes d'un ticket contrôlées (article actif, prix, remises, n° de série) depuis la saisie.</summary>
    async Task<(List<LigneTicket> Lignes, Dictionary<int, Article> Articles)> ConstruireLignes(Parametres p, List<LigneTicketSaisie> saisie, decimal remiseGlobalePct,
        IReadOnlyList<LigneTicket>? figees = null)
    {
        if (remiseGlobalePct < 0 || remiseGlobalePct > 100) throw new ErreurMetier("Remise globale invalide.");
        if (remiseGlobalePct > 0 && !p.PosRemise) throw new ErreurMetier("Les remises ne sont pas autorisées au point de vente.");
        if (remiseGlobalePct > p.RemiseMaxLigne) throw new ErreurMetier($"Remise globale supérieure au maximum autorisé ({p.RemiseMaxLigne:0.##} %).");
        var lignes = saisie.Where(l => l.Quantite != 0).ToList();
        if (figees != null && (figees.Count != lignes.Count || remiseGlobalePct != 0)) throw new ErreurMetier("Les lignes de la commande sont figées.");
        if (lignes.Count == 0) throw new ErreurMetier("Le ticket est vide.");
        if (lignes.Any(l => l.Quantite < 0)) throw new ErreurMetier("Quantité négative : retirez l'article du ticket.");
        var ids = lignes.Select(l => l.ArticleId).Distinct().ToList();
        var articles = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var res = new List<LigneTicket>();
        var ordre = 0;
        foreach (var l in lignes)
        {
            if (!articles.TryGetValue(l.ArticleId, out var a) || !a.Actif || a.EstModele) throw new ErreurMetier("Article introuvable ou inactif.");
            if (!a.Vendable) throw new ErreurMetier($"{a.Code} est un article d'achat seulement : il ne peut pas être vendu.");
            var figee = figees?[ordre];
            if (figee != null && (figee.ArticleId != l.ArticleId || figee.Quantite != l.Quantite || figee.PrixUnitaireTtc != l.PrixUnitaireTtc || l.RemisePct != 0 || l.NumerosSerie != null))
                throw new ErreurMetier("Les lignes de la commande sont figées.");
            var taux = figee?.TauxTva ?? a.TauxTva?.Taux ?? 0;
            var catalogue = PosCalculs.PrixTtc(a, taux);
            var pu = figee?.PrixUnitaireTtc ?? l.PrixUnitaireTtc ?? catalogue;
            if (figee == null && Math.Abs(pu - catalogue) > 0.0005m && !p.PosModifierPrix)
                throw new ErreurMetier($"{a.Code} : le prix de vente ne se modifie pas au point de vente ({catalogue:0.000}).");
            if (pu < 0) throw new ErreurMetier("Prix négatif.");
            if (l.RemisePct < 0 || l.RemisePct > 100) throw new ErreurMetier("Remise invalide.");
            if (l.RemisePct > 0 && !p.PosRemise) throw new ErreurMetier("Les remises ne sont pas autorisées au point de vente.");
            if (l.RemisePct > p.RemiseMaxLigne) throw new ErreurMetier($"{a.Code} : remise supérieure au maximum autorisé ({p.RemiseMaxLigne:0.##} %).");
            if (a.Suivi == TypeSuivi.Serie && StockCalculs.DecouperSeries(l.NumerosSerie).Count() != l.Quantite)
                throw new ErreurMetier($"{a.Code} : saisissez {l.Quantite:0.###} n° de série.");
            res.Add(new LigneTicket
            {
                Ordre = ++ordre, ArticleId = a.Id, Code = figee?.Code ?? a.Code, Designation = figee?.Designation ?? a.Designation, Quantite = l.Quantite, PrixUnitaireTtc = Montant.A3(pu),
                RemisePct = l.RemisePct, TauxTva = taux, NumerosSerie = string.IsNullOrWhiteSpace(l.NumerosSerie) ? null : string.Join(",", StockCalculs.DecouperSeries(l.NumerosSerie))
            });
        }
        return (res, articles);
    }

    /// <summary>Paiements contrôlés (chèque : banque et n° ; carte : autorisation) ; le rendu est déduit des espèces.</summary>
    async Task<(List<PaiementTicket> Paiements, decimal Recu, decimal Rendu)> ConstruirePaiements(decimal aPayer, List<PaiementTicketSaisie> saisie)
    {
        var modes = await db.ModesPaiement.AsNoTracking().ToDictionaryAsync(m => m.Id);
        var pays = saisie.Where(x => x.Montant > 0).ToList();
        var comptes = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).Select(c => c.Id).ToListAsync();
        if (pays.Count == 0 && aPayer > 0) throw new ErreurMetier("Indiquez le paiement.");
        if (pays.Any(x => !modes.ContainsKey(x.ModePaiementId))) throw new ErreurMetier("Mode de paiement inconnu.");
        foreach (var x in pays)
        {
            var m = modes[x.ModePaiementId];
            if (m.Cheque && (string.IsNullOrWhiteSpace(x.Reference) || x.BanqueId == null))
                throw new ErreurMetier("Chèque : indiquez la banque et le n° du chèque.");
            if (m.Carte && string.IsNullOrWhiteSpace(x.Reference)) throw new ErreurMetier("Carte bancaire : indiquez le n° d'autorisation.");
            // Carte : compte bancaire de la société crédité (pour l'écriture de banque), dès qu'un compte est déclaré
            if (m.Carte && comptes.Count > 0 && (x.CompteBanqueId == null || !comptes.Contains(x.CompteBanqueId.Value)))
                throw new ErreurMetier("Carte bancaire : choisissez le compte bancaire crédité.");
            if (m.NecessiteReference && string.IsNullOrWhiteSpace(x.Reference)) throw new ErreurMetier($"{m.Libelle} : la référence est obligatoire.");
        }
        var especes = pays.Where(x => modes[x.ModePaiementId].Especes).Sum(x => x.Montant);
        var autres = pays.Where(x => !modes[x.ModePaiementId].Especes).Sum(x => x.Montant);
        if (PosCalculs.ControlerPaiement(aPayer, especes, autres, out var rendu) is { } err) throw new ErreurMetier(err);
        var res = new List<PaiementTicket>();
        var resteRendu = rendu;
        foreach (var x in pays)
        {
            var m = Montant.A3(x.Montant);
            if (modes[x.ModePaiementId].Especes && resteRendu > 0) { var d = Math.Min(m, resteRendu); m -= d; resteRendu -= d; }
            if (m > 0) res.Add(new PaiementTicket
            {
                ModePaiementId = x.ModePaiementId, Montant = m, Reference = x.Reference?.Trim(), BanqueId = modes[x.ModePaiementId].Cheque ? x.BanqueId : null,
                Tireur = string.IsNullOrWhiteSpace(x.Tireur) ? null : x.Tireur.Trim(), DateEcheance = x.DateEcheance,
                CompteBanqueId = modes[x.ModePaiementId].Carte ? x.CompteBanqueId : null
            });
        }
        return (res, Montant.A3(especes + autres), rendu);
    }

    /// <summary>La session du ticket est la session ouverte du caissier connecté.</summary>
    public async Task<bool> SessionCourante(int? sessionId) =>
        sessionId != null && await db.SessionsPos.AnyAsync(x => x.Id == sessionId && x.Statut == StatutSessionPos.Ouverte && x.UtilisateurId == UtilisateurId);

    record SortieNette(int ArticleId, int DepotId, int? ZoneId, int? LotId, string? Serie, decimal Quantite, decimal Cout);

    /// <summary>
    /// Ce qui est encore sorti du stock pour un ticket, par article, dépôt, zone, lot et n° de série :
    /// ventes moins retours (modifications successives comprises).
    /// </summary>
    async Task<List<SortieNette>> SortiesNettes(int ticketId)
    {
        var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.TicketPosId == ticketId).OrderBy(m => m.Id).ToListAsync();
        return mvts.GroupBy(m => (m.ArticleId, m.DepotId, m.ZoneId, m.LotId, m.NumeroSerieId))
            .Select(g => new SortieNette(g.Key.ArticleId, g.Key.DepotId, g.Key.ZoneId, g.Key.LotId, g.First().NumeroSerie?.Numero, -g.Sum(m => m.Quantite),
                g.Where(m => m.Quantite < 0).Select(m => m.CoutUnitaire).LastOrDefault()))
            .Where(x => x.Quantite > 0.0000001m).ToList();
    }

    static string Contenu(IEnumerable<LigneTicket> lignes) => string.Join("\n", lignes.OrderBy(l => l.Ordre).Select(l =>
        $"{l.Quantite:0.###} × {l.Code} {l.Designation}{(l.RemisePct > 0 ? $" (−{l.RemisePct:0.##} %)" : "")}{(l.NumerosSerie != null ? $" [{l.NumerosSerie}]" : "")} = {l.MontantTtc:0.000}"));

    /// <summary>
    /// Modification d'un ticket sans l'annuler (privilège « modification ») : les lignes sont remplacées, le stock ajusté
    /// (retours et sorties complémentaires seulement) et la différence réglée :
    /// • session POS du ticket encore ouverte (celle du caissier) : complément payé dans la session, ou rendu en espèces de la session ;
    /// • session clôturée : complément encaissé ou remboursement par une caisse ouverte choisie (module Caisse), pas par le POS.
    /// </summary>
    public async Task<(TicketPos Ticket, ModificationTicket Modif)> Modifier(int id, ModificationTicketSaisie s)
    {
        var p = await VerifierActif();
        if (!await droits.Peut(Modules.Pos, ActionDroit.Modifier)) throw new ErreurDroit("Modifier un ticket demande le privilège « modification » du point de vente.");
        await RefuserModificationRestauration(id);
        var t = await db.TicketsPos.Include(x => x.Lignes).Include(x => x.Paiements).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ticket introuvable.");
        if (t.Statut == StatutTicket.Annule) throw new ErreurMetier("Ticket annulé : il ne se modifie plus.");
        await RefuserSiFacture(t);
        var sessionTicket = t.SessionPosId == null ? null : await db.SessionsPos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.SessionPosId);
        var dansSession = sessionTicket?.Statut == StatutSessionPos.Ouverte;
        if (dansSession && sessionTicket!.UtilisateurId != UtilisateurId)
            throw new ErreurMetier($"Ce ticket appartient à la session {sessionTicket.Numero}, encore ouverte par un autre caissier : il se modifie depuis cette session.");

        var (lignes, articles) = await ConstruireLignes(p, s.Lignes, s.RemiseGlobalePct);
        var ancienContenu = Contenu(t.Lignes);
        var ancienTotal = t.TotalTtc;
        var clientModif = await db.Tiers.AsNoTracking().Include(x => x.RegimeFiscal).FirstOrDefaultAsync(x => x.Id == (s.TierId ?? t.TierId));
        var exonere = clientModif != null && !clientModif.AppliqueTimbre;
        var essai = new TicketPos { RemiseGlobalePct = s.RemiseGlobalePct, Lignes = lignes };
        PosCalculs.Totaliser(essai, p, exonere);
        var difference = Montant.A3(essai.TotalTtc - ancienTotal);

        // Règlement de la différence, contrôlé avant toute écriture
        List<PaiementTicket> complements = new();
        decimal recu = 0, rendu = 0;
        string reglement;
        ModePaiement? especes = null;
        if (dansSession)
        {
            if (difference > 0)
            {
                (complements, recu, rendu) = await ConstruirePaiements(difference, s.Paiements ?? new());
                reglement = $"Complément de {difference:0.000} encaissé dans la session {sessionTicket!.Numero}";
            }
            else
            {
                especes = await db.ModesPaiement.AsNoTracking().FirstOrDefaultAsync(m => m.Especes && m.Actif)
                          ?? throw new ErreurMetier("Aucun mode de paiement « espèces » actif pour rendre la différence.");
                reglement = difference < 0 ? $"{-difference:0.000} rendu en espèces (session {sessionTicket!.Numero})" : "Sans différence";
            }
        }
        else
        {
            if (difference != 0 && s.CaisseId == null)
                throw new ErreurMetier("La session de ce ticket est clôturée : choisissez la caisse qui " + (difference > 0 ? "encaisse le complément." : "rembourse la différence."));
            reglement = difference == 0 ? "Sans différence" : difference > 0 ? $"Complément de {difference:0.000} encaissé en espèces" : $"{-difference:0.000} remboursé en espèces";
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        // Stock : on ne retourne que ce qui sort du ticket et on ne sort que ce qui s'y ajoute
        var nettes = await SortiesNettes(t.Id);
        var mod = $"MOD {t.Numero}";
        var ctxRetour = new Contexte(TypeMouvement.RetourClient, mod, $"Modification du ticket {t.Numero}", TicketPosId: t.Id);
        var ctxVente = new Contexte(TypeMouvement.Vente, t.Numero, $"Modification du ticket {t.Numero} (POS)", TicketPosId: t.Id);
        foreach (var artId in nettes.Select(n => n.ArticleId).Union(lignes.Select(l => l.ArticleId)).Distinct().ToList())
        {
            var a = articles.GetValueOrDefault(artId) ?? await db.Articles.AsNoTracking().FirstAsync(x => x.Id == artId);
            var avant = nettes.Where(n => n.ArticleId == artId).ToList();
            var apres = lignes.Where(l => l.ArticleId == artId).ToList();
            if (a.Suivi == TypeSuivi.Serie)
            {
                var seriesApres = apres.SelectMany(l => StockCalculs.DecouperSeries(l.NumerosSerie)).ToHashSet();
                foreach (var n in avant.Where(n => n.Serie != null && !seriesApres.Contains(n.Serie)))
                    await stock.Entrer(new EntreeStock(artId, n.DepotId, n.ZoneId, n.Quantite, n.Cout, n.LotId, Series: new[] { n.Serie! }), ctxRetour);
                var ajout = seriesApres.Where(x => !avant.Any(n => n.Serie == x)).ToList();
                if (ajout.Count > 0) await stock.Sortir(new SortieStock(artId, t.DepotId, ajout.Count, Series: ajout), ctxVente);
                continue;
            }
            if (!a.Stockable && avant.Count == 0) continue;
            var delta = apres.Sum(l => l.Quantite) - avant.Sum(n => n.Quantite);
            if (delta > 0 && a.Stockable) await stock.Sortir(new SortieStock(artId, t.DepotId, delta), ctxVente);
            for (var i = avant.Count - 1; i >= 0 && delta < 0; i--)
            {
                var q = Math.Min(avant[i].Quantite, -delta);
                await stock.Entrer(new EntreeStock(artId, avant[i].DepotId, avant[i].ZoneId, q, avant[i].Cout, avant[i].LotId), ctxRetour);
                delta += q;
            }
        }
        // Coût de revient des nouvelles lignes : coût moyen de ce qui reste sorti
        var restant = await SortiesNettes(t.Id);
        foreach (var l in lignes)
        {
            var r = restant.Where(n => n.ArticleId == l.ArticleId).ToList();
            var q = r.Sum(n => n.Quantite);
            l.CoutUnitaire = q > 0 ? Montant.Cout(r.Sum(n => n.Quantite * n.Cout) / q) : 0;
        }

        // Nouveau contenu du ticket
        db.LignesTicket.RemoveRange(t.Lignes);
        t.Lignes = lignes;
        t.RemiseGlobalePct = s.RemiseGlobalePct;
        if (s.TierId != null)
        {
            var client = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.TierId) ?? throw new ErreurMetier("Client introuvable.");
            t.TierId = client.Id; t.ClientNom = client.RaisonSociale;
        }
        if (s.Notes != null) t.Notes = s.Notes;
        PosCalculs.Totaliser(t, p, exonere);
        t.NbModifications++;
        t.ModifieLe = DateTime.UtcNow;

        var modif = new ModificationTicket
        {
            TicketId = t.Id, Utilisateur = acces.Login, AncienTotal = ancienTotal, NouveauTotal = t.TotalTtc, Difference = difference,
            AncienContenu = ancienContenu, NouveauContenu = Contenu(t.Lignes), Motif = string.IsNullOrWhiteSpace(s.Motif) ? null : s.Motif.Trim(),
        };
        if (dansSession)
        {
            modif.SessionPosId = sessionTicket!.Id;
            if (difference > 0) { t.Paiements.AddRange(complements); t.MontantRecu += recu; t.MontantRendu += rendu; }
            else if (difference < 0) t.Paiements.Add(new PaiementTicket { ModePaiementId = especes!.Id, Montant = difference, Reference = $"Rendu — modification {t.NbModifications}" });
        }
        else if (difference != 0)
        {
            var mvt = await caisses.DifferenceTicket(s.CaisseId!.Value, difference,
                difference > 0 ? $"Complément du ticket {t.Numero} (modifié)" : $"Remboursement du ticket {t.Numero} (modifié)", mod, t.Id);
            modif.CaisseId = mvt.CaisseId;
            reglement += $" — caisse {await db.Caisses.Where(c => c.Id == mvt.CaisseId).Select(c => c.Libelle).FirstAsync()} ({mvt.Numero})";
        }
        modif.Reglement = reglement;
        db.ModificationsTicket.Add(modif);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (t, modif);
    }

    /// <summary>Un ticket ne se corrige que s'il est valide et que sa session est encore ouverte.</summary>
    async Task ControlerCorrection(TicketPos t)
    {
        if (t.Statut == StatutTicket.Annule) throw new ErreurMetier("Ticket déjà annulé.");
        if (t.SessionPosId != null && await db.SessionsPos.AnyAsync(x => x.Id == t.SessionPosId && x.Statut != StatutSessionPos.Ouverte))
            throw new ErreurMetier("La session de caisse de ce ticket est clôturée : il ne se modifie ni ne s'annule plus.");
    }

    async Task RefuserModificationRestauration(int ticketId)
    {
        if (await db.CommandesRestauration.AnyAsync(c => c.TicketPosId == ticketId))
            throw new ErreurMetier("Ce ticket est lié à une commande de restauration : son contenu est figé. Annulez le ticket si nécessaire, puis créez une nouvelle commande.");
    }

    // ------------------------------------------------------------------ Sessions de caisse
    public Task<SessionPos?> SessionOuverte() =>
        db.SessionsPos.Include(x => x.Modes).FirstOrDefaultAsync(x => x.UtilisateurId == UtilisateurId && x.Statut == StatutSessionPos.Ouverte);

    public async Task<SessionPos> Ouvrir(OuvertureSession s)
    {
        await VerifierActif();
        if (await SessionOuverte() is { } deja) return deja;
        if (s.FondInitial < 0) throw new ErreurMetier("Fond de caisse négatif.");
        Caisse? source = null;
        if (s.FondInitial > 0 && s.CaisseFondId != null && await caisses.Active()) source = await caisses.Acceder(s.CaisseFondId.Value);
        await using var tx = await db.Database.BeginTransactionAsync();
        var session = new SessionPos
        {
            Numero = await sequences.Suivant("SPS", DateOnly.FromDateTime(DateTime.Today)), UtilisateurId = UtilisateurId, Utilisateur = acces.Login,
            FondInitial = Montant.A3(s.FondInitial), CaisseFondId = source?.Id
        };
        db.SessionsPos.Add(session);
        await db.SaveChangesAsync();
        if (source != null) await caisses.MouvementSession(source, session, -session.FondInitial, $"Fond de caisse de la session {session.Numero} ({session.Utilisateur})");
        await tx.CommitAsync();
        return session;
    }

    /// <summary>Paiements autres qu'en espèces de la session (chèques, talons de carte, tickets…) : ils sont transmis avec elle.</summary>
    public IQueryable<PaiementTicket> PiecesSession(int sessionId) => db.PaiementsTicket
        .Where(x => !x.ModePaiement!.Especes && db.TicketsPos.Any(t => t.Id == x.TicketId && t.SessionPosId == sessionId && t.Statut == StatutTicket.Valide));

    /// <summary>Montants attendus par mode : paiements des tickets valides de la session, plus le fond en espèces.</summary>
    public async Task<List<(ModePaiement Mode, decimal Theorique, int Nombre)>> Attendus(SessionPos session)
    {
        var parMode = await db.PaiementsTicket.AsNoTracking()
            .Where(x => db.TicketsPos.Any(t => t.Id == x.TicketId && t.SessionPosId == session.Id && t.Statut == StatutTicket.Valide))
            .GroupBy(x => x.ModePaiementId).Select(g => new { g.Key, Montant = g.Sum(x => x.Montant), Nombre = g.Count() }).ToListAsync();
        var modes = await db.ModesPaiement.AsNoTracking().Where(m => m.Actif && !m.GenereTraite).ToListAsync();
        var especes = modes.FirstOrDefault(m => m.Especes);
        return modes.Select(m =>
        {
            var x = parMode.FirstOrDefault(y => y.Key == m.Id);
            return (m, (x?.Montant ?? 0) + (m.Id == especes?.Id ? session.FondInitial : 0), x?.Nombre ?? 0);
        }).Where(x => x.Item2 != 0 || x.Item1.Especes).ToList();
    }

    public async Task<SessionPos> Cloturer(int id, ClotureSession s)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var session = (await db.SessionsPos.FromSqlInterpolated($"SELECT * FROM \"SessionsPos\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Session introuvable.");
        await db.Entry(session).ReloadAsync();
        await db.Entry(session).Collection(x => x.Modes).LoadAsync();
        if (session.UtilisateurId != UtilisateurId && !acces.EstAdmin) throw new ErreurDroit("Seul le caissier clôture sa session.");
        if (session.Statut != StatutSessionPos.Ouverte) throw new ErreurMetier("Session déjà clôturée.");
        var attendus = await Attendus(session);
        db.SessionsPosModes.RemoveRange(session.Modes);
        session.Modes = attendus.Select(a => new SessionPosMode
        {
            ModePaiementId = a.Mode.Id, Theorique = a.Theorique, Nombre = a.Nombre,
            Compte = Montant.A3(s.Comptes.FirstOrDefault(c => c.ModePaiementId == a.Mode.Id)?.Montant ?? 0)
        }).ToList();
        foreach (var c in s.Comptes.Where(c => c.Montant != 0 && session.Modes.All(m => m.ModePaiementId != c.ModePaiementId)))
            session.Modes.Add(new SessionPosMode { ModePaiementId = c.ModePaiementId, Compte = Montant.A3(c.Montant) });
        var tickets = db.TicketsPos.Where(t => t.SessionPosId == id && t.Statut == StatutTicket.Valide);
        session.NbTickets = await tickets.CountAsync();
        session.TotalVentes = await tickets.SumAsync(t => (decimal?)t.TotalTtc) ?? 0;
        session.Statut = StatutSessionPos.Cloturee;
        session.Fermeture = DateTime.UtcNow;
        session.NotesCloture = s.Notes;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return session;
    }

    /// <summary>Remise de la session clôturée à une caisse : en attente de réception par son titulaire / ses utilisateurs.</summary>
    public async Task<SessionPos> Remettre(int id, RemiseSession s)
    {
        var session = await db.SessionsPos.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Session introuvable.");
        if (session.UtilisateurId != UtilisateurId && !acces.EstAdmin) throw new ErreurDroit("Seul le caissier remet sa session.");
        if (session.Statut != StatutSessionPos.Cloturee) throw new ErreurMetier("Clôturez d'abord la session.");
        if (!await db.Caisses.AnyAsync(c => c.Id == s.CaisseId && c.Actif)) throw new ErreurMetier("Caisse destinataire introuvable.");
        session.CaisseDestinationId = s.CaisseId;
        session.Statut = StatutSessionPos.EnTransfert;
        session.RemiseLe = DateTime.UtcNow;
        session.MotifRefus = null;
        await db.SaveChangesAsync();
        return session;
    }

    /// <summary>
    /// Réception par la caisse destinataire : montants reçus par mode (conformité) ; à l'acceptation, les espèces reçues
    /// entrent dans la caisse. Un refus (motif) renvoie la session au caissier.
    /// </summary>
    public async Task<SessionPos> Receptionner(int id, ReceptionSession s)
    {
        var session = await db.SessionsPos.Include(x => x.Modes).ThenInclude(m => m.ModePaiement).FirstOrDefaultAsync(x => x.Id == id)
                      ?? throw new ErreurMetier("Session introuvable.");
        if (session.Statut != StatutSessionPos.EnTransfert || session.CaisseDestinationId == null) throw new ErreurMetier("Cette session n'est pas en attente de réception.");
        var caisseActive = await caisses.Active();
        var caisse = caisseActive ? await caisses.Acceder(session.CaisseDestinationId.Value)
            : await db.Caisses.FirstAsync(c => c.Id == session.CaisseDestinationId);
        if (!await droits.Peut(caisseActive ? Modules.Caisse : Modules.Pos, ActionDroit.Modifier))
            throw new ErreurDroit("Réceptionner une session demande le droit « modification » sur la caisse.");
        if (session.UtilisateurId == UtilisateurId && !acces.EstAdmin) throw new ErreurDroit("Le caissier ne réceptionne pas sa propre session.");
        if (!s.Accepter)
        {
            if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Indiquez le motif du refus.");
            session.Statut = StatutSessionPos.Cloturee;
            session.MotifRefus = s.Motif.Trim();
            session.CaisseDestinationId = null;
            await db.SaveChangesAsync();
            return session;
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var m in session.Modes)
            m.Recu = Montant.A3(s.Recus?.FirstOrDefault(r => r.ModePaiementId == m.ModePaiementId)?.Montant ?? m.Compte);
        // Pointage des chèques et talons transmis avec la session
        var pieces = await PiecesSession(session.Id).ToListAsync();
        foreach (var x in pieces) x.Recu = s.PaiementsRecus == null || s.PaiementsRecus.Contains(x.Id);
        // Cartes : compte bancaire choisi ou corrigé à la réception ; obligatoire dès qu'un compte est déclaré
        var comptesActifs = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).Select(c => c.Id).ToListAsync();
        var modesCarte = await db.ModesPaiement.AsNoTracking().Where(m => m.Carte).Select(m => m.Id).ToListAsync();
        foreach (var x in pieces.Where(p => modesCarte.Contains(p.ModePaiementId)))
        {
            var choix = s.ComptesCartes?.FirstOrDefault(c => c.PaiementId == x.Id);
            if (choix != null)
            {
                if (!comptesActifs.Contains(choix.CompteBanqueId)) throw new ErreurMetier("Compte bancaire introuvable ou inactif.");
                x.CompteBanqueId = choix.CompteBanqueId;
            }
            if (x.Recu == true && x.CompteBanqueId == null && comptesActifs.Count > 0)
                throw new ErreurMetier("Choisissez le compte bancaire crédité pour chaque paiement par carte reçu.");
        }
        session.Statut = StatutSessionPos.Receptionnee;
        session.ReceptionneePar = acces.Login;
        session.ReceptionneeLe = DateTime.UtcNow;
        session.NotesReception = s.Notes;
        await db.SaveChangesAsync();
        var especes = session.Modes.Where(m => m.ModePaiement!.Especes).Sum(m => m.Recu ?? 0);
        if (caisseActive && especes > 0)
            await caisses.MouvementSession(caisse, session, especes, $"Session {session.Numero} ({session.Utilisateur}) — espèces reçues");
        // Cartes reçues : une écriture par compte bancaire crédité
        foreach (var g in pieces.Where(p => p.Recu == true && p.CompteBanqueId != null && modesCarte.Contains(p.ModePaiementId)).GroupBy(p => p.CompteBanqueId!.Value))
            banque.Ecrire(g.Key, DateOnly.FromDateTime(DateTime.Today), TypeMouvementBanque.EncaissementCarte, g.Sum(p => p.Montant), session.Numero,
                $"Session {session.Numero} ({session.Utilisateur}) — cartes bancaires ({g.Count()})", string.Join(", ", g.Select(p => p.Reference)), sessionPosId: session.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return session;
    }

    /// <summary>Un ticket facturé ne change plus : la facture doit d'abord être rouverte puis supprimée.</summary>
    async Task RefuserSiFacture(TicketPos t)
    {
        if (t.FactureId == null) return;
        var num = await db.Documents.Where(d => d.Id == t.FactureId).Select(d => d.Numero).FirstOrDefaultAsync();
        throw new ErreurMetier($"Ce ticket est facturé ({num ?? "facture brouillon"}) : rouvrez puis supprimez la facture avant de le modifier ou de l'annuler.");
    }

    public async Task<TicketPos> Annuler(int id, string? motif, bool transaction = true)
    {
        await VerifierActif();
        var facture = await db.TicketsPos.AsNoTracking().Where(x => x.Id == id).Select(x => new TicketPos { Id = x.Id, FactureId = x.FactureId }).FirstOrDefaultAsync();
        if (facture != null) await RefuserSiFacture(facture);
        if (!transaction && db.Database.CurrentTransaction == null) throw new InvalidOperationException("Une transaction partagée est requise.");
        await using var tx = transaction && db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        var commandeId = await db.CommandesRestauration.AsNoTracking().Where(c => c.TicketPosId == id).Select(c => (int?)c.Id).FirstOrDefaultAsync();
        CommandeRestauration? commande = null;
        if (commandeId != null)
        {
            commande = (await db.CommandesRestauration.FromSqlInterpolated($"SELECT * FROM \"CommandesRestauration\" WHERE \"Id\" = {commandeId.Value} FOR UPDATE").ToListAsync()).Single();
            var depots = await acces.Depots();
            if (depots != null && !depots.Contains(commande.DepotId)) throw new ErreurDroit("Ce dépôt ne vous est pas affecté.");
        }
        var sessionId = await db.TicketsPos.AsNoTracking().Where(t => t.Id == id).Select(t => t.SessionPosId).FirstOrDefaultAsync();
        if (sessionId != null)
        {
            var session = (await db.SessionsPos.FromSqlInterpolated($"SELECT * FROM \"SessionsPos\" WHERE \"Id\" = {sessionId.Value} FOR UPDATE")
                .AsNoTracking().ToListAsync()).FirstOrDefault();
            if (session?.Statut != StatutSessionPos.Ouverte) throw new ErreurMetier("La session de caisse de ce ticket est clôturée.");
        }
        var t = (await db.TicketsPos.FromSqlInterpolated($"SELECT * FROM \"TicketsPos\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Ticket introuvable.");
        await db.Entry(t).ReloadAsync();
        await ControlerCorrection(t);
        var nettes = await SortiesNettes(id);
        var lib = $"Annulation du ticket {t.Numero}" + (string.IsNullOrWhiteSpace(motif) ? "" : $" : {motif}");
        foreach (var m in nettes)
            await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, m.Quantite, m.Cout, m.LotId, Series: m.Serie != null ? new[] { m.Serie } : null),
                new Contexte(TypeMouvement.RetourClient, $"ANN {t.Numero}", lib, TicketPosId: t.Id));
        await caisses.AnnulerPaiement(null, null, t.Numero, t.Id);
        t.Statut = StatutTicket.Annule;
        t.AnnuleLe = DateTime.UtcNow;
        t.MotifAnnulation = motif;
        if (commande != null)
        {
            // Le lien est conservé pour la traçabilité ; la commande annulée ne peut pas être réencaissée.
            commande.Statut = StatutCommandeRestauration.Annulee; commande.AnnuleeLe = t.AnnuleLe;
            commande.MotifAnnulation = motif ?? $"Annulation du ticket {t.Numero}";
            commande.ModifieLe = DateTime.UtcNow; commande.Version++;
        }
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return t;
    }

    /// <summary>Rapport journalier (« Z ») : tickets, totaux, TVA, paiements, annulations, meilleures ventes.</summary>
    public async Task<object> Rapport(DateOnly date, int? caisseId, string? utilisateur, int? sessionId = null)
    {
        var q = sessionId != null ? db.TicketsPos.AsNoTracking().Where(t => t.SessionPosId == sessionId)
            : db.TicketsPos.AsNoTracking().Where(t => t.Date == date && (caisseId == null || t.CaisseId == caisseId)
                                                       && (utilisateur == null || t.Utilisateur == utilisateur));
        var valides = q.Where(t => t.Statut == StatutTicket.Valide);
        var lignes = await db.LignesTicket.AsNoTracking().Where(l => valides.Any(t => t.Id == l.TicketId)).ToListAsync();
        var paiements = await db.PaiementsTicket.AsNoTracking().Where(x => valides.Any(t => t.Id == x.TicketId))
            .GroupBy(x => x.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Montant = g.Sum(x => x.Montant), Nombre = g.Count() }).ToListAsync();
        var annules = await q.Where(t => t.Statut == StatutTicket.Annule).Select(t => new { t.Numero, t.TotalTtc, t.MotifAnnulation }).ToListAsync();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        return new
        {
            Date = date, Session = sessionId == null ? null : await db.SessionsPos.Where(s => s.Id == sessionId).Select(s => new { s.Numero, s.Utilisateur, s.Ouverture, s.Fermeture, s.FondInitial, s.Statut,
                Modes = s.Modes.Select(m => new { Mode = m.ModePaiement!.Libelle, m.Theorique, m.Compte, m.Recu }).ToList() }).FirstOrDefaultAsync(),
            Caisse = caisseId == null ? null : await db.Caisses.Where(c => c.Id == caisseId).Select(c => c.Libelle).FirstOrDefaultAsync(),
            Utilisateur = utilisateur, Nombre = await valides.CountAsync(),
            Premier = await valides.OrderBy(t => t.Id).Select(t => t.Numero).FirstOrDefaultAsync(),
            Dernier = await valides.OrderByDescending(t => t.Id).Select(t => t.Numero).FirstOrDefaultAsync(),
            Timbre = await valides.SumAsync(t => (decimal?)t.Timbre) ?? 0,
            TotalTtc = lignes.Sum(l => l.MontantTtc) + (await valides.SumAsync(t => (decimal?)t.Timbre) ?? 0), TotalHt = lignes.Sum(l => l.MontantHt), TotalTva = lignes.Sum(l => l.MontantTva),
            TotalRemise = lignes.Sum(l => l.MontantRemise),
            Tva = PosCalculs.RecapTva(lignes).Select(x => new { x.Taux, x.Ht, x.Tva, x.Ttc }),
            Paiements = paiements, Annules = annules,
            Articles = lignes.GroupBy(l => new { l.Code, l.Designation }).Select(g => new { g.Key.Code, g.Key.Designation, Quantite = g.Sum(l => l.Quantite), Ttc = g.Sum(l => l.MontantTtc) })
                .OrderByDescending(x => x.Ttc).Take(20),
            Largeur = p.TicketLargeurMm
        };
    }
}
