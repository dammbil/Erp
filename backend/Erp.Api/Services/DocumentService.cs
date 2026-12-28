using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneSaisie(int? ArticleId, string? CodeArticle, string Designation, string? Unite, decimal Quantite,
    decimal PrixUnitaireHt, decimal RemisePct, int? TauxTvaId, int? LotId = null, string? NumerosSerie = null, decimal CoutUnitaire = 0, int? LigneBonStockId = null, bool Location = false);

public record DocumentSaisie(TypeDocument Type, int TierId, DateOnly Date, DateOnly? DateEcheance, int? ModePaiementId,
    int? ConditionPaiementId, string? ReferenceClient, string? Objet, decimal RemiseGlobalePct, bool AppliquerTimbre,
    string? Notes, int? DocumentOrigineId, List<LigneSaisie> Lignes, int? DepotId = null);

public record GenerationTraites(int NbEcheances, DateOnly PremiereEcheance, int IntervalleJours, string? LieuCreation);

public class DocumentService(ErpDbContext db, SequenceService sequences, TierService tiers, StockService stock, AccesDepots acces)
{
    public static string CodeSequence(TypeDocument t) => t switch
    {
        TypeDocument.Devis => "DEV", TypeDocument.Avoir => "AVO", TypeDocument.Commande => "CMD", _ => "FAC"
    };

    public Task<Document?> Charger(int id) => db.Documents
        .Include(d => d.Lignes.OrderBy(l => l.Ordre)).ThenInclude(l => l.Article)
        .Include(d => d.Lignes).ThenInclude(l => l.Lot)
        .Include(d => d.Tier).ThenInclude(t => t!.RegimeFiscal)
        .Include(d => d.Tier).ThenInclude(t => t!.Comptes).ThenInclude(c => c.Banque)
        .Include(d => d.ModePaiement).Include(d => d.ConditionPaiement).Include(d => d.TauxRetenue)
        .Include(d => d.DocumentOrigine).Include(d => d.Depot)
        .FirstOrDefaultAsync(d => d.Id == id);

    async Task Appliquer(Document doc, DocumentSaisie s)
    {
        var tier = await db.Tiers.Include(t => t.RegimeFiscal).Include(t => t.TauxRetenue)
                       .FirstOrDefaultAsync(t => t.Id == s.TierId) ?? throw new ErreurMetier("Tiers introuvable.");
        // Nouvelle pièce (ou changement de tiers) : interdite avec un tiers bloqué ou inactif ; l'avoir reste possible pour solder son compte
        if ((doc.Id == 0 || doc.TierId != tier.Id) && s.Type != TypeDocument.Avoir)
            RegleTiers.ExigerUtilisable(tier, s.Type switch { TypeDocument.Devis => "un devis", TypeDocument.Commande => "une commande", _ => "une facture" });
        var p = await db.Parametres.FirstAsync();
        doc.Type = s.Type;
        doc.TierId = tier.Id;
        doc.Tier = tier;
        doc.Date = s.Date;
        doc.ModePaiementId = s.ModePaiementId ?? tier.ModePaiementId;
        doc.ConditionPaiementId = s.ConditionPaiementId ?? tier.ConditionPaiementId;
        if (s.DateEcheance.HasValue) doc.DateEcheance = s.DateEcheance;
        else if (doc.ConditionPaiementId != null)
            doc.DateEcheance = (await db.ConditionsPaiement.FindAsync(doc.ConditionPaiementId))!.Echeance(s.Date);
        else doc.DateEcheance = s.Date.AddDays(p.EcheanceDefautJours);
        doc.ReferenceClient = s.ReferenceClient;
        doc.Objet = s.Objet;
        doc.RemiseGlobalePct = s.RemiseGlobalePct;
        doc.AppliquerTimbre = s.AppliquerTimbre;
        doc.Notes = s.Notes;
        if (s.DocumentOrigineId != null) doc.DocumentOrigineId = s.DocumentOrigineId;
        doc.ExonereTva = tier.ExonereTva;
        doc.MentionFiscale = tier.RegimeFiscal?.MentionFacture;
        doc.TauxRetenueId = tier.SoumisRetenue ? tier.TauxRetenueId : null;
        doc.TauxRetenue = tier.SoumisRetenue ? tier.TauxRetenue : null;

        // Devis et commande ne touchent pas au stock : pas de dépôt (il se choisit au bon de livraison),
        // et un commercial sans accès aux dépôts peut les préparer.
        var sansDepot = s.Type is TypeDocument.Devis or TypeDocument.Commande;
        if (s.DepotId != null && !sansDepot) await acces.Verifier(s.DepotId);
        var autorises = await acces.Depots();
        doc.DepotId = sansDepot ? null : s.DepotId ?? await db.Depots.Where(d => d.Actif && (autorises == null || autorises.Contains(d.Id)))
            .OrderByDescending(d => d.ParDefaut).Select(d => (int?)d.Id).FirstOrDefaultAsync();

        var tvas = await db.TauxTva.ToDictionaryAsync(t => t.Id);
        var artIds = s.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => artIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        // Avoir : retour d'un article déjà vendu, accepté même s'il est passé depuis en « achat seulement »
        if (s.Type != TypeDocument.Avoir && arts.Values.FirstOrDefault(a => !a.Vendable) is { } achatSeul)
            throw new ErreurMetier($"{achatSeul.Code} est un article d'achat seulement : il ne peut pas être vendu.");
        db.LignesDocument.RemoveRange(doc.Lignes);
        doc.Lignes = s.Lignes.Select((l, i) => new LigneDocument
        {
            Ordre = i + 1,
            ArticleId = l.ArticleId,
            CodeArticle = l.CodeArticle,
            Designation = l.Designation,
            Unite = l.Unite,
            Quantite = l.Quantite,
            PrixUnitaireHt = l.PrixUnitaireHt,
            RemisePct = l.RemisePct,
            TauxTvaId = l.TauxTvaId,
            TauxTvaValeur = l.TauxTvaId != null && tvas.TryGetValue(l.TauxTvaId.Value, out var tv) ? tv.Taux : 0,
            LotId = l.LotId,
            LigneBonStockId = l.LigneBonStockId,
            Location = l.Location,
            NumerosSerie = string.IsNullOrWhiteSpace(l.NumerosSerie) ? null : string.Join(",", StockCalculs.DecouperSeries(l.NumerosSerie)),
            // Coût estimé (définitif à la validation, selon la valorisation du stock)
            CoutUnitaire = l.Location ? 0 : l.CoutUnitaire > 0 ? l.CoutUnitaire
                : l.ArticleId != null && arts.TryGetValue(l.ArticleId.Value, out var ar) ? StockCalculs.CoutReference(ar) : 0
        }).ToList();
        CalculDocument.Recalculer(doc, p, tier);
    }

    public async Task<Document> Creer(DocumentSaisie s, string? utilisateur)
    {
        var doc = new Document { CreePar = utilisateur };
        await Appliquer(doc, s);
        db.Documents.Add(doc);
        await db.SaveChangesAsync();
        return doc;
    }

    public async Task<Document> Modifier(int id, DocumentSaisie s)
    {
        var doc = await db.Documents.Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == id)
                  ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Statut != StatutDocument.Brouillon)
            throw new ErreurMetier("Seul un brouillon peut être modifié. Pour corriger une facture validée, établissez un avoir.");
        await Appliquer(doc, s with { Type = doc.Type });
        await db.SaveChangesAsync();
        return doc;
    }

    public async Task Supprimer(int id)
    {
        var doc = await db.Documents.FindAsync(id) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Statut != StatutDocument.Brouillon)
            throw new ErreurMetier("Un document validé ne peut pas être supprimé (numérotation continue). Établissez un avoir ou annulez le devis.");
        db.Documents.Remove(doc);
        // Facture d'un ticket de caisse : le ticket redevient facturable (et modifiable)
        if (doc.TicketPosId != null) await db.TicketsPos.Where(t => t.FactureId == id).ExecuteUpdateAsync(x => x.SetProperty(t => t.FactureId, (int?)null));
        // Les bons de livraison repris par ce brouillon redeviennent à facturer
        await db.BonsStock.Where(b => b.FactureId == id).ExecuteUpdateAsync(x => x.SetProperty(b => b.FactureId, (int?)null));
        // Location : la période facturée par ce brouillon redevient à facturer
        await db.LignesBonStock.Where(l => l.FactureId == id).ExecuteUpdateAsync(x => x.SetProperty(l => l.FactureId, (int?)null));
        var periodes = await db.FacturesLocation.Where(f => f.DocumentId == id).ToListAsync();
        foreach (var c in periodes.Select(f => f.ContratLocationId).Distinct())
        {
            var contrat = await db.ContratsLocation.FindAsync(c);
            var reste = await db.FacturesLocation.Where(f => f.ContratLocationId == c && f.DocumentId != id).Select(f => (DateOnly?)f.Au).MaxAsync();
            if (contrat != null)
            {
                contrat.FactureJusquau = reste;
                if (contrat.Statut == StatutContratLocation.Termine) { contrat.Statut = StatutContratLocation.EnCours; contrat.ClotureLe = null; }
            }
        }
        db.FacturesLocation.RemoveRange(periodes);
        await db.SaveChangesAsync();
    }

    public async Task<Document> Valider(int id)
    {
        var doc = await Charger(id) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Statut != StatutDocument.Brouillon) throw new ErreurMetier("Ce document est déjà validé.");
        if (doc.Lignes.Count == 0) throw new ErreurMetier("Le document ne contient aucune ligne.");
        var t = doc.Tier!;
        if (t.Bloque && doc.Type is TypeDocument.Facture or TypeDocument.Commande) throw new ErreurMetier("Ce client est bloqué.");
        var p = await db.Parametres.FirstAsync();
        if (doc.Type == TypeDocument.Facture)
        {
            if (t.EstProspect || !t.EstClient) { t.EstClient = true; t.EstProspect = false; } // facturé : le prospect devient client
            var enc = await tiers.Encours(t.Id, t.PlafondEncours);
            if (doc.TicketPosId == null && p.BloquerDepassementEncours && t.PlafondEncours > 0 && enc.Encours + doc.TotalTtc > t.PlafondEncours)
                throw new ErreurMetier($"Plafond d'encours dépassé ({enc.Encours:0.000} + {doc.TotalTtc:0.000} > {t.PlafondEncours:0.000}).");
        }

        // Prix plancher
        var ids = doc.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        if (doc.Type != TypeDocument.Avoir && doc.TicketPosId == null)   // ticket : vente déjà conclue au comptoir
            foreach (var l in doc.Lignes.Where(l => l.ArticleId != null && !l.Location))
            {
                var a = arts[l.ArticleId!.Value];
                var net = l.PrixUnitaireHt * (1 - l.RemisePct / 100) * (1 - doc.RemiseGlobalePct / 100);
                if (a.PrixVenteMinHt > 0 && net < a.PrixVenteMinHt)
                    throw new ErreurMetier($"{a.Code} : prix net {net:0.000} inférieur au prix plancher {a.PrixVenteMinHt:0.000}.");
            }

        await using var tx = await db.Database.BeginTransactionAsync();
        // Commande client rouverte : elle garde son numéro
        if (doc.Type != TypeDocument.Commande || doc.Numero == null) doc.Numero = await sequences.Suivant(CodeSequence(doc.Type), doc.Date);

        // Les factures et avoirs ne mouvementent pas le stock : les sorties et retours passent par les bons de livraison
        // et de retour (le coût de revient vient du bon) ; sinon coût de référence de l'article, pour le calcul de marge.
        var lignesBon = doc.Lignes.Where(l => l.LigneBonStockId != null).Select(l => l.LigneBonStockId!.Value).ToList();
        var couts = await db.LignesBonStock.AsNoTracking().Where(l => lignesBon.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.CoutUnitaire ?? 0);
        foreach (var l in doc.Lignes.Where(l => l.ArticleId != null && !l.Location))
        {
            if (l.LigneBonStockId != null && couts.TryGetValue(l.LigneBonStockId.Value, out var c) && c > 0) l.CoutUnitaire = c;
            else if (l.CoutUnitaire == 0) l.CoutUnitaire = StockCalculs.CoutReference(arts[l.ArticleId!.Value]);
        }
        var bons = await db.LignesBonStock.Where(l => lignesBon.Contains(l.Id)).Select(l => l.BonStockId).Distinct().ToListAsync();
        await db.BonsStock.Where(b => bons.Contains(b.Id)).ExecuteUpdateAsync(x => x.SetProperty(b => b.Statut, StatutBonStock.Facture));
        doc.StockMouvemente = false;
        doc.Statut = StatutDocument.Valide;
        doc.ValideLe = DateTime.UtcNow;
        doc.ClientNom = t.NomComplet;
        doc.ClientIdentifiant = t.IdentifiantFiscal;
        doc.ClientAdresse = t.AdresseComplete;
        if (doc.TicketPosId != null) { doc.MontantRegle = doc.TotalTtc; doc.Statut = StatutDocument.Paye; }   // déjà encaissée au comptoir
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return doc;
    }

    /// <summary>
    /// Réouverture d'une pièce validée (facture, avoir, devis) pour la modifier ou la supprimer : autorisée seulement pour la dernière
    /// pièce numérotée de sa série, sans règlement, imputation, traite, facture électronique transmise ni écriture comptable validée.
    /// Le numéro est rendu à la séquence : la pièce le reprendra à la prochaine validation, la numérotation reste continue.
    /// </summary>
    public async Task<Document> Rouvrir(int id, string? utilisateur)
    {
        var doc = await db.Documents.FirstOrDefaultAsync(d => d.Id == id) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Type == TypeDocument.Commande) return await RouvrirCommande(doc);
        if (doc.Statut == StatutDocument.Brouillon) throw new ErreurMetier("Ce document est déjà en brouillon.");
        if (doc.TicketPosId == null && (doc.Statut is StatutDocument.PayePartiel or StatutDocument.Paye || doc.MontantRegle != 0))
            throw new ErreurMetier("Ce document a reçu des règlements ou des imputations : supprimez-les d'abord.");
        if (doc.TicketPosId != null && doc.Statut == StatutDocument.Paye) { doc.MontantRegle = 0; doc.Statut = StatutDocument.Valide; }   // réglée par le ticket
        if (doc.Statut != StatutDocument.Valide) throw new ErreurMetier("Seul un document validé peut être rouvert (pas un devis transformé ou annulé).");
        if (await db.Imputations.AnyAsync(x => x.FactureId == id || x.AvoirId == id))
            throw new ErreurMetier("Ce document est lettré avec un règlement ou un avoir : supprimez d'abord l'imputation.");
        if (await db.Traites.AnyAsync(t => t.DocumentId == id && t.Statut != StatutTraite.Annulee))
            throw new ErreurMetier("Des traites ont été émises sur cette facture : annulez-les d'abord.");
        if (await db.Documents.AnyAsync(d => d.DocumentOrigineId == id && d.Type != TypeDocument.Devis && d.Statut != StatutDocument.Annule))
            throw new ErreurMetier("Une commande, une facture ou un avoir a été établi à partir de ce document : supprimez-le d'abord.");
        if (await db.BonsStock.AnyAsync(b => b.DocumentOrigineId == id && b.Statut != StatutBonStock.Annule))
            throw new ErreurMetier("Des bons de livraison ont été établis à partir de ce document : supprimez-les ou annulez-les d'abord.");
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(x => x.DocumentId == id);
        if (ef != null && ef.Statut is StatutEfacture.Envoye or StatutEfacture.Accepte)
            throw new ErreurMetier("La facture électronique a été transmise à l'administration : la correction passe par un avoir.");
        var cle = $"FV:{id}";
        if (await db.Ecritures.AnyAsync(e => e.CleSource == cle && e.Statut == StatutEcriture.Validee))
            throw new ErreurMetier("L'écriture comptable de ce document est validée : contre-passez-la d'abord (Comptabilité › Écritures).");

        await using var tx = await db.Database.BeginTransactionAsync();
        if (!await sequences.Liberer(CodeSequence(doc.Type), doc.Numero, doc.Date))
            throw new ErreurMetier($"Seule la dernière pièce numérotée de la série peut être rouverte (numérotation continue) : {doc.Numero} a été suivie d'un autre numéro. Établissez un avoir.");
        var numero = doc.Numero;
        doc.Numero = null;
        doc.Statut = StatutDocument.Brouillon;
        doc.ValideLe = null;
        // Les bons de livraison facturés redeviennent « validés » tant que la facture est en brouillon
        var lignesBon = await db.LignesDocument.Where(l => l.DocumentId == id && l.LigneBonStockId != null).Select(l => l.LigneBonStockId!.Value).ToListAsync();
        var bons = await db.LignesBonStock.Where(l => lignesBon.Contains(l.Id)).Select(l => l.BonStockId).Distinct().ToListAsync();
        await db.BonsStock.Where(b => bons.Contains(b.Id) && b.Statut == StatutBonStock.Facture).ExecuteUpdateAsync(x => x.SetProperty(b => b.Statut, StatutBonStock.Valide));
        // JoFotara : le compteur ICV et l'UUID déjà attribués sont conservés pour la prochaine génération (pas de trou dans l'ICV) ;
        // le XML devient obsolète et sera régénéré. Sans ICV (El Fatoora), la préparation non transmise est supprimée.
        if (ef is { Icv: not null }) { ef.Xml = ""; ef.Statut = StatutEfacture.Genere; ef.Message = "Pièce rouverte : XML à régénérer."; }
        else if (ef != null) db.FacturesElectroniques.Remove(ef);
        await db.Ecritures.Where(e => e.CleSource == cle && e.Statut == StatutEcriture.Brouillard).ExecuteDeleteAsync();
        db.JournalEfacture.Add(new JournalEfacture { DocumentId = id, Utilisateur = utilisateur, Operation = "Réouverture", Message = $"{numero} rouvert en brouillon (numéro rendu à la séquence)." });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return doc;
    }

    public async Task<Document> Annuler(int id)
    {
        var doc = await db.Documents.FindAsync(id) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Type is not (TypeDocument.Devis or TypeDocument.Commande))
            throw new ErreurMetier("Une facture validée ne s'annule pas : établissez un avoir.");
        if (doc.Type == TypeDocument.Commande && await db.BonsStock.AnyAsync(b => b.DocumentOrigineId == id && b.Statut != StatutBonStock.Annule && b.Statut != StatutBonStock.Brouillon))
            throw new ErreurMetier("Cette commande a déjà été (partiellement) livrée : annulez d'abord ses bons de livraison, ou soldez-la.");
        if (doc.Type == TypeDocument.Commande)   // ses bons de livraison brouillons n'ont plus d'objet
            await db.BonsStock.Where(b => b.DocumentOrigineId == id && b.Statut == StatutBonStock.Brouillon).ExecuteDeleteAsync();
        doc.Statut = StatutDocument.Annule;
        await db.SaveChangesAsync();
        return doc;
    }

    DocumentSaisie Copie(Document src, TypeDocument type) => new(type, src.TierId, DateOnly.FromDateTime(DateTime.Today), null,
        src.ModePaiementId, src.ConditionPaiementId, src.ReferenceClient, src.Objet, src.RemiseGlobalePct,
        src.AppliquerTimbre, src.Notes, src.Id,
        src.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneSaisie(l.ArticleId, l.CodeArticle, l.Designation, l.Unite,
            l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId,
            l.LotId, l.NumerosSerie, type == TypeDocument.Avoir ? l.CoutUnitaire : 0, null, l.Location)).ToList(),
        src.DepotId);

    /// <summary>
    /// Devis ou commande → facture. Une commande déjà (partiellement) livrée se facture par ses bons de livraison
    /// (Ventes › Bons de livraison › Facturer), pour ne pas facturer deux fois.
    /// </summary>
    public async Task<Document> TransformerEnFacture(int devisId, string? utilisateur)
    {
        var devis = await Charger(devisId) ?? throw new ErreurMetier("Devis introuvable.");
        if (devis.Type is not (TypeDocument.Devis or TypeDocument.Commande)) throw new ErreurMetier("Seul un devis ou une commande se transforme en facture.");
        if (devis.Statut is StatutDocument.Transforme or StatutDocument.Annule) throw new ErreurMetier("Document déjà transformé ou annulé.");
        if (devis.Statut == StatutDocument.Brouillon) throw new ErreurMetier("Validez d'abord le document.");
        if (devis.Type == TypeDocument.Commande && await db.BonsStock.AnyAsync(b => b.DocumentOrigineId == devisId && b.Statut != StatutBonStock.Annule))
            throw new ErreurMetier("Cette commande a des bons de livraison : facturez-la à partir de ses bons de livraison.");
        var f = await Creer(Copie(devis, TypeDocument.Facture) with { AppliquerTimbre = true }, utilisateur);
        devis.Statut = StatutDocument.Transforme;
        await db.SaveChangesAsync();
        return f;
    }

    /// <summary>
    /// Facture d'un ticket de caisse, à la demande du client : client existant ou créé à la volée (le ticket lui est rattaché),
    /// lignes et remises du ticket (prix TTC ramenés en HT), sans timbre, validée et réglée d'office par le ticket.
    /// </summary>
    public async Task<Document> FacturerTicket(int ticketId, int? tierId, Tier? nouveau, string? utilisateur)
    {
        var t = await db.TicketsPos.Include(x => x.Lignes).Include(x => x.Paiements).ThenInclude(x => x.ModePaiement)
            .FirstOrDefaultAsync(x => x.Id == ticketId) ?? throw new ErreurMetier("Ticket introuvable.");
        if (t.Statut != StatutTicket.Valide) throw new ErreurMetier("Ticket annulé : il ne se facture pas.");
        if (t.FactureId != null)
        {
            var num = await db.Documents.Where(d => d.Id == t.FactureId).Select(d => d.Numero).FirstOrDefaultAsync();
            throw new ErreurMetier($"Ce ticket est déjà facturé ({num ?? "facture brouillon"}).");
        }
        var p = await db.Parametres.FirstAsync();
        Tier client;
        if (nouveau != null && !string.IsNullOrWhiteSpace(nouveau.RaisonSociale))
        {
            nouveau.EstClient = true; nouveau.EstProspect = false; nouveau.EstFournisseur = false;
            client = await tiers.Creer(nouveau);
        }
        else
        {
            client = await db.Tiers.FindAsync(tierId ?? t.TierId ?? 0) ?? throw new ErreurMetier("Choisissez ou créez le client à facturer.");
            if (client.Id == p.PosClientId) throw new ErreurMetier("Choisissez le client réel (pas le client comptant du point de vente) ou créez-le.");
        }
        RegleTiers.ExigerUtilisable(client, "une facture");

        var taux = await db.TauxTva.AsNoTracking().ToListAsync();
        var articles = t.Lignes.Select(l => l.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.Unite).Where(a => articles.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        int? TauxId(LigneTicket l) =>
            arts.TryGetValue(l.ArticleId, out var a) && a.TauxTvaId != null && taux.Any(x => x.Id == a.TauxTvaId && x.Taux == l.TauxTva)
                ? a.TauxTvaId : taux.Where(x => x.Taux == l.TauxTva).OrderByDescending(x => x.ParDefaut).Select(x => (int?)x.Id).FirstOrDefault();
        var modes = t.Paiements.Where(x => x.Montant > 0).OrderByDescending(x => x.Montant).ToList();
        var notes = $"Facture du ticket de caisse {t.Numero} du {t.Date:dd/MM/yyyy}, réglé au comptoir"
            + (modes.Count > 0 ? " (" + string.Join(", ", modes.Select(x => x.ModePaiement?.Libelle).Distinct()) + ")" : "") + ".";
        var saisie = new DocumentSaisie(TypeDocument.Facture, client.Id, DateOnly.FromDateTime(DateTime.Today), null, modes.FirstOrDefault()?.ModePaiementId,
            null, t.Numero, null, t.RemiseGlobalePct, false, notes, null,
            t.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneSaisie(l.ArticleId, l.Code, l.Designation,
                arts.TryGetValue(l.ArticleId, out var a) ? a.Unite?.Code : null, l.Quantite,
                Montant.A3(l.PrixUnitaireTtc / (1 + l.TauxTva / 100)), l.RemisePct, TauxId(l), null, l.NumerosSerie, l.CoutUnitaire)).ToList(),
            t.DepotId);
        var doc = await Creer(saisie, utilisateur);
        doc.TicketPosId = t.Id;
        t.FactureId = doc.Id;
        t.TierId = client.Id;
        t.ClientNom = client.NomComplet;
        await db.SaveChangesAsync();
        try { return await Valider(doc.Id); }
        catch (ErreurMetier e) { throw new ErreurMetier($"Facture {doc.Reference} créée en brouillon mais non validée : {e.Message}"); }
    }

    /// <summary>Devis validé → bon de commande client (brouillon) ; le devis passe « transformé ».</summary>
    public async Task<Document> TransformerEnCommande(int devisId, string? utilisateur)
    {
        var devis = await Charger(devisId) ?? throw new ErreurMetier("Devis introuvable.");
        if (devis.Type != TypeDocument.Devis) throw new ErreurMetier("Seul un devis se transforme en commande.");
        if (devis.Statut != StatutDocument.Valide) throw new ErreurMetier("Seul un devis validé (ni transformé ni annulé) peut devenir une commande.");
        if (await db.BonsStock.AnyAsync(b => b.DocumentOrigineId == devisId && b.Statut != StatutBonStock.Annule))
            throw new ErreurMetier("Ce devis est déjà livré par des bons de livraison : facturez-les directement.");
        var c = await Creer(Copie(devis, TypeDocument.Commande) with { AppliquerTimbre = false }, utilisateur);
        devis.Statut = StatutDocument.Transforme;
        await db.SaveChangesAsync();
        return c;
    }

    /// <summary>
    /// Avancement des livraisons d'une commande client, recalculé depuis ses bons de livraison validés (non annulés) :
    /// quantités livrées réparties sur les lignes du même article (dans l'ordre), statut Valide / Partiellement livrée / Livrée.
    /// </summary>
    public async Task MajLivraisonsCommande(int commandeId)
    {
        var c = await db.Documents.Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == commandeId);
        if (c == null || c.Type != TypeDocument.Commande || c.Statut is StatutDocument.Brouillon or StatutDocument.Annule) return;
        var livre = await db.LignesBonStock.AsNoTracking()
            .Where(l => db.BonsStock.Any(b => b.Id == l.BonStockId && b.DocumentOrigineId == commandeId && b.Type == TypeBonStock.Livraison
                && (b.Statut == StatutBonStock.Valide || b.Statut == StatutBonStock.Facture)))
            .GroupBy(l => new { l.ArticleId, D = l.ArticleId == null ? l.Designation : null })
            .Select(g => new { g.Key.ArticleId, g.Key.D, Q = g.Sum(l => l.Quantite) }).ToListAsync();
        foreach (var l in c.Lignes) l.QuantiteLivree = 0;
        foreach (var x in livre)
        {
            var reste = x.Q;
            var lignes = c.Lignes.Where(l => x.ArticleId != null ? l.ArticleId == x.ArticleId : l.ArticleId == null && l.Designation == x.D).OrderBy(l => l.Ordre).ToList();
            for (var i = 0; i < lignes.Count && reste > 0; i++)
            {
                var q = i == lignes.Count - 1 ? reste : Math.Min(reste, lignes[i].Quantite);
                lignes[i].QuantiteLivree = q;
                reste -= q;
            }
        }
        if (c.Statut != StatutDocument.Transforme)
        {
            var aLivrer = c.Lignes.Where(l => l.Quantite > 0).ToList();
            c.Statut = aLivrer.All(l => l.QuantiteLivree >= l.Quantite) && aLivrer.Count > 0 ? StatutDocument.Livre
                : aLivrer.Any(l => l.QuantiteLivree > 0) ? StatutDocument.PartiellementLivre : StatutDocument.Valide;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Réouverture d'une commande client :
    /// annulée → validée de nouveau (livraisons recomptées) ; soldée → reliquat de nouveau attendu ;
    /// validée sans livraison → brouillon modifiable (elle garde son numéro).
    /// </summary>
    async Task<Document> RouvrirCommande(Document c)
    {
        switch (c.Statut)
        {
            case StatutDocument.Brouillon:
                throw new ErreurMetier("Cette commande est déjà en brouillon.");
            case StatutDocument.Transforme:
                throw new ErreurMetier("Cette commande est facturée : supprimez ou rouvrez d'abord la facture.");
            case StatutDocument.PartiellementLivre:
                throw new ErreurMetier("Cette commande est déjà ouverte (livrée en partie) : le reliquat peut être livré. Pour la modifier, supprimez d'abord ses bons de livraison.");
            case StatutDocument.Annule:
            case StatutDocument.Livre:
                var avant = c.Statut;
                if (c.Numero == null) { c.Statut = StatutDocument.Brouillon; break; }
                c.Statut = StatutDocument.Valide;
                await db.SaveChangesAsync();
                await MajLivraisonsCommande(c.Id);
                if (avant == StatutDocument.Livre && c.Statut == StatutDocument.Livre)
                    throw new ErreurMetier("Cette commande est entièrement livrée : rien à rouvrir. Supprimez ou annulez d'abord un bon de livraison.");
                c.Notes = string.Join("\n", new[] { c.Notes, $"Rouverte le {DateTime.Today:dd/MM/yyyy}." }.Where(x => !string.IsNullOrWhiteSpace(x)));
                break;
            default:   // validée
                if (await db.BonsStock.AnyAsync(b => b.DocumentOrigineId == c.Id && b.Statut != StatutBonStock.Annule && b.Statut != StatutBonStock.Brouillon))
                    throw new ErreurMetier("Des bons de livraison ont été établis pour cette commande : supprimez-les ou annulez-les d'abord.");
                if (await db.Documents.AnyAsync(d => d.DocumentOrigineId == c.Id && d.Type != TypeDocument.Devis && d.Statut != StatutDocument.Annule))
                    throw new ErreurMetier("Une facture a été établie à partir de cette commande : supprimez-la d'abord.");
                c.Statut = StatutDocument.Brouillon;
                c.ValideLe = null;
                break;
        }
        await db.SaveChangesAsync();
        return c;
    }

    /// <summary>Commande soldée sans tout livrer (reliquat abandonné) : elle passe « livrée ».</summary>
    public async Task<Document> SolderCommande(int id)
    {
        var c = await db.Documents.FindAsync(id) ?? throw new ErreurMetier("Commande introuvable.");
        if (c.Type != TypeDocument.Commande || c.Statut != StatutDocument.PartiellementLivre)
            throw new ErreurMetier("Seule une commande partiellement livrée peut être soldée.");
        c.Statut = StatutDocument.Livre;
        c.Notes = string.Join("\n", new[] { c.Notes, $"Soldée le {DateTime.Today:dd/MM/yyyy} : reliquat abandonné." }.Where(x => !string.IsNullOrWhiteSpace(x)));
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<Document> Dupliquer(int id, string? utilisateur)
    {
        var src = await Charger(id) ?? throw new ErreurMetier("Document introuvable.");
        return await Creer(Copie(src, src.Type) with { DocumentOrigineId = null }, utilisateur);
    }

    public async Task<Document> CreerAvoir(int factureId, string? utilisateur)
    {
        var f = await Charger(factureId) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Type != TypeDocument.Facture || !f.EstComptable) throw new ErreurMetier("Un avoir s'établit sur une facture validée.");
        if (f.TicketPosId != null)
            throw new ErreurMetier("Facture d'un ticket de caisse : un retour ou un remboursement passe par le point de vente (modification ou annulation du ticket), après réouverture et suppression de la facture.");
        var p = await db.Parametres.FirstAsync();
        return await Creer(Copie(f, TypeDocument.Avoir) with { AppliquerTimbre = p.TimbreSurAvoir && f.AppliquerTimbre }, utilisateur);
    }

    /// <summary>Impute (compense) un avoir validé sur une facture du même client.</summary>
    public async Task ImputerAvoir(int avoirId, int factureId, decimal montant)
    {
        var a = await db.Documents.FindAsync(avoirId) ?? throw new ErreurMetier("Avoir introuvable.");
        var f = await db.Documents.FindAsync(factureId) ?? throw new ErreurMetier("Facture introuvable.");
        if (a.Type != TypeDocument.Avoir || !a.EstComptable) throw new ErreurMetier("L'avoir doit être validé.");
        if (f.Type != TypeDocument.Facture || !f.EstComptable) throw new ErreurMetier("La facture doit être validée.");
        if (a.TierId != f.TierId) throw new ErreurMetier("L'avoir et la facture doivent concerner le même client.");
        montant = Montant.A3(montant);
        if (montant <= 0 || montant > a.ResteAPayer || montant > f.ResteAPayer)
            throw new ErreurMetier($"Montant invalide (disponible sur l'avoir : {a.ResteAPayer:0.000}, reste facture : {f.ResteAPayer:0.000}).");
        db.Imputations.Add(new Imputation { AvoirId = a.Id, FactureId = f.Id, Montant = montant });
        a.MontantRegle += montant;
        f.MontantRegle += montant;
        CalculDocument.MajStatutPaiement(a);
        CalculDocument.MajStatutPaiement(f);
        await db.SaveChangesAsync();
    }

    public async Task<List<Traite>> GenererTraites(int factureId, GenerationTraites g)
    {
        var f = await Charger(factureId) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Type != TypeDocument.Facture || !f.EstComptable) throw new ErreurMetier("Les traites se génèrent sur une facture validée.");
        var dejaEmis = await db.Traites.Where(t => t.DocumentId == f.Id && t.Statut != StatutTraite.Annulee).SumAsync(t => t.Montant);
        var reste = f.ResteAPayer - f.RetenuePrevue - dejaEmis;
        if (reste <= 0) throw new ErreurMetier("Aucun montant restant à couvrir par des traites.");
        var p = await db.Parametres.FirstAsync();
        var t = f.Tier!;
        var rib = t.Comptes.FirstOrDefault(c => c.Principal) ?? t.Comptes.FirstOrDefault();

        await using var tx = await db.Database.BeginTransactionAsync();
        var res = new List<Traite>();
        foreach (var (ech, m) in CalculDocument.Echeancier(reste, g.NbEcheances, g.PremiereEcheance, g.IntervalleJours))
        {
            var tr = new Traite
            {
                Numero = await sequences.Suivant("TRA", f.Date),
                DocumentId = f.Id, TierId = t.Id, Montant = m,
                DateCreation = DateOnly.FromDateTime(DateTime.Today), DateEcheance = ech,
                LieuCreation = g.LieuCreation ?? p.TraiteLieuCreation,
                BanqueId = rib?.BanqueId, Agence = rib?.Agence, RibTire = rib?.Rib,
                NomTire = t.NomComplet, AdresseTire = t.AdresseComplete
            };
            db.Traites.Add(tr);
            res.Add(tr);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return res;
    }
}
