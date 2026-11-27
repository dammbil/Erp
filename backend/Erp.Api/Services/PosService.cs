using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneTicketSaisie(int ArticleId, decimal Quantite, decimal? PrixUnitaireTtc, decimal RemisePct, string? NumerosSerie);
public record PaiementTicketSaisie(int ModePaiementId, decimal Montant, string? Reference, int? BanqueId = null, string? Tireur = null, DateOnly? DateEcheance = null);
public record TicketSaisie(int? TierId, int? CaisseId, string? Notes, List<LigneTicketSaisie> Lignes, List<PaiementTicketSaisie> Paiements, int? DepotId = null,
    decimal RemiseGlobalePct = 0, int? RemplaceTicketId = null);
public record OuvertureSession(decimal FondInitial, int? CaisseFondId);
public record MontantMode(int ModePaiementId, decimal Montant);
public record ClotureSession(List<MontantMode> Comptes, string? Notes);
public record RemiseSession(int CaisseId);
/// <param name="PaiementsRecus">Chèques et talons (cartes, tickets…) effectivement reçus ; null = tous.</param>
public record ReceptionSession(bool Accepter, List<MontantMode>? Recus, string? Motif, string? Notes, List<int>? PaiementsRecus = null);

/// <summary>
/// Point de vente : validation d'un ticket en une transaction (numéro, sortie de stock du dépôt du POS, espèces en caisse),
/// annulation (retour en stock et retrait de caisse), rapport journalier.
/// </summary>
public class PosService(ErpDbContext db, SequenceService sequences, StockService stock, CaisseService caisses, AccesDepots acces, Droits droits,
    IHttpContextAccessor http)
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

    public async Task<TicketPos> Valider(TicketSaisie s)
    {
        var p = await VerifierActif();
        var session = await SessionOuverte() ?? throw new ErreurMetier("Ouvrez votre session de caisse avant de vendre.");
        TicketPos? ancien = null;
        if (s.RemplaceTicketId != null)
        {
            if (!await droits.Peut(Modules.Pos, ActionDroit.Modifier)) throw new ErreurDroit("Modifier un ticket demande le privilège « modification » du point de vente.");
            ancien = await db.TicketsPos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.RemplaceTicketId) ?? throw new ErreurMetier("Ticket à modifier introuvable.");
            await ControlerCorrection(ancien);
        }
        if (s.RemiseGlobalePct < 0 || s.RemiseGlobalePct > 100) throw new ErreurMetier("Remise globale invalide.");
        if (s.RemiseGlobalePct > 0 && !p.PosRemise) throw new ErreurMetier("Les remises ne sont pas autorisées au point de vente.");
        if (s.RemiseGlobalePct > p.RemiseMaxLigne) throw new ErreurMetier($"Remise globale supérieure au maximum autorisé ({p.RemiseMaxLigne:0.##} %).");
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
            Utilisateur = acces.Login, DateHeure = DateTime.UtcNow, Date = DateOnly.FromDateTime(DateTime.Now),
            SessionPosId = session.Id, RemiseGlobalePct = s.RemiseGlobalePct, RemplaceId = ancien?.Id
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
        foreach (var x in pays)
        {
            var m = modes[x.ModePaiementId];
            if (m.Cheque && (string.IsNullOrWhiteSpace(x.Reference) || x.BanqueId == null))
                throw new ErreurMetier("Chèque : indiquez la banque et le n° du chèque.");
            if (m.Carte && string.IsNullOrWhiteSpace(x.Reference)) throw new ErreurMetier("Carte bancaire : indiquez le n° d'autorisation.");
            if (m.NecessiteReference && string.IsNullOrWhiteSpace(x.Reference)) throw new ErreurMetier($"{m.Libelle} : la référence est obligatoire.");
        }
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
            if (m > 0) t.Paiements.Add(new PaiementTicket
            {
                ModePaiementId = x.ModePaiementId, Montant = m, Reference = x.Reference?.Trim(), BanqueId = modes[x.ModePaiementId].Cheque ? x.BanqueId : null,
                Tireur = string.IsNullOrWhiteSpace(x.Tireur) ? null : x.Tireur.Trim(), DateEcheance = x.DateEcheance
            });
        }
        // Les espèces restent dans la session du caissier : elles entrent en caisse à la réception de la session

        await using var tx = await db.Database.BeginTransactionAsync();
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
        await tx.CommitAsync();
        return t;
    }

    /// <summary>Un ticket ne se corrige que s'il est valide et que sa session est encore ouverte.</summary>
    async Task ControlerCorrection(TicketPos t)
    {
        if (t.Statut == StatutTicket.Annule) throw new ErreurMetier("Ticket déjà annulé.");
        if (t.SessionPosId != null && await db.SessionsPos.AnyAsync(x => x.Id == t.SessionPosId && x.Statut != StatutSessionPos.Ouverte))
            throw new ErreurMetier("La session de caisse de ce ticket est clôturée : il ne se modifie ni ne s'annule plus.");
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
        var session = await db.SessionsPos.Include(x => x.Modes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Session introuvable.");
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
        session.Statut = StatutSessionPos.Receptionnee;
        session.ReceptionneePar = acces.Login;
        session.ReceptionneeLe = DateTime.UtcNow;
        session.NotesReception = s.Notes;
        await db.SaveChangesAsync();
        var especes = session.Modes.Where(m => m.ModePaiement!.Especes).Sum(m => m.Recu ?? 0);
        if (caisseActive && especes > 0)
            await caisses.MouvementSession(caisse, session, especes, $"Session {session.Numero} ({session.Utilisateur}) — espèces reçues");
        await tx.CommitAsync();
        return session;
    }

    public async Task<TicketPos> Annuler(int id, string? motif, bool transaction = true)
    {
        await VerifierActif();
        var t = await db.TicketsPos.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ticket introuvable.");
        await ControlerCorrection(t);
        var mvts = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.TicketPosId == id).OrderByDescending(m => m.Id).ToListAsync();
        var tx = transaction ? await db.Database.BeginTransactionAsync() : null;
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
        if (tx != null) { await tx.CommitAsync(); await tx.DisposeAsync(); }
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
