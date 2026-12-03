using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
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
public class AssistantOutils(ErpDbContext db, AccesDepots acces, Droits droits)
{
    static readonly StatutDocument[] Comptables = [StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye];
    static string M(decimal v) => v.ToString("N3", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
    static string P(ArgsOutil a) => a.Du.Year <= 2000 ? $"au {a.Au:dd/MM/yyyy}" : a.Du == a.Au ? $"le {a.Du:dd/MM/yyyy}" : $"du {a.Du:dd/MM/yyyy} au {a.Au:dd/MM/yyyy}";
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
        _ => throw new ErreurMetier("Outil inconnu."),
    };

    async Task<ResultatOutil> VentesCa(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir)
            && d.Date >= a.Du && d.Date <= a.Au && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)));
        var fac = await q.Where(d => d.Type == TypeDocument.Facture).SumAsync(d => (decimal?)d.TotalHt) ?? 0;
        var av = await q.Where(d => d.Type == TypeDocument.Avoir).SumAsync(d => (decimal?)d.TotalHt) ?? 0;
        var nb = await q.CountAsync(d => d.Type == TypeDocument.Facture);
        var top = await q.GroupBy(d => d.Tier!.RaisonSociale)
            .Select(g => new { Client = g.Key, Ht = g.Sum(d => d.Type == TypeDocument.Facture ? d.TotalHt : -d.TotalHt), Nb = g.Count() })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new("Chiffre d'affaires", $"Chiffre d'affaires HT {P(a)} : {M(fac - av)} {dev} ({nb} facture(s), avoirs {M(av)} {dev}).",
            ["Client", $"CA HT ({dev})", "Pièces"], top.Select(x => new object?[] { x.Client, x.Ht, x.Nb }).ToList(), "/documents/factures");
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
        string Etat(StatutDocument s) => s switch { StatutDocument.Paye => "Payée", StatutDocument.PayePartiel => "Payée en partie", _ => "À encaisser" };
        return new("Factures", nb == 0 ? $"Aucune facture validée {P(a)}." : $"{nb} pièce(s) {P(a)}, total {M(ttc)} {dev} TTC" + (nb > limite ? $" (les {limite} plus récentes ci-dessous)." : "."),
            ["Pièce", "Client", "Date", $"TTC ({dev})", $"Reste ({dev})", "État"],
            l.Select(x => new object?[] { (x.Type == TypeDocument.Avoir ? "Avoir " : "") + x.Numero, x.Client, x.Date, x.TotalTtc, x.Type == TypeDocument.Avoir ? 0m : x.Reste, Etat(x.Statut) }).ToList(),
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
        return new("Factures clients impayées", $"{nb} facture(s) non soldée(s) : reste à encaisser {M(total)} {dev}, dont {M(echu)} {dev} échu.",
            ["Facture", "Client", "Échéance", $"Reste ({dev})"], l.Select(x => new object?[] { x.Numero, x.Client, x.DateEcheance, x.Reste }).ToList(), "/reglements");
    }

    async Task<ResultatOutil> TiersFiche(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche)) return new("Fiche tiers", "Précisez le nom ou le code du client ou du fournisseur, par exemple : « situation du client Dupont ».", [], []);
        var dev = await Devise();
        var like = Like(a.Recherche);
        var t = await db.Tiers.AsNoTracking().Where(x => x.RaisonSociale.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || (x.NomCommercial ?? "").ToLower().Contains(like))
            .OrderByDescending(x => x.Actif).ThenBy(x => x.RaisonSociale).FirstOrDefaultAsync();
        if (t == null) return new("Fiche tiers", $"Aucun tiers ne correspond à « {a.Recherche} ».", [], []);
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
        var role = string.Join(" et ", new[] { t.EstClient ? "client" : null, t.EstFournisseur ? "fournisseur" : null }.Where(x => x != null));
        return new($"{t.RaisonSociale} ({t.Code})",
            $"{t.RaisonSociale} ({role}{(t.Bloque ? ", bloqué" : "")}{(t.Actif ? "" : ", inactif")})"
            + (voirVentes ? $" — encours client {M(encours)} {dev}" + (t.PlafondEncours > 0 ? $" sur un plafond de {M(t.PlafondEncours)}" : "") + $", CA HT {P(a)} {M(ca)} {dev}" : "")
            + (t.EstFournisseur && voirAchats ? $", reste à lui payer {M(dette)} {dev}" : "") + (t.Telephone != null ? $". Tél. {t.Telephone}" : "") + ".",
            ["Pièce", "Type", "Date", $"TTC ({dev})", $"Reste ({dev})"], der.Select(x => new object?[] { x.Numero, x.Type.ToString(), x.Date, x.TotalTtc, x.Reste }).ToList(),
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
        return new("Dettes fournisseurs", $"Reste à payer aux fournisseurs : {M(total)} {dev}, dont {M(echu)} {dev} échu ({await q.CountAsync()} facture(s)).",
            ["Facture", "N° fournisseur", "Fournisseur", "Échéance", $"Reste ({dev})"],
            l.Select(x => new object?[] { x.Numero, x.NumeroFournisseur, x.Fournisseur, x.DateEcheance, x.Reste }).ToList(), "/achats/echeancier");
    }

    async Task<ResultatOutil> Achats(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.FacturesAchat.AsNoTracking().Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= a.Du && f.Date <= a.Au);
        var ht = await q.SumAsync(f => (decimal?)(f.EstAvoir ? -f.TotalHt : f.TotalHt)) ?? 0;
        var top = await q.GroupBy(f => f.Fournisseur!.RaisonSociale).Select(g => new { F = g.Key, Ht = g.Sum(f => f.EstAvoir ? -f.TotalHt : f.TotalHt), Nb = g.Count() })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new("Achats", $"Achats HT {P(a)} : {M(ht)} {dev} ({await q.CountAsync()} facture(s) fournisseurs).",
            ["Fournisseur", $"HT ({dev})", "Factures"], top.Select(x => new object?[] { x.F, x.Ht, x.Nb }).ToList(), "/achats/factures");
    }

    async Task<ResultatOutil> CommandesFournisseurs(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.BonsCommande.AsNoTracking().Where(b => (b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu)
            && (depots == null || depots.Contains(b.DepotId)));
        var l = await q.OrderBy(b => b.DateLivraisonPrevue ?? b.Date).Take(a.Limite)
            .Select(b => new { b.Numero, F = b.Fournisseur!.RaisonSociale, b.Date, b.DateLivraisonPrevue, b.Statut, b.TotalTtc }).ToListAsync();
        return new("Commandes fournisseurs en attente", $"{await q.CountAsync()} commande(s) en attente de réception pour {M(await q.SumAsync(b => (decimal?)b.TotalTtc) ?? 0)} {dev} TTC.",
            ["Commande", "Fournisseur", "Date", "Livraison prévue", "État", $"TTC ({dev})"],
            l.Select(x => new object?[] { x.Numero, x.F, x.Date, x.DateLivraisonPrevue, x.Statut == StatutBonCommande.PartiellementRecu ? "Reçue en partie" : "Validée", x.TotalTtc }).ToList(),
            "/achats/commandes");
    }

    async Task<ResultatOutil> DevisOuverts(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide);
        var l = await q.OrderByDescending(d => d.Date).Take(a.Limite).Select(d => new { d.Numero, C = d.Tier!.RaisonSociale, d.Date, d.TotalHt }).ToListAsync();
        return new("Devis en cours", $"{await q.CountAsync()} devis validé(s) non transformé(s), pour {M(await q.SumAsync(d => (decimal?)d.TotalHt) ?? 0)} {dev} HT.",
            ["Devis", "Client", "Date", $"HT ({dev})"], l.Select(x => new object?[] { x.Numero, x.C, x.Date, x.TotalHt }).ToList(), "/documents/devis");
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
        return new("Alertes de stock", l.Count == 0 ? "Aucun article en rupture ni sous le stock minimum."
                : $"{(l.Count > a.Limite ? "Plus de " + a.Limite : l.Count.ToString())} article(s) en alerte, dont {ruptures} en rupture (dépôts autorisés).",
            ["Code", "Article", "Stock", "Minimum"], l.Take(a.Limite).Select(x => new object?[] { x.Code, x.Designation, x.Qte, x.StockMin }).ToList(), "/stock/etat?alerte=sousMin");
    }

    async Task<ResultatOutil> StockArticle(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche)) return new("Stock d'un article", "Précisez l'article, par exemple : « stock de l'article ciment ».", [], []);
        var like = Like(a.Recherche);
        var art = await db.Articles.AsNoTracking().Where(x => !x.EstModele && (x.Designation.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || x.CodeBarre == a.Recherche))
            .OrderByDescending(x => x.Actif).ThenBy(x => x.Designation.Length).FirstOrDefaultAsync();
        if (art == null) return new("Stock d'un article", $"Aucun article ne correspond à « {a.Recherche} ».", [], []);
        var dev = await Devise();
        var par = await (await Stocks()).Where(s => s.ArticleId == art.Id).GroupBy(s => s.Depot!.Libelle)
            .Select(g => new { Depot = g.Key, Qte = g.Sum(s => s.Quantite) }).OrderByDescending(x => x.Qte).ToListAsync();
        var tot = par.Sum(x => x.Qte);
        return new($"{art.Designation} ({art.Code})", $"{art.Designation} : {tot:0.###} en stock (dépôts autorisés), valeur {M(tot * art.CoutMoyen)} {dev} au coût moyen"
            + (art.StockMin > 0 ? $", minimum {art.StockMin:0.###}" : "") + $", prix de vente HT {M(art.PrixVenteHt)} {dev}.",
            ["Dépôt", "Quantité"], par.Select(x => new object?[] { x.Depot, x.Qte }).ToList(), $"/articles/{art.Id}");
    }

    async Task<ResultatOutil> ValeurStock(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await (await Stocks()).GroupBy(s => s.Depot!.Libelle)
            .Select(g => new { Depot = g.Key, Valeur = g.Sum(s => s.Quantite * s.Article!.CoutMoyen), Articles = g.Select(s => s.ArticleId).Distinct().Count() })
            .OrderByDescending(x => x.Valeur).ToListAsync();
        return new("Valeur du stock", $"Valeur du stock au coût moyen : {M(l.Sum(x => x.Valeur))} {dev} ({l.Count} dépôt(s) autorisé(s)).",
            ["Dépôt", $"Valeur ({dev})", "Articles"], l.Select(x => new object?[] { x.Depot, x.Valeur, x.Articles }).ToList(), "/stock/etat");
    }

    async Task<ResultatOutil> TopArticles(ArgsOutil a)
    {
        var dev = await Devise();
        var l = await db.LignesDocument.AsNoTracking().Where(x => x.ArticleId != null && db.Documents.Any(d => d.Id == x.DocumentId && Comptables.Contains(d.Statut)
                && d.Type == TypeDocument.Facture && d.Date >= a.Du && d.Date <= a.Au))
            .GroupBy(x => new { x.CodeArticle, x.Designation }).Select(g => new { g.Key.CodeArticle, g.Key.Designation, Q = g.Sum(x => x.Quantite), Ht = g.Sum(x => x.MontantHt) })
            .OrderByDescending(x => x.Ht).Take(a.Limite).ToListAsync();
        return new("Articles les plus vendus", l.Count == 0 ? $"Aucune vente facturée {P(a)}." : $"{l[0].Designation} est l'article le plus vendu {P(a)} ({M(l[0].Ht)} {dev} HT).",
            ["Code", "Article", "Quantité", $"HT ({dev})"], l.Select(x => new object?[] { x.CodeArticle, x.Designation, x.Q, x.Ht }).ToList(), "/marges");
    }

    async Task<ResultatOutil> Marges(ArgsOutil a)
    {
        var dev = await Devise();
        var parArticle = await db.LignesDocument.AsNoTracking()
            .Join(db.Documents.Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.Date >= a.Du && d.Date <= a.Au),
                x => x.DocumentId, d => d.Id, (x, d) => new { Signe = d.Type == TypeDocument.Avoir ? -1m : 1m, x.MontantHt, Cout = x.CoutUnitaire * x.Quantite, x.Designation })
            .GroupBy(x => x.Designation).Select(g => new { A = g.Key, Ht = g.Sum(x => x.Signe * x.MontantHt), Mg = g.Sum(x => x.Signe * (x.MontantHt - x.Cout)) }).ToListAsync();
        var ventes = parArticle.Sum(x => x.Ht);
        var couts = ventes - parArticle.Sum(x => x.Mg);
        var marge = ventes - couts;
        var top = parArticle.OrderByDescending(x => x.Mg).Take(a.Limite).ToList();
        return new("Marge brute", $"Marge brute {P(a)} : {M(marge)} {dev} sur {M(ventes)} {dev} de ventes HT ({(ventes == 0 ? 0 : marge / ventes * 100):0.#} %).",
            ["Article", $"Ventes HT ({dev})", $"Marge ({dev})"], top.Select(x => new object?[] { x.A, x.Ht, x.Mg }).ToList(), "/marges");
    }

    async Task<ResultatOutil> Tresorerie(ArgsOutil a)
    {
        var dev = await Devise();
        var banques = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif)
            .Select(c => new { c.Libelle, Solde = c.SoldeOuverture + (db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0) }).ToListAsync();
        var voirCaisses = await droits.Peut(Modules.Caisse, ActionDroit.Lire) && await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync();
        var caisses = await db.Caisses.AsNoTracking().Where(c => voirCaisses && c.Actif)
            .Select(c => new { c.Libelle, Solde = c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date <= a.Au).Sum(m => (decimal?)m.Montant) ?? 0) }).ToListAsync();
        var lignes = banques.Select(b => new object?[] { "Banque", b.Libelle, b.Solde }).Concat(caisses.Select(c => new object?[] { "Caisse", c.Libelle, c.Solde })).ToList();
        return new("Trésorerie", $"Trésorerie au {a.Au:dd/MM/yyyy} : banques {M(banques.Sum(x => x.Solde))} {dev}, caisses {M(caisses.Sum(x => x.Solde))} {dev}, "
            + $"total {M(banques.Sum(x => x.Solde) + caisses.Sum(x => x.Solde))} {dev}.", ["Type", "Compte", $"Solde ({dev})"], lignes, "/banque");
    }

    async Task<ResultatOutil> Encaissements(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.Reglements.AsNoTracking().Where(r => r.Date >= a.Du && r.Date <= a.Au);
        var l = await q.GroupBy(r => r.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Montant = g.Sum(r => r.Montant), Nb = g.Count() })
            .OrderByDescending(x => x.Montant).ToListAsync();
        return new("Encaissements", $"Règlements clients {P(a)} : {M(l.Sum(x => x.Montant))} {dev} ({l.Sum(x => x.Nb)} règlement(s)).",
            ["Mode", $"Montant ({dev})", "Nombre"], l.Select(x => new object?[] { x.Mode, x.Montant, x.Nb }).ToList(), "/reglements");
    }

    async Task<ResultatOutil> PosVentes(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= a.Du && t.Date <= a.Au && (depots == null || depots.Contains(t.DepotId)));
        var l = await q.GroupBy(t => t.Depot!.Libelle).Select(g => new { D = g.Key, Ttc = g.Sum(t => t.TotalTtc), Nb = g.Count() }).OrderByDescending(x => x.Ttc).ToListAsync();
        var tot = l.Sum(x => x.Ttc); var nb = l.Sum(x => x.Nb);
        return new("Ventes du point de vente", $"Point de vente {P(a)} : {M(tot)} {dev} TTC sur {nb} ticket(s)" + (nb > 0 ? $", panier moyen {M(tot / nb)} {dev}." : "."),
            ["Dépôt", $"TTC ({dev})", "Tickets"], l.Select(x => new object?[] { x.D, x.Ttc, x.Nb }).ToList(), "/pos/rapport");
    }

    async Task<ResultatOutil> RhEffectif(ArgsOutil a)
    {
        var actifs = db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif);
        var parService = await actifs.GroupBy(e => e.ServiceId).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fins = await db.ContratsTravail.AsNoTracking().CountAsync(c => c.Statut == StatutContrat.Actif && c.DateFin != null && c.DateFin >= auj && c.DateFin <= auj.AddDays(60));
        var tot = parService.Sum(x => x.Nb);
        return new("Effectif", $"{tot} employé(s) actif(s) ; {fins} contrat(s) arrivent à échéance dans les 60 jours.",
            ["Service", "Effectif"], parService.OrderByDescending(x => x.Nb).Select(x => new object?[] { x.Key is int id && services.TryGetValue(id, out var s) ? s : "Sans service", x.Nb }).ToList(),
            "/rh/employes");
    }

    async Task<ResultatOutil> RhAbsences(ArgsOutil a)
    {
        var q = db.DemandesAbsence.AsNoTracking().Where(d => d.Du <= a.Au && d.Au >= a.Du && (d.Statut == StatutDemandeAbsence.Approuvee || d.Statut == StatutDemandeAbsence.Demandee));
        var l = await q.OrderBy(d => d.Du).Take(a.Limite)
            .Select(d => new { E = d.Employe!.Prenom + " " + d.Employe.Nom, T = d.TypeAbsence!.Libelle, d.Du, d.Au, d.NbJours, d.Statut }).ToListAsync();
        var approuvees = await q.CountAsync(d => d.Statut == StatutDemandeAbsence.Approuvee);
        return new("Absences et congés", $"{approuvees} absence(s) approuvée(s) et {await q.CountAsync() - approuvees} demande(s) en attente {P(a)}.",
            ["Employé", "Type", "Du", "Au", "Jours", "État"], l.Select(x => new object?[] { x.E, x.T, x.Du, x.Au, x.NbJours, x.Statut == StatutDemandeAbsence.Approuvee ? "Approuvée" : "En attente" }).ToList(),
            "/rh/conges");
    }

    async Task<ResultatOutil> RhPresence(ArgsOutil a)
    {
        var q = db.PresencesJour.AsNoTracking().Where(p => p.Date >= a.Du && p.Date <= a.Au);
        var parStatut = await q.GroupBy(p => p.Statut).Select(g => new { g.Key, Nb = g.Count() }).ToListAsync();
        int N(params StatutPresence[] s) => parStatut.Where(x => s.Contains(x.Key)).Sum(x => x.Nb);
        var retards = await q.Where(p => p.RetardMin > 0).OrderByDescending(p => p.RetardMin).Take(a.Limite)
            .Select(p => new { E = db.Employes.Where(e => e.Id == p.EmployeId).Select(e => e.Prenom + " " + e.Nom).First(), p.Date, p.RetardMin }).ToListAsync();
        return new("Présence", $"Présence {P(a)} : {N(StatutPresence.Present, StatutPresence.Retard)} présence(s) dont {N(StatutPresence.Retard)} retard(s), "
            + $"{N(StatutPresence.Absent)} absence(s) injustifiée(s), {N(StatutPresence.Conge, StatutPresence.Absence)} congé(s) ou absence(s) autorisée(s), {N(StatutPresence.Incomplet)} journée(s) incomplète(s).",
            ["Employé", "Date", "Retard (min)"], retards.Select(x => new object?[] { x.E, x.Date, x.RetardMin }).ToList(), "/rh/presence/jour");
    }

    async Task<ResultatOutil> PaieMasse(ArgsOutil a)
    {
        var dev = await Devise();
        int de = a.Du.Year * 100 + a.Du.Month, au = a.Au.Year * 100 + a.Au.Month;
        var l = await db.BulletinsPaie.AsNoTracking().Where(b => b.Annee * 100 + b.Mois >= de && b.Annee * 100 + b.Mois <= au)
            .GroupBy(b => new { b.Annee, b.Mois }).Select(g => new { g.Key.Annee, g.Key.Mois, Nb = g.Count(), Brut = g.Sum(b => b.Brut), Net = g.Sum(b => b.NetAPayer), Cout = g.Sum(b => b.CoutEmployeur) })
            .OrderBy(x => x.Annee).ThenBy(x => x.Mois).ToListAsync();
        return new("Masse salariale", l.Count == 0 ? $"Aucun bulletin calculé {P(a)}."
                : $"Masse salariale {P(a)} : brut {M(l.Sum(x => x.Brut))} {dev}, net à payer {M(l.Sum(x => x.Net))} {dev}, coût employeur {M(l.Sum(x => x.Cout))} {dev}.",
            ["Mois", "Bulletins", $"Brut ({dev})", $"Net ({dev})", $"Coût employeur ({dev})"],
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
        return new("Ordres de fabrication", $"{N(StatutOrdreFabrication.EnCours)} OF en cours, {N(StatutOrdreFabrication.Confirme)} confirmé(s) à lancer"
            + $" ({l.Count(o => o.DatePrevue < auj)} en retard), {N(StatutOrdreFabrication.Termine)} terminé(s) {P(a)}.",
            ["OF", "Article", "Quantité", "Produite", "Prévue le", "État"], l.Select(x => new object?[] { x.Numero, x.A, x.Quantite, x.QuantiteProduite, x.DatePrevue, x.Statut.ToString() }).ToList(),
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
        return new("Locations en cours", $"{await q.CountAsync()} contrat(s) de location en cours, dont {aFacturer} avec une période à facturer.",
            ["Contrat", "Client", "Début", "Fin", "Facturé jusqu'au"], l.Select(x => new object?[] { x.Numero, x.T, x.DateDebut, x.DateFin, x.FactureJusquau }).ToList(), "/locations");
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
        return new("Restauration", $"{parStatut.Sum(x => x.Nb)} commande(s) active(s), {tables} table(s) occupée(s) ; encaissé {P(a)} : {M(ca)} {dev} TTC"
            + $" ({await enc.CountAsync()} commande(s)) ; {traiteur} événement(s) traiteur à venir sous 7 jours.",
            ["État", "Commandes"], parStatut.OrderBy(x => x.Key).Select(x => new object?[] { x.Key.ToString(), x.Nb }).ToList(), "/restauration/commandes");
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
            return new object?[] { c.Numero, c.Libelle, c.Statut.ToString(), s.AvancementPct, s.BudgetHt, s.CoutReelHt, s.TachesEnRetard };
        }).ToList();
        var depasse = lignes.Count(l => (decimal)l[4]! > 0 && (decimal)l[5]! > (decimal)l[4]!);
        return new("Chantiers", $"{await q.CountAsync()} chantier(s) actif(s) ; {depasse} dépasse(nt) son budget, {lignes.Count(l => (int)l[6]! > 0)} avec des tâches en retard.",
            ["Chantier", "Libellé", "État", "Avancement %", $"Budget HT ({dev})", $"Coût réel HT ({dev})", "Tâches en retard"], lignes, "/btp/chantiers");
    }

    async Task<ResultatOutil> Analytique(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var axe = await db.AxesAnalytiques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (axe == null) return new("Résultat analytique", "Aucun axe analytique actif.", [], []);
        var l = await db.LignesPiecesAnalytiques.AsNoTracking()
            .Join(db.PiecesAnalytiques.AsNoTracking(), l => l.PieceId, p => p.Id, (l, p) => new { l, p })
            .Where(x => x.p.Statut == StatutPieceAnalytique.Validee && x.p.AxeId == axe.Id && x.p.Date >= a.Du && x.p.Date <= a.Au && (depots == null || depots.Contains(x.p.DepotId)))
            .GroupBy(x => new { x.l.CentreCode, x.l.CentreLibelle })
            .Select(g => new { g.Key.CentreCode, g.Key.CentreLibelle, Ch = g.Sum(x => x.p.Nature == NatureAnalytique.Charge ? x.l.Montant : 0), Pr = g.Sum(x => x.p.Nature == NatureAnalytique.Produit ? x.l.Montant : 0) })
            .ToListAsync();
        return new($"Résultat analytique — {axe.Libelle}", $"Axe {axe.Libelle} {P(a)} : produits {M(l.Sum(x => x.Pr))} {dev}, charges {M(l.Sum(x => x.Ch))} {dev}, résultat {M(l.Sum(x => x.Pr - x.Ch))} {dev}.",
            ["Centre", "Libellé", $"Produits ({dev})", $"Charges ({dev})", $"Résultat ({dev})"],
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
        return new("Facture électronique JoFotara", $"{P(a)} : {N(StatutEfacture.Accepte)} acceptée(s), {N(StatutEfacture.Envoye)} envoyée(s) en attente, "
            + $"{N(StatutEfacture.Rejete) + N(StatutEfacture.Erreur)} refusée(s) ou en erreur, {N(null) + N(StatutEfacture.Genere)} non transmise(s).",
            ["Pièce", "Client", "Date", "Motif"], refus.Select(x => new object?[] { x.Numero, x.C, x.Date, x.M }).ToList(), "/jofotara");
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
        var nom = clients ? "client" : "fournisseur";
        return new(clients ? "Clients" : "Fournisseurs", $"{nb} {nom}(s) actif(s), dont {nouveaux} créé(s) ce mois" + (clients ? $" et {bloques} bloqué(s)." : ".") + " Les plus récents :",
            ["Code", "Raison sociale", "Ville", "Téléphone"], l.Select(x => new object?[] { x.Code, x.RaisonSociale + (x.Bloque ? " (bloqué)" : ""), x.Ville, x.Telephone }).ToList(),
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
        return new("Articles", $"{nb} article(s) actif(s), dont {prestations} prestation(s). Les plus récents :",
            ["Code", "Désignation", "Famille", $"Prix HT ({dev})"], l.Select(x => new object?[] { x.Code, x.Designation, x.Famille, x.PrixVenteHt }).ToList(), "/articles");
    }

    async Task<ResultatOutil> ListeEmployes(ArgsOutil a)
    {
        var q = db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(e => (e.Nom + " " + e.Prenom).ToLower().Contains(r) || e.Matricule.ToLower().Contains(r)); }
        var services = await db.ServicesRh.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Libelle);
        var l = await q.OrderBy(e => e.Nom).Take(Math.Max(a.Limite, 20)).Select(e => new { e.Matricule, Nom = e.Prenom + " " + e.Nom, e.ServiceId, e.DateEmbauche }).ToListAsync();
        return new("Employés", $"{await q.CountAsync()} employé(s) actif(s).", ["Matricule", "Nom", "Service", "Embauche"],
            l.Select(x => new object?[] { x.Matricule, x.Nom, x.ServiceId is int id && services.TryGetValue(id, out var sv) ? sv : null, x.DateEmbauche }).ToList(), "/rh/employes");
    }

    async Task<ResultatOutil> PaiementsFournisseurs(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.PaiementsFournisseur.AsNoTracking().Where(x => x.Date >= a.Du && x.Date <= a.Au);
        var l = await q.GroupBy(x => x.ModePaiement!.Libelle).Select(g => new { Mode = g.Key, Net = g.Sum(x => x.MontantNet), Nb = g.Count() }).OrderByDescending(x => x.Net).ToListAsync();
        return new("Paiements fournisseurs", $"Paiements aux fournisseurs {P(a)} : {M(l.Sum(x => x.Net))} {dev} net ({l.Sum(x => x.Nb)} paiement(s)).",
            ["Mode", $"Net ({dev})", "Nombre"], l.Select(x => new object?[] { x.Mode, x.Net, x.Nb }).ToList(), "/achats/paiements");
    }

    async Task<ResultatOutil> Receptions(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        var q = db.Receptions.AsNoTracking().Where(r => !r.Annulee && (depots == null || depots.Contains(r.DepotId)));
        var periode = q.Where(r => r.Date >= a.Du && r.Date <= a.Au);
        var aFacturer = q.Where(r => r.FactureAchatId == null);
        var l = await aFacturer.OrderBy(r => r.Date).Take(a.Limite).Select(r => new { r.Numero, F = r.Fournisseur!.RaisonSociale, r.Date, r.ReferenceBl, r.TotalHt }).ToListAsync();
        return new("Réceptions", $"{await periode.CountAsync()} réception(s) {P(a)} pour {M(await periode.SumAsync(r => (decimal?)r.TotalHt) ?? 0)} {dev} HT ; "
            + $"{await aFacturer.CountAsync()} réception(s) pas encore facturée(s) ({M(await aFacturer.SumAsync(r => (decimal?)r.TotalHt) ?? 0)} {dev} HT).",
            ["Réception", "Fournisseur", "Date", "BL", $"HT ({dev})"], l.Select(x => new object?[] { x.Numero, x.F, x.Date, x.ReferenceBl, x.TotalHt }).ToList(), "/achats/receptions");
    }

    async Task<ResultatOutil> MouvementsStock(ArgsOutil a)
    {
        var depots = await acces.Depots();
        var du = DateTime.SpecifyKind(a.Du.ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var au = DateTime.SpecifyKind(a.Au.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Local).ToUniversalTime();
        var q = db.Mouvements.AsNoTracking().Where(m => m.Date >= du && m.Date < au && (depots == null || depots.Contains(m.DepotId)));
        var l = await q.GroupBy(m => m.Type).Select(g => new { g.Key, Nb = g.Count(), Qte = g.Sum(m => m.Quantite), Valeur = g.Sum(m => m.Quantite * m.CoutUnitaire) })
            .OrderByDescending(x => x.Nb).ToListAsync();
        return new("Mouvements de stock", $"{l.Sum(x => x.Nb)} mouvement(s) de stock {P(a)}.", ["Type", "Mouvements", "Quantité", "Valeur au coût"],
            l.Select(x => new object?[] { x.Key.ToString(), x.Nb, x.Qte, x.Valeur }).ToList(), "/stock/mouvements");
    }

    async Task<ResultatOutil> LotsExpiration(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var l = await (await Stocks()).Where(s => s.Quantite > 0 && s.Lot != null && s.Lot.DateExpiration != null && s.Lot.DateExpiration <= auj.AddDays(60))
            .OrderBy(s => s.Lot!.DateExpiration).Take(a.Limite + 10)
            .Select(s => new { s.Article!.Designation, Lot = s.Lot!.Numero, s.Lot.DateExpiration, s.Quantite, Depot = s.Depot!.Libelle }).ToListAsync();
        var perimes = l.Count(x => x.DateExpiration < auj);
        return new("Lots à expiration", l.Count == 0 ? "Aucun lot en stock n'expire dans les 60 jours." : $"{l.Count} lot(s) en stock expirent dans les 60 jours, dont {perimes} déjà périmé(s).",
            ["Article", "Lot", "Expiration", "Quantité", "Dépôt"], l.Take(a.Limite + 10).Select(x => new object?[] { x.Designation, x.Lot, x.DateExpiration, x.Quantite, x.Depot }).ToList(), "/stock/etat");
    }

    async Task<ResultatOutil> Traites(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var fin = a.Du.Year <= 2000 ? auj.AddDays(30) : a.Au;
        var q = db.Traites.AsNoTracking().Where(t => t.Statut == StatutTraite.Emise || t.Statut == StatutTraite.Acceptee || t.Statut == StatutTraite.RemiseEncaissement);
        var echeance = q.Where(t => t.DateEcheance <= fin);
        var l = await echeance.OrderBy(t => t.DateEcheance).Take(a.Limite).Select(t => new { t.Numero, T = t.Tier!.RaisonSociale, t.DateEcheance, t.Montant, t.Statut }).ToListAsync();
        return new("Traites", $"{await q.CountAsync()} traite(s) en circulation pour {M(await q.SumAsync(t => (decimal?)t.Montant) ?? 0)} {dev} ; "
            + $"{await echeance.CountAsync()} à échéance au {fin:dd/MM/yyyy} ({M(await echeance.SumAsync(t => (decimal?)t.Montant) ?? 0)} {dev}).",
            ["Traite", "Tiré", "Échéance", $"Montant ({dev})", "État"], l.Select(x => new object?[] { x.Numero, x.T, x.DateEcheance, x.Montant, x.Statut.ToString() }).ToList(), "/traites");
    }

    async Task<ResultatOutil> ContratsEcheance(ArgsOutil a)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var horizon = auj.AddDays(60);
        var l = await db.ContratsTravail.AsNoTracking().Where(c => c.Statut == StatutContrat.Actif
                && ((c.DateFin != null && c.DateFin >= auj && c.DateFin <= horizon) || (c.FinPeriodeEssai != null && c.FinPeriodeEssai >= auj && c.FinPeriodeEssai <= horizon)))
            .OrderBy(c => c.DateFin ?? c.FinPeriodeEssai).Take(a.Limite + 10)
            .Select(c => new { c.Numero, E = c.Employe!.Prenom + " " + c.Employe.Nom, c.Type, c.DateFin, c.FinPeriodeEssai }).ToListAsync();
        return new("Contrats à échéance", l.Count == 0 ? "Aucun contrat ni période d'essai n'arrive à échéance dans les 60 jours."
                : $"{l.Count(x => x.DateFin <= horizon)} contrat(s) et {l.Count(x => x.FinPeriodeEssai >= auj && x.FinPeriodeEssai <= horizon)} période(s) d'essai arrivent à échéance dans les 60 jours.",
            ["Contrat", "Employé", "Type", "Fin du contrat", "Fin d'essai"], l.Select(x => new object?[] { x.Numero, x.E, x.Type.ToString(), x.DateFin, x.FinPeriodeEssai }).ToList(), "/rh/employes");
    }

    async Task<ResultatOutil> Resume(ArgsOutil a)
    {
        var dev = await Devise();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var debutMois = new DateOnly(auj.Year, auj.Month, 1);
        var debutAn = new DateOnly(auj.Year, 1, 1);
        var ventes = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir));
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
            ["CA HT du mois", caMois], ["CA HT de l'année", caAn], ["Encours clients", encours], ["Dont échu", echu],
            ["Dettes fournisseurs", dettes], ["Devis en cours", devis], ["Commandes clients à livrer", cmdClients], ["Commandes fournisseurs en attente", cmd],
        ];
        return new("Résumé de l'activité", $"CA du mois {M(caMois)} {dev} HT, de l'année {M(caAn)} {dev} HT ; encours clients {M(encours)} {dev} dont {M(echu)} {dev} échu ; "
            + $"dettes fournisseurs {M(dettes)} {dev}.", ["Indicateur", "Valeur"], l, "/");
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
        if (comptes.Count == 0) return new("Comptes courants", "Aucun compte bancaire actif n'est paramétré (Trésorerie › Comptes bancaires).", [], [], "/banque");
        var total = comptes.Sum(c => c.Solde);
        var texte = comptes.Count == 1
            ? $"Compte {comptes[0].Libelle} : solde {M(comptes[0].Solde)} {dev} au {a.Au:dd/MM/yyyy}"
            : $"{comptes.Count} comptes courants : solde total {M(total)} {dev} au {a.Au:dd/MM/yyyy}";
        texte += $" ; {P(a)} : entrées {M(comptes.Sum(c => c.Entrees))} {dev}, sorties {M(comptes.Sum(c => c.Sorties))} {dev}.";
        var aDecouvert = comptes.Where(c => c.Solde < 0).ToList();
        if (aDecouvert.Count > 0) texte += $" ⚠ {string.Join(", ", aDecouvert.Select(c => c.Libelle))} à découvert" + (aDecouvert.Any(c => c.Decouvert > 0 && -c.Solde > c.Decouvert) ? " (au-delà de l'autorisation)" : "") + ".";
        var np = comptes.Sum(c => c.NonPointes);
        if (np > 0) texte += $" {np} mouvement(s) à pointer avec le relevé de la banque.";
        List<object?[]> lignes = comptes.Select(c => new object?[] { c.Libelle, c.Entrees, c.Sorties, c.Solde }).ToList();
        if (comptes.Count == 1)
        {
            var mvts = await db.MouvementsBanque.AsNoTracking().Where(m => m.CompteBanqueId == comptes[0].Id && m.Date <= a.Au).OrderByDescending(m => m.Date).ThenByDescending(m => m.Id)
                .Take(a.Limite).Select(m => new { m.Date, m.Libelle, m.Montant }).ToListAsync();
            return new($"Compte courant — {comptes[0].Libelle}", texte + " Derniers mouvements :", ["Date", "Libellé", $"Montant ({dev})"],
                mvts.Select(m => new object?[] { m.Date, m.Libelle, m.Montant }).ToList(), "/banque");
        }
        return new("Comptes courants", texte, ["Compte", $"Entrées ({dev})", $"Sorties ({dev})", $"Solde ({dev})"], lignes, "/banque");
    }

    /// <summary>État de caisse : solde de chaque caisse, mouvements de la période par nature, dernière clôture et écart.</summary>
    async Task<ResultatOutil> EtatCaisse(ArgsOutil a)
    {
        var dev = await Devise();
        if (!await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync())
            return new("État de caisse", "Le module Caisse n'est pas activé (Administration › Modules).", [], []);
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
        if (caisses.Count == 0) return new("État de caisse", "Aucune caisse active.", [], [], "/caisse");
        var parType = await db.MouvementsCaisse.AsNoTracking().Where(m => caisses.Select(c => c.Id).Contains(m.CaisseId) && m.Date >= a.Du && m.Date <= a.Au)
            .GroupBy(m => m.Type).Select(g => new { g.Key, Total = g.Sum(m => m.Montant), Nb = g.Count() }).ToListAsync();
        string Nom(TypeMouvementCaisse t) => t switch
        {
            TypeMouvementCaisse.Encaissement => "règlements clients", TypeMouvementCaisse.Decaissement => "paiements fournisseurs",
            TypeMouvementCaisse.Entree => "entrées diverses", TypeMouvementCaisse.Sortie => "dépenses", TypeMouvementCaisse.TransfertEntrant => "alimentations",
            TypeMouvementCaisse.TransfertSortant => "versements en banque", _ => "écarts",
        };
        var total = caisses.Sum(c => c.Solde);
        var texte = (caisses.Count == 1 ? $"Caisse {caisses[0].Libelle} : solde {M(caisses[0].Solde)} {dev}" : $"{caisses.Count} caisses : solde total {M(total)} {dev}")
            + $" au {a.Au:dd/MM/yyyy}. {P(a)} : entrées {M(caisses.Sum(c => c.Entrees))} {dev}, sorties {M(caisses.Sum(c => c.Sorties))} {dev}";
        if (parType.Count > 0) texte += " (" + string.Join(", ", parType.OrderByDescending(x => Math.Abs(x.Total)).Select(x => $"{Nom(x.Key)} {M(Math.Abs(x.Total))}")) + ")";
        texte += ".";
        foreach (var c in caisses)
        {
            if (c.Plafond > 0 && c.Solde > c.Plafond) texte += $" ⚠ {c.Libelle} dépasse son plafond de {M(c.Plafond)} {dev} : pensez à un versement en banque.";
            if (c.Solde < 0) texte += $" ⚠ {c.Libelle} est en solde négatif.";
        }
        var derniere = caisses.Where(c => c.Cloture != null).OrderByDescending(c => c.Cloture!.Date).FirstOrDefault();
        if (derniere != null) texte += $" Dernière clôture : {derniere.Libelle} le {derniere.Cloture!.Date:dd/MM/yyyy}" + (derniere.Cloture.Ecart != 0 ? $", écart {M(derniere.Cloture.Ecart)} {dev}." : ", sans écart.");
        else texte += " Aucune clôture de caisse enregistrée.";
        return new("État de caisse", texte, ["Caisse", $"Entrées ({dev})", $"Sorties ({dev})", $"Solde ({dev})", "Dernière clôture"],
            caisses.Select(c => new object?[] { c.Libelle, c.Entrees, c.Sorties, c.Solde, c.Cloture?.Date }).ToList(), "/caisse");
    }

    /// <summary>Relevé (compte courant) d'un client ou fournisseur : solde, échu, dernières pièces et règlements, chèques impayés.</summary>
    async Task<ResultatOutil> ReleveTiers(ArgsOutil a)
    {
        if (string.IsNullOrWhiteSpace(a.Recherche))
            return new("Relevé de compte", "De quel client ou fournisseur ? Par exemple : « relevé du client Dupont » ou « compte courant du fournisseur Atlas ».", [], []);
        var dev = await Devise();
        var like = Like(a.Recherche);
        var t = await db.Tiers.AsNoTracking().Where(x => x.RaisonSociale.ToLower().Contains(like) || x.Code.ToLower().Contains(like) || (x.NomCommercial ?? "").ToLower().Contains(like))
            .OrderBy(x => x.RaisonSociale.Length).FirstOrDefaultAsync();
        if (t == null) return new("Relevé de compte", $"Aucun client ou fournisseur ne correspond à « {a.Recherche} ».", [], []);
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var mouvements = new List<(DateOnly Date, string Piece, decimal Debit, decimal Credit)>();
        decimal du = 0, echu = 0;
        if (t.EstClient || !t.EstFournisseur)
        {
            var docs = await db.Documents.AsNoTracking().Where(d => d.TierId == t.Id && Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir))
                .Select(d => new { d.Date, d.Numero, d.Type, d.TotalTtc, d.MontantRegle, d.DateEcheance }).ToListAsync();
            mouvements.AddRange(docs.Select(d => (d.Date, (d.Type == TypeDocument.Avoir ? "Avoir " : "Facture ") + d.Numero, d.Type == TypeDocument.Facture ? d.TotalTtc : 0, d.Type == TypeDocument.Avoir ? d.TotalTtc : 0)));
            var regs = await db.Reglements.AsNoTracking().Where(r => r.TierId == t.Id).Select(r => new { r.Date, r.Numero, Total = r.Montant + r.MontantRetenue }).ToListAsync();
            mouvements.AddRange(regs.Select(r => (r.Date, "Règlement " + r.Numero, 0m, r.Total)));
            var imp = await db.LignesBordereau.AsNoTracking().Where(l => l.DateImpaye != null && l.ReglementId != null && db.Reglements.Any(r => r.Id == l.ReglementId && r.TierId == t.Id))
                .Select(l => new { l.DateImpaye, l.Numero, l.Montant, l.Etat, l.DateSuite }).ToListAsync();
            mouvements.AddRange(imp.Select(x => (x.DateImpaye!.Value, "Chèque impayé " + x.Numero, x.Montant, 0m)));
            mouvements.AddRange(imp.Where(x => x.Etat == EtatRemise.Represente && x.DateSuite != null).Select(x => (x.DateSuite!.Value, "Chèque représenté " + x.Numero, 0m, x.Montant)));
            du = docs.Where(d => d.Type == TypeDocument.Facture).Sum(d => d.TotalTtc - d.MontantRegle);
            echu = docs.Where(d => d.Type == TypeDocument.Facture && d.DateEcheance < auj).Sum(d => d.TotalTtc - d.MontantRegle);
        }
        decimal fournisseur = 0;
        if (t.EstFournisseur)
        {
            var fa = await db.FacturesAchat.AsNoTracking().Where(f => f.FournisseurId == t.Id && f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee)
                .Select(f => new { f.Date, f.Numero, f.EstAvoir, f.TotalTtc, f.MontantRegle }).ToListAsync();
            mouvements.AddRange(fa.Select(f => (f.Date, (f.EstAvoir ? "Avoir fournisseur " : "Facture fournisseur ") + f.Numero, f.EstAvoir ? f.TotalTtc : 0, f.EstAvoir ? 0 : f.TotalTtc)));
            var pf = await db.PaiementsFournisseur.AsNoTracking().Where(p => p.FournisseurId == t.Id).Select(p => new { p.Date, p.Numero, p.MontantBrut }).ToListAsync();
            mouvements.AddRange(pf.Select(p => (p.Date, "Paiement " + p.Numero, p.MontantBrut, 0m)));
            fournisseur = fa.Where(f => !f.EstAvoir).Sum(f => f.TotalTtc - f.MontantRegle);
        }
        var solde = mouvements.Sum(m => m.Debit - m.Credit);
        var periode = mouvements.Where(m => m.Date >= a.Du && m.Date <= a.Au).OrderByDescending(m => m.Date).Take(a.Limite).ToList();
        var texte = $"{t.Code} — {t.RaisonSociale} : solde du compte {M(Math.Abs(solde))} {dev} " + (solde > 0 ? "en faveur de la société (le tiers nous doit)" : solde < 0 ? "en faveur du tiers" : "(soldé)") + ".";
        if (du > 0) texte += $" Factures clients non soldées {M(du)} {dev}" + (echu > 0 ? $", dont {M(echu)} {dev} échu" : "") + ".";
        if (fournisseur > 0) texte += $" Reste à payer au fournisseur {M(fournisseur)} {dev}.";
        if (t.PlafondEncours > 0 && du > t.PlafondEncours) texte += $" ⚠ Encours au-delà du plafond de {M(t.PlafondEncours)} {dev}.";
        texte += periode.Count > 0 ? (a.Du.Year <= 2000 ? " Derniers mouvements :" : $" Mouvements {P(a)} :") : " Aucun mouvement sur la période.";
        return new($"Relevé — {t.RaisonSociale}", texte, ["Date", "Pièce", $"Débit ({dev})", $"Crédit ({dev})"],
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
            ["Disponible (banques + caisses)", dispo], ["Bordereaux en cours d'encaissement", remis],
            [$"Factures clients à encaisser d'ici le {horizon:dd/MM/yyyy}", aEncaisser], [$"Factures fournisseurs à payer d'ici le {horizon:dd/MM/yyyy}", -aPayer],
            ["Trésorerie prévisionnelle", prevu],
        ];
        var texte = $"Trésorerie prévisionnelle au {horizon:dd/MM/yyyy} : {M(prevu)} {dev} (disponible {M(dispo)} + à encaisser {M(aEncaisser + remis)} − à payer {M(aPayer)})."
            + (echuClients > 0 ? $" Dont {M(echuClients)} {dev} de factures clients déjà échues : leur recouvrement conditionne la prévision." : "")
            + (prevu < 0 ? " ⚠ Trésorerie prévisionnelle négative : relancez les clients ou décalez des paiements." : "");
        return new("Prévision de trésorerie", texte, ["Poste", $"Montant ({dev})"], l, "/banque");
    }

    /// <summary>TVA de la période : collectée sur les ventes, déductible sur les achats, à payer ou crédit (estimation depuis les factures).</summary>
    async Task<ResultatOutil> TvaPeriode(ArgsOutil a)
    {
        var dev = await Devise();
        var ventes = db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.Date >= a.Du && d.Date <= a.Au);
        var collectee = await ventes.SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalTva : d.TotalTva)) ?? 0;
        var pos = await db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= a.Du && t.Date <= a.Au).SumAsync(t => (decimal?)t.TotalTva) ?? 0;
        var deductible = await db.FacturesAchat.AsNoTracking().Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= a.Du && f.Date <= a.Au)
            .SumAsync(f => (decimal?)(f.EstAvoir ? -f.TotalTva : f.TotalTva)) ?? 0;
        var timbre = await ventes.SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.MontantTimbre : d.MontantTimbre)) ?? 0;
        var solde = collectee + pos - deductible;
        List<object?[]> l = [["Taxe collectée (factures)", collectee], ["Taxe collectée (point de vente)", pos], ["Taxe déductible (achats)", -deductible],
            [solde >= 0 ? "Taxe à payer" : "Crédit de taxe", Math.Abs(solde)]];
        return new("Taxe générale sur les ventes", $"Taxe sur les ventes {P(a)} : collectée {M(collectee + pos)} {dev}, déductible {M(deductible)} {dev} → "
            + (solde >= 0 ? $"taxe à payer {M(solde)} {dev}" : $"crédit de taxe {M(-solde)} {dev}") + $". Estimation à partir des factures : la déclaration officielle est dans Comptabilité › Déclaration de taxe.",
            ["Poste", $"Montant ({dev})"], l, "/comptabilite/tva");
    }

    /// <summary>Chèques revenus impayés à recouvrer.</summary>
    async Task<ResultatOutil> ChequesImpayes(ArgsOutil a)
    {
        var dev = await Devise();
        var q = db.LignesBordereau.AsNoTracking().Where(l => l.Etat == EtatRemise.Impaye);
        if (!string.IsNullOrWhiteSpace(a.Recherche)) { var r = Like(a.Recherche); q = q.Where(l => l.Tireur.ToLower().Contains(r) || l.Numero.Contains(r)); }
        var l = await q.OrderBy(x => x.DateImpaye).Take(a.Limite).Select(x => new { x.Numero, x.Tireur, x.Montant, x.DateImpaye, x.MotifImpaye }).ToListAsync();
        var nb = await q.CountAsync(); var total = await q.SumAsync(x => (decimal?)x.Montant) ?? 0;
        return new("Chèques et traites impayés", nb == 0 ? "Aucun chèque ni traite impayé en cours." : $"{nb} impayé(s) à recouvrer pour {M(total)} {dev}. Représentez-les ou régularisez-les depuis le suivi des impayés.",
            ["N°", "Tireur", $"Montant ({dev})", "Impayé le", "Motif"], l.Select(x => new object?[] { x.Numero, x.Tireur, x.Montant, x.DateImpaye, x.MotifImpaye }).ToList(), "/bordereaux/cheques/impayes");
    }

    /// <summary>Chiffre d'affaires comparé : période demandée, période précédente de même durée et même période de l'an dernier.</summary>
    async Task<ResultatOutil> ComparaisonCa(ArgsOutil a)
    {
        var dev = await Devise();
        var depots = await acces.Depots();
        async Task<decimal> Ca(DateOnly du, DateOnly au) => await db.Documents.AsNoTracking()
            .Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.Date >= du && d.Date <= au
                && (depots == null || d.DepotId == null || depots.Contains(d.DepotId.Value)))
            .SumAsync(d => (decimal?)(d.Type == TypeDocument.Avoir ? -d.TotalHt : d.TotalHt)) ?? 0;
        var jours = a.Au.DayNumber - a.Du.DayNumber;
        var moisEntier = a.Du.Day == 1;
        var (pdu, pau) = moisEntier ? (a.Du.AddMonths(-1), a.Du.AddMonths(-1).AddDays(jours)) : (a.Du.AddDays(-jours - 1), a.Du.AddDays(-1));
        var (ndu, nau) = (a.Du.AddYears(-1), a.Au.AddYears(-1));
        var c = await Ca(a.Du, a.Au); var cp = await Ca(pdu, pau); var cn = await Ca(ndu, nau);
        var texte = $"CA HT {P(a)} : {M(c)} {dev}. Période précédente ({pdu:dd/MM}–{pau:dd/MM/yyyy}) : {M(cp)} {dev}{Evol(cp, c)}. "
            + $"Même période l'an dernier : {M(cn)} {dev}{Evol(cn, c)}.";
        if (cp > 0) texte += c >= cp ? " 📈 L'activité progresse." : " 📉 L'activité recule : voyez les meilleurs clients et articles pour comprendre l'écart.";
        return new("Évolution du chiffre d'affaires", texte, ["Période", $"CA HT ({dev})", "Variation"],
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
        return new("Échéances clients à venir", $"{await q.CountAsync()} facture(s) arrivent à échéance d'ici le {fin:dd/MM/yyyy} pour {M(total)} {dev} à encaisser.",
            ["Facture", "Client", "Échéance", $"Reste ({dev})"], l.Select(x => new object?[] { x.Numero, x.Client, x.DateEcheance, x.Reste }).ToList(), "/reglements");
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
        await Si(Modules.Factures, "Factures clients échues", async () =>
        {
            var q = db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel) && d.DateEcheance < auj);
            return (await q.CountAsync(), await q.SumAsync(d => (decimal?)(d.TotalTtc - d.MontantRegle)));
        });
        await Si(Modules.FacturesFournisseurs, "Factures fournisseurs échues", async () =>
        {
            var q = db.FacturesAchat.AsNoTracking().Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel) && f.DateEcheance < auj);
            return (await q.CountAsync(), await q.SumAsync(f => (decimal?)(f.TotalTtc - f.MontantRegle)));
        });
        await Si(Modules.BordereauxCheques, "Chèques impayés à recouvrer", async () =>
        {
            var q = db.LignesBordereau.AsNoTracking().Where(x => x.Etat == EtatRemise.Impaye);
            return (await q.CountAsync(), await q.SumAsync(x => (decimal?)x.Montant));
        });
        await Si(Modules.Stock, "Articles en rupture ou sous le minimum", async () =>
            (await db.Articles.AsNoTracking().CountAsync(x => x.Actif && x.GereStock && x.StockMin > 0 && db.Stocks.Where(s => s.ArticleId == x.Id).Sum(s => (decimal?)s.Quantite) < x.StockMin), null));
        await Si(Modules.Stock, "Lots périmés ou expirant sous 30 jours", async () =>
            (await db.Stocks.AsNoTracking().Where(x => x.Quantite > 0 && x.Lot != null && x.Lot.DateExpiration != null && x.Lot.DateExpiration <= auj.AddDays(30)).Select(x => x.LotId).Distinct().CountAsync(), null));
        await Si(Modules.Devis, "Devis à relancer (validés depuis plus de 15 jours)", async () =>
            (await db.Documents.AsNoTracking().CountAsync(d => d.Type == TypeDocument.Devis && d.Statut == StatutDocument.Valide && d.Date <= auj.AddDays(-15)), null));
        await Si(Modules.CommandesClients, "Commandes clients à livrer depuis plus de 7 jours", async () =>
            (await db.Documents.AsNoTracking().CountAsync(d => d.Type == TypeDocument.Commande && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PartiellementLivre) && d.Date <= auj.AddDays(-7)), null));
        await Si(Modules.Commandes, "Commandes fournisseurs en retard de livraison", async () =>
            (await db.BonsCommande.AsNoTracking().CountAsync(b => (b.Statut == StatutBonCommande.Valide || b.Statut == StatutBonCommande.PartiellementRecu) && b.DateLivraisonPrevue < auj), null));
        if (await db.Parametres.AsNoTracking().Select(p => p.CaisseActive).FirstAsync())
            await Si(Modules.Caisse, "Caisses au-delà de leur plafond", async () =>
                (await db.Caisses.AsNoTracking().CountAsync(c => c.Actif && c.Plafond > 0 && c.SoldeOuverture + (db.MouvementsCaisse.Where(m => m.CaisseId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0) > c.Plafond), null));
        var texte = l.Count == 0 ? "✅ Rien à signaler aujourd'hui : pas d'échéance dépassée, de rupture ni d'impayé."
            : $"{l.Count} point(s) d'attention aujourd'hui. Demandez le détail, par exemple « factures échues » ou « articles en rupture ».";
        return new("Points d'attention", texte, ["Point", "Nombre", $"Montant ({dev})"], l, "/");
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
        if (l.Count == 0) return new("Résultat comptable", $"Aucune écriture de gestion {P(a)}. Comptabilisez les pièces depuis Comptabilité › Tableau de bord.", [], [], "/comptabilite");
        var res = produits - charges;
        return new("Résultat comptable", $"Résultat {P(a)} (écritures, brouillard inclus) : {(res >= 0 ? "bénéfice" : "perte")} de {M(Math.Abs(res))} {dev} — produits {M(produits)} {dev}, charges {M(charges)} {dev}"
            + (produits != 0 ? $", marge nette {Math.Round(res / produits * 100, 1)} %." : "."),
            ["Rubrique", $"Montant ({dev})"], l.OrderByDescending(x => x.Nature).ThenBy(x => x.Rubrique).Select(x => new object?[] { x.Rubrique, x.Montant }).ToList(), "/comptabilite/etats");
    }
}
