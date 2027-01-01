using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using static Erp.Core.Services.Traduction;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Arguments d'un outil : période, texte recherché (client, article…), nombre de lignes.</summary>
public record ArgsOutil(DateOnly Du, DateOnly Au, string? Recherche, int Limite = 10);

/// <summary>Résultat compact : phrase de synthèse, tableau court et lien vers l'écran de l'ERP.</summary>
public record ResultatOutil(string Titre, string Reponse, string[] Colonnes, List<object?[]> Lignes, string? Lien = null);

/// <summary>
/// Outils de l'assistant : requêtes de lecture seule, agrégées côté serveur (jamais de données brutes envoyées au LLM),
/// limitées aux dépôts de l'utilisateur. Le contrôle des droits par module est fait par <see cref="AssistantService"/>.
/// </summary>
public class AssistantOutils(ErpDbContext db, AccesDepots acces, Droits droits, ParcService parc, ComptabiliteService compta)
{
    static readonly StatutDocument[] Comptables = [StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye];
    static string M(decimal v) => v.ToString("N3", Culture);
    static string P(ArgsOutil a) => a.Du.Year <= 2000 ? F($"au {a.Au:dd/MM/yyyy}") : a.Du == a.Au ? F($"le {a.Du:dd/MM/yyyy}") : F($"du {a.Du:dd/MM/yyyy} au {a.Au:dd/MM/yyyy}");
    static string Like(string s) => s.Trim().ToLower();

    async Task<string> Devise() => await db.Societes.AsNoTracking().Select(s => s.Devise).FirstOrDefaultAsync() ?? "";

    public async Task<ResultatOutil> Executer(string outil, ArgsOutil a) => outil switch
    {
        "ventes_ca" => await VentesCa(a),
        "factures_liste" => await FacturesListe(a),
        "impayes_clients" => await ImpayesClients(a),
        "tiers_fiche" => await TiersFiche(a),
        "dettes_fournisseurs" => await DettesFournisseurs(a),
        "achats" => await Achats(a),
        "commandes_fournisseurs" => await CommandesFournisseurs(a),
        "devis_ouverts" => await DevisOuverts(a),
        "stock_alertes" => await StockAlertes(a),
        "stock_article" => await StockArticle(a),
        "valeur_stock" => await ValeurStock(a),
        "top_articles" => await TopArticles(a),
        "marges" => await Marges(a),
        "tresorerie" => await Tresorerie(a),
        "encaissements" => await Encaissements(a),
        "pos_ventes" => await PosVentes(a),
        "rh_effectif" => await RhEffectif(a),
        "rh_absences" => await RhAbsences(a),
        "rh_presence" => await RhPresence(a),
        "paie_masse" => await PaieMasse(a),
        "fabrication_of" => await Fabrication(a),
        "location" => await Location(a),
        "restauration" => await Restauration(a),
        "btp_chantiers" => await Chantiers(a),
        "analytique" => await Analytique(a),
        "efacture" => await Efacture(a),
        "liste_clients" => await ListeTiers(a, true),
        "liste_fournisseurs" => await ListeTiers(a, false),
        "liste_articles" => await ListeArticles(a),
        "liste_employes" => await ListeEmployes(a),
        "paiements_fournisseurs" => await PaiementsFournisseurs(a),
        "receptions" => await Receptions(a),
        "mouvements_stock" => await MouvementsStock(a),
        "lots_expiration" => await LotsExpiration(a),
        "traites" => await Traites(a),
        "contrats_echeance" => await ContratsEcheance(a),
        "contrats_commerciaux" => await ContratsCommerciaux(a),
        "resume" => await Resume(a),
        "compte_courant" => await CompteCourant(a),
        "etat_caisse" => await EtatCaisse(a),
        "releve_tiers" => await ReleveTiers(a),
        "previsions_tresorerie" => await PrevisionsTresorerie(a),
        "tva_periode" => await TvaPeriode(a),
        "cheques_impayes" => await ChequesImpayes(a),
        "comparaison_ca" => await ComparaisonCa(a),
        "echeances_clients" => await EcheancesClients(a),
        "alertes" => await Alertes(a),
        "resultat_comptable" => await ResultatComptable(a),
        "gmao_demandes" => await GmaoDemandes(a),
        "gmao_ordres" => await GmaoOrdres(a),
        "gmao_preventif" => await GmaoPreventif(a),
        "gmao_equipements" => await GmaoEquipements(a),
        "gmao_indicateurs" => await GmaoIndicateurs(a),
        "gmao_alarmes" => await GmaoAlarmes(a),
        "immo_registre" => await ImmoRegistre(a),
        "immo_dotations" => await ImmoDotations(a),
        "parc_vehicules" => await ParcVehicules(a),
        "parc_echeances" => await ParcEcheances(a),
        "parc_carburant" => await ParcCarburant(a),
        "parc_couts" => await ParcCouts(a),
        "parc_sinistres" => await ParcSinistres(a),
        "parc_reservations" => await ParcReservations(a),
        "commandes_clients" => await CommandesClients(a),
        "livraisons" => await Livraisons(a),
        "inventaires" => await Inventaires(a),
        "demandes_transfert" => await DemandesTransfert(a),
        "retenues_source" => await RetenuesSource(a),
        "ordres_paiement" => await OrdresPaiement(a),
        "compta_a_valider" => await ComptaAValider(a),
        "balance_comptable" => await BalanceComptable(a),
        "solde_compte" => await SoldeCompte(a),
        "comptes_auxiliaires" => await ComptesAuxiliaires(a),
        "situations_btp" => await SituationsBtp(a),
        "tiers_bloques" => await TiersBloques(a),
        "articles_inactifs" => await ArticlesInactifs(a),
        _ => throw new ErreurMetier(T("Outil inconnu.")),
    };

    async Task<ResultatOutil> VentesCa(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null
            && d.Date >= a.Du && d.Date <= a.Au && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)));
        var fac = await q.Where(d => d.Type == TypeDocument.Facture).SumAsync(d => (decimal?)d.TotalHt) ?? 0;
        var av = await q.Where(d => d.Type == TypeDocument.Avoir).SumAsync(d => (decimal?)d.TotalHt) ?? 0;
        var nb = await q.CountAsync(d => d.Type == TypeDocument.Facture);
        var top = await q.GroupBy(d => d.Tier!.RaisonSociale)
            .Select(g => new { Client = g.Key, Ht = g.Sum(d => d.Type == TypeDocument.Facture ? d.TotalHt : -d.TotalHt), Nb = g.Count() })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new(T("Chiffre d'affaires"), F($"Chiffre d'affaires HT {P(a)} : {M(fac - av)} {dev} ({nb} facture(s), avoirs {M(av)} {dev})."),
            [T("Client"), F($"CA HT ({dev})"), T("Pièces")], top.Select(x => new object?[] { x.Client, x.Ht, x.Nb }).ToList(), "/documents/factures");
    }

    async Task<ResultatOutil> FacturesListe(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir)
            && d.Date >= a.Du && d.Date <= a.Au && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(d => d.Tier!.RaisonSociale.ToLower().Contains(r) || (d.Numero ?? "").ToLower().Contains(r)); }
        var nb = await q.CountAsync();
        var ttc = await q.SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalTtc : d.TotalTtc)) ?? 0;
        var limite = Math.Max(a.Limite, 15);
        var l = await q.OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(limite)
            .Select(d => new { d.Id, d.Numero, d.Type, Client = d.Tier!.RaisonSociale, d.Date, d.TotalTtc, Reste = d.TotalTtc - d.MontantRegle, d.Statut }).ToListAsync();
        string Etat(StatutDocument s) => s switch { StatutDocument.Paye => T("Payée"), StatutDocument.PayePartiel => T("Payée en partie"), _ => T("À encaisser") };
        return new(T("Factures"), nb == 0 ? F($"Aucune facture validée {P(a)}.") : F($"{nb} pièce(s) {P(a)}, total {M(ttc)} {dev} TTC") + (nb > limite ? F($" (les {limite} plus récentes ci-dessous).") : "."),
            [T("Pièce"), T("Client"), T("Date"), F($"TTC ({dev})"), F($"Reste ({dev})"), T("État")],
            l.Select(x => new object?[] { (x.Type == TypeDocument.Avoir ? T("Avoir ") : "") + x.Numero, x.Client, x.Date, x.TotalTtc, x.Type == TypeDocument.Avoir ? 0m : x.Reste, Etat(x.Statut) }).ToList(),
            "/documents/factures");
    }

    async Task<ResultatOutil> ImpayesClients(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(d => d.Tier!.RaisonSociale.ToLower().Contains(r)); }
        var total = await q.SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var echu = await q.Where(d => d.DateEcheance < auj).SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var nb = await q.CountAsync();
        var l = await q.OrderBy(d => d.DateEcheance ?? d.Date).Take(a.Limite)
            .Select(d => new { d.Numero, Client = d.Tier!.RaisonSociale, d.DateEcheance, Reste = d.TotalTtc - d.MontantRegle }).ToListAsync();
        return new(T("Factures clients impayées"), F($"{nb} facture(s) non soldée(s) : reste à encaisser {M(total)} {dev}, dont {M(echu)} {dev} échu."),
            [T("Facture"), T("Client"), T("Échéance"), F($"Reste ({dev})")], l.Select(x => new object?[] { x.Numero, x.Client, x.DateEcheance, x.Reste }).ToList(), "/reglements");
    }

    async Task<ResultatOutil> TiersFiche(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche)) return new(T("Fiche tiers"), T("Précisez le nom ou le code du client ou du fournisseur, par exemple : « situation du client Dupont »."), [], []);
        var dev = await Devise();
        var like = Like(a.Recherche);
        var t = await db.Tiers.AsNoTracking().Where(x => x.RaisonSociale.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || (x.NomCommercial ?? "").ToLower().Contains(like))
            .OrderByDescending(x => x.Actif).ThenBy(x => x.RaisonSociale).FirstOrDefaultAsync();
        if (t == null) return new(T("Fiche tiers"), F($"Aucun tiers ne correspond à « {a.Recherche} »."), [], []);
        // Chaque partie de la fiche suit le droit de son module : ventes (factures), achats (factures fournisseurs)
        var voirVentes = await droits.Peut(Modules.Factures, ActionDroit.Lire);
        var voirAchats = await droits.Peut(Modules.FacturesFournisseurs, ActionDroit.Lire);
        var ventes = db.Documents.AsNoTracking().Where(d => voirVentes && d.TierId == t.Id && Comptables.Contains(d.Statut));
        var encours = await ventes.Where(d => d.Type == TypeDocument.Facture).SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var ca = await ventes.Where(d => d.Date >= a.Du && d.Date <= a.Au).SumAsync(d => (decimal?)(d.Type == TypeDocument.Facture ? d.TotalHt : d.Type == TypeDocument.Avoir ? -d.TotalHt : 0)) ?? 0;
        var dette = await db.FacturesAchat.AsNoTracking().Where(f => voirAchats && f.FournisseurId == t.Id && !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel))
            .SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)) ?? 0;
        var der = await ventes.Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir)).OrderByDescending(d => d.Date).Take(a.Limite)
            .Select(d => new { d.Numero, d.Type, d.Date, d.TotalTtc, Reste = d.TotalTtc - d.MontantRegle }).ToListAsync();
        var role = string.Join(T(" et "), new[] { t.EstClient ? T("client") : null, t.EstFournisseur ? T("fournisseur") : null }.Where(x => x != null));
        return new($"{t.RaisonSociale} ({t.Code})",
            $"{t.RaisonSociale} ({role}{(t.Bloque ? T(", bloqué") : "")}{(t.Actif ? "" : T(", inactif"))})"
            + (voirVentes ? F($" — encours client {M(encours)} {dev}") + (t.PlafondEncours > 0 ? F($" sur un plafond de {M(t.PlafondEncours)}") : "") + F($", CA HT {P(a)} {M(ca)} {dev}") : "")
            + (t.EstFournisseur && voirAchats ? F($", reste à lui payer {M(dette)} {dev}") : "") + (t.Telephone != null ? F($". Tél. {t.Telephone}") : "") + ".",
            [T("Pièce"), T("Type"), T("Date"), F($"TTC ({dev})"), F($"Reste ({dev})")], der.Select(x => new object?[] { x.Numero, T(x.Type.ToString()), x.Date, x.TotalTtc, x.Reste }).ToList(),
            $"/tiers/{t.Id}");
    }

    async Task<ResultatOutil> DettesFournisseurs(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var q = db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(f => f.Fournisseur!.RaisonSociale.ToLower().Contains(r)); }
        var total = await q.SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)) ?? 0;
        var echu = await q.Where(f => f.DateEcheance < auj).SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)) ?? 0;
        var l = await q.OrderBy(f => f.DateEcheance ?? f.Date).Take(a.Limite)
            .Select(f => new { f.Numero, f.NumeroFournisseur, Fournisseur = f.Fournisseur!.RaisonSociale, f.DateEcheance, Reste = f.TotalTtc - f.MontantRegle }).ToListAsync();
        return new(T("Dettes fournisseurs"), F($"Reste à payer aux fournisseurs : {M(total)} {dev}, dont {M(echu)} {dev} échu ({await q.CountAsync()} facture(s))."),
            [T("Facture"), T("N° fournisseur"), T("Fournisseur"), T("Échéance"), F($"Reste ({dev})")],
            l.Select(x => new object?[] { x.Numero, x.NumeroFournisseur, x.Fournisseur, x.DateEcheance, x.Reste }).ToList(), "/achats/echeancier");
    }

    async Task<ResultatOutil> Achats(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.FacturesAchat.AsNoTracking().Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= a.Du && f.Date <= a.Au);
        var ht = await q.SumAsync(f => (decimal?)(f.EstAvoir ? -f.TotalHt : f.TotalHt)) ?? 0;
        var top = await q.GroupBy(f => f.Fournisseur!.RaisonSociale).Select(g => new { F = g.Key, Ht = g.Sum(f => f.EstAvoir ? -f.TotalHt : f.TotalHt), Nb = g.Count() })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new(T("Achats"), F($"Achats HT {P(a)} : {M(ht)} {dev} ({await q.CountAsync()} facture(s) fournisseurs)."),
            [T("Fournisseur"), F($"HT ({dev})"), T("Factures")], top.Select(x => new object?[] { x.F, x.Ht, x.Nb }).ToList(), "/achats/factures");
    }

    async Task<ResultatOutil> CommandesFournisseurs(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.BonsCommande.AsNoTracking().Where(b => (b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu)
            && (depots == null || depots.Contains(b.DepotId)));
        var l = await q.OrderBy(b => b.DateLivraisonPrevue ?? b.Date).Take(a.Limite)
            .Select(b => new { b.Numero, F = b.Fournisseur!.RaisonSociale, b.Date, b.DateLivraisonPrevue, b.Statut, b.TotalTtc }).ToListAsync();
        return new(T("Commandes fournisseurs en attente"), F($"{await q.CountAsync()} commande(s) en attente de réception pour {M(await q.SumAsync(b => (decimal?)b.TotalTtc) ?? 0)} {dev} TTC."),
            [T("Commande"), T("Fournisseur"), T("Date"), T("Livraison prévue"), T("État"), F($"TTC ({dev})")],
            l.Select(x => new object?[] { x.Numero, x.F, x.Date, x.DateLivraisonPrevue, x.Statut == StatutBonCommande.PartiellementRecu ? T("Reçue en partie") : T("Validée"), x.TotalTtc }).ToList(),
            "/achats/commandes");
    }

    async Task<ResultatOutil> DevisOuverts(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide);
        var l = await q.OrderByDescending(d => d.Date).Take(a.Limite).Select(d => new { d.Numero, C = d.Tier!.RaisonSociale, d.Date, d.TotalHt }).ToListAsync();
        return new(T("Devis en cours"), F($"{await q.CountAsync()} devis validé(s) non transformé(s), pour {M(await q.SumAsync(d => (decimal?)d.TotalHt) ?? 0)} {dev} HT."),
            [T("Devis"), T("Client"), T("Date"), F($"HT ({dev})")], l.Select(x => new object?[] { x.Numero, x.C, x.Date, x.TotalHt }).ToList(), "/documents/devis");
    }

    async Task<IQueryable<StockLigne>> Stocks()
    {
        var depots = await acces.Depots();
        return db.Stocks.AsNoTracking().Where(s => !s.Depot!.Virtuel && (depots == null || depots.Contains(s.DepotId)));
    }

    async Task<ResultatOutil> StockAlertes(ArgsOutil a)
    {
        var st = await Stocks();
        var l = await db.Articles.AsNoTracking().Where(x => x.Actif && x.GereStock && !x.EstModele)
            .Select(x => new { x.Code, x.Designation, x.StockMin, Qte = st.Where(s => s.ArticleId == x.Id).Sum(s => (decimal?)s.Quantite) ?? 0 })
            .Where(x => x.Qte <= 0 || (x.StockMin > 0 && x.Qte < x.StockMin)).OrderBy(x => x.Qte).Take(a.Limite + 1).ToListAsync();
        var ruptures = l.Count(x => x.Qte <= 0);
        return new(T("Alertes de stock"), l.Count == 0 ? T("Aucun article en rupture ni sous le stock minimum.")
                : F($"{(l.Count > a.Limite ? T("Plus de ") + a.Limite : l.Count.ToString())} article(s) en alerte, dont {ruptures} en rupture (dépôts autorisés)."),
            [T("Code"), T("Article"), T("Stock"), T("Minimum")], l.Take(a.Limite).Select(x => new object?[] { x.Code, x.Designation, x.Qte, x.StockMin }).ToList(), "/stock/etat?alerte=sousMin");
    }

    async Task<ResultatOutil> StockArticle(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche)) return new(T("Stock d'un article"), T("Précisez l'article, par exemple : « stock de l'article ciment »."), [], []);
        var like = Like(a.Recherche);
        var art = await db.Articles.AsNoTracking().Where(x => !x.EstModele && (x.Designation.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || x.CodeBarre == a.Recherche))
            .OrderByDescending(x => x.Actif).ThenBy(x => x.Designation.Length).FirstOrDefaultAsync();
        if (art == null) return new(T("Stock d'un article"), F($"Aucun article ne correspond à « {a.Recherche} »."), [], []);
        var dev = await Devise();
        var par = await (await Stocks()).Where(s => s.ArticleId == art.Id).GroupBy(s => s.Depot!.Libelle)
            .Select(g => new { Depot = g.Key, Qte = g.Sum(s => s.Quantite) }).OrderByDescending(x => x.Qte).ToListAsync();
        var tot = par.Sum(x => x.Qte);
        return new($"{art.Designation} ({art.Code})", F($"{art.Designation} : {tot:0.###} en stock (dépôts autorisés), valeur {M(tot * art.CoutMoyen)} {dev} au coût moyen")
            + (art.StockMin > 0 ? F($", minimum {art.StockMin:0.###}") : "") + F($", prix de vente HT {M(art.PrixVenteHt)} {dev}."),
            [T("Dépôt"), T("Quantité")], par.Select(x => new object?[] { x.Depot, x.Qte }).ToList(), $"/articles/{art.Id}");
    }

    async Task<ResultatOutil> ValeurStock(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await (await Stocks()).GroupBy(s => s.Depot!.Libelle)
            .Select(g => new { Depot = g.Key, Valeur = g.Sum(s => s.Quantite * s.Article!.CoutMoyen), Articles = g.Select(s => s.ArticleId).Distinct().Count() })
            .OrderByDescending(x => x.Valeur).ToListAsync();
        return new(T("Valeur du stock"), F($"Valeur du stock au coût moyen : {M(l.Sum(x => x.Valeur))} {dev} ({l.Count} dépôt(s) autorisé(s))."),
            [T("Dépôt"), F($"Valeur ({dev})"), T("Articles")], l.Select(x => new object?[] { x.Depot, x.Valeur, x.Articles }).ToList(), "/stock/etat");
    }

    async Task<ResultatOutil> TopArticles(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await db.LignesDocument.AsNoTracking().Where(x => x.ArticleId != null && db.Documents.Any(d => d.Id == x.DocumentId && Comptables.Contains(d.Statut)
                && d.Type == TypeDocument.Facture && d.TicketPosId == null && d.Date >= a.Du && d.Date <= a.Au))
            .GroupBy(x => new { x.CodeArticle, x.Designation }).Select(g => new { g.Key.CodeArticle, g.Key.Designation, Q = g.Sum(x => x.Quantite), Ht = g.Sum(x => x.MontantHt) })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new(T("Articles les plus vendus"), l.Count == 0 ? F($"Aucune vente facturée {P(a)}.") : F($"{l[0].Designation} est l'article le plus vendu {P(a)} ({M(l[0].Ht)} {dev} HT)."),
            [T("Code"), T("Article"), T("Quantité"), F($"HT ({dev})")], l.Select(x => new object?[] { x.CodeArticle, x.Designation, x.Q, x.Ht }).ToList(), "/marges");
    }

    async Task<ResultatOutil> Marges(ArgsOutil a)
    {
        var dev = await Devise();
        var parArticle = await db.LignesDocument.AsNoTracking()
            .Join(db.Documents.Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null && d.Date >= a.Du && d.Date <= a.Au),
                x => x.DocumentId, d => d.Id, (x, d) => new { Signe = d.Type == TypeDocument.Avoir ? -1m : 1m, x.MontantHt, Cout = x.CoutUnitaire * x.Quantite, x.Designation })
            .GroupBy(x => x.Designation).Select(g => new { A = g.Key, Ht = g.Sum(x => x.Signe * x.MontantHt), Mg = g.Sum(x => x.Signe * (x.MontantHt - x.Cout)) }).ToListAsync();
        var ventes = parArticle.Sum(x => x.Ht);
        var couts = ventes - parArticle.Sum(x => x.Mg);
        var marge = ventes - couts;
        var top = parArticle.OrderByDescending(x => x.Mg).Take(a.Limite).ToList();
        return new(T("Marge brute"), F($"Marge brute {P(a)} : {M(marge)} {dev} sur {M(ventes)} {dev} de ventes HT ({(ventes == 0 ? 0 : marge / ventes * 100):0.#} %)."),
            [T("Article"), F($"Ventes HT ({dev})"), F($"Marge ({dev})")], top.Select(x => new object?[] { x.A, x.Ht, x.Mg }).ToList(), "/marges");
    }

    async Task<ResultatOutil> Tresorerie(ArgsOutil a)
    {
        var dev = await Devise();
        var banques = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif)
            .Select(c => new { c.Libelle, Solde = c.SoldeOuverture + (db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0) }).ToListAsync();
        var voirCaisses = await droits.Peut(Modules.Caisse, ActionDroit.Lire) && await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync();
        var caisses = await db.Caisses.AsNoTracking().Where(c => voirCaisses && c.Actif)
            .Select(c => new { c.Libelle, Solde = c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0) }).ToListAsync();
        var lignes = banques.Select(b => new object?[] { T("Banque"), b.Libelle, b.Solde }).Concat(caisses.Select(c => new object?[] { T("Caisse"), c.Libelle, c.Solde })).ToList();
        return new(T("Trésorerie"), F($"Trésorerie au {a.Au:dd/MM/yyyy} : banques {M(banques.Sum(x => x.Solde))} {dev}, caisses {M(caisses.Sum(x => x.Solde))} {dev}, ")
            + F($"total {M(banques.Sum(x => x.Solde) + caisses.Sum(x => x.Solde))} {dev}."), [T("Type"), T("Compte"), F($"Solde ({dev})")], lignes, "/banque");
    }

    async Task<ResultatOutil> Encaissements(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.Reglements.AsNoTracking().Where(r => r.Date >= a.Du && r.Date <= a.Au);
        var l = await q.GroupBy(r => r.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Montant = g.Sum(r => r.Montant), Nb = g.Count() })
            .OrderByDescending(x => x.Montant).ToListAsync();
        return new(T("Encaissements"), F($"Règlements clients {P(a)} : {M(l.Sum(x => x.Montant))} {dev} ({l.Sum(x => x.Nb)} règlement(s))."),
            [T("Mode"), F($"Montant ({dev})"), T("Nombre")], l.Select(x => new object?[] { x.Mode, x.Montant, x.Nb }).ToList(), "/reglements");
    }

    async Task<ResultatOutil> PosVentes(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= a.Du && t.Date <= a.Au && (depots == null || depots.Contains(t.DepotId)));
        var l = await q.GroupBy(t => t.Depot!.Libelle).Select(g => new { D = g.Key, Ttc = g.Sum(t => t.TotalTtc), Nb = g.Count() }).OrderByDescending(x => x.Ttc).ToListAsync();
        var tot = l.Sum(x => x.Ttc); var nb = l.Sum(x => x.Nb);
        return new(T("Ventes du point de vente"), F($"Point de vente {P(a)} : {M(tot)} {dev} TTC sur {nb} ticket(s)") + (nb > 0 ? F($", panier moyen {M(tot / nb)} {dev}.") : "."),
            [T("Dépôt"), F($"TTC ({dev})"), T("Tickets")], l.Select(x => new object?[] { x.D, x.Ttc, x.Nb }).ToList(), "/pos/rapport");
    }

    async Task<ResultatOutil> RhEffectif(ArgsOutil a)
    {
        var actifs = db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif);
        var parService = await actifs.GroupBy(e => e.ServiceId).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fins = await db.ContratsTravail.AsNoTracking().CountAsync(c => c.Statut == StatutContrat.Actif && c.DateFin != null && c.DateFin >= auj && c.DateFin <= auj.AddDays(60));
        var tot = parService.Sum(x => x.Nb);
        return new(T("Effectif"), F($"{tot} employé(s) actif(s) ; {fins} contrat(s) arrivent à échéance dans les 60 jours."),
            [T("Service"), T("Effectif")], parService.OrderByDescending(x => x.Nb).Select(x => new object?[] { x.Key is int id && services.TryGetValue(id, out var s) ? s : T("Sans service"), x.Nb }).ToList(),
            "/rh/employes");
    }

    async Task<ResultatOutil> RhAbsences(ArgsOutil a)
    {
        var q = db.DemandesAbsence.AsNoTracking().Where(d => d.Du <= a.Au && d.Au >= a.Du && (d.Statut == StatutDemandeAbsence.Approuvee || d.Statut == StatutDemandeAbsence.Demandee));
        var l = await q.OrderBy(d => d.Du).Take(a.Limite)
            .Select(d => new { E = d.Employe!.Prenom + " " + d.Employe.Nom, T = d.TypeAbsence!.Libelle, d.Du, d.Au, d.NbJours, d.Statut }).ToListAsync();
        var approuvees = await q.CountAsync(d => d.Statut == StatutDemandeAbsence.Approuvee);
        return new(T("Absences et congés"), F($"{approuvees} absence(s) approuvée(s) et {await q.CountAsync() - approuvees} demande(s) en attente {P(a)}."),
            [T("Employé"), T("Type"), T("Du"), T("Au"), T("Jours"), T("État")], l.Select(x => new object?[] { x.E, x.T, x.Du, x.Au, x.NbJours, x.Statut == StatutDemandeAbsence.Approuvee ? T("Approuvée") : T("En attente") }).ToList(),
            "/rh/conges");
    }

    async Task<ResultatOutil> RhPresence(ArgsOutil a)
    {
        var q = db.PresencesJour.AsNoTracking().Where(p => p.Date >= a.Du && p.Date <= a.Au);
        var parStatut = await q.GroupBy(p => p.Statut).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        int N(params StatutPresence[] s) => parStatut.Where(x => s.Contains(x.Key)).Sum(x => x.Nb);
        var retards = await q.Where(p => p.RetardMin > 0).OrderByDescending(p => p.RetardMin).Take(a.Limite)
            .Select(p => new { E = db.Employes.Where(e => e.Id == p.EmployeId).Select(e => e.Prenom + " " + e.Nom).First(), p.Date, p.RetardMin }).ToListAsync();
        return new(T("Présence"), F($"Présence {P(a)} : {N(StatutPresence.Present, StatutPresence.Retard)} présence(s) dont {N(StatutPresence.Retard)} retard(s), ")
            + F($"{N(StatutPresence.Absent)} absence(s) injustifiée(s), {N(StatutPresence.Conge, StatutPresence.Absence)} congé(s) ou absence(s) autorisée(s), {N(StatutPresence.Incomplet)} journée(s) incomplète(s)."),
            [T("Employé"), T("Date"), T("Retard (min)")], retards.Select(x => new object?[] { x.E, x.Date, x.RetardMin }).ToList(), "/rh/presence/jour");
    }

    async Task<ResultatOutil> PaieMasse(ArgsOutil a)
    {
        var dev = await Devise();
        int de = a.Du.Year * 100 + a.Du.Month, au = a.Au.Year * 100 + a.Au.Month;
        var l = await db.BulletinsPaie.AsNoTracking().Where(b => b.Annee * 100 + b.Mois >= de && b.Annee * 100 + b.Mois <= au)
            .GroupBy(b => new { b.Annee, b.Mois }).Select(g => new { g.Key.Annee, g.Key.Mois, Nb = g.Count(), Brut = g.Sum(b => b.Brut), Net = g.Sum(b => b.NetAPayer), Cout = g.Sum(b => b.CoutEmployeur) })
            .OrderBy(x => x.Annee).ThenBy(x => x.Mois).ToListAsync();
        return new(T("Masse salariale"), l.Count == 0 ? F($"Aucun bulletin calculé {P(a)}.")
                : F($"Masse salariale {P(a)} : brut {M(l.Sum(x => x.Brut))} {dev}, net à payer {M(l.Sum(x => x.Net))} {dev}, coût employeur {M(l.Sum(x => x.Cout))} {dev}."),
            [T("Mois"), T("Bulletins"), F($"Brut ({dev})"), F($"Net ({dev})"), F($"Coût employeur ({dev})")],
            l.Select(x => new object?[] { $"{x.Mois:00}/{x.Annee}", x.Nb, x.Brut, x.Net, x.Cout }).ToList(), "/paie");
    }

    async Task<ResultatOutil> Fabrication(ArgsOutil a)
    {
        var q = db.OrdresFabrication.AsNoTracking().Where(o => o.Statut == StatutOrdreFabrication.EnCours || o.Statut == StatutOrdreFabrication.Confirme
            || (o.Statut == StatutOrdreFabrication.Termine && o.DatePrevue >= a.Du && o.DatePrevue <= a.Au));
        var parStatut = await q.GroupBy(o => o.Statut).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var l = await q.Where(o => o.Statut != StatutOrdreFabrication.Termine).OrderBy(o => o.DatePrevue).Take(a.Limite)
            .Select(o => new { o.Numero, A = o.Article!.Designation, o.Quantite, o.QuantiteProduite, o.DatePrevue, o.Statut }).ToListAsync();
        int N(StatutOrdreFabrication s) => parStatut.FirstOrDefault(x => x.Key == s)?.Nb ?? 0;
        return new(T("Ordres de fabrication"), F($"{N(StatutOrdreFabrication.EnCours)} OF en cours, {N(StatutOrdreFabrication.Confirme)} confirmé(s) à lancer")
            + F($" ({l.Count(o => o.DatePrevue < auj)} en retard), {N(StatutOrdreFabrication.Termine)} terminé(s) {P(a)}."),
            ["OF", T("Article"), T("Quantité"), T("Produite"), T("Prévue le"), T("État")], l.Select(x => new object?[] { x.Numero, x.A, x.Quantite, x.QuantiteProduite, x.DatePrevue, T(x.Statut.ToString()) }).ToList(),
            "/fabrication/ordres");
    }

    async Task<ResultatOutil> Location(ArgsOutil a)
    {
        var depots = await acces.Depots();
        var q = db.ContratsLocation.AsNoTracking().Where(c => c.Statut == StatutContratLocation.EnCours && (depots == null || depots.Contains(c.DepotId)));
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var l = await q.OrderBy(c => c.DateFin ?? DateOnly.MaxValue).Take(a.Limite)
            .Select(c => new { c.Numero, T = c.Tier!.RaisonSociale, c.DateDebut, c.DateFin, c.FactureJusquau }).ToListAsync();
        var aFacturer = await q.CountAsync(c => c.FactureJusquau == null || c.FactureJusquau < auj);
        return new(T("Locations en cours"), F($"{await q.CountAsync()} contrat(s) de location en cours, dont {aFacturer} avec une période à facturer."),
            [T("Contrat"), T("Client"), T("Début"), T("Fin"), T("Facturé jusqu'au")], l.Select(x => new object?[] { x.Numero, x.T, x.DateDebut, x.DateFin, x.FactureJusquau }).ToList(), "/locations");
    }

    async Task<ResultatOutil> Restauration(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.CommandesRestauration.AsNoTracking().Where(c => depots == null || depots.Contains(c.DepotId));
        var actives = q.Where(c => c.Statut != StatutCommandeRestauration.Encaissee && c.Statut != StatutCommandeRestauration.Annulee);
        var parStatut = await actives.GroupBy(c => c.Statut).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        var tables = await actives.CountAsync(c => c.TableId != null);
        var du = DateTime.SpecifyKind(a.Du.ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var au = DateTime.SpecifyKind(a.Au.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var enc = q.Where(c => c.Statut == StatutCommandeRestauration.Encaissee && c.EncaisseeLe >= du && c.EncaisseeLe < au);
        var ca = await enc.SumAsync(c => (decimal?)c.TotalTtc) ?? 0;
        var traiteur = await q.CountAsync(c => c.Mode == ModeCommandeRestauration.Traiteur && c.Statut != StatutCommandeRestauration.Annulee
            && c.DateEvenement >= a.Du.ToDateTime(TimeOnly.MinValue) && c.DateEvenement < a.Au.AddDays(7).ToDateTime(TimeOnly.MinValue));
        return new(T("Restauration"), F($"{parStatut.Sum(x => x.Nb)} commande(s) active(s), {tables} table(s) occupée(s) ; encaissé {P(a)} : {M(ca)} {dev} TTC")
            + F($" ({await enc.CountAsync()} commande(s)) ; {traiteur} événement(s) traiteur à venir sous 7 jours."),
            [T("État"), T("Commandes")], parStatut.OrderBy(x => x.Key).Select(x => new object?[] { x.Key.ToString(), x.Nb }).ToList(), "/restauration/commandes");
    }

    async Task<ResultatOutil> Chantiers(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Chantiers.AsNoTracking().Where(c => (c.Statut == StatutChantier.EnCours || c.Statut == StatutChantier.Planifie || c.Statut == StatutChantier.Suspendu)
            && (depots == null || depots.Contains(c.DepotId)));
        if (!string.IsNullOrWhiteSpace(a.Recherche))
        {
            var r = Like(a.Recherche);
            q = q.Where(c => c.Libelle.ToLower().Contains(r) || c.Numero.ToLower().Contains(r) || c.ClientNom.ToLower().Contains(r));
        }
        var ch = await q.OrderBy(c => c.DateFinPrevue).Take(a.Limite).ToListAsync();
        var ids = ch.Select(c => c.Id).ToList();
        var lots = await db.LotsChantier.AsNoTracking().Where(l => ids.Contains(l.ChantierId)).ToListAsync();
        var taches = await db.TachesChantier.AsNoTracking().Where(l => ids.Contains(l.ChantierId)).ToListAsync();
        var dep = await db.DepensesChantier.AsNoTracking().Where(l => ids.Contains(l.ChantierId)).ToListAsync();
        var cons = await db.ConsommationsChantier.AsNoTracking().Where(l => ids.Contains(l.ChantierId)).ToListAsync();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var lignes = ch.Select(c =>
        {
            var s = BtpCalculs.Synthese(c, lots.Where(l => l.ChantierId == c.Id), taches.Where(t => t.ChantierId == c.Id), dep.Where(d => d.ChantierId == c.Id),
                cons.Where(x => x.ChantierId == c.Id), auj);
            return new object?[] { c.Numero, c.Libelle, T(c.Statut.ToString()), s.AvancementPct, s.BudgetHt, s.CoutReelHt, s.TachesEnRetard };
        }).ToList();
        var depasse = lignes.Count(l => (decimal)l[4]! > 0 && (decimal)l[5]! > (decimal)l[4]!);
        return new(T("Chantiers"), F($"{await q.CountAsync()} chantier(s) actif(s) ; {depasse} dépasse(nt) son budget, {lignes.Count(l => (int)l[6]! > 0)} avec des tâches en retard."),
            [T("Chantier"), T("Libellé"), T("État"), T("Avancement %"), F($"Budget HT ({dev})"), F($"Coût réel HT ({dev})"), T("Tâches en retard")], lignes, "/btp/chantiers");
    }

    async Task<ResultatOutil> Analytique(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var axe = await db.AxesAnalytiques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (axe == null) return new(T("Résultat analytique"), T("Aucun axe analytique actif."), [], []);
        var l = await db.LignesPiecesAnalytiques.AsNoTracking()
            .Join(db.PiecesAnalytiques.AsNoTracking(), l => l.PieceId, p => p.Id, (l, p) => new { l, p })
            .Where(x => x.p.Statut == StatutPieceAnalytique.Validee && x.p.AxeId == axe.Id && x.p.Date >= a.Du && x.p.Date <= a.Au && (depots == null || depots.Contains(x.p.DepotId)))
            .GroupBy(x => new { x.l.CentreCode, x.l.CentreLibelle })
            .Select(g => new { g.Key.CentreCode, g.Key.CentreLibelle, Ch = g.Sum(x => x.p.Nature == NatureAnalytique.Charge ? x.l.Montant : 0), Pr = g.Sum(x => x.p.Nature == NatureAnalytique.Produit ? x.l.Montant : 0) })
            .ToListAsync();
        return new(F($"Résultat analytique — {axe.Libelle}"), F($"Axe {axe.Libelle} {P(a)} : produits {M(l.Sum(x => x.Pr))} {dev}, charges {M(l.Sum(x => x.Ch))} {dev}, résultat {M(l.Sum(x => x.Pr - x.Ch))} {dev}."),
            [T("Centre"), T("Libellé"), F($"Produits ({dev})"), F($"Charges ({dev})"), F($"Résultat ({dev})")],
            l.OrderByDescending(x => x.Pr - x.Ch).Take(a.Limite).Select(x => new object?[] { x.CentreCode, x.CentreLibelle, x.Pr, x.Ch, x.Pr - x.Ch }).ToList(), "/analytique/rapports");
    }

    async Task<ResultatOutil> Efacture(ArgsOutil a)
    {
        var q = db.Documents.AsNoTracking().Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && Comptables.Contains(d.Statut) && d.Date >= a.Du && d.Date <= a.Au);
        var etats = await q.Select(d => db.FacturesElectroniques.Where(e => e.DocumentId == d.Id && e.Plateforme == JoFotaraService.Plateforme).Select(e => (StatutEfacture?)e.Statut).FirstOrDefault())
            .GroupBy(s => s).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        var refus = await q.Where(d => db.FacturesElectroniques.Any(e => e.DocumentId == d.Id && e.Plateforme == JoFotaraService.Plateforme && (e.Statut == StatutEfacture.Rejete || e.Statut == StatutEfacture.Erreur)))
            .Take(a.Limite).Select(d => new { d.Numero, C = d.Tier!.RaisonSociale, d.Date, M = db.FacturesElectroniques.Where(e => e.DocumentId == d.Id).Select(e => e.Message).FirstOrDefault() }).ToListAsync();
        int N(StatutEfacture? s) => etats.FirstOrDefault(x => x.Key == s)?.Nb ?? 0;
        return new(T("Facture électronique JoFotara"), F($"{P(a)} : {N(StatutEfacture.Accepte)} acceptée(s), {N(StatutEfacture.Envoye)} envoyée(s) en attente, ")
            + F($"{N(StatutEfacture.Rejete) + N(StatutEfacture.Erreur)} refusée(s) ou en erreur, {N(null) + N(StatutEfacture.Genere)} non transmise(s)."),
            [T("Pièce"), T("Client"), T("Date"), T("Motif")], refus.Select(x => new object?[] { x.Numero, x.C, x.Date, x.M }).ToList(), "/jofotara");
    }

    async Task<ResultatOutil> ListeTiers(ArgsOutil a, bool clients)
    {
        var q = db.Tiers.AsNoTracking().Where(t => t.Actif && (clients ? t.EstClient : t.EstFournisseur));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(t => t.RaisonSociale.ToLower().Contains(r) || t.Code.ToLower().Contains(r) || (t.Ville ?? "").ToLower().Contains(r)); }
        var nb = await q.CountAsync();
        var debutMois = new DateOnly(a.Au.Year, a.Au.Month, 1).ToDateTime(TimeOnly.MinValue);
        var nouveaux = await q.CountAsync(t => t.CreeLe >= DateTime.SpecifyKind(debutMois, DateTimeKind.Utc));
        var bloques = clients ? await q.CountAsync(t => t.Bloque) : 0;
        var l = await q.OrderByDescending(t => t.CreeLe).Take(Math.Max(a.Limite, 15)).Select(t => new { t.Code, t.RaisonSociale, t.Ville, t.Telephone, t.Bloque }).ToListAsync();
        return new(clients ? T("Clients") : T("Fournisseurs"), (clients ? F($"{nb} client(s) actif(s), dont {nouveaux} créé(s) ce mois") : F($"{nb} fournisseur(s) actif(s), dont {nouveaux} créé(s) ce mois")) + (clients ? F($" et {bloques} bloqué(s).") : ".") + T(" Les plus récents :"),
            [T("Code"), T("Raison sociale"), T("Ville"), T("Téléphone")], l.Select(x => new object?[] { x.Code, x.RaisonSociale + (x.Bloque ? T(" (bloqué)") : ""), x.Ville, x.Telephone }).ToList(),
            clients ? "/tiers?type=clients" : "/tiers?type=fournisseurs");
    }

    async Task<ResultatOutil> ListeArticles(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.Articles.AsNoTracking().Where(x => x.Actif && !x.EstModele);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(x => x.Designation.ToLower().Contains(r) || x.Code.ToLower().Contains(r)); }
        var nb = await q.CountAsync();
        var prestations = await q.CountAsync(x => x.Type == TypeArticle.Prestation);
        var l = await q.OrderByDescending(x => x.Id).Take(Math.Max(a.Limite, 15)).Select(x => new { x.Code, x.Designation, Famille = x.Famille != null ? x.Famille.Libelle : null, x.PrixVenteHt }).ToListAsync();
        return new(T("Articles"), F($"{nb} article(s) actif(s), dont {prestations} prestation(s). Les plus récents :"),
            [T("Code"), T("Désignation"), T("Famille"), F($"Prix HT ({dev})")], l.Select(x => new object?[] { x.Code, x.Designation, x.Famille, x.PrixVenteHt }).ToList(), "/articles");
    }

    async Task<ResultatOutil> ListeEmployes(ArgsOutil a)
    {
        var q = db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(e => (e.Nom + " " + e.Prenom).ToLower().Contains(r) || e.Matricule.ToLower().Contains(r)); }
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var l = await q.OrderBy(e => e.Nom).Take(Math.Max(a.Limite, 20)).Select(e => new { e.Matricule, Nom = e.Prenom + " " + e.Nom, e.ServiceId, e.DateEmbauche }).ToListAsync();
        return new(T("Employés"), F($"{await q.CountAsync()} employé(s) actif(s)."), [T("Matricule"), T("Nom"), T("Service"), T("Embauche")],
            l.Select(x => new object?[] { x.Matricule, x.Nom, x.ServiceId is int id && services.TryGetValue(id, out var sv) ? sv : null, x.DateEmbauche }).ToList(), "/rh/employes");
    }

    async Task<ResultatOutil> PaiementsFournisseurs(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.PaiementsFournisseur.AsNoTracking().Where(x => x.Date >= a.Du && x.Date <= a.Au);
        var l = await q.GroupBy(x => x.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Net = g.Sum(x => x.MontantNet), Nb = g.Count() }).OrderByDescending(x => x.Net).ToListAsync();
        return new(T("Paiements fournisseurs"), F($"Paiements aux fournisseurs {P(a)} : {M(l.Sum(x => x.Net))} {dev} net ({l.Sum(x => x.Nb)} paiement(s))."),
            [T("Mode"), F($"Net ({dev})"), T("Nombre")], l.Select(x => new object?[] { x.Mode, x.Net, x.Nb }).ToList(), "/achats/paiements");
    }

    async Task<ResultatOutil> Receptions(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Receptions.AsNoTracking().Where(r => !r.Annulee && (depots == null || depots.Contains(r.DepotId)));
        var periode = q.Where(r => r.Date >= a.Du && r.Date <= a.Au);
        var aFacturer = q.Where(r => r.FactureAchatId == null);
        var l = await aFacturer.OrderBy(r => r.Date).Take(a.Limite).Select(r => new { r.Numero, F = r.Fournisseur!.RaisonSociale, r.Date, r.ReferenceBl, r.TotalHt }).ToListAsync();
        return new(T("Réceptions"), F($"{await periode.CountAsync()} réception(s) {P(a)} pour {M(await periode.SumAsync(r => (decimal?)r.TotalHt) ?? 0)} {dev} HT ; ")
            + F($"{await aFacturer.CountAsync()} réception(s) pas encore facturée(s) ({M(await aFacturer.SumAsync(r => (decimal?)r.TotalHt) ?? 0)} {dev} HT)."),
            [T("Réception"), T("Fournisseur"), T("Date"), "BL", F($"HT ({dev})")], l.Select(x => new object?[] { x.Numero, x.F, x.Date, x.ReferenceBl, x.TotalHt }).ToList(), "/achats/receptions");
    }

    async Task<ResultatOutil> MouvementsStock(ArgsOutil a)
    {
        var depots = await acces.Depots();
        var du = DateTime.SpecifyKind(a.Du.ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var au = DateTime.SpecifyKind(a.Au.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var q = db.Mouvements.AsNoTracking().Where(m => m.Date >= du && m.Date < au && (depots == null || depots.Contains(m.DepotId)));
        var l = await q.GroupBy(m => m.Type).Select(g => new { g.Key, Nb = g.Count(), Qte = g.Sum(m => m.Quantite), Valeur = g.Sum(m => m.Quantite * m.CoutUnitaire) })
            .OrderByDescending(x => x.Nb).ToListAsync();
        return new(T("Mouvements de stock"), F($"{l.Sum(x => x.Nb)} mouvement(s) de stock {P(a)}."), [T("Type"), T("Mouvements"), T("Quantité"), T("Valeur au coût")],
            l.Select(x => new object?[] { x.Key.ToString(), x.Nb, x.Qte, x.Valeur }).ToList(), "/stock/mouvements");
    }

    async Task<ResultatOutil> LotsExpiration(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var l = await (await Stocks()).Where(s => s.Quantite > 0 && s.Lot != null && s.Lot.DateExpiration != null && s.Lot.DateExpiration <= auj.AddDays(60))
            .OrderBy(s => s.Lot!.DateExpiration).Take(a.Limite + 10)
            .Select(s => new { s.Article!.Designation, Lot = s.Lot!.Numero, s.Lot.DateExpiration, s.Quantite, Depot = s.Depot!.Libelle }).ToListAsync();
        var perimes = l.Count(x => x.DateExpiration < auj);
        return new(T("Lots à expiration"), l.Count == 0 ? T("Aucun lot en stock n'expire dans les 60 jours.") : F($"{l.Count} lot(s) en stock expirent dans les 60 jours, dont {perimes} déjà périmé(s)."),
            [T("Article"), T("Lot"), T("Expiration"), T("Quantité"), T("Dépôt")], l.Take(a.Limite + 10).Select(x => new object?[] { x.Designation, x.Lot, x.DateExpiration, x.Quantite, x.Depot }).ToList(), "/stock/etat");
    }

    async Task<ResultatOutil> Traites(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fin = a.Du.Year <= 2000 ? auj.AddDays(30) : a.Au;
        var q = db.Traites.AsNoTracking().Where(t => t.Statut == StatutTraite.Emise || t.Statut == StatutTraite.Acceptee || t.Statut == StatutTraite.RemiseEncaissement);
        var echeance = q.Where(t => t.DateEcheance <= fin);
        var l = await echeance.OrderBy(t => t.DateEcheance).Take(a.Limite).Select(t => new { t.Numero, T = t.Tier!.RaisonSociale, t.DateEcheance, t.Montant, t.Statut }).ToListAsync();
        return new(T("Traites"), F($"{await q.CountAsync()} traite(s) en circulation pour {M(await q.SumAsync(t => (decimal?)t.Montant) ?? 0)} {dev} ; ")
            + F($"{await echeance.CountAsync()} à échéance au {fin:dd/MM/yyyy} ({M(await echeance.SumAsync(t => (decimal?)t.Montant) ?? 0)} {dev})."),
            [T("Traite"), T("Tiré"), T("Échéance"), F($"Montant ({dev})"), T("État")], l.Select(x => new object?[] { x.Numero, x.T, x.DateEcheance, x.Montant, T(x.Statut.ToString()) }).ToList(), "/traites");
    }

    async Task<ResultatOutil> ContratsEcheance(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var horizon = auj.AddDays(60);
        var l = await db.ContratsTravail.AsNoTracking().Where(c => c.Statut == StatutContrat.Actif
                && ((c.DateFin != null && c.DateFin >= auj && c.DateFin <= horizon) || (c.FinPeriodeEssai != null && c.FinPeriodeEssai >= auj && c.FinPeriodeEssai <= horizon)))
            .OrderBy(c => c.DateFin ?? c.FinPeriodeEssai).Take(a.Limite + 10)
            .Select(c => new { c.Numero, E = c.Employe!.Prenom + " " + c.Employe.Nom, c.Type, c.DateFin, c.FinPeriodeEssai }).ToListAsync();
        return new(T("Contrats à échéance"), l.Count == 0 ? T("Aucun contrat ni période d'essai n'arrive à échéance dans les 60 jours.")
                : F($"{l.Count(x => x.DateFin <= horizon)} contrat(s) et {l.Count(x => x.FinPeriodeEssai >= auj && x.FinPeriodeEssai <= horizon)} période(s) d'essai arrivent à échéance dans les 60 jours."),
            [T("Contrat"), T("Employé"), T("Type"), T("Fin du contrat"), T("Fin d'essai")], l.Select(x => new object?[] { x.Numero, x.E, T(x.Type.ToString()), x.DateFin, x.FinPeriodeEssai }).ToList(), "/rh/employes");
    }

    async Task<ResultatOutil> ContratsCommerciaux(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var horizon = auj.AddDays(60);
        var q = db.ContratsCommerciaux.AsNoTracking().Where(c => c.ContratParentId == null);
        if (!string.IsNullOrWhiteSpace(a.Recherche))
        {
            var s = a.Recherche.Trim().ToLower();
            q = q.Where(c => c.Tier!.RaisonSociale.ToLower().Contains(s) || c.Objet.ToLower().Contains(s) || (c.Numero ?? "").ToLower().Contains(s));
        }
        var vigueur = await q.CountAsync(c => c.Statut == StatutContratCommercial.EnVigueur);
        var expires = await q.CountAsync(c => c.Statut == StatutContratCommercial.Expire);
        var revue = await q.CountAsync(c => c.Statut == StatutContratCommercial.EnRevue);
        var l = await q.Where(c => (c.Statut == StatutContratCommercial.EnVigueur && c.DateFin != null && c.DateFin <= horizon) || c.Statut == StatutContratCommercial.Expire)
            .OrderBy(c => c.DateFin).Take(a.Limite + 10)
            .Select(c => new { c.Numero, T = c.Tier!.RaisonSociale, c.Objet, c.DateFin, c.PreavisJours, c.ReconductionTacite, c.Statut }).ToListAsync();
        var proches = l.Count(x => x.Statut == StatutContratCommercial.EnVigueur);
        return new(T("Contrats"), F($"{vigueur} contrat(s) en vigueur ; {proches} arrivent à échéance dans les 60 jours, {expires} expiré(s) à renouveler, {revue} en attente d'approbation."),
            [T("Contrat"), T("Cocontractant"), T("Objet"), T("Échéance"), T("Préavis avant le"), T("Reconduction")],
            l.Select(x => new object?[] { x.Numero, x.T, x.Objet, x.DateFin, x.DateFin?.AddDays(-x.PreavisJours), x.Statut == StatutContratCommercial.Expire ? T("Expiré") : x.ReconductionTacite ? T("Tacite") : T("Non") }).ToList(),
            "/contrats?echeance=60");
    }

    async Task<ResultatOutil> Resume(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var debutMois = new DateOnly(auj.Year, auj.Month, 1);
        var debutAn = new DateOnly(auj.Year, 1, 1);
        var ventes = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null);
        async Task<decimal> Ca(DateOnly du) => await ventes.Where(d => d.Date >= du).SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalHt : d.TotalHt)) ?? 0;
        var ouvertes = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel));
        var encours = await ouvertes.SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var echu = await ouvertes.Where(d => d.DateEcheance < auj).SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var dettes = await db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel))
            .SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)) ?? 0;
        var devis = await db.Documents.CountAsync(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide);
        var cmd = await db.BonsCommande.CountAsync(b => b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu);
        var cmdClients = await db.Documents.CountAsync(d => d.Type == TypeDocument.Commande && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PartiellementLivre));
        var caMois = await Ca(debutMois); var caAn = await Ca(debutAn);
        List<object?[]> l =
        [
            [T("CA HT du mois"), caMois], [T("CA HT de l'année"), caAn], [T("Encours clients"), encours], [T("Dont échu"), echu],
            [T("Dettes fournisseurs"), dettes], [T("Devis en cours"), devis], [T("Commandes clients à livrer"), cmdClients], [T("Commandes fournisseurs en attente"), cmd],
        ];
        return new(T("Résumé de l'activité"), F($"CA du mois {M(caMois)} {dev} HT, de l'année {M(caAn)} {dev} HT ; encours clients {M(encours)} {dev} dont {M(echu)} {dev} échu ; ")
            + F($"dettes fournisseurs {M(dettes)} {dev}."), [T("Indicateur"), T("Valeur")], l, "/");
    }

    // ------------------------------------------------------------------ Trésorerie détaillée, tiers, alertes

    static decimal Var(decimal avant, decimal apres) => avant == 0 ? 0 : Math.Round((apres - avant) / Math.Abs(avant) * 100, 1);
    static string Evol(decimal avant, decimal apres) => avant == 0 ? "" : $" ({(apres >= avant ? "+" : "")}{Var(avant, apres)} %)";

    /// <summary>Compte courant bancaire : solde à date, entrées et sorties de la période, découvert, derniers mouvements (recherche : banque ou compte).</summary>
    async Task<ResultatOutil> CompteCourant(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.ComptesBanque.AsNoTracking().Where(c => c.Actif);
        if (!string.IsNullOrWhiteSpace(a.Recherche))
        {
            var r = Like(a.Recherche);
            var filtre = q.Where(c => c.Libelle.ToLower().Contains(r) || c.Code.ToLower().Contains(r) || (c.Banque != null && (c.Banque.Nom.ToLower().Contains(r) || (c.Banque.Sigle ?? "").ToLower().Contains(r))) || (c.Rib ?? "").Contains(r));
            if (await filtre.AnyAsync()) q = filtre;
        }
        var comptes = await q.Select(c => new
        {
            c.Id, c.Libelle, c.Decouvert,
            Solde = c.SoldeOuverture + (db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0),
            Entrees = db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date >= a.Du && m.Date <= a.Au && m.Montant > 0).Sum(m => (decimal?)m.Montant) ?? 0,
            Sorties = db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date >= a.Du && m.Date <= a.Au && m.Montant < 0).Sum(m => (decimal?)-m.Montant) ?? 0,
            NonPointes = db.MouvementsBanque.Count(m => m.CompteBanqueId == c.Id && !m.Pointe && m.Date <= a.Au),
        }).OrderBy(c => c.Libelle).ToListAsync();
        if (comptes.Count == 0) return new(T("Comptes courants"), T("Aucun compte bancaire actif n'est paramétré (Trésorerie › Comptes bancaires)."), [], [], "/banque");
        var total = comptes.Sum(c => c.Solde);
        var texte = comptes.Count == 1
            ? F($"Compte {comptes[0].Libelle} : solde {M(comptes[0].Solde)} {dev} au {a.Au:dd/MM/yyyy}")
            : F($"{comptes.Count} comptes courants : solde total {M(total)} {dev} au {a.Au:dd/MM/yyyy}");
        texte += F($" ; {P(a)} : entrées {M(comptes.Sum(c => c.Entrees))} {dev}, sorties {M(comptes.Sum(c => c.Sorties))} {dev}.");
        var aDecouvert = comptes.Where(c => c.Solde < 0).ToList();
        if (aDecouvert.Count > 0) texte += F($" ⚠ {string.Join(", ", aDecouvert.Select(c => c.Libelle))} à découvert") + (aDecouvert.Any(c => c.Decouvert > 0 && -c.Solde > c.Decouvert) ? T(" (au-delà de l'autorisation)") : "") + ".";
        var np = comptes.Sum(c => c.NonPointes);
        if (np > 0) texte += F($" {np} mouvement(s) à pointer avec le relevé de la banque.");
        List<object?[]> lignes = comptes.Select(c => new object?[] { c.Libelle, c.Entrees, c.Sorties, c.Solde }).ToList();
        if (comptes.Count == 1)
        {
            var mvts = await db.MouvementsBanque.AsNoTracking().Where(m => m.CompteBanqueId == comptes[0].Id && m.Date <= a.Au).OrderByDescending(m => m.Date).ThenByDescending(m => m.Id)
                .Take(a.Limite).Select(m => new { m.Date, m.Libelle, m.Montant }).ToListAsync();
            return new(F($"Compte courant — {comptes[0].Libelle}"), texte + T(" Derniers mouvements :"), [T("Date"), T("Libellé"), F($"Montant ({dev})")],
                mvts.Select(m => new object?[] { m.Date, m.Libelle, m.Montant }).ToList(), "/banque");
        }
        return new(T("Comptes courants"), texte, [T("Compte"), F($"Entrées ({dev})"), F($"Sorties ({dev})"), F($"Solde ({dev})")], lignes, "/banque");
    }

    /// <summary>État de caisse : solde de chaque caisse, mouvements de la période par nature, dernière clôture et écart.</summary>
    async Task<ResultatOutil> EtatCaisse(ArgsOutil a)
    {
        var dev = await Devise();
        if (!await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync())
            return new(T("État de caisse"), T("Le module Caisse n'est pas activé (Administration › Modules)."), [], []);
        var q = db.Caisses.AsNoTracking().Where(c => c.Actif);
        if (!string.IsNullOrWhiteSpace(a.Recherche))
        {
            var r = Like(a.Recherche);
            var f = q.Where(c => c.Libelle.ToLower().Contains(r) || c.Code.ToLower().Contains(r));
            if (await f.AnyAsync()) q = f;
        }
        var caisses = await q.Select(c => new
        {
            c.Id, c.Libelle, c.Plafond,
            Solde = c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0),
            Entrees = db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date >= a.Du && m.Date <= a.Au && m.Montant > 0).Sum(m => (decimal?)m.Montant) ?? 0,
            Sorties = db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date >= a.Du && m.Date <= a.Au && m.Montant < 0).Sum(m => (decimal?)-m.Montant) ?? 0,
            Cloture = db.CloturesCaisse.Where(x => x.CaisseId == c.Id).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Select(x => new { x.Date, x.Ecart }).FirstOrDefault(),
        }).OrderBy(c => c.Libelle).ToListAsync();
        if (caisses.Count == 0) return new(T("État de caisse"), T("Aucune caisse active."), [], [], "/caisse");
        var parType = await db.MouvementsCaisse.AsNoTracking().Where(m => caisses.Select(c => c.Id).Contains(m.CaisseId) && m.Date >= a.Du && m.Date <= a.Au)
            .GroupBy(m => m.Type).Select(g => new { g.Key, Total = g.Sum(m => m.Montant), Nb = g.Count() }).ToListAsync();
        string Nom(TypeMouvementCaisse t) => t switch
        {
            TypeMouvementCaisse.Encaissement => T("règlements clients"), TypeMouvementCaisse.Decaissement => T("paiements fournisseurs"),
            TypeMouvementCaisse.Entree => T("entrées diverses"), TypeMouvementCaisse.Sortie => T("dépenses"), TypeMouvementCaisse.TransfertEntrant => T("alimentations"),
            TypeMouvementCaisse.TransfertSortant => T("versements en banque"), _ => T("écarts"),
        };
        var total = caisses.Sum(c => c.Solde);
        var texte = (caisses.Count == 1 ? F($"Caisse {caisses[0].Libelle} : solde {M(caisses[0].Solde)} {dev}") : F($"{caisses.Count} caisses : solde total {M(total)} {dev}"))
            + F($" au {a.Au:dd/MM/yyyy}. {P(a)} : entrées {M(caisses.Sum(c => c.Entrees))} {dev}, sorties {M(caisses.Sum(c => c.Sorties))} {dev}");
        if (parType.Count > 0) texte += " (" + string.Join(", ", parType.OrderByDescending(x => Math.Abs(x.Total)).Select(x => $"{Nom(x.Key)} {M(Math.Abs(x.Total))}")) + ")";
        texte += ".";
        foreach (var c in caisses)
        {
            if (c.Plafond > 0 && c.Solde > c.Plafond) texte += F($" ⚠ {c.Libelle} dépasse son plafond de {M(c.Plafond)} {dev} : pensez à un versement en banque.");
            if (c.Solde < 0) texte += F($" ⚠ {c.Libelle} est en solde négatif.");
        }
        var derniere = caisses.Where(c => c.Cloture != null).OrderByDescending(c => c.Cloture!.Date).FirstOrDefault();
        if (derniere != null) texte += F($" Dernière clôture : {derniere.Libelle} le {derniere.Cloture!.Date:dd/MM/yyyy}") + (derniere.Cloture.Ecart != 0 ? F($", écart {M(derniere.Cloture.Ecart)} {dev}.") : T(", sans écart."));
        else texte += T(" Aucune clôture de caisse enregistrée.");
        return new(T("État de caisse"), texte, [T("Caisse"), F($"Entrées ({dev})"), F($"Sorties ({dev})"), F($"Solde ({dev})"), T("Dernière clôture")],
            caisses.Select(c => new object?[] { c.Libelle, c.Entrees, c.Sorties, c.Solde, c.Cloture?.Date }).ToList(), "/caisse");
    }

    /// <summary>Relevé (compte courant) d'un client ou fournisseur : solde, échu, dernières pièces et règlements, chèques impayés.</summary>
    async Task<ResultatOutil> ReleveTiers(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche))
            return new(T("Relevé de compte"), T("De quel client ou fournisseur ? Par exemple : « relevé du client Dupont » ou « compte courant du fournisseur Atlas »."), [], []);
        var dev = await Devise();
        var like = Like(a.Recherche);
        var t = await db.Tiers.AsNoTracking().Where(x => x.RaisonSociale.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || (x.NomCommercial ?? "").ToLower().Contains(like))
            .OrderBy(x => x.RaisonSociale.Length).FirstOrDefaultAsync();
        if (t == null) return new(T("Relevé de compte"), F($"Aucun client ou fournisseur ne correspond à « {a.Recherche} »."), [], []);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var mouvements = new List<(DateOnly Date, string Piece, decimal Debit, decimal Credit)>();
        decimal du = 0, echu = 0;
        if (t.EstClient || !t.EstFournisseur)
        {
            var docs = await db.Documents.AsNoTracking().Where(d => d.TierId == t.Id && Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir))
                .Select(d => new { d.Date, d.Numero, d.Type, d.TotalTtc, d.MontantRegle, d.DateEcheance, d.TicketPosId,
                    Ticket = db.TicketsPos.Where(x => x.Id == d.TicketPosId).Select(x => x.Numero).FirstOrDefault() }).ToListAsync();
            mouvements.AddRange(docs.Select(d => (d.Date, (d.Type == TypeDocument.Avoir ? T("Avoir ") : T("Facture ")) + d.Numero, d.Type == TypeDocument.Facture ? d.TotalTtc : 0, d.Type == TypeDocument.Avoir ? d.TotalTtc : 0)));
            // facture d'un ticket de caisse : réglée au comptoir
            mouvements.AddRange(docs.Where(d => d.TicketPosId != null).Select(d => (d.Date, T("Ticket de caisse ") + d.Ticket, 0m, d.MontantRegle)));
            var regs = await db.Reglements.AsNoTracking().Where(r => r.TierId == t.Id).Select(r => new { r.Date, r.Numero, Total = r.Montant + r.MontantRetenue }).ToListAsync();
            mouvements.AddRange(regs.Select(r => (r.Date, T("Règlement ") + r.Numero, 0m, r.Total)));
            var imp = await db.LignesBordereau.AsNoTracking().Where(l => l.DateImpaye != null && l.ReglementId != null && db.Reglements.Any(r => r.Id == l.ReglementId && r.TierId == t.Id))
                .Select(l => new { l.DateImpaye, l.Numero, l.Montant, l.Etat, l.DateSuite }).ToListAsync();
            mouvements.AddRange(imp.Select(x => (x.DateImpaye!.Value, T("Chèque impayé ") + x.Numero, x.Montant, 0m)));
            mouvements.AddRange(imp.Where(x => x.Etat == EtatRemise.Represente && x.DateSuite != null).Select(x => (x.DateSuite!.Value, T("Chèque représenté ") + x.Numero, 0m, x.Montant)));
            du = docs.Where(d => d.Type == TypeDocument.Facture).Sum(d => d.TotalTtc - d.MontantRegle);
            echu = docs.Where(d => d.Type == TypeDocument.Facture && d.DateEcheance < auj).Sum(d => d.TotalTtc - d.MontantRegle);
        }
        decimal fournisseur = 0;
        if (t.EstFournisseur)
        {
            var fa = await db.FacturesAchat.AsNoTracking().Where(f => f.FournisseurId == t.Id && f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee)
                .Select(f => new { f.Date, f.Numero, f.EstAvoir, f.TotalTtc, f.MontantRegle }).ToListAsync();
            mouvements.AddRange(fa.Select(f => (f.Date, (f.EstAvoir ? T("Avoir fournisseur ") : T("Facture fournisseur ")) + f.Numero, f.EstAvoir ? f.TotalTtc : 0, f.EstAvoir ? 0 : f.TotalTtc)));
            var pf = await db.PaiementsFournisseur.AsNoTracking().Where(p => p.FournisseurId == t.Id).Select(p => new { p.Date, p.Numero, p.MontantBrut }).ToListAsync();
            mouvements.AddRange(pf.Select(p => (p.Date, T("Paiement ") + p.Numero, p.MontantBrut, 0m)));
            fournisseur = fa.Where(f => !f.EstAvoir).Sum(f => f.TotalTtc - f.MontantRegle);
        }
        var solde = mouvements.Sum(m => m.Debit - m.Credit);
        var periode = mouvements.Where(m => m.Date >= a.Du && m.Date <= a.Au).OrderByDescending(m => m.Date).Take(a.Limite).ToList();
        var texte = F($"{t.Code} — {t.RaisonSociale} : solde du compte {M(Math.Abs(solde))} {dev} ") + (solde > 0 ? T("en faveur de la société (le tiers nous doit)") : solde < 0 ? T("en faveur du tiers") : T("(soldé)")) + ".";
        if (du > 0) texte += F($" Factures clients non soldées {M(du)} {dev}") + (echu > 0 ? F($", dont {M(echu)} {dev} échu") : "") + ".";
        if (fournisseur > 0) texte += F($" Reste à payer au fournisseur {M(fournisseur)} {dev}.");
        if (t.PlafondEncours > 0 && du > t.PlafondEncours) texte += F($" ⚠ Encours au-delà du plafond de {M(t.PlafondEncours)} {dev}.");
        texte += periode.Count > 0 ? (a.Du.Year <= 2000 ? T(" Derniers mouvements :") : F($" Mouvements {P(a)} :")) : T(" Aucun mouvement sur la période.");
        return new(F($"Relevé — {t.RaisonSociale}"), texte, [T("Date"), T("Pièce"), F($"Débit ({dev})"), F($"Crédit ({dev})")],
            periode.Select(m => new object?[] { m.Date, m.Piece, m.Debit == 0 ? null : m.Debit, m.Credit == 0 ? null : m.Credit }).ToList(), $"/tiers/{t.Id}");
    }

    /// <summary>Prévision de trésorerie à 30 jours : disponible + encaissements attendus − décaissements prévus (factures, chèques et traites à l'encaissement).</summary>
    async Task<ResultatOutil> PrevisionsTresorerie(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var horizon = a.Au > auj ? a.Au : auj.AddDays(30);
        var banque = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).SumAsync(c => (decimal?)(c.SoldeOuverture + (db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0))) ?? 0;
        var caisse = await db.Caisses.AsNoTracking().Where(c => c.Actif).SumAsync(c => (decimal?)(c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0))) ?? 0;
        var clients = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel));
        var aEncaisser = await clients.Where(d => (d.DateEcheance ?? d.Date) <= horizon).SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var echuClients = await clients.Where(d => (d.DateEcheance ?? d.Date) < auj).SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var fourn = db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel));
        var aPayer = await fourn.Where(f => (f.DateEcheance ?? f.Date) <= horizon).SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)) ?? 0;
        var remis = await db.Bordereaux.AsNoTracking().Where(b => b.Statut == StatutBordereau.Remis || b.Statut == StatutBordereau.Prepare).SumAsync(b => (decimal?)b.Total) ?? 0;
        var dispo = banque + caisse;
        var prevu = dispo + remis + aEncaisser - aPayer;
        List<object?[]> l =
        [
            [T("Disponible (banques + caisses)"), dispo], [T("Bordereaux en cours d'encaissement"), remis],
            [F($"Factures clients à encaisser d'ici le {horizon:dd/MM/yyyy}"), aEncaisser], [F($"Factures fournisseurs à payer d'ici le {horizon:dd/MM/yyyy}"), -aPayer],
            [T("Trésorerie prévisionnelle"), prevu],
        ];
        var texte = F($"Trésorerie prévisionnelle au {horizon:dd/MM/yyyy} : {M(prevu)} {dev} (disponible {M(dispo)} + à encaisser {M(aEncaisser + remis)} − à payer {M(aPayer)}).")
            + (echuClients > 0 ? F($" Dont {M(echuClients)} {dev} de factures clients déjà échues : leur recouvrement conditionne la prévision.") : "")
            + (prevu < 0 ? T(" ⚠ Trésorerie prévisionnelle négative : relancez les clients ou décalez des paiements.") : "");
        return new(T("Prévision de trésorerie"), texte, [T("Poste"), F($"Montant ({dev})")], l, "/banque");
    }

    /// <summary>TVA de la période : collectée sur les ventes, déductible sur les achats, à payer ou crédit (estimation depuis les factures).</summary>
    async Task<ResultatOutil> TvaPeriode(ArgsOutil a)
    {
        var dev = await Devise();
        var ventes = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null && d.Date >= a.Du && d.Date <= a.Au);
        var collectee = await ventes.SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalTva : d.TotalTva)) ?? 0;
        var pos = await db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= a.Du && t.Date <= a.Au).SumAsync(t => (decimal?)t.TotalTva) ?? 0;
        var deductible = await db.FacturesAchat.AsNoTracking().Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= a.Du && f.Date <= a.Au)
            .SumAsync(f => (decimal?)(f.EstAvoir ? -f.TotalTva : f.TotalTva)) ?? 0;
        var timbre = await ventes.SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.MontantTimbre : d.MontantTimbre)) ?? 0;
        var solde = collectee + pos - deductible;
        List<object?[]> l = [[T("Taxe collectée (factures)"), collectee], [T("Taxe collectée (point de vente)"), pos], [T("Taxe déductible (achats)"), -deductible],
            [solde >= 0 ? T("Taxe à payer") : T("Crédit de taxe"), Math.Abs(solde)]];
        return new(T("Taxe générale sur les ventes"), F($"Taxe sur les ventes {P(a)} : collectée {M(collectee + pos)} {dev}, déductible {M(deductible)} {dev} → ")
            + (solde >= 0 ? F($"taxe à payer {M(solde)} {dev}") : F($"crédit de taxe {M(-solde)} {dev}")) + T(". Estimation à partir des factures : la déclaration officielle est dans Comptabilité › Déclaration de taxe."),
            [T("Poste"), F($"Montant ({dev})")], l, "/comptabilite/tva");
    }

    /// <summary>Chèques revenus impayés à recouvrer.</summary>
    async Task<ResultatOutil> ChequesImpayes(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.LignesBordereau.AsNoTracking().Where(l => l.Etat == EtatRemise.Impaye);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(l => l.Tireur.ToLower().Contains(r) || l.Numero.Contains(r)); }
        var l = await q.OrderBy(x => x.DateImpaye).Take(a.Limite).Select(x => new { x.Numero, x.Tireur, x.Montant, x.DateImpaye, x.MotifImpaye }).ToListAsync();
        var nb = await q.CountAsync(); var total = await q.SumAsync(x => (decimal?)x.Montant) ?? 0;
        return new(T("Chèques et traites impayés"), nb == 0 ? T("Aucun chèque ni traite impayé en cours.") : F($"{nb} impayé(s) à recouvrer pour {M(total)} {dev}. Représentez-les ou régularisez-les depuis le suivi des impayés."),
            ["N°", T("Tireur"), F($"Montant ({dev})"), T("Impayé le"), T("Motif")], l.Select(x => new object?[] { x.Numero, x.Tireur, x.Montant, x.DateImpaye, x.MotifImpaye }).ToList(), "/bordereaux/cheques/impayes");
    }

    /// <summary>Chiffre d'affaires comparé : période demandée, période précédente de même durée et même période de l'an dernier.</summary>
    async Task<ResultatOutil> ComparaisonCa(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        async Task<decimal> Ca(DateOnly du, DateOnly au) => await db.Documents.AsNoTracking()
            .Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null && d.Date >= du && d.Date <= au
                && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)))
            .SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalHt : d.TotalHt)) ?? 0;
        var jours = a.Au.DayNumber - a.Du.DayNumber;
        var moisEntier = a.Du.Day == 1;
        var (pdu, pau) = moisEntier ? (a.Du.AddMonths(-1), a.Du.AddMonths(-1).AddDays(jours)) : (a.Du.AddDays(-jours - 1), a.Du.AddDays(-1));
        var (ndu, nau) = (a.Du.AddYears(-1), a.Au.AddYears(-1));
        var c = await Ca(a.Du, a.Au); var cp = await Ca(pdu, pau); var cn = await Ca(ndu, nau);
        var texte = F($"CA HT {P(a)} : {M(c)} {dev}. Période précédente ({pdu:dd/MM}–{pau:dd/MM/yyyy}) : {M(cp)} {dev}{Evol(cp, c)}. ")
            + F($"Même période l'an dernier : {M(cn)} {dev}{Evol(cn, c)}.");
        if (cp > 0) texte += c >= cp ? T(" 📈 L'activité progresse.") : T(" 📉 L'activité recule : voyez les meilleurs clients et articles pour comprendre l'écart.");
        return new(T("Évolution du chiffre d'affaires"), texte, [T("Période"), F($"CA HT ({dev})"), T("Variation")],
            [[$"{a.Du:dd/MM/yyyy} – {a.Au:dd/MM/yyyy}", c, null], [$"{pdu:dd/MM/yyyy} – {pau:dd/MM/yyyy}", cp, cp == 0 ? null : $"{Var(cp, c)} %"], [$"{ndu:dd/MM/yyyy} – {nau:dd/MM/yyyy}", cn, cn == 0 ? null : $"{Var(cn, c)} %"]], "/");
    }

    /// <summary>Factures clients arrivant à échéance (encaissements attendus) dans les jours à venir.</summary>
    async Task<ResultatOutil> EcheancesClients(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fin = a.Au > auj ? a.Au : auj.AddDays(30);
        var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel)
            && d.DateEcheance >= auj && d.DateEcheance <= fin);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(d => d.Tier!.RaisonSociale.ToLower().Contains(r)); }
        var total = await q.SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)) ?? 0;
        var l = await q.OrderBy(d => d.DateEcheance).Take(a.Limite).Select(d => new { d.Numero, Client = d.Tier!.RaisonSociale, d.DateEcheance, Reste = d.TotalTtc - d.MontantRegle }).ToListAsync();
        return new(T("Échéances clients à venir"), F($"{await q.CountAsync()} facture(s) arrivent à échéance d'ici le {fin:dd/MM/yyyy} pour {M(total)} {dev} à encaisser."),
            [T("Facture"), T("Client"), T("Échéance"), F($"Reste ({dev})")], l.Select(x => new object?[] { x.Numero, x.Client, x.DateEcheance, x.Reste }).ToList(), "/reglements");
    }

    /// <summary>Points d'attention du jour, tous modules : échus, ruptures, lots, impayés, caisses, devis, commandes en retard.</summary>
    async Task<ResultatOutil> Alertes(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var l = new List<object?[]>();
        async Task Si(string module, string libelle, Func<Task<(int Nb, decimal? Montant)>> calcul)
        {
            if (!await droits.Peut(module, ActionDroit.Lire)) return;
            var (nb, m) = await calcul();
            if (nb > 0) l.Add([libelle, nb, m]);
        }
        await Si(Modules.Factures, T("Factures clients échues"), async () =>
        {
            var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel) && d.DateEcheance < auj);
            return (await q.CountAsync(), await q.SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)));
        });
        await Si(Modules.FacturesFournisseurs, T("Factures fournisseurs échues"), async () =>
        {
            var q = db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel) && f.DateEcheance < auj);
            return (await q.CountAsync(), await q.SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)));
        });
        await Si(Modules.BordereauxCheques, T("Chèques impayés à recouvrer"), async () =>
        {
            var q = db.LignesBordereau.AsNoTracking().Where(x => x.Etat == EtatRemise.Impaye);
            return (await q.CountAsync(), await q.SumAsync(x => (decimal?)x.Montant));
        });
        await Si(Modules.Stock, T("Articles en rupture ou sous le minimum"), async () =>
            (await db.Articles.AsNoTracking().CountAsync(x => x.Actif && x.GereStock && x.StockMin > 0 && db.Stocks.Where(s => s.ArticleId == x.Id).Sum(s => (decimal?)s.Quantite) < x.StockMin), null));
        await Si(Modules.Stock, T("Lots périmés ou expirant sous 30 jours"), async () =>
            (await db.Stocks.AsNoTracking().Where(x => x.Quantite > 0 && x.Lot != null && x.Lot.DateExpiration != null && x.Lot.DateExpiration <= auj.AddDays(30)).Select(x => x.LotId).Distinct().CountAsync(), null));
        await Si(Modules.Devis, T("Devis à relancer (validés depuis plus de 15 jours)"), async () =>
            (await db.Documents.AsNoTracking().CountAsync(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide && d.Date <= auj.AddDays(-15)), null));
        await Si(Modules.CommandesClients, T("Commandes clients à livrer depuis plus de 7 jours"), async () =>
            (await db.Documents.AsNoTracking().CountAsync(d => d.Type == TypeDocument.Commande && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PartiellementLivre) && d.Date <= auj.AddDays(-7)), null));
        await Si(Modules.Commandes, T("Commandes fournisseurs en retard de livraison"), async () =>
            (await db.BonsCommande.AsNoTracking().CountAsync(b => (b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu) && b.DateLivraisonPrevue < auj), null));
        if (await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync())
            await Si(Modules.Caisse, T("Caisses au-delà de leur plafond"), async () =>
                (await db.Caisses.AsNoTracking().CountAsync(c => c.Actif && c.Plafond > 0 && c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0) > c.Plafond), null));
        if (await droits.Peut(Modules.OrdresPaiement, ActionDroit.Modifier))
        {
            var login = acces.Login;
            var uid = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == login).Select(u => u.Id).FirstOrDefaultAsync();
            var mesCaisses = await db.Caisses.AsNoTracking().Where(c => c.ResponsableId == uid || db.CaissesUtilisateurs.Any(u => u.CaisseId == c.Id && u.UtilisateurId == uid))
                .Select(c => c.Id).ToListAsync();
            var tout = await droits.EstAdmin();
            await Si(Modules.OrdresPaiement, T("Ordres de paiement à régler (avances, salaires, divers)"), async () =>
            {
                var q = db.OrdresPaiement.AsNoTracking().Where(o => o.Statut == StatutOrdrePaiement.APayer
                    && (tout || o.Mode != ModeOrdrePaiement.Especes || (o.CaisseId != null && mesCaisses.Contains(o.CaisseId.Value))));
                return (await q.CountAsync(), await q.SumAsync(o => (decimal?)o.Montant));
            });
        }
        if (await db.Parametres.AsNoTracking().Select(p => p.ParcActive).FirstAsync())
        {
            var limite = auj.AddDays(await db.Parametres.AsNoTracking().Select(p => p.ParcAlerteJours).FirstAsync());
            var depotsParc = await acces.Depots();
            var vehicules = await db.Vehicules.AsNoTracking().Where(v => v.Statut == StatutVehicule.EnService && (depotsParc == null || depotsParc.Contains(v.Equipement!.DepotId)))
                .Select(v => v.Id).ToListAsync();
            await Si(Modules.Parc, T("Assurances et échéances des véhicules à renouveler"), async () =>
                (await db.EcheancesVehicule.AsNoTracking().CountAsync(e => vehicules.Contains(e.VehiculeId) && !e.Renouvelee && e.Fin <= limite)
                    + await db.AssurancesVehicule.AsNoTracking().CountAsync(a => vehicules.Contains(a.VehiculeId) && !a.Renouvelee && a.Fin <= limite), null));
            await Si(Modules.Parc, T("Sinistres de véhicules en cours"), async () =>
                (await db.SinistresVehicule.AsNoTracking().CountAsync(x => vehicules.Contains(x.VehiculeId) && x.Statut != StatutSinistre.Clos && x.Statut != StatutSinistre.SansSuite), null));
            if (await droits.Peut(Modules.ParcReservations, ActionDroit.Modifier))
                await Si(Modules.ParcReservations, T("Demandes de véhicules à traiter"), async () =>
                    (await db.ReservationsVehicule.AsNoTracking().CountAsync(r => r.Statut == StatutReservationVehicule.Demandee), null));
        }
        if (await db.Parametres.AsNoTracking().Select(p => p.GmaoActive).FirstAsync())
        {
            var eqs = await EquipementsVisibles();
            await Si(Modules.GmaoDemandes, T("Demandes d'intervention à traiter"), async () =>
                (await db.DemandesIntervention.AsNoTracking().CountAsync(d => d.Statut == StatutDemandeIntervention.Nouvelle && eqs.Contains(d.EquipementId)), null));
            var moi = acces.Login;
            await Si(Modules.GmaoDemandes, T("Travaux de maintenance à valider (vos demandes)"), async () =>
                (await db.DemandesIntervention.AsNoTracking().CountAsync(d => !d.Automatique && d.Demandeur == moi
                    && db.OrdresTravail.Any(o => o.Id == d.OrdreTravailId && o.Statut == StatutOrdreTravail.Termine && o.ValideLe == null)), null));
            await Si(Modules.GmaoCloture, T("Ordres de travail validés à clôturer"), async () =>
                (await db.OrdresTravail.AsNoTracking().CountAsync(o => o.Statut == StatutOrdreTravail.Termine && eqs.Contains(o.EquipementId)
                    && (o.ValideLe != null || o.DemandeId == null || db.DemandesIntervention.Any(d => d.Id == o.DemandeId && (d.Automatique || d.Demandeur == null)))), null));
            await Si(Modules.Gmao, T("Ordres de travail de maintenance en retard"), async () =>
                (await OrdresOuverts().CountAsync(o => o.DatePrevue < auj && eqs.Contains(o.EquipementId)), null));
            await Si(Modules.Gmao, T("Alarmes actives des équipements connectés"), async () =>
                (await db.EvenementsEquipement.AsNoTracking().CountAsync(e => e.Active && e.Niveau != NiveauAlarme.Information && eqs.Contains(e.EquipementId)), null));
        }
        var texte = l.Count == 0 ? T("✅ Rien à signaler aujourd'hui : pas d'échéance dépassée, de rupture ni d'impayé.")
            : F($"{l.Count} point(s) d'attention aujourd'hui. Demandez le détail, par exemple « factures échues » ou « articles en rupture ».");
        return new(T("Points d'attention"), texte, [T("Point"), T("Nombre"), F($"Montant ({dev})")], l, "/");
    }

    /// <summary>Résultat comptable de la période (produits − charges) depuis la comptabilité générale.</summary>
    async Task<ResultatOutil> ResultatComptable(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await db.LignesEcriture.AsNoTracking().Where(x => db.Ecritures.Any(e => e.Id == x.EcritureId && e.Date >= a.Du && e.Date <= a.Au))
            .Join(db.ComptesComptables, x => x.CompteId, c => c.Id, (x, c) => new { c.Nature, c.Rubrique, x.Debit, x.Credit })
            .Where(x => x.Nature == NatureCompte.Produit || x.Nature == NatureCompte.Charge)
            .GroupBy(x => new { x.Nature, x.Rubrique }).Select(g => new { g.Key.Nature, g.Key.Rubrique, Montant = g.Sum(x => x.Credit - x.Debit) }).ToListAsync();
        var produits = l.Where(x => x.Nature == NatureCompte.Produit).Sum(x => x.Montant);
        var charges = -l.Where(x => x.Nature == NatureCompte.Charge).Sum(x => x.Montant);
        if (l.Count == 0) return new(T("Résultat comptable"), F($"Aucune écriture de gestion {P(a)}. Comptabilisez les pièces depuis Comptabilité › Tableau de bord."), [], [], "/comptabilite");
        var res = produits - charges;
        return new(T("Résultat comptable"), F($"Résultat {P(a)} (écritures, brouillard inclus) : {(res >= 0 ? T("bénéfice") : T("perte"))} de {M(Math.Abs(res))} {dev} — produits {M(produits)} {dev}, charges {M(charges)} {dev}")
            + (produits != 0 ? F($", marge nette {Math.Round(res / produits * 100, 1)} %.") : "."),
            [T("Rubrique"), F($"Montant ({dev})")], l.OrderByDescending(x => x.Nature).ThenBy(x => x.Rubrique).Select(x => new object?[] { x.Rubrique, x.Montant }).ToList(), "/comptabilite/etats");
    }

    // ───────────── Ventes, stock, trésorerie : modules complémentaires ─────────────

    async Task<ResultatOutil> CommandesClients(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Commande
            && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PartiellementLivre || d.Statut == StatutDocument.Livre)
            && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(d => d.Tier!.RaisonSociale.ToLower().Contains(r) || d.Numero.ToLower().Contains(r)); }
        var parStatut = await q.GroupBy(d => d.Statut).Select(g => new { g.Key, Nb = g.Count(), Ttc = g.Sum(d => d.TotalTtc) }).ToListAsync();
        var l = await q.OrderBy(d => d.Date).Take(a.Limite).Select(d => new { d.Numero, C = d.Tier!.RaisonSociale, d.Date, d.Statut, d.TotalTtc }).ToListAsync();
        string Etat(StatutDocument st) => st switch { StatutDocument.PartiellementLivre => T("Livrée en partie"), StatutDocument.Livre => T("Livrée, à facturer"), _ => T("À livrer") };
        return new(T("Commandes clients en cours"),
            F($"{parStatut.Sum(x => x.Nb)} commande(s) client en cours pour {M(parStatut.Sum(x => x.Ttc))} {dev} TTC : {parStatut.Where(x => x.Key == StatutDocument.Valide).Sum(x => x.Nb)} à livrer, ")
            + F($"{parStatut.Where(x => x.Key == StatutDocument.PartiellementLivre).Sum(x => x.Nb)} livrée(s) en partie, {parStatut.Where(x => x.Key == StatutDocument.Livre).Sum(x => x.Nb)} livrée(s) à facturer."),
            [T("Commande"), T("Client"), T("Date"), T("État"), F($"TTC ({dev})")], l.Select(x => new object?[] { x.Numero, x.C, x.Date, Etat(x.Statut), x.TotalTtc }).ToList(), "/documents/commandes");
    }

    async Task<ResultatOutil> Livraisons(ArgsOutil a)
    {
        var depots = await acces.Depots();
        var bl = db.BonsStock.AsNoTracking().Where(b => b.Type == TypeBonStock.Livraison && (depots == null || depots.Contains(b.DepotId)));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); bl = bl.Where(b => b.Tier != null && b.Tier.RaisonSociale.ToLower().Contains(r)); }
        var periode = bl.Where(b => b.Date >= a.Du && b.Date <= a.Au && b.Statut != StatutBonStock.Annule && b.Statut != StatutBonStock.Brouillon);
        var nonFactures = bl.Where(b => b.Statut == StatutBonStock.Valide);
        var l = await nonFactures.OrderBy(b => b.Date).Take(a.Limite).Select(b => new { b.Numero, C = b.Tier != null ? b.Tier.RaisonSociale : null, b.Date, D = b.Depot!.Libelle, Lignes = b.Lignes.Count }).ToListAsync();
        return new(T("Bons de livraison"),
            F($"{await periode.CountAsync()} bon(s) de livraison validé(s) {P(a)} ; {await nonFactures.CountAsync()} bon(s) livré(s) non encore facturé(s) au total."),
            [T("Bon"), T("Client"), T("Date"), T("Dépôt"), T("Lignes")], l.Select(x => new object?[] { x.Numero, x.C, x.Date, x.D, x.Lignes }).ToList(), "/stock/bons/livraisons");
    }

    async Task<ResultatOutil> Inventaires(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Inventaires.AsNoTracking().Where(i => depots == null || depots.Contains(i.DepotId));
        var enCours = await q.Where(i => i.Statut == StatutInventaire.EnComptage).OrderBy(i => i.Date)
            .Select(i => new { i.Numero, i.Libelle, D = i.Depot!.Libelle, i.Date, Lignes = i.Lignes.Count, Comptees = i.Lignes.Count(x => x.QuantiteComptee != null) }).ToListAsync();
        var valides = await q.Where(i => i.Statut == StatutInventaire.Valide && i.Date >= a.Du && i.Date <= a.Au).OrderByDescending(i => i.Date).Take(a.Limite)
            .Select(i => new { i.Numero, i.Libelle, D = i.Depot!.Libelle, i.Date, // écart = compté − théorique (Ecart est calculé en C#, non traduisible en SQL)
                Ecart = i.Lignes.Where(x => x.QuantiteComptee != null).Sum(x => (decimal?)((x.QuantiteComptee!.Value - x.QuantiteTheorique) * x.CoutUnitaire)) ?? 0,
                Lignes = i.Lignes.Count(x => x.QuantiteComptee != null && x.QuantiteComptee != x.QuantiteTheorique) }).ToListAsync();
        var lignes = enCours.Take(a.Limite).Select(x => new object?[] { x.Numero, x.Libelle ?? x.D, x.Date, F($"En comptage ({x.Comptees}/{x.Lignes})"), null })
            .Concat(valides.Select(x => new object?[] { x.Numero, x.Libelle ?? x.D, x.Date, F($"Validé ({x.Lignes} écart(s))"), x.Ecart })).ToList();
        return new(T("Inventaires"), F($"{enCours.Count} inventaire(s) en comptage ; {valides.Count} validé(s) {P(a)}, écart valorisé {M(valides.Sum(x => x.Ecart))} {dev}."),
            [T("Inventaire"), T("Libellé"), T("Date"), T("État"), F($"Écart ({dev})")], lignes, "/stock/inventaires");
    }

    async Task<ResultatOutil> DemandesTransfert(ArgsOutil a)
    {
        var depots = await acces.Depots();
        var q = db.DemandesTransfert.AsNoTracking().Where(d => (d.Statut == StatutDemandeTransfert.Envoyee || d.Statut == StatutDemandeTransfert.Acceptee)
            && (depots == null || depots.Contains(d.DepotSourceId) || depots.Contains(d.DepotDemandeurId)));
        var l = await q.OrderBy(d => d.DateSouhaitee ?? d.Date).Take(a.Limite)
            .Select(d => new { d.Numero, Src = d.DepotSource!.Libelle, Dem = d.DepotDemandeur!.Libelle, d.Date, d.DateSouhaitee, d.Statut, Lignes = d.Lignes.Count }).ToListAsync();
        var aTraiter = await q.CountAsync(d => d.Statut == StatutDemandeTransfert.Envoyee);
        return new(T("Demandes de transfert"), F($"{aTraiter} demande(s) de transfert à accepter ou refuser, {await q.CountAsync() - aTraiter} acceptée(s) en attente de transfert."),
            [T("Demande"), T("Dépôt source"), T("Dépôt demandeur"), T("Date"), T("Souhaitée le"), T("État"), T("Lignes")],
            l.Select(x => new object?[] { x.Numero, x.Src, x.Dem, x.Date, x.DateSouhaitee, x.Statut == StatutDemandeTransfert.Envoyee ? T("À traiter") : T("Acceptée"), x.Lignes }).ToList(),
            "/stock/demandes");
    }

    async Task<ResultatOutil> RetenuesSource(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.CertificatsRetenue.AsNoTracking().Where(c => !c.Annule && c.Date >= a.Du && c.Date <= a.Au);
        var total = await q.SumAsync(c => (decimal?)c.MontantRetenue) ?? 0;
        var nonDeclares = await q.CountAsync(c => c.TejStatut == StatutTej.NonDeclare || c.TejStatut == StatutTej.Rejete);
        var l = await q.GroupBy(c => c.BeneficiaireNom).Select(g => new { g.Key, Nb = g.Count(), Brut = g.Sum(c => c.MontantBrut), Ret = g.Sum(c => c.MontantRetenue) })
            .OrderByDescending(x => x.Ret).Take(a.Limite).ToListAsync();
        return new(T("Retenues à la source"), F($"Retenues à la source {P(a)} : {M(total)} {dev} sur {await q.CountAsync()} certificat(s) ; {nonDeclares} non déclaré(s) ou rejeté(s) sur TEJ."),
            [T("Bénéficiaire"), T("Certificats"), F($"Brut ({dev})"), F($"Retenue ({dev})")], l.Select(x => new object?[] { x.Key, x.Nb, x.Brut, x.Ret }).ToList(), "/achats/certificats");
    }

    async Task<ResultatOutil> OrdresPaiement(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.OrdresPaiement.AsNoTracking().Where(o => o.Statut == StatutOrdrePaiement.APayer);
        var l = await q.OrderBy(o => o.DateSouhaitee ?? o.Date).Take(a.Limite).Select(o => new { o.Numero, o.Beneficiaire, o.Motif, o.DateSouhaitee, o.Date, o.Mode, o.Montant }).ToListAsync();
        var payes = db.OrdresPaiement.AsNoTracking().Where(o => o.Statut == StatutOrdrePaiement.Paye && o.PayeLe >= a.Du && o.PayeLe <= a.Au);
        return new(T("Ordres de paiement"), F($"{await q.CountAsync()} ordre(s) de paiement à payer pour {M(await q.SumAsync(o => (decimal?)o.Montant) ?? 0)} {dev} ; ")
            + F($"{await payes.CountAsync()} payé(s) {P(a)} pour {M(await payes.SumAsync(o => (decimal?)o.Montant) ?? 0)} {dev}."),
            [T("Ordre"), T("Bénéficiaire"), T("Motif"), T("Date souhaitée"), T("Mode"), F($"Montant ({dev})")],
            l.Select(x => new object?[] { x.Numero, x.Beneficiaire, x.Motif, x.DateSouhaitee ?? x.Date, T(x.Mode switch { ModeOrdrePaiement.Especes => "Espèces", ModeOrdrePaiement.Cheque => "Chèque", _ => "Virement" }), x.Montant }).ToList(),
            "/tresorerie/ordres-paiement");
    }

    // ───────────── Comptabilité générale ─────────────

    async Task<ResultatOutil> ComptaAValider(ArgsOutil a)
    {
        var dev = await Devise();
        var brouillard = db.Ecritures.AsNoTracking().Where(e => e.Statut == StatutEcriture.Brouillard);
        var nb = await brouillard.CountAsync();
        var montant = await brouillard.SumAsync(e => (decimal?)e.TotalDebit) ?? 0;
        var parJournal = await brouillard.GroupBy(e => e.Journal!.Code).Select(g => new { g.Key, Nb = g.Count(), D = g.Sum(e => e.TotalDebit) }).OrderByDescending(x => x.Nb).ToListAsync();
        var aCompta = System.Text.Json.JsonSerializer.SerializeToElement(await compta.AComptabiliser(a.Du, a.Au), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var pieces = aCompta.EnumerateObject().Where(x => x.Value.ValueKind == System.Text.Json.JsonValueKind.Number).Sum(x => x.Value.GetInt32());
        return new(T("Comptabilité : travail en attente"),
            F($"{pieces} pièce(s) à comptabiliser {P(a)} ; {nb} écriture(s) en brouillard à valider ({M(montant)} {dev})."),
            [T("Journal"), T("Brouillards"), F($"Montant ({dev})")], parJournal.Select(x => new object?[] { x.Key, x.Nb, x.D }).ToList(), "/comptabilite");
    }

    async Task<ResultatOutil> BalanceComptable(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await db.LignesEcriture.AsNoTracking().Where(x => db.Ecritures.Any(e => e.Id == x.EcritureId && e.Date >= a.Du && e.Date <= a.Au))
            .GroupBy(x => x.CompteCode.Substring(0, 1)).Select(g => new { Classe = g.Key, D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit) }).OrderBy(x => x.Classe).ToListAsync();
        if (l.Count == 0) return new(T("Balance générale"), F($"Aucune écriture {P(a)}."), [], [], "/comptabilite/balance");
        var d = l.Sum(x => x.D); var c = l.Sum(x => x.C);
        return new(T("Balance générale"), F($"Balance {P(a)} (brouillard inclus) : débit {M(d)} {dev}, crédit {M(c)} {dev}") + (d == c ? T(", équilibrée.") : F($", écart {M(d - c)} {dev}.")),
            [T("Classe"), F($"Débit ({dev})"), F($"Crédit ({dev})"), F($"Solde ({dev})")], l.Select(x => new object?[] { F($"Classe {x.Classe}"), x.D, x.C, x.D - x.C }).ToList(), "/comptabilite/balance");
    }

    async Task<ResultatOutil> SoldeCompte(ArgsOutil a)
    {
        var dev = await Devise();
        var r = (a.Recherche ?? "").Trim().ToLower().Replace("compte", "").Trim();
        var code = System.Text.RegularExpressions.Regex.Match(r, @"\d+").Value;
        if (r.Length == 0) return new(T("Solde d'un compte"), T("Précisez le compte : « solde du compte comptable 411 » ou « grand livre 512 »."), [], [], "/comptabilite/grand-livre");
        var comptes = db.ComptesComptables.AsNoTracking().Where(x => code.Length > 0 ? x.Code.StartsWith(code) : x.Libelle.ToLower().Contains(r));
        var l = await db.LignesEcriture.AsNoTracking().Where(x => comptes.Any(c => c.Id == x.CompteId) && db.Ecritures.Any(e => e.Id == x.EcritureId && e.Date >= a.Du && e.Date <= a.Au))
            .GroupBy(x => x.CompteCode).Select(g => new { Code = g.Key, D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit), Nb = g.Count() })
            .OrderBy(x => x.Code).Take(Math.Max(a.Limite, 20)).ToListAsync();
        var libelles = await comptes.Select(c => new { c.Code, c.Libelle }).ToDictionaryAsync(c => c.Code, c => c.Libelle);
        var solde = l.Sum(x => x.D - x.C);
        return new(T("Solde d'un compte"),
            l.Count == 0 ? F($"Aucun mouvement {P(a)} sur les comptes « {a.Recherche} ».")
                : F($"Comptes « {(code.Length > 0 ? code : a.Recherche)} » {P(a)} : solde {(solde >= 0 ? T("débiteur") : T("créditeur"))} de {M(Math.Abs(solde))} {dev} ({l.Sum(x => x.Nb)} ligne(s))."),
            [T("Compte"), T("Libellé"), F($"Débit ({dev})"), F($"Crédit ({dev})"), F($"Solde ({dev})")],
            l.Select(x => new object?[] { x.Code, libelles.GetValueOrDefault(x.Code), x.D, x.C, x.D - x.C }).ToList(),
            code.Length > 0 ? $"/comptabilite/grand-livre?compte={code}" : "/comptabilite/grand-livre");
    }

    async Task<ResultatOutil> ComptesAuxiliaires(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.LignesEcriture.AsNoTracking().Where(x => x.TierId != null && db.Ecritures.Any(e => e.Id == x.EcritureId && e.Date >= a.Du && e.Date <= a.Au));
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(x => db.Tiers.Any(t => t.Id == x.TierId && t.RaisonSociale.ToLower().Contains(r)) || (x.Auxiliaire ?? "").ToLower().Contains(r)); }
        var soldes = await q.GroupBy(x => x.TierId).Select(g => new { TierId = g.Key, Aux = g.Max(x => x.Auxiliaire), D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit) })
            .Where(x => x.D != x.C).ToListAsync();
        var noms = await db.Tiers.AsNoTracking().Where(t => soldes.Select(s => s.TierId).Contains(t.Id)).Select(t => new { t.Id, t.RaisonSociale }).ToDictionaryAsync(t => t.Id, t => t.RaisonSociale);
        var deb = soldes.Where(x => x.D > x.C).Sum(x => x.D - x.C); var cre = soldes.Where(x => x.C > x.D).Sum(x => x.C - x.D);
        return new(T("Comptes auxiliaires"), F($"{soldes.Count} compte(s) de tiers non soldé(s) {P(a)} : soldes débiteurs {M(deb)} {dev}, soldes créditeurs {M(cre)} {dev}."),
            [T("Auxiliaire"), T("Tiers"), F($"Débit ({dev})"), F($"Crédit ({dev})"), F($"Solde ({dev})")],
            soldes.OrderByDescending(x => Math.Abs(x.D - x.C)).Take(a.Limite).Select(x => new object?[] { x.Aux, noms.GetValueOrDefault(x.TierId!.Value), x.D, x.C, x.D - x.C }).ToList(),
            "/comptabilite/auxiliaires");
    }

    // ───────────── BTP, référentiels ─────────────

    async Task<ResultatOutil> SituationsBtp(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.SituationsTravaux.AsNoTracking().Where(s => s.Statut == StatutSituation.Validee
            && db.Chantiers.Any(c => c.Id == s.ChantierId && (depots == null || depots.Contains(c.DepotId))));
        var periode = q.Where(s => s.Date >= a.Du && s.Date <= a.Au);
        var aFacturer = q.Where(s => s.DocumentId == null);
        var l = await aFacturer.OrderBy(s => s.Date).Take(a.Limite)
            .Join(db.Chantiers, s => s.ChantierId, c => c.Id, (s, c) => new { c.Numero, c.Libelle, c.ClientNom, S = s.Numero, s.Date, s.NetAPayer }).ToListAsync();
        return new(T("Situations de travaux"), F($"{await periode.CountAsync()} situation(s) validée(s) {P(a)} pour {M(await periode.SumAsync(s => (decimal?)s.NetAPayer) ?? 0)} {dev} net à payer ; ")
            + F($"{await aFacturer.CountAsync()} situation(s) à facturer ({M(await aFacturer.SumAsync(s => (decimal?)s.NetAPayer) ?? 0)} {dev})."),
            [T("Chantier"), T("Client"), T("Situation"), T("Date"), F($"Net à payer ({dev})")],
            l.Select(x => new object?[] { $"{x.Numero} — {x.Libelle}", x.ClientNom, F($"n° {x.S}"), x.Date, x.NetAPayer }).ToList(), "/btp/chantiers");
    }

    static readonly string[] MotsStatut = ["bloque", "bloques", "bloquee", "bloquees", "inactif", "inactifs", "inactive", "inactives", "desactive", "desactives", "blocked"];
    static ArgsOutil SansStatut(ArgsOutil a) => a.Recherche != null && a.Recherche.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(m => MotsStatut.Contains(AssistantRouteur.Normaliser(m).Trim()))
        ? a with { Recherche = null } : a;

    async Task<ResultatOutil> TiersBloques(ArgsOutil a)
    {
        a = SansStatut(a);
        var q = db.Tiers.AsNoTracking().Where(t => t.Bloque || !t.Actif);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(t => t.RaisonSociale.ToLower().Contains(r) || t.Code.ToLower().Contains(r)); }
        var bloques = await q.CountAsync(t => t.Bloque);
        var l = await q.OrderByDescending(t => t.Bloque).ThenBy(t => t.RaisonSociale).Take(a.Limite)
            .Select(t => new { t.Code, t.RaisonSociale, t.Bloque, t.EstClient, t.EstFournisseur, t.Ville }).ToListAsync();
        return new(T("Tiers bloqués et inactifs"), F($"{bloques} tiers bloqué(s) (aucune nouvelle pièce) et {await q.CountAsync() - bloques} inactif(s)."),
            [T("Code"), T("Tiers"), T("Statut"), T("Rôle"), T("Ville")],
            l.Select(x => new object?[] { x.Code, x.RaisonSociale, x.Bloque ? T("Bloqué") : T("Inactif"),
                string.Join(", ", new[] { x.EstClient ? T("client") : null, x.EstFournisseur ? T("fournisseur") : null }.Where(y => y != null)), x.Ville }).ToList(), "/tiers");
    }

    async Task<ResultatOutil> ArticlesInactifs(ArgsOutil a)
    {
        a = SansStatut(a);
        var q = db.Articles.AsNoTracking().Where(x => !x.Actif && x.ModeleId == null);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(x => x.Designation.ToLower().Contains(r) || x.Code.ToLower().Contains(r)); }
        var l = await q.OrderBy(x => x.Code).Take(a.Limite).Select(x => new
        {
            x.Code, x.Designation, x.Type, Stock = db.Stocks.Where(s => s.ArticleId == x.Id || db.Articles.Any(v => v.ModeleId == x.Id && v.Id == s.ArticleId)).Sum(s => (decimal?)s.Quantite) ?? 0,
        }).ToListAsync();
        var avecStock = await q.CountAsync(x => db.Stocks.Any(s => s.ArticleId == x.Id && s.Quantite != 0));
        return new(T("Articles inactifs"), F($"{await q.CountAsync()} article(s) ou prestation(s) inactif(s), dont {avecStock} avec du stock restant. Ils se réactivent depuis Articles › onglet Inactifs."),
            [T("Code"), T("Désignation"), T("Type"), T("Stock")], l.Select(x => new object?[] { x.Code, x.Designation, x.Type == TypeArticle.Prestation ? T("Prestation") : T("Article"), x.Stock }).ToList(),
            "/articles?actif=false");
    }

    // ───────────── Maintenance (GMAO) ─────────────

    static readonly Dictionary<string, string> StatutsEquipement = new() { ["EnService"] = "En service", ["EnPanne"] = "En panne", ["EnMaintenance"] = "En maintenance", ["Arrete"] = "À l'arrêt", ["Reforme"] = "Réformé" };
    static readonly Dictionary<string, string> StatutsOrdre = new() { ["Brouillon"] = "Brouillon", ["Planifie"] = "Planifié", ["EnCours"] = "En cours", ["AttentePieces"] = "Attente pièces", ["Termine"] = "Terminé", ["Cloture"] = "Clôturé", ["Annule"] = "Annulé" };
    static readonly Dictionary<string, string> Priorites = new() { ["Urgente"] = "Urgente", ["Haute"] = "Haute", ["Normale"] = "Normale", ["Basse"] = "Basse" };
    static readonly Dictionary<string, string> TypesMaintenance = new()
    {
        ["PreventiveSystematique"] = "Préventive systématique", ["PreventiveConditionnelle"] = "Préventive conditionnelle", ["CorrectivePalliative"] = "Corrective palliative",
        ["CorrectiveCurative"] = "Corrective curative", ["Ameliorative"] = "Améliorative", ["Reglementaire"] = "Contrôle réglementaire",
    };
    static readonly Dictionary<string, string> Niveaux = new() { ["Information"] = "Information", ["Avertissement"] = "Avertissement", ["Panne"] = "Panne" };
    static string L(Dictionary<string, string> d, Enum e) => T(d.GetValueOrDefault(e.ToString()) ?? e.ToString());
    static string H(decimal? h) => h == null ? "—" : F($"{Math.Round(h.Value, 1)} h");

    /// <summary>Équipements des dépôts de l'utilisateur, filtrés par le texte recherché (code, désignation, n° de série, localisation).</summary>
    async Task<IQueryable<int>> EquipementsVisibles(string? recherche = null)
    {
        var depots = await acces.Depots();
        var q = db.Equipements.AsNoTracking().Where(e => depots == null || depots.Contains(e.DepotId));
        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var r = Like(recherche);
            q = q.Where(e => e.Code.ToLower().Contains(r) || e.Designation.ToLower().Contains(r) || (e.NumeroSerie ?? "").ToLower().Contains(r) || (e.Localisation ?? "").ToLower().Contains(r));
        }
        return q.Select(e => e.Id);
    }

    IQueryable<OrdreTravail> OrdresOuverts() => db.OrdresTravail.AsNoTracking().Where(o => o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie
        || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces);

    async Task<ResultatOutil> GmaoDemandes(ArgsOutil a)
    {
        var eqs = await EquipementsVisibles(a.Recherche);
        var q = db.DemandesIntervention.AsNoTracking().Where(d => d.Statut == StatutDemandeIntervention.Nouvelle && eqs.Contains(d.EquipementId));
        var n = await q.CountAsync();
        var auto = await q.CountAsync(d => d.Automatique);
        var arret = await q.CountAsync(d => d.EquipementArrete);
        var l = await q.OrderBy(d => d.Priorite).ThenBy(d => d.Date).Take(a.Limite)
            .Select(d => new { d.Numero, d.Date, Equipement = d.Equipement!.Code + " — " + d.Equipement.Designation, d.Priorite, d.Automatique, d.Demandeur, d.EquipementArrete, d.Description }).ToListAsync();
        var texte = n == 0 ? T("Aucune demande d'intervention à traiter.")
            : F($"{n} demande(s) d'intervention à traiter, dont {auto} ouverte(s) automatiquement par la supervision et {arret} avec l'équipement arrêté.");
        return new(T("Demandes d'intervention"), texte, [T("Demande"), T("Date"), T("Équipement"), T("Priorité"), T("Demandeur"), T("Description")],
            l.Select(x => new object?[] { x.Numero, DateOnly.FromDateTime(x.Date.ToLocalTime()), x.Equipement, L(Priorites, x.Priorite),
                x.Automatique ? T("Supervision (automatique)") : x.Demandeur, (x.EquipementArrete ? T("[arrêt] ") : "") + (x.Description.Length > 90 ? x.Description[..89] + "…" : x.Description) }).ToList(),
            "/gmao/demandes");
    }

    async Task<ResultatOutil> GmaoOrdres(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var eqs = await EquipementsVisibles(a.Recherche);
        var q = OrdresOuverts().Where(o => eqs.Contains(o.EquipementId));
        var n = await q.CountAsync();
        var retard = await q.CountAsync(o => o.DatePrevue < auj);
        var urgents = await q.CountAsync(o => o.Priorite == PrioriteMaintenance.Urgente || o.Priorite == PrioriteMaintenance.Haute);
        var enCours = await q.CountAsync(o => o.Statut == StatutOrdreTravail.EnCours);
        var charge = await q.SumAsync(o => (decimal?)o.DureeEstimeeHeures) ?? 0;
        var l = await q.OrderBy(o => o.DatePrevue < auj ? 0 : 1).ThenBy(o => o.Priorite).ThenBy(o => o.DatePrevue).Take(a.Limite)
            .Select(o => new { o.Numero, o.Titre, Equipement = o.Equipement!.Code, o.Type, o.Priorite, o.Statut, o.DatePrevue,
                Technicien = o.Technicien == null ? null : o.Technicien.Prenom + " " + o.Technicien.Nom }).ToListAsync();
        var texte = n == 0 ? T("Aucun ordre de travail de maintenance ouvert.")
            : F($"{n} ordre(s) de travail ouvert(s) : {retard} en retard, {urgents} urgent(s) ou prioritaire(s), {enCours} en cours ; charge estimée {Math.Round(charge, 1)} h.");
        return new(T("Ordres de travail de maintenance"), texte, [T("Ordre"), T("Titre"), T("Équipement"), T("Type"), T("Priorité"), T("État"), T("Prévu le"), T("Technicien")],
            l.Select(x => new object?[] { x.Numero, x.Titre, x.Equipement, L(TypesMaintenance, x.Type), L(Priorites, x.Priorite), L(StatutsOrdre, x.Statut), x.DatePrevue, x.Technicien }).ToList(),
            "/gmao/ordres?ouverts=1");
    }

    async Task<ResultatOutil> GmaoPreventif(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var eqs = await EquipementsVisibles(a.Recherche);
        var plans = await db.PlansMaintenance.AsNoTracking().Include(x => x.Equipement).Where(x => x.Actif && eqs.Contains(x.EquipementId)
            && x.Equipement!.Statut != StatutEquipement.Reforme).ToListAsync();
        var ouverts = await OrdresOuverts().Where(o => o.PlanId != null).Select(o => new { PlanId = o.PlanId!.Value, o.Numero }).ToListAsync();
        var lignes = plans.Select(x =>
        {
            var ot = ouverts.FirstOrDefault(o => o.PlanId == x.Id)?.Numero;
            var compteur = x.Equipement!.Compteur;
            var enRetard = GmaoCalculs.EnRetard(x, auj, compteur);
            var aLancer = ot == null && GmaoCalculs.AGenerer(x, auj, compteur);
            var prochain = x.ProchaineDate != null && x.ProchaineDate <= auj.AddDays(30);
            var etat = enRetard ? T("En retard") : ot != null ? F($"Ordre {ot} ouvert") : aLancer ? T("À lancer") : T("À venir");
            var echeance = x.Periodicite == PeriodiciteMaintenance.Compteur ? F($"{x.ProchainCompteur} {x.Equipement.UniteCompteur}") : (object?)x.ProchaineDate;
            return (x, enRetard, aLancer, prochain, Ligne: new object?[] { x.Code, x.Libelle, x.Equipement.Code + " — " + x.Equipement.Designation, echeance, etat });
        }).ToList();
        var retard = lignes.Count(l => l.enRetard);
        var lancer = lignes.Count(l => l.aLancer);
        var prochains = lignes.Count(l => l.prochain && !l.enRetard);
        var texte = plans.Count == 0 ? T("Aucun plan de maintenance préventive actif.")
            : F($"{plans.Count} plan(s) préventif(s) actif(s) : {retard} en retard, {lancer} à lancer, {prochains} échéance(s) dans les 30 jours.")
              + (lancer > 0 ? T(" Lancez « Générer les ordres préventifs » dans Maintenance › Vue d'ensemble.") : "");
        return new(T("Maintenance préventive"), texte, [T("Plan"), T("Libellé"), T("Équipement"), T("Échéance"), T("État")],
            lignes.Where(l => l.enRetard || l.aLancer || l.prochain).OrderByDescending(l => l.enRetard).ThenByDescending(l => l.aLancer).ThenBy(l => l.x.ProchaineDate)
                .Take(a.Limite).Select(l => l.Ligne).ToList(), "/gmao/plans?echus=1");
    }

    async Task<ResultatOutil> GmaoEquipements(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var depuis = DateTime.Today.AddMonths(-12);
        var eqs = await EquipementsVisibles(a.Recherche);
        var parc = db.Equipements.AsNoTracking().Where(e => eqs.Contains(e.Id) && e.Statut != StatutEquipement.Reforme);
        if (!string.IsNullOrWhiteSpace(a.Recherche) && await parc.CountAsync() == 1)
        {
            var e = await parc.FirstAsync();
            var ots = await OrdresOuverts().CountAsync(o => o.EquipementId == e.Id);
            var pannes = await db.OrdresTravail.AsNoTracking().CountAsync(o => o.EquipementId == e.Id && o.Defaillance && o.Statut != StatutOrdreTravail.Annule && o.CreeLe >= depuis);
            var alarmes = await db.EvenementsEquipement.AsNoTracking().CountAsync(x => x.EquipementId == e.Id && x.Active && x.Niveau != NiveauAlarme.Information);
            var derniers = await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == e.Id).OrderByDescending(o => o.Id).Take(a.Limite)
                .Select(o => new { o.Numero, o.Titre, o.Type, o.Statut, o.DatePrevue, o.CoutTotal }).ToListAsync();
            var dev = await Devise();
            var texte = F($"{e.Code} — {e.Designation} : {L(StatutsEquipement, e.Statut)}, criticité {e.Criticite}") + (e.Localisation != null ? F($", {e.Localisation}") : "")
                + F($" ; {ots} ordre(s) ouvert(s), {pannes} panne(s) sur 12 mois, {alarmes} alarme(s) active(s).")
                + (e.FinGarantie != null ? (e.FinGarantie >= auj ? F($" Garantie jusqu'au {e.FinGarantie:dd/MM/yyyy}.") : F($" Garantie expirée le {e.FinGarantie:dd/MM/yyyy}.")) : "")
                + (e.UniteCompteur != null ? F($" Compteur : {e.Compteur} {e.UniteCompteur}.") : "");
            return new(F($"Équipement {e.Code}"), texte, [T("Ordre"), T("Titre"), T("Type"), T("État"), T("Prévu le"), F($"Coût ({dev})")],
                derniers.Select(x => new object?[] { x.Numero, x.Titre, L(TypesMaintenance, x.Type), L(StatutsOrdre, x.Statut), x.DatePrevue, x.CoutTotal }).ToList(), $"/gmao/equipements/{e.Id}");
        }
        var parStatut = await parc.GroupBy(e => e.Statut).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        int N(StatutEquipement s) => parStatut.FirstOrDefault(x => x.Key == s)?.N ?? 0;
        var total = parStatut.Sum(x => x.N);
        var garanties = await parc.CountAsync(e => e.FinGarantie != null && e.FinGarantie >= auj && e.FinGarantie <= auj.AddDays(60));
        var l = await parc.Where(e => e.Statut != StatutEquipement.EnService).OrderBy(e => e.Statut).ThenBy(e => e.Criticite).ThenBy(e => e.Code).Take(a.Limite)
            .Select(e => new { e.Code, e.Designation, e.Statut, e.Criticite, e.Localisation, Ots = db.OrdresTravail.Count(o => o.EquipementId == e.Id
                && (o.Statut == StatutOrdreTravail.Brouillon || o.Statut == StatutOrdreTravail.Planifie || o.Statut == StatutOrdreTravail.EnCours || o.Statut == StatutOrdreTravail.AttentePieces)) }).ToListAsync();
        var texte2 = total == 0 ? T("Aucun équipement enregistré.")
            : F($"{total} équipement(s) : {N(StatutEquipement.EnService)} en service, {N(StatutEquipement.EnPanne)} en panne, {N(StatutEquipement.EnMaintenance)} en maintenance, {N(StatutEquipement.Arrete)} à l'arrêt ; {garanties} garantie(s) expirant dans les 60 jours.");
        return new(T("Parc d'équipements"), texte2, [T("Équipement"), T("Désignation"), T("État"), T("Criticité"), T("Localisation"), T("Ordres ouverts")],
            l.Select(x => new object?[] { x.Code, x.Designation, L(StatutsEquipement, x.Statut), x.Criticite.ToString(), x.Localisation, x.Ots }).ToList(), "/gmao/equipements");
    }

    async Task<ResultatOutil> GmaoIndicateurs(ArgsOutil a)
    {
        var dev = await Devise();
        var hpj = await db.Parametres.AsNoTracking().Select(p => p.GmaoHeuresParJour).FirstAsync();
        var eqs = await EquipementsVisibles(a.Recherche);
        var debutParc = a.Du.Year <= 2000 ? DateTime.Today.AddMonths(-12) : a.Du.ToDateTime(TimeOnly.MinValue);
        var fin = a.Au.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var nbEq = await db.Equipements.AsNoTracking().CountAsync(e => eqs.Contains(e.Id) && e.Statut != StatutEquipement.Reforme);
        if (nbEq == 0) return new(T("Indicateurs de maintenance"), T("Aucun équipement enregistré."), [], [], "/gmao/indicateurs");
        var ots = db.OrdresTravail.AsNoTracking().Where(o => eqs.Contains(o.EquipementId) && o.Statut != StatutOrdreTravail.Annule);
        var arrets = await ots.Where(o => o.ArretDebut != null && o.ArretDebut < fin && (o.ArretFin == null || o.ArretFin > debutParc))
            .Select(o => new { o.EquipementId, Arret = new ArretEquipement(o.ArretDebut!.Value, o.ArretFin, o.Defaillance) }).ToListAsync();
        var pannesSansArret = await ots.CountAsync(o => o.Defaillance && o.ArretDebut == null && o.CreeLe >= debutParc && o.CreeLe < fin);
        var k = GmaoCalculs.Indicateurs(arrets.Select(x => x.Arret).Concat(Enumerable.Range(0, pannesSansArret).Select(_ => new ArretEquipement(fin.AddSeconds(-1), fin))),
            debutParc, fin, hpj, nbEq);
        var faits = ots.Where(o => (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture) && o.Fin >= debutParc && o.Fin < fin);
        var cout = await faits.SumAsync(o => (decimal?)o.CoutTotal) ?? 0;
        var preventif = await faits.Where(o => o.Type == TypeMaintenance.PreventiveSystematique || o.Type == TypeMaintenance.PreventiveConditionnelle || o.Type == TypeMaintenance.Reglementaire)
            .SumAsync(o => (decimal?)o.CoutTotal) ?? 0;
        var top = await ots.Where(o => o.Defaillance && o.CreeLe >= debutParc && o.CreeLe < fin)
            .GroupBy(o => new { o.EquipementId, o.Equipement!.Code, o.Equipement.Designation })
            .Select(g => new { g.Key.EquipementId, Equipement = g.Key.Code + " — " + g.Key.Designation, Pannes = g.Count(), Cout = g.Sum(o => o.CoutTotal) })
            .OrderByDescending(x => x.Pannes).ThenByDescending(x => x.Cout).Take(a.Limite).ToListAsync();
        var periode = a.Du.Year <= 2000 ? T("sur 12 mois") : P(a);
        var texte = F($"Parc de {nbEq} équipement(s) {periode} : disponibilité {Math.Round(k.Disponibilite, 2)} %, MTBF {H(k.Mtbf)}, MTTR {H(k.Mttr)}, {k.Defaillances} défaillance(s), {H(k.HeuresArret)} d'arrêt ; coût de maintenance {M(cout)} {dev}")
            + (cout > 0 ? F($" (préventif {Math.Round(preventif / cout * 100, 1)} %).") : ".");
        return new(T("Indicateurs de maintenance"), texte, [T("Équipement"), T("Pannes"), T("Heures d'arrêt"), F($"Coût ({dev})")],
            top.Select(x => new object?[] { x.Equipement, x.Pannes,
                Math.Round(arrets.Where(r => r.EquipementId == x.EquipementId && r.Arret.Defaillance).Sum(r => GmaoCalculs.Heures(r.Arret.Debut, r.Arret.Fin ?? DateTime.Now, debutParc, fin)) * hpj / 24m, 1),
                x.Cout }).ToList(), "/gmao/indicateurs");
    }

    async Task<ResultatOutil> GmaoAlarmes(ArgsOutil a)
    {
        var eqs = await EquipementsVisibles(a.Recherche);
        var connexions = await db.ConnexionsEquipement.AsNoTracking().Where(c => c.Actif && eqs.Contains(c.EquipementId))
            .Select(c => new { c.EchecsConsecutifs }).ToListAsync();
        if (connexions.Count == 0)
            return new(T("Supervision des équipements"), T("Aucun équipement connecté : reliez-les depuis la fiche de l'équipement, onglet « Connexion et alarmes »."), [], [], "/gmao/supervision");
        var q = db.EvenementsEquipement.AsNoTracking().Where(e => e.Active && e.Niveau != NiveauAlarme.Information && eqs.Contains(e.EquipementId));
        var n = await q.CountAsync();
        var pannes = await q.CountAsync(e => e.Niveau == NiveauAlarme.Panne);
        var enDefaut = connexions.Count(c => c.EchecsConsecutifs > 0);
        var l = await q.OrderByDescending(e => e.Niveau).ThenByDescending(e => e.DerniereOccurrence).Take(a.Limite)
            .Select(e => new { e.Date, e.Niveau, e.Code, e.Message, e.Occurrences,
                Equipement = db.Equipements.Where(x => x.Id == e.EquipementId).Select(x => x.Code).FirstOrDefault(),
                Demande = db.DemandesIntervention.Where(d => d.Id == e.DemandeInterventionId).Select(d => d.Numero).FirstOrDefault() }).ToListAsync();
        var texte = (n == 0 ? T("Aucune alarme active.") : F($"{n} alarme(s) active(s), dont {pannes} panne(s)."))
            + F($" {connexions.Count} connexion(s) supervisée(s), {enDefaut} en défaut de communication.");
        return new(T("Supervision des équipements"), texte, [T("Depuis"), T("Équipement"), T("Gravité"), T("Alarme"), T("Répétitions"), T("Demande")],
            l.Select(x => new object?[] { DateOnly.FromDateTime(x.Date.ToLocalTime()), x.Equipement, L(Niveaux, x.Niveau),
                (x.Code != null ? x.Code + " : " : "") + (x.Message.Length > 90 ? x.Message[..89] + "…" : x.Message), x.Occurrences, x.Demande }).ToList(), "/gmao/supervision");
    }

    // ───────────── Immobilisations ─────────────

    static readonly Dictionary<string, string> StatutsImmo = new() { ["EnCours"] = "Non mise en service", ["EnService"] = "En service", ["Sortie"] = "Sortie" };
    static readonly Dictionary<string, string> MethodesImmo = new() { ["Lineaire"] = "linéaire", ["Degressif"] = "dégressif", ["UnitesOeuvre"] = "selon l'usage", ["NonAmortissable"] = "non amortissable" };

    async Task<IQueryable<Immobilisation>> ImmosVisibles()
    {
        var depots = await acces.Depots();
        return db.Immobilisations.AsNoTracking().Where(i => i.Statut != StatutImmobilisation.Sortie && (depots == null || depots.Contains(i.DepotId)));
    }

    async Task<ResultatOutil> ImmoRegistre(ArgsOutil a)
    {
        var dev = await Devise();
        var q = await ImmosVisibles();
        if (!string.IsNullOrWhiteSpace(a.Recherche))
        {
            var r = Like(a.Recherche);
            var f = q.Where(i => i.Code.ToLower().Contains(r) || i.Designation.ToLower().Contains(r) || (i.NumeroSerie ?? "").ToLower().Contains(r) || (i.Localisation ?? "").ToLower().Contains(r));
            var n = await f.CountAsync();
            if (n == 1)
            {
                var i = await f.Include(x => x.Categorie).FirstAsync();
                var vnc = i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations;
                var site = await db.Depots.AsNoTracking().Where(d => d.Id == i.DepotId).Select(d => d.Libelle).FirstOrDefaultAsync();
                var texte = F($"{i.Code} — {i.Designation} ({i.Categorie!.Libelle}) : {L(StatutsImmo, i.Statut)}, acquise le {i.DateAcquisition:dd/MM/yyyy} pour {M(i.ValeurBrute)} {dev}")
                    + (i.DateMiseEnService != null ? F($", mise en service le {i.DateMiseEnService:dd/MM/yyyy}") : "")
                    + (i.Methode == MethodeAmortissement.NonAmortissable ? T(", non amortissable") : F($", amortissement {L(MethodesImmo, i.Methode)} sur {i.DureeMois} mois"))
                    + F($" ; amortissements et dépréciations {M(i.CumulAmortissements + i.CumulDepreciations)} {dev}, valeur nette {M(vnc)} {dev}.")
                    + (site != null ? F($" Site : {site}") + (i.Localisation != null ? F($", {i.Localisation}") : "") + "." : "");
                var dots = await db.DotationsImmobilisation.AsNoTracking().Where(d => d.ImmobilisationId == i.Id).OrderByDescending(d => d.Au).Take(a.Limite)
                    .Select(d => new { d.Au, d.Montant }).ToListAsync();
                return new(F($"Immobilisation {i.Code}"), texte, [T("Dotation au"), F($"Montant ({dev})")], dots.Select(d => new object?[] { d.Au, d.Montant }).ToList(), $"/immobilisations/{i.Id}");
            }
            if (n > 1) q = f;
        }
        var parCat = await q.GroupBy(i => i.Categorie!.Libelle).Select(g => new
        {
            Categorie = g.Key, N = g.Count(), Brut = g.Sum(i => i.ValeurBrute), Amort = g.Sum(i => i.CumulAmortissements + i.CumulDepreciations),
        }).OrderByDescending(x => x.Brut).ToListAsync();
        var total = parCat.Sum(x => x.N);
        if (total == 0) return new(T("Registre des immobilisations"), T("Aucune immobilisation enregistrée."), [], [], "/immobilisations/registre");
        var brut = parCat.Sum(x => x.Brut); var am = parCat.Sum(x => x.Amort);
        var encours = await q.CountAsync(i => i.Statut == StatutImmobilisation.EnCours);
        var amorties = await q.CountAsync(i => i.Statut == StatutImmobilisation.EnService && i.Methode != MethodeAmortissement.NonAmortissable
            && i.ValeurBrute - i.CumulAmortissements - i.CumulDepreciations <= i.ValeurResiduelle);
        var texte2 = F($"{total} immobilisation(s) : valeur brute {M(brut)} {dev}, amortissements et dépréciations {M(am)} {dev}, valeur nette comptable {M(brut - am)} {dev} ; {encours} non mise(s) en service, {amorties} totalement amortie(s).");
        return new(T("Registre des immobilisations"), texte2, [T("Catégorie"), T("Biens"), F($"Valeur brute ({dev})"), F($"Amortissements ({dev})"), F($"VNC ({dev})")],
            parCat.Take(Math.Max(a.Limite, 12)).Select(x => new object?[] { x.Categorie, x.N, x.Brut, x.Amort, x.Brut - x.Amort }).ToList(), "/immobilisations/registre");
    }

    async Task<ResultatOutil> ImmoDotations(ArgsOutil a)
    {
        var dev = await Devise();
        var visibles = (await ImmosVisibles()).Select(i => i.Id);
        var dots = db.DotationsImmobilisation.AsNoTracking().Where(d => d.Au >= a.Du && d.Au <= a.Au && (visibles.Contains(d.ImmobilisationId)
            || db.Immobilisations.Any(i => i.Id == d.ImmobilisationId && i.Statut == StatutImmobilisation.Sortie)));
        var total = await dots.SumAsync(d => (decimal?)d.Montant) ?? 0;
        var lots = await db.LotsDotations.AsNoTracking().Where(l => l.Au >= a.Du && l.Au <= a.Au).OrderByDescending(l => l.Au).Take(Math.Max(a.Limite, 12)).ToListAsync();
        var dernier = await db.LotsDotations.AsNoTracking().OrderByDescending(l => l.Au).Select(l => (DateOnly?)l.Au).FirstOrDefaultAsync();
        var encours = await (await ImmosVisibles()).CountAsync(i => i.Statut == StatutImmobilisation.EnCours);
        var texte = (total == 0 ? F($"Aucune dotation aux amortissements {P(a)}.") : F($"Dotations aux amortissements {P(a)} : {M(total)} {dev}."))
            + (dernier != null ? F($" Dernière génération au {dernier:dd/MM/yyyy}.") : T(" Aucune dotation générée à ce jour."))
            + (encours > 0 ? F($" {encours} immobilisation(s) pas encore mise(s) en service (non amorties).") : "");
        return new(T("Dotations aux amortissements"), texte, [T("Lot"), T("Du"), T("Au"), T("Biens"), F($"Montant ({dev})")],
            lots.Select(l => new object?[] { l.Numero, l.Du, l.Au, l.Nombre, l.Total }).ToList(), "/immobilisations/dotations");
    }

    // ───────────── Parc automobile ─────────────

    static readonly Dictionary<string, string> TypesEcheanceVeh = new()
    {
        ["Vignette"] = "Vignette", ["VisiteTechnique"] = "Visite technique", ["CarteGrise"] = "Carte grise", ["AutorisationTransport"] = "Autorisation de transport",
        ["Tachygraphe"] = "Tachygraphe", ["Extincteur"] = "Extincteur", ["ControlePollution"] = "Contrôle de pollution", ["Autre"] = "Autre",
    };
    static readonly Dictionary<string, string> StatutsSinistre = new()
        { ["Declare"] = "Déclaré", ["EnExpertise"] = "En expertise", ["EnReparation"] = "En réparation", ["Indemnise"] = "Indemnisé", ["Clos"] = "Clos", ["SansSuite"] = "Sans suite" };
    static readonly Dictionary<string, string> TypesSinistre = new()
    {
        ["Accident"] = "Accident", ["BrisDeGlace"] = "Bris de glace", ["Vol"] = "Vol", ["TentativeVol"] = "Tentative de vol", ["Incendie"] = "Incendie",
        ["Vandalisme"] = "Vandalisme", ["EvenementNaturel"] = "Événement naturel", ["Autre"] = "Autre",
    };
    static readonly Dictionary<string, string> StatutsReservation = new()
        { ["Demandee"] = "Demandée", ["Acceptee"] = "Acceptée", ["Refusee"] = "Refusée", ["EnCours"] = "En cours", ["Terminee"] = "Terminée", ["Annulee"] = "Annulée" };
    static readonly Dictionary<string, string> AffectationsVeh = new() { ["Nominative"] = "Nominative", ["Service"] = "Service", ["Pool"] = "Pool" };

    async Task<IQueryable<Vehicule>> VehiculesVisibles()
    {
        var depots = await acces.Depots();
        return db.Vehicules.AsNoTracking().Where(v => v.Statut == StatutVehicule.EnService && (depots == null || depots.Contains(v.Equipement!.DepotId)));
    }

    /// <summary>Véhicules correspondant au texte recherché (immatriculation, marque, modèle) ; tous si rien ne correspond.</summary>
    async Task<IQueryable<Vehicule>> VehiculesRecherche(string? recherche)
    {
        var q = await VehiculesVisibles();
        if (string.IsNullOrWhiteSpace(recherche)) return q;
        var r = Like(recherche); var immat = ParcCalculs.NormaliserImmatriculation(recherche);
        var f = q.Where(v => v.Immatriculation == immat || v.Immatriculation.ToLower().Contains(r) || (v.Vin ?? "").ToLower() == r
            || (v.Equipement!.Fabricant ?? "").ToLower().Contains(r) || (v.Equipement!.Modele ?? "").ToLower().Contains(r) || v.Equipement!.Code.ToLower() == r);
        return await f.AnyAsync() ? f : q;
    }

    async Task<ResultatOutil> ParcVehicules(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var q = await VehiculesRecherche(a.Recherche);
        var affs = db.AffectationsVehicule.AsNoTracking().Where(x => x.Fin == null);
        if (!string.IsNullOrWhiteSpace(a.Recherche) && await q.CountAsync() == 1)
        {
            var v = await q.Include(x => x.Equipement).FirstAsync();
            var e = v.Equipement!;
            var aff = await affs.Where(x => x.VehiculeId == v.Id).OrderByDescending(x => x.Debut).Select(x => new { x.Type, Conducteur = x.Employe == null ? null : x.Employe.Prenom + " " + x.Employe.Nom }).FirstOrDefaultAsync();
            var pleins = await db.PleinsCarburant.AsNoTracking().Where(p => p.VehiculeId == v.Id).OrderBy(p => p.Date).ThenBy(p => p.Kilometrage)
                .Select(p => new PleinCalcul(p.Date, p.Kilometrage, p.Litres, p.PleinComplet)).ToListAsync();
            var conso = ParcCalculs.ConsommationMoyenne(pleins);
            var ech = (await db.EcheancesVehicule.AsNoTracking().Where(x => x.VehiculeId == v.Id && !x.Renouvelee).Select(x => new { Objet = x.Type.ToString(), x.Fin, Assurance = false }).ToListAsync())
                .Concat(await db.AssurancesVehicule.AsNoTracking().Where(x => x.VehiculeId == v.Id && !x.Renouvelee).Select(x => new { Objet = x.NumeroPolice, x.Fin, Assurance = true }).ToListAsync())
                .OrderBy(x => x.Fin).Take(a.Limite).ToList();
            var ots = await OrdresOuverts().CountAsync(o => o.EquipementId == e.Id);
            var texte = F($"{v.Immatriculation} — {e.Fabricant} {e.Modele} : {L(StatutsEquipement, e.Statut)}, {e.Compteur:N0} km")
                + (aff == null ? T(", non affecté") : aff.Conducteur != null ? F($", affecté à {aff.Conducteur}") : F($", affectation {L(AffectationsVeh, aff.Type)}"))
                + (conso != null ? F($", consommation moyenne {conso} L/100 km") : "") + F($" ; {ots} ordre(s) de maintenance ouvert(s).");
            return new(F($"Véhicule {v.Immatriculation}"), texte, [T("Échéance"), T("Fin"), T("État")],
                ech.Select(x => new object?[] { x.Assurance ? F($"Assurance {x.Objet}") : T(TypesEcheanceVeh.GetValueOrDefault(x.Objet) ?? x.Objet), x.Fin,
                    x.Fin < auj ? T("Expirée") : x.Fin <= auj.AddDays(30) ? T("À renouveler") : T("Valide") }).ToList(), $"/parc/vehicules/{v.Id}");
        }
        var total = await q.CountAsync();
        if (total == 0) return new(T("Parc automobile"), T("Aucun véhicule en service."), [], [], "/parc/vehicules");
        var indispo = await q.CountAsync(v => v.Equipement!.Statut != StatutEquipement.EnService);
        var pool = await q.CountAsync(v => v.Pool);
        var loues = await q.CountAsync(v => v.Propriete != ProprieteVehicule.Propriete);
        var nominatifs = await q.CountAsync(v => affs.Any(x => x.VehiculeId == v.Id && x.Type == TypeAffectationVehicule.Nominative));
        var l = await q.OrderBy(v => v.Equipement!.Statut == StatutEquipement.EnService ? 1 : 0).ThenBy(v => v.Immatriculation).Take(Math.Max(a.Limite, 15))
            .Select(v => new
            {
                v.Immatriculation, Vehicule = v.Equipement!.Fabricant + " " + v.Equipement.Modele, Km = v.Equipement.Compteur, v.Equipement.Statut,
                Conducteur = affs.Where(x => x.VehiculeId == v.Id).OrderByDescending(x => x.Debut).Select(x => x.Employe == null ? null : x.Employe.Prenom + " " + x.Employe.Nom).FirstOrDefault(),
            }).ToListAsync();
        var texte2 = F($"{total} véhicule(s) en service : {total - indispo} disponible(s), {indispo} en panne ou en maintenance ; {nominatifs} affecté(s) à un conducteur, {pool} en pool, {loues} en location.");
        return new(T("Parc automobile"), texte2, [T("Immatriculation"), T("Véhicule"), T("Kilométrage"), T("Conducteur"), T("État")],
            l.Select(x => new object?[] { x.Immatriculation, x.Vehicule, x.Km, x.Conducteur, L(StatutsEquipement, x.Statut) }).ToList(), "/parc/vehicules");
    }

    async Task<ResultatOutil> ParcEcheances(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var jours = await db.Parametres.AsNoTracking().Select(p => p.ParcAlerteJours).FirstAsync();
        if (jours <= 0) jours = 30;
        var limite = auj.AddDays(jours);
        var q = await VehiculesRecherche(a.Recherche);
        var ids = q.Select(v => v.Id);
        var lignes = new List<(string Immat, string Objet, DateOnly Fin)>();
        lignes.AddRange((await db.EcheancesVehicule.AsNoTracking().Where(e => ids.Contains(e.VehiculeId) && !e.Renouvelee && e.Fin <= limite)
            .Select(e => new { e.Vehicule!.Immatriculation, e.Type, e.Fin }).ToListAsync()).Select(e => (e.Immatriculation, L(TypesEcheanceVeh, e.Type), e.Fin)));
        lignes.AddRange((await db.AssurancesVehicule.AsNoTracking().Where(e => ids.Contains(e.VehiculeId) && !e.Renouvelee && e.Fin <= limite)
            .Select(e => new { e.Vehicule!.Immatriculation, e.NumeroPolice, e.Fin }).ToListAsync()).Select(e => (e.Immatriculation, F($"Assurance {e.NumeroPolice}"), e.Fin)));
        lignes.AddRange((await q.Where(v => v.Propriete != ProprieteVehicule.Propriete && v.FinLocation != null && v.FinLocation <= limite)
            .Select(v => new { v.Immatriculation, v.FinLocation }).ToListAsync()).Select(v => (v.Immatriculation, T("Fin de location"), v.FinLocation!.Value)));
        var sansAssurance = await q.CountAsync(v => !db.AssurancesVehicule.Any(x => x.VehiculeId == v.Id && x.Debut <= auj && x.Fin >= auj));
        var permis = await db.PermisConduire.AsNoTracking().Where(p => p.Expiration != null && p.Expiration <= limite && p.Employe!.Statut == StatutEmploye.Actif)
            .Select(p => new { Nom = p.Employe!.Prenom + " " + p.Employe.Nom, p.Expiration }).ToListAsync();
        lignes.AddRange(permis.Select(p => (p.Nom, T("Permis de conduire"), p.Expiration!.Value)));
        var expirees = lignes.Count(x => x.Fin < auj);
        var texte = lignes.Count == 0 && sansAssurance == 0 ? F($"Aucune échéance à renouveler dans les {jours} jours.")
            : F($"{lignes.Count} échéance(s) à renouveler dans les {jours} jours, dont {expirees} expirée(s) ; {sansAssurance} véhicule(s) sans assurance en cours.");
        return new(T("Échéances du parc automobile"), texte, [T("Véhicule ou conducteur"), T("Objet"), T("Fin"), T("État")],
            lignes.OrderBy(x => x.Fin).Take(Math.Max(a.Limite, 20)).Select(x => new object?[] { x.Immat, x.Objet, x.Fin, x.Fin < auj ? T("Expirée") : T("À renouveler") }).ToList(), "/parc/echeances");
    }

    async Task<ResultatOutil> ParcCarburant(ArgsOutil a)
    {
        var dev = await Devise();
        var ids = (await VehiculesRecherche(a.Recherche)).Select(v => v.Id);
        var t1 = a.Du.ToDateTime(TimeOnly.MinValue); var t2 = a.Au.ToDateTime(TimeOnly.MaxValue);
        var pleins = await db.PleinsCarburant.AsNoTracking().Where(p => ids.Contains(p.VehiculeId) && p.Date >= t1 && p.Date <= t2)
            .Select(p => new { p.VehiculeId, p.Vehicule!.Immatriculation, p.Date, p.Kilometrage, p.Litres, p.Montant, p.PleinComplet, p.Anomalies }).ToListAsync();
        if (pleins.Count == 0) return new(T("Carburant"), F($"Aucun plein enregistré {P(a)}."), [], [], "/parc/carburant");
        var l = pleins.GroupBy(p => p.Immatriculation).Select(g =>
        {
            var o = g.OrderBy(p => p.Date).ThenBy(p => p.Kilometrage).ToList();
            return new
            {
                Immat = g.Key, N = o.Count, Litres = o.Sum(p => p.Litres), Montant = o.Sum(p => p.Montant), Km = o.Max(p => p.Kilometrage) - o.Min(p => p.Kilometrage),
                Conso = ParcCalculs.ConsommationMoyenne(o.Select(p => new PleinCalcul(p.Date, p.Kilometrage, p.Litres, p.PleinComplet)).ToList()),
            };
        }).OrderByDescending(x => x.Montant).ToList();
        var anomalies = pleins.Count(p => !string.IsNullOrEmpty(p.Anomalies));
        var texte = F($"Carburant {P(a)} : {pleins.Count} plein(s), {pleins.Sum(p => p.Litres):N1} L pour {M(pleins.Sum(p => p.Montant))} {dev} ; {anomalies} plein(s) avec anomalie (surconsommation, kilométrage, réservoir).");
        return new(T("Carburant"), texte, [T("Véhicule"), T("Pleins"), T("Litres"), F($"Montant ({dev})"), T("Km parcourus"), T("L/100 km")],
            l.Take(Math.Max(a.Limite, 15)).Select(x => new object?[] { x.Immat, x.N, x.Litres, x.Montant, x.Km, x.Conso }).ToList(), "/parc/carburant");
    }

    async Task<ResultatOutil> ParcCouts(ArgsOutil a)
    {
        var dev = await Devise();
        var du = a.Du.Year <= 2000 ? new DateOnly(a.Au.Year, 1, 1) : a.Du;
        var l = await parc.CoutsResume(du, a.Au, a.Recherche);
        var per = a with { Du = du };
        if (l.Count == 0) return new(T("Coûts du parc automobile"), T("Aucun véhicule en service."), [], [], "/parc/couts");
        var total = l.Sum(x => x.Total); var km = l.Sum(x => x.Km);
        var texte = F($"Coût de possession du parc {P(per)} : {M(total)} {dev} pour {km:N0} km parcourus")
            + (km > 0 ? F($" ({M(total / km)} {dev}/km)") : "") + F($" ; carburant {M(l.Sum(x => x.Carburant))} {dev}, entretien {M(l.Sum(x => x.Entretien))} {dev}.");
        return new(T("Coûts du parc automobile"), texte, [T("Véhicule"), F($"Carburant ({dev})"), F($"Entretien ({dev})"), F($"Autres ({dev})"), F($"Total ({dev})"), F($"Coût/km ({dev})")],
            l.OrderByDescending(x => x.Total).Take(Math.Max(a.Limite, 15)).Select(x => new object?[] { x.Immatriculation, x.Carburant, x.Entretien, x.Autres, x.Total, x.CoutKm }).ToList(), "/parc/couts");
    }

    async Task<ResultatOutil> ParcSinistres(ArgsOutil a)
    {
        var dev = await Devise();
        var ids = (await VehiculesRecherche(a.Recherche)).Select(v => v.Id);
        var tous = db.SinistresVehicule.AsNoTracking().Where(x => ids.Contains(x.VehiculeId));
        var encours = await tous.CountAsync(x => x.Statut != StatutSinistre.Clos && x.Statut != StatutSinistre.SansSuite);
        var t1 = a.Du.ToDateTime(TimeOnly.MinValue); var t2 = a.Au.ToDateTime(TimeOnly.MaxValue);
        var per = tous.Where(x => x.Date >= t1 && x.Date <= t2);
        var n = await per.CountAsync();
        var degats = await per.SumAsync(x => (decimal?)x.MontantDegats) ?? 0;
        var indem = await per.SumAsync(x => (decimal?)x.Indemnite) ?? 0;
        var resp = await per.CountAsync(x => x.Responsabilite == ResponsabiliteSinistre.Responsable);
        var l = await tous.Where(x => (x.Date >= t1 && x.Date <= t2) || (x.Statut != StatutSinistre.Clos && x.Statut != StatutSinistre.SansSuite))
            .OrderByDescending(x => x.Date).Take(Math.Max(a.Limite, 15))
            .Select(x => new { x.Numero, x.Date, x.Vehicule!.Immatriculation, x.Type, Conducteur = x.Conducteur == null ? null : x.Conducteur.Prenom + " " + x.Conducteur.Nom, x.Statut, x.MontantDegats }).ToListAsync();
        var texte = F($"{encours} sinistre(s) en cours de traitement ; {n} sinistre(s) {P(a)}, dont {resp} responsable(s) : dégâts {M(degats)} {dev}, indemnités {M(indem)} {dev}.");
        return new(T("Sinistres des véhicules"), texte, [T("Sinistre"), T("Date"), T("Véhicule"), T("Type"), T("Conducteur"), T("État"), F($"Dégâts ({dev})")],
            l.Select(x => new object?[] { x.Numero, DateOnly.FromDateTime(x.Date.ToLocalTime()), x.Immatriculation, L(TypesSinistre, x.Type), x.Conducteur, L(StatutsSinistre, x.Statut), x.MontantDegats }).ToList(),
            "/parc/sinistres");
    }

    async Task<ResultatOutil> ParcReservations(ArgsOutil a)
    {
        var maintenant = DateTime.UtcNow;
        var debutJour = DateTime.Today.ToUniversalTime(); var finJour = debutJour.AddDays(1);
        var q = db.ReservationsVehicule.AsNoTracking();
        var demandes = await q.CountAsync(r => r.Statut == StatutReservationVehicule.Demandee);
        var sorties = await q.CountAsync(r => r.Statut == StatutReservationVehicule.EnCours);
        var retards = await q.CountAsync(r => r.Statut == StatutReservationVehicule.EnCours && r.Fin < maintenant);
        var jour = await q.CountAsync(r => r.Statut == StatutReservationVehicule.Acceptee && r.Debut < finJour && r.Fin > debutJour);
        var l = await q.Where(r => r.Statut == StatutReservationVehicule.Demandee || r.Statut == StatutReservationVehicule.EnCours
                || (r.Statut == StatutReservationVehicule.Acceptee && r.Fin > maintenant))
            .OrderBy(r => r.Statut).ThenBy(r => r.Debut).Take(Math.Max(a.Limite, 15))
            .Select(r => new { r.Numero, r.Demandeur, r.Debut, r.Fin, r.Destination, r.Statut, Immat = r.Vehicule == null ? null : r.Vehicule.Immatriculation }).ToListAsync();
        var texte = F($"{demandes} demande(s) de véhicule à traiter, {jour} réservation(s) acceptée(s) pour aujourd'hui, {sorties} véhicule(s) sorti(s)")
            + (retards > 0 ? F($", dont {retards} en retard de retour.") : ".");
        return new(T("Réservations de véhicules"), texte, [T("Réservation"), T("Demandeur"), T("Début"), T("Fin"), T("Destination"), T("État"), T("Véhicule")],
            l.Select(r => new object?[] { r.Numero, r.Demandeur, r.Debut.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), r.Fin.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), r.Destination,
                L(StatutsReservation, r.Statut), r.Immat }).ToList(), "/parc/reservations");
    }
}
