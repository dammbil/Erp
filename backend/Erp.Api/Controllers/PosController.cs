using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Point de vente : catalogue en TTC, tickets, annulation, rapport journalier.</summary>
[ApiController]
[Route("api/pos")]
[Module(Modules.Pos)]
public class PosController(ErpDbContext db, PosService service, CaisseService caisses) : ControllerBase
{
    /// <summary>Contexte de l'écran de vente : dépôt, caisse, client comptant, réglages, modes de paiement.</summary>
    [HttpGet("contexte")]
    public async Task<object> Contexte()
    {
        var p = await service.VerifierActif();
        var depot = await service.Depot(p);
        var caisseActive = await caisses.Active();
        return new
        {
            DepotId = depot, Depots = (await service.DepotsVente()).Select(d => new { d.Id, d.Code, d.Libelle }),
            ClientId = p.PosClientId, Client = p.PosClientId == null ? "Client comptant" : await db.Tiers.Where(t => t.Id == p.PosClientId).Select(t => t.RaisonSociale).FirstOrDefaultAsync(),
            CaisseActive = caisseActive,
            Caisses = caisseActive ? await (await caisses.Filtrer(db.Caisses.AsNoTracking())).Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Libelle }).ToListAsync() : null,
            CaisseDefaut = caisseActive ? await caisses.ParDefaut() : null,
            p.PosModifierPrix, p.PosRemise, p.PosTuiles, p.RemiseMaxLigne, p.TicketImpressionAuto, p.PosPaveNumerique,
            Timbre = new { Actif = p.PosTimbreActif, Montant = p.PosTimbreMontant, Seuil = p.PosTimbreSeuil, Libelle = p.PosTimbreLibelle },
            ClientExonereTimbre = p.PosClientId != null && await db.Tiers.AnyAsync(t => t.Id == p.PosClientId && (!t.SoumisTimbre || t.RegimeFiscal!.ExonereTimbre)),
            Session = await SessionVue(await service.SessionOuverte()),
            Modes = await db.ModesPaiement.AsNoTracking().Where(m => m.Actif && !m.GenereTraite).OrderByDescending(m => m.Especes).ThenBy(m => m.Id)
                .Select(m => new { m.Id, m.Code, m.Libelle, m.Especes, m.Cheque, m.Carte, m.NecessiteReference }).ToListAsync(),
            Banques = await db.Banques.AsNoTracking().OrderBy(b => b.Nom).Select(b => new { b.Id, b.Nom }).ToListAsync(),
            ComptesBanque = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Libelle }).ToListAsync(),
            Familles = await db.Familles.AsNoTracking().Where(f => f.Actif && db.Articles.Any(a => a.FamilleId == f.Id && a.Actif && !a.EstModele && a.Usage != UsageArticle.Achat))
                .OrderBy(f => f.Libelle).Select(f => new { f.Id, f.Libelle }).ToListAsync(),
        };
    }

    /// <summary>Articles vendables avec prix TTC et stock du dépôt du POS ; <paramref name="code"/> = code-barres ou code exact (douchette).</summary>
    [HttpGet("articles")]
    public async Task<object> Articles(string? q, int? familleId, string? code, int? depotId, int taille = 60)
    {
        var p = await service.VerifierActif();
        var depot = await service.Depot(p, depotId);
        var r = db.Articles.AsNoTracking().Where(a => a.Actif && !a.EstModele && a.Usage != UsageArticle.Achat);
        if (!string.IsNullOrWhiteSpace(code)) { var c = code.Trim(); r = r.Where(a => a.CodeBarre == c || a.Code == c); }
        else if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(a => a.Code.ToLower().Contains(s) || a.Designation.ToLower().Contains(s) || a.CodeBarre == q.Trim());
        }
        if (familleId != null) r = r.Where(a => a.FamilleId == familleId);
        var liste = await r.Include(a => a.TauxTva).OrderBy(a => a.Designation).Take(Math.Clamp(taille, 1, 200)).ToListAsync();
        var idsArt = liste.Select(a => a.Id).ToList();
        var stocks = await db.Stocks.AsNoTracking().Where(s => idsArt.Contains(s.ArticleId) && s.DepotId == depot)
            .GroupBy(s => s.ArticleId).Select(g => new { g.Key, Q = g.Sum(s => s.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        return liste.Select(a => new
        {
            a.Id, a.Code, a.Designation, a.CodeBarre, a.Suivi, Stockable = a.Stockable, Tva = a.TauxTva?.Taux ?? 0,
            PrixTtc = PosCalculs.PrixTtc(a, a.TauxTva?.Taux ?? 0), Stock = stocks.GetValueOrDefault(a.Id)
        });
    }

    [HttpPost("tickets")]
    public async Task<object> Valider(TicketSaisie s) { var t = await service.Valider(s); return new { t.Id, t.Numero, t.TotalTtc, t.MontantRendu }; }

    [HttpGet("tickets")]
    public async Task<object> Tickets(DateOnly? du, DateOnly? au, string? q, StatutTicket? statut)
    {
        await service.VerifierActif();
        var d1 = du ?? DateOnly.FromDateTime(DateTime.Today);
        var d2 = au ?? d1;
        var r = db.TicketsPos.AsNoTracking().Where(t => t.Date >= d1 && t.Date <= d2 && (statut == null || t.Statut == statut));
        if (!string.IsNullOrWhiteSpace(q)) r = r.Where(t => t.Numero.Contains(q) || t.ClientNom.ToLower().Contains(q.ToLower()));
        return await r.OrderByDescending(t => t.Id).Take(500).Select(t => new
        {
            t.Id, t.Numero, t.Date, t.DateHeure, t.ClientNom, t.TotalTtc, t.Statut, t.Utilisateur, Caisse = t.Caisse == null ? null : t.Caisse.Libelle,
            t.RemplaceParId, t.RemplaceId, t.NbModifications, t.FactureId, t.TierId,
            Facture = db.Documents.Where(d => d.Id == t.FactureId).Select(d => d.Numero).FirstOrDefault(), Session = db.SessionsPos.Where(x => x.Id == t.SessionPosId).Select(x => new { x.Numero, x.Statut }).FirstOrDefault(),
            Articles = t.Lignes.Count, Paiements = t.Paiements.Select(x => x.ModePaiement!.Libelle).ToList()
        }).ToListAsync();
    }

    /// <summary>Ticket complet (affichage et impression du reçu, avec les réglages d'impression).</summary>
    [HttpGet("tickets/{id:int}")]
    public async Task<ActionResult<object>> Ticket(int id)
    {
        var t = await db.TicketsPos.AsNoTracking().Include(x => x.Lignes).Include(x => x.Paiements).ThenInclude(x => x.ModePaiement)
            .Include(x => x.Paiements).ThenInclude(x => x.Banque)
            .Include(x => x.Caisse).Include(x => x.Tier).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        var caissier = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == t.Utilisateur).Select(u => u.NomComplet).FirstOrDefaultAsync();
        return new
        {
            t.Id, t.Numero, t.Date, t.DateHeure, t.ClientNom, ClientMf = t.Tier?.MatriculeFiscal, t.Statut, t.TotalHt, t.TotalTva, t.TotalRemise, t.Timbre, t.TotalTtc,
            t.MontantRecu, t.MontantRendu, t.Notes, t.MotifAnnulation, Caisse = t.Caisse?.Libelle, Caissier = caissier ?? t.Utilisateur,
            t.RemiseGlobalePct, t.TierId, t.RemplaceId, t.RemplaceParId, t.SessionPosId, t.NbModifications, t.ModifieLe, t.FactureId,
            Facture = await db.Documents.Where(d => d.Id == t.FactureId).Select(d => d.Numero).FirstOrDefaultAsync(),
            Session = await db.SessionsPos.Where(x => x.Id == t.SessionPosId).Select(x => x.Numero).FirstOrDefaultAsync(),
            SessionStatut = await db.SessionsPos.Where(x => x.Id == t.SessionPosId).Select(x => (StatutSessionPos?)x.Statut).FirstOrDefaultAsync(),
            SessionCourante = await service.SessionCourante(t.SessionPosId),
            Modifications = await db.ModificationsTicket.AsNoTracking().Where(m => m.TicketId == t.Id).OrderBy(m => m.Id)
                .Select(m => new { m.Date, m.Utilisateur, m.AncienTotal, m.NouveauTotal, m.Difference, m.Reglement, m.Motif, m.AncienContenu }).ToListAsync(),
            Lignes = t.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.ArticleId, l.Code, l.Designation, l.Quantite, l.PrixUnitaireTtc, l.RemisePct, l.TauxTva, l.MontantRemise,
                l.MontantRemiseGlobale, l.MontantTtc, l.NumerosSerie }),
            Paiements = t.Paiements.Select(x => new { Mode = x.ModePaiement!.Libelle, x.Montant, x.Reference, Especes = x.ModePaiement.Especes,
                x.ModePaiement.Cheque, x.ModePaiement.Carte, Banque = x.Banque == null ? null : x.Banque.Nom, x.Tireur }),
            Tva = PosCalculs.RecapTva(t.Lignes).Select(x => new { x.Taux, x.Ht, x.Tva, x.Ttc }),
        };
    }

    /// <summary>Modification sur place (privilège « modification ») : la différence est réglée dans la session ouverte, sinon par une caisse.</summary>
    [Droit(ActionDroit.Modifier), HttpPost("tickets/{id:int}/modifier")]
    public async Task<object> Modifier(int id, ModificationTicketSaisie s)
    {
        var (t, m) = await service.Modifier(id, s);
        return new { t.Id, t.Numero, t.TotalTtc, m.AncienTotal, m.Difference, m.Reglement, Rendu = m.Difference < 0 ? -m.Difference : 0m };
    }

    public record AnnulationSaisie(string? Motif);

    /// <summary>Client de la facture d'un ticket : existant (TierId) ou créé à la volée (NouveauClient).</summary>
    public record FactureTicketSaisie(int? TierId, Tier? NouveauClient);

    /// <summary>Facture du ticket à la demande du client (droit de création des factures ; création du client avec le droit Tiers).</summary>
    [HttpPost("tickets/{id:int}/facturer")]
    public async Task<object> Facturer(int id, FactureTicketSaisie s, [FromServices] DocumentService documents, [FromServices] Droits droits)
    {
        await service.VerifierActif();
        await droits.Exiger(Modules.Factures, ActionDroit.Creer);
        if (s.NouveauClient != null && !string.IsNullOrWhiteSpace(s.NouveauClient.RaisonSociale)) await droits.Exiger(Modules.Tiers, ActionDroit.Creer);
        var f = await documents.FacturerTicket(id, s.TierId, s.NouveauClient, User.Identity?.Name);
        return new { f.Id, f.Numero, f.TotalTtc, f.Statut };
    }

    [Droit(ActionDroit.Supprimer), HttpPost("tickets/{id:int}/annuler")]
    public async Task<object> Annuler(int id, AnnulationSaisie s) { var t = await service.Annuler(id, s.Motif); return new { t.Id, t.Statut }; }

    // ------------------------------------------------------------------ Sessions de caisse
    async Task<object?> SessionVue(SessionPos? s) => s == null ? null : new
    {
        s.Id, s.Numero, s.Ouverture, s.FondInitial, s.Statut,
        NbTickets = await db.TicketsPos.CountAsync(t => t.SessionPosId == s.Id && t.Statut == StatutTicket.Valide),
        Total = await db.TicketsPos.Where(t => t.SessionPosId == s.Id && t.Statut == StatutTicket.Valide).SumAsync(t => (decimal?)t.TotalTtc) ?? 0,
        Modes = (await service.Attendus(s)).Select(a => new { Mode = a.Mode.Libelle, a.Mode.Especes, a.Mode.Cheque, a.Mode.Carte, Montant = a.Theorique, a.Nombre })
    };

    /// <summary>Chèques et talons (cartes, tickets…) de la session, transmis avec elle à la caisse destinataire.</summary>
    /// <summary>Comptes bancaires de la société, pour créditer les paiements par carte (réception de session).</summary>
    [LectureLibre, HttpGet("comptes-banque")]
    public async Task<object> ComptesBanque() =>
        await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Libelle }).ToListAsync();

    /// <summary>Lisibles par le caissier de la session, par les caisses destinataires autorisées et par l'administrateur.</summary>
    [LectureLibre, HttpGet("sessions/{id:int}/pieces")]
    public async Task<object> Pieces(int id)
    {
        var session = await db.SessionsPos.AsNoTracking().Where(s => s.Id == id).Select(s => new { s.UtilisateurId, s.CaisseDestinationId }).FirstOrDefaultAsync()
                      ?? throw new ErreurMetier("Session introuvable.");
        var moi = int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var v) ? v : 0;
        if (session.UtilisateurId != moi && !User.IsInRole(nameof(RoleUtilisateur.Admin)))
        {
            var mes = await caisses.Autorisees();
            if (mes != null && !mes.Contains(session.CaisseDestinationId ?? 0)) throw new ErreurDroit("Cette session ne vous concerne pas.");
        }
        return await service.PiecesSession(id).AsNoTracking().OrderBy(x => x.ModePaiementId).ThenBy(x => x.Id)
        .Select(x => new
        {
            x.Id, x.ModePaiementId, Mode = x.ModePaiement!.Libelle, x.ModePaiement.Cheque, x.ModePaiement.Carte, x.Montant, x.Reference,
            Banque = x.Banque == null ? null : x.Banque.Nom, x.Tireur, x.DateEcheance, x.Recu,
            x.CompteBanqueId, CompteBanque = x.CompteBanque == null ? null : x.CompteBanque.Libelle,
            Ticket = db.TicketsPos.Where(t => t.Id == x.TicketId).Select(t => t.Numero).FirstOrDefault()
        }).ToListAsync();
    }

    [HttpGet("session")]
    public async Task<object?> SessionCourante() { await service.VerifierActif(); return await SessionVue(await service.SessionOuverte()); }

    [Droit(ActionDroit.Creer), HttpPost("session/ouvrir")]
    public async Task<object?> Ouvrir(OuvertureSession s) => await SessionVue(await service.Ouvrir(s));

    /// <summary>Montants attendus par mode pour la clôture.</summary>
    [HttpGet("sessions/{id:int}/attendus")]
    public async Task<object> Attendus(int id)
    {
        var s = await db.SessionsPos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Session introuvable.");
        return (await service.Attendus(s)).Select(a => new { ModePaiementId = a.Mode.Id, Mode = a.Mode.Libelle, a.Mode.Especes, a.Theorique, a.Nombre });
    }

    [Droit(ActionDroit.Creer), HttpPost("sessions/{id:int}/cloturer")]
    public async Task<object> Cloturer(int id, ClotureSession s) { var x = await service.Cloturer(id, s); return new { x.Id, x.Statut }; }

    [Droit(ActionDroit.Creer), HttpPost("sessions/{id:int}/remettre")]
    public async Task<object> Remettre(int id, RemiseSession s) { var x = await service.Remettre(id, s); return new { x.Id, x.Statut }; }

    /// <summary>Droit vérifié par le service : modification sur la caisse destinataire (module Caisse actif), sinon sur le POS.</summary>
    [ModuleDynamique, HttpPost("sessions/{id:int}/receptionner")]
    public async Task<object> Receptionner(int id, ReceptionSession s) { var x = await service.Receptionner(id, s); return new { x.Id, x.Statut }; }

    /// <summary>
    /// <paramref name="vue"/> : « mes » (mes sessions), « a-recevoir » (remises aux caisses auxquelles j'ai accès), « toutes » (administrateur : toutes).
    /// </summary>
    [LectureLibre, HttpGet("sessions")]
    public async Task<object> Sessions(string vue = "mes")
    {
        var moi = int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var v) ? v : 0;
        var q = db.SessionsPos.AsNoTracking().AsQueryable();
        if (vue == "a-recevoir")
        {
            var mes = await caisses.Autorisees();
            q = q.Where(s => s.Statut == StatutSessionPos.EnTransfert && (mes == null || mes.Contains(s.CaisseDestinationId ?? 0)));
        }
        else if (vue == "toutes" && User.IsInRole(nameof(RoleUtilisateur.Admin))) { }
        else q = q.Where(s => s.UtilisateurId == moi);
        return await q.OrderByDescending(s => s.Id).Take(300).Select(s => new
        {
            s.Id, s.Numero, s.Utilisateur, s.Ouverture, s.Fermeture, s.FondInitial, s.Statut, s.NbTickets, s.TotalVentes, s.MotifRefus,
            s.CaisseDestinationId, CaisseDestination = s.CaisseDestination == null ? null : s.CaisseDestination.Libelle, s.RemiseLe, s.ReceptionneePar, s.ReceptionneeLe,
            Modes = s.Modes.Select(m => new { m.ModePaiementId, Mode = m.ModePaiement!.Libelle, m.ModePaiement.Especes, m.Theorique, m.Compte, m.Recu, m.Nombre }).ToList()
        }).ToListAsync();
    }

    /// <summary>Caisses vers lesquelles un caissier peut remettre sa session (toutes les caisses actives).</summary>
    [LectureLibre, HttpGet("caisses-destination")]
    public async Task<object> CaissesDestination() => await db.Caisses.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code)
        .Select(c => new { c.Id, c.Code, c.Libelle, Responsable = c.Responsable == null ? null : c.Responsable.NomComplet }).ToListAsync();

    [HttpGet("rapport")]
    public async Task<object> Rapport(DateOnly? date, int? caisseId, string? utilisateur, int? sessionId)
    {
        await service.VerifierActif();
        return await service.Rapport(date ?? DateOnly.FromDateTime(DateTime.Today), caisseId, utilisateur, sessionId);
    }
}

/// <summary>Étiquettes articles : données à imprimer selon un modèle.</summary>
[ApiController]
[Route("api/etiquettes")]
[Module(Modules.Etiquettes)]
public class EtiquettesController(ErpDbContext db) : ControllerBase
{
    [LectureLibre, HttpGet("modeles")]
    public async Task<List<ModeleEtiquette>> Modeles() =>
        await db.ModelesEtiquette.AsNoTracking().Where(m => m.Actif).OrderByDescending(m => m.ParDefaut).ThenBy(m => m.Nom).ToListAsync();

    /// <summary>Lots en stock et numéros de série disponibles d'un article, pour choisir les étiquettes à imprimer.</summary>
    [HttpGet("tracabilite/{articleId:int}")]
    public async Task<object> Tracabilite(int articleId)
    {
        var a = await db.Articles.AsNoTracking().Where(x => x.Id == articleId).Select(x => new { x.Id, x.Code, x.Designation, x.Suivi }).FirstOrDefaultAsync()
                ?? throw new ErreurMetier("Article introuvable.");
        var stocks = await db.Stocks.AsNoTracking().Where(l => l.ArticleId == articleId && l.LotId != null)
            .GroupBy(l => l.LotId!.Value).Select(g => new { LotId = g.Key, Quantite = g.Sum(l => l.Quantite) }).ToListAsync();
        var parLot = stocks.ToDictionary(x => x.LotId, x => x.Quantite);
        var lots = (await db.Lots.AsNoTracking().Where(l => l.ArticleId == articleId).OrderByDescending(l => l.DateReception).ThenBy(l => l.Numero)
                .Select(l => new { l.Id, l.Numero, l.DateExpiration, l.DateFabrication }).ToListAsync())
            .Select(l => new { l.Id, l.Numero, l.DateExpiration, l.DateFabrication, Stock = parLot.GetValueOrDefault(l.Id) })
            .Where(l => l.Stock > 0).ToList();
        var series = await db.NumerosSerie.AsNoTracking().Where(n => n.ArticleId == articleId && n.Statut == StatutSerie.EnStock)
            .OrderBy(n => n.Numero).Select(n => new { n.Id, n.Numero, n.DateExpiration }).Take(2000).ToListAsync();
        return new { a.Id, a.Code, a.Designation, Suivi = a.Suivi.ToString(), Lots = lots, Series = series };
    }

    private sealed record Demande(int ArticleId, int Qte, string? Lot = null, DateOnly? Expiration = null, string? Serie = null, decimal? PrixLotHt = null);

    /// <summary>
    /// <paramref name="articles"/> : « id:quantité,… » ; <paramref name="lots"/> : « lotId:quantité,… » (étiquettes du lot, avec son numéro et sa date d'expiration) ;
    /// <paramref name="series"/> : « serieId,… » (une étiquette par numéro de série) ; ou <paramref name="receptionId"/> : une étiquette par unité reçue,
    /// avec le lot ou le numéro de série reçu. <paramref name="codeBarre"/> = « tracabilite » : le code-barres porte le n° de série ou de lot.
    /// </summary>
    [HttpGet]
    public async Task<object> Donnees(string? articles, string? lots, string? series, int? receptionId, int? modeleId, string? codeBarre)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EtiquettesActive) throw new ErreurMetier("L'impression d'étiquettes est désactivée (Administration › Modules).");
        var demandes = new List<Demande>();
        static IEnumerable<(int Id, int Qte)> Paires(string? txt)
        {
            foreach (var part in (txt ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var x = part.Split(':');
                if (int.TryParse(x[0], out var id)) yield return (id, x.Length > 1 && int.TryParse(x[1], out var n) ? n : 1);
            }
        }
        if (receptionId != null)
        {
            var lignes = await db.Receptions.AsNoTracking().Where(r => r.Id == receptionId).SelectMany(r => r.Lignes)
                .Select(l => new { l.ArticleId, l.Quantite, l.NumeroLot, l.DateExpiration, l.NumerosSerie, l.PrixVenteLot }).ToListAsync();
            foreach (var l in lignes)
            {
                var numeros = (l.NumerosSerie ?? "").Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (numeros.Length > 0)
                    demandes.AddRange(numeros.Select(n => new Demande(l.ArticleId, 1, l.NumeroLot, l.DateExpiration, n, l.PrixVenteLot)));
                else
                    demandes.Add(new Demande(l.ArticleId, (int)Math.Ceiling(l.Quantite), string.IsNullOrWhiteSpace(l.NumeroLot) ? null : l.NumeroLot, l.DateExpiration, null, l.PrixVenteLot));
            }
        }
        else
        {
            demandes.AddRange(Paires(articles).Select(x => new Demande(x.Id, x.Qte)));
            var parLot = Paires(lots).ToList();
            if (parLot.Count > 0)
            {
                var ids = parLot.Select(x => x.Id).ToList();
                var lotsDb = await db.Lots.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id);
                demandes.AddRange(parLot.Where(x => lotsDb.ContainsKey(x.Id)).Select(x =>
                {
                    var l = lotsDb[x.Id];
                    return new Demande(l.ArticleId, x.Qte, l.Numero, l.DateExpiration, null, l.PrixVenteHt);
                }));
            }
            var idsSerie = Paires(series).Select(x => x.Id).ToList();
            if (idsSerie.Count > 0)
            {
                var ns = await db.NumerosSerie.AsNoTracking().Where(n => idsSerie.Contains(n.Id)).ToListAsync();
                var lotIds = ns.Where(n => n.LotId != null).Select(n => n.LotId!.Value).Distinct().ToList();
                var lotsSerie = await db.Lots.AsNoTracking().Where(l => lotIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id);
                demandes.AddRange(ns.OrderBy(n => idsSerie.IndexOf(n.Id)).Select(n =>
                {
                    var l = n.LotId != null ? lotsSerie.GetValueOrDefault(n.LotId.Value) : null;
                    return new Demande(n.ArticleId, 1, l?.Numero, n.DateExpiration ?? l?.DateExpiration, n.Numero, l?.PrixVenteHt);
                }));
            }
        }
        if (demandes.Sum(x => x.Qte) > 2000) throw new ErreurMetier("2 000 étiquettes au plus par impression.");
        var idsArt = demandes.Select(x => x.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Include(a => a.Famille).Include(a => a.Unite)
            .Where(a => idsArt.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var modele = await db.ModelesEtiquette.AsNoTracking().Where(m => modeleId == null ? m.ParDefaut : m.Id == modeleId).FirstOrDefaultAsync()
                     ?? await db.ModelesEtiquette.AsNoTracking().FirstOrDefaultAsync()
                     ?? throw new ErreurMetier("Aucun modèle d'étiquette (Administration › Modules › Étiquettes).");
        var societe = await db.Societes.AsNoTracking().Select(s => s.RaisonSociale).FirstOrDefaultAsync();
        var surTracabilite = string.Equals(codeBarre, "tracabilite", StringComparison.OrdinalIgnoreCase);
        return new
        {
            Modele = modele, Societe = societe,
            Etiquettes = demandes.Where(x => arts.ContainsKey(x.ArticleId) && x.Qte > 0).Select(x =>
            {
                var a = arts[x.ArticleId];
                var taux = a.TauxTva?.Taux ?? 0;
                var ht = x.PrixLotHt ?? StockCalculs.PrixVente(a);
                var ttc = x.PrixLotHt != null ? Montant.A3(x.PrixLotHt.Value * (1 + taux / 100)) : PosCalculs.PrixTtc(a, taux);
                var trace = x.Serie ?? x.Lot;
                return new
                {
                    a.Id, a.Code, a.Designation, CodeBarre = surTracabilite && trace != null ? trace : a.CodeBarre,
                    Famille = a.Famille?.Libelle, Unite = a.Unite?.Code,
                    PrixHt = ht, PrixTtc = ttc, Quantite = x.Qte,
                    Lot = x.Lot, Serie = x.Serie, DateExpiration = x.Expiration
                };
            })
        };
    }
}

[Route("api/param/modeles-etiquettes")] public class ModelesEtiquetteController(ErpDbContext db) : CrudController<ModeleEtiquette>(db);
