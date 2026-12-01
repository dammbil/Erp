using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Erp.Core.Services;

/// <summary>Une capacité de l'assistant : outil de lecture, module de droits, mots-clés (fr, en, ar), période par défaut, exemple.</summary>
public record IntentionAssistant(string Outil, string Module, string Description, string[] MotsCles, string PeriodeDefaut, string Exemple,
    string? Entite = null);

/// <summary>Question analysée sans LLM : outil retenu, période, texte recherché, score et confiance.</summary>
public record AnalyseQuestion(string? Outil, DateOnly Du, DateOnly Au, string? Recherche, int Score, bool Confiant, string Normalisee, string Cle,
    bool PeriodeExplicite);

/// <summary>
/// Routeur local de l'assistant : il reconnaît la plupart des questions (français, anglais, arabe) par mots-clés et période,
/// sans appeler de modèle de langage. Le LLM n'intervient que si aucune intention n'est reconnue avec confiance.
/// </summary>
public static class AssistantRouteur
{
    /// <summary>Catalogue des capacités, couvrant tous les modules de l'ERP. Les mots-clés sont sans accents et en minuscules.</summary>
    public static readonly IntentionAssistant[] Catalogue =
    [
        new("ventes_ca", "factures", "Chiffre d'affaires (factures − avoirs) sur une période, nombre de factures, meilleurs clients",
            ["chiffre d affaire", "ca ", "ventes", "vente total", "revenue", "sales", "turnover", "المبيعات", "رقم المعاملات", "مبيعات"], "mois",
            "Quel est le chiffre d'affaires de ce mois ?"),
        new("factures_liste", "factures", "Liste des factures et avoirs clients d'une période (numéro, client, montant, état de paiement)",
            ["~facture", "~avoir", "factures du", "factures de", "factures pour", "liste des factures", "liste de factures", "dernieres factures", "invoices", "invoice list", "~invoice", "الفواتير", "~فاتورة"], "mois",
            "Liste des factures de ce mois", "tiers"),
        new("impayes_clients", "factures", "Factures clients non soldées : reste à encaisser, échues, plus anciennes",
            ["impaye", "non paye", "non regle", "reste a encaisser", "encours client", "creance", "echu", "echeance depassee", "retard de paiement", "unpaid", "overdue", "receivable", "الذمم المدينة", "غير مدفوعة", "مستحقات"], "aucune",
            "Quelles factures clients sont impayées ?"),
        new("tiers_fiche", "tiers", "Fiche d'un client ou fournisseur : coordonnées, encours, dernières factures",
            ["fiche client", "fiche fournisseur", "client ", "fournisseur ", "customer", "supplier", "العميل", "زبون", "المورد"], "annee",
            "Situation du client Dupont ?", "tiers"),
        new("dettes_fournisseurs", "factures-fournisseurs", "Factures fournisseurs non réglées : reste à payer, échéances",
            ["dette", "a payer", "reste a payer", "doit on", "devons", "aux fournisseurs", "facture fournisseur", "factures fournisseurs", "payable", "owe", "الذمم الدائنة", "ديون", "مستحقات الموردين"], "aucune",
            "Combien doit-on aux fournisseurs ?"),
        new("achats", "factures-fournisseurs", "Total des achats (factures fournisseurs) sur une période, principaux fournisseurs",
            ["achat", "achats", "purchase", "purchases", "spend", "المشتريات", "مشتريات"], "mois",
            "Total des achats du mois dernier ?"),
        new("commandes_fournisseurs", "commandes", "Bons de commande fournisseurs en attente de réception",
            ["bon de commande", "bons de commande", "commande fournisseur", "commandes fournisseurs", "purchase order", "أوامر الشراء", "طلبيات"], "aucune",
            "Quelles commandes fournisseurs sont en attente ?"),
        new("devis_ouverts", "devis", "Devis validés non transformés en facture",
            ["devis", "quote", "quotation", "proposal", "عروض الأسعار", "عرض سعر"], "aucune",
            "Quels devis sont en cours ?"),
        new("stock_alertes", "stock", "Articles en rupture ou sous le stock minimum",
            ["rupture", "stock minimum", "sous le minimum", "alerte stock", "reapprovision", "manque de stock", "out of stock", "low stock", "نفاد", "نقص المخزون"], "aucune",
            "Quels articles sont en rupture ?"),
        new("stock_article", "stock", "Stock d'un article par dépôt et sa valeur",
            ["stock de", "stock du", "stock d ", "quantite en stock", "disponible", "inventaire de", "in stock", "~stock", "مخزون", "الكمية"], "aucune",
            "Quel est le stock de l'article ciment ?", "article"),
        new("valeur_stock", "stock", "Valeur totale du stock au coût moyen, par dépôt",
            ["valeur du stock", "valeur stock", "valorisation", "stock value", "قيمة المخزون"], "aucune",
            "Quelle est la valeur du stock ?"),
        new("top_articles", "factures", "Articles les plus vendus (quantité et montant HT) sur une période",
            ["plus vendu", "meilleures ventes", "top article", "top produit", "best seller", "top selling", "الأكثر مبيعا"], "mois",
            "Quels sont les articles les plus vendus cette année ?"),
        new("marges", "marges", "Marge brute sur les ventes (prix de vente − coût) sur une période",
            ["marge", "margin", "rentabilite", "profit", "benefice", "هامش", "الربح"], "mois",
            "Quelle est la marge de ce mois ?"),
        new("tresorerie", "banque", "Soldes des comptes bancaires et des caisses",
            ["tresorerie", "solde", "banque", "caisse", "liquidite", "cash", "balance", "bank", "الخزينة", "رصيد", "البنك", "الصندوق"], "aucune",
            "Quel est le solde de la trésorerie ?"),
        new("encaissements", "reglements", "Règlements clients encaissés sur une période, par mode de paiement",
            ["encaissement", "encaisse", "reglement", "recouvrement", "paiement recu", "collections", "payments received", "التحصيلات", "مقبوضات"], "mois",
            "Combien a-t-on encaissé cette semaine ?"),
        new("pos_ventes", "pos", "Ventes du point de vente (tickets) sur une période, par dépôt",
            ["ticket", "point de vente", "pos", "caisse enregistreuse", "comptoir", "نقطة البيع", "تذاكر"], "jour",
            "Ventes du point de vente aujourd'hui ?"),
        new("rh_effectif", "rh", "Effectif actif par service et contrats arrivant à échéance",
            ["effectif", "employe", "salarie", "personnel", "headcount", "staff", "employees", "الموظفين", "العمال", "عدد الموظفين"], "aucune",
            "Combien d'employés avons-nous ?"),
        new("rh_absences", "rh-conges", "Absences et congés approuvés ou en attente sur une période",
            ["absence", "absent", "conge", "vacances", "leave", "holiday", "الغياب", "إجازة", "عطلة"], "jour",
            "Qui est en congé aujourd'hui ?"),
        new("rh_presence", "rh-presence", "Présence du jour : présents, retards, absents",
            ["presence", "retard", "pointage", "attendance", "late", "الحضور", "التأخير"], "jour",
            "Combien de retards aujourd'hui ?"),
        new("paie_masse", "rh-paie", "Masse salariale : brut, net, charges patronales et coût employeur par mois",
            ["masse salariale", "paie", "salaire", "bulletin", "payroll", "salary", "الرواتب", "كشف الرواتب", "الأجور"], "mois",
            "Quelle est la masse salariale du mois ?"),
        new("fabrication_of", "fabrication", "Ordres de fabrication en cours, planifiés ou terminés sur une période",
            ["fabrication", "ordre de fabrication", "production", "of en cours", "manufacturing", "work order", "الإنتاج", "التصنيع"], "aucune",
            "Quels ordres de fabrication sont en cours ?"),
        new("location", "location", "Contrats de location en cours et matériel chez les clients",
            ["location", "contrat de location", "loue", "rental", "lease", "الإيجار", "تأجير"], "aucune",
            "Quels contrats de location sont en cours ?"),
        new("restauration", "restauration", "Commandes de restauration actives, tables occupées et ventes du service",
            ["restaurant", "restauration", "table", "cuisine", "commande en salle", "traiteur", "couvert", "مطعم", "الطاولات", "المطبخ"], "jour",
            "Combien de tables sont occupées ?"),
        new("btp_chantiers", "btp", "Chantiers : avancement, budget, coûts réels et retards",
            ["chantier", "btp", "travaux", "construction", "site", "project", "ورشة", "المشاريع", "مشروع"], "aucune",
            "Où en sont les chantiers en cours ?"),
        new("analytique", "analytique", "Résultat analytique (charges, produits) par centre sur une période",
            ["analytique", "centre de cout", "centre", "cost center", "تحليلي", "مراكز التكلفة"], "annee",
            "Résultat analytique par centre cette année ?"),
        new("efacture", "jofotara", "Factures électroniques JoFotara à déclarer, envoyées, acceptées ou refusées",
            ["facture electronique", "factures electroniques", "efacture", "e-facture", "el fatoora", "ttn", "jofotara", "e-invoice", "الفوترة الإلكترونية", "جوفوترة"], "mois",
            "Quelles factures électroniques sont refusées ?"),
        // ---- Listes et comptages (« ~ » : mot générique de poids 1)
        new("liste_clients", "tiers", "Clients : nombre, nouveaux clients du mois, liste",
            ["liste des clients", "nombre de clients", "nouveaux clients", "nos clients", "mes clients", "~clients", "customers", "العملاء", "الزبائن"], "aucune",
            "Combien de clients avons-nous ?"),
        new("liste_fournisseurs", "tiers", "Fournisseurs : nombre et liste",
            ["liste des fournisseurs", "nombre de fournisseurs", "nos fournisseurs", "~fournisseurs", "suppliers", "vendors", "الموردين", "الموردون"], "aucune",
            "Liste des fournisseurs"),
        new("liste_articles", "articles", "Articles : nombre d'articles actifs, derniers créés, recherche par nom",
            ["liste des articles", "nombre d articles", "catalogue", "~articles", "~produits", "products", "items", "المنتجات", "الأصناف"], "aucune",
            "Combien d'articles sont actifs ?"),
        new("liste_employes", "rh", "Liste des employés actifs (matricule, service, fonction, embauche)",
            ["liste des employes", "liste du personnel", "nos employes", "~employes", "employee list", "قائمة الموظفين"], "aucune",
            "Liste des employés"),
        new("paiements_fournisseurs", "paiements-fournisseurs", "Paiements aux fournisseurs d'une période, par mode",
            ["paiement fournisseur", "paiements fournisseurs", "decaissement", "reglement fournisseur", "paye aux fournisseurs", "supplier payments", "المدفوعات للموردين"], "mois",
            "Paiements fournisseurs du mois"),
        new("receptions", "receptions", "Réceptions fournisseurs d'une période et réceptions non facturées",
            ["reception", "bon de reception", "receptions a facturer", "livraison fournisseur", "goods received", "الاستلام"], "mois",
            "Réceptions non facturées"),
        new("mouvements_stock", "stock", "Mouvements de stock (entrées, sorties) d'une période par type",
            ["mouvement", "entree de stock", "sortie de stock", "entrees en stock", "sorties de stock", "stock movements", "حركة المخزون"], "semaine",
            "Mouvements de stock cette semaine"),
        new("lots_expiration", "stock", "Lots qui expirent dans les 60 jours ou sont périmés",
            ["expir", "perime", "peremption", "date limite", "dlc", "expiry", "expired", "انتهاء الصلاحية"], "aucune",
            "Quels lots expirent bientôt ?"),
        new("traites", "reglements", "Traites et effets en circulation et à échéance",
            ["traite", "effet", "lettre de change", "kambiala", "bill of exchange", "كمبيالة", "الكمبيالات"], "aucune",
            "Traites à échéance ce mois"),
        new("contrats_echeance", "rh", "Contrats de travail arrivant à échéance et fins de période d'essai",
            ["fin de contrat", "contrat qui expire", "contrats qui expirent", "periode d essai", "renouvellement", "contract end", "انتهاء العقد"], "aucune",
            "Quels contrats arrivent à échéance ?"),
        new("resume", "tableau-de-bord", "Synthèse : CA du mois et de l'année, encours clients, échus, dettes, devis, commandes",
            ["resume", "synthese", "tableau de bord", "situation generale", "comment va", "bilan", "indicateurs", "kpi", "overview", "summary", "dashboard", "ملخص", "لوحة القيادة"], "aucune",
            "Résumé de l'activité"),
        // ---- Conversation : réponses locales, sans données ni IA
        new("salutation", "", "Salutation", ["bonjour", "bonsoir", "salut", "hello", "hi ", "hey ", "salam", "marhaba", "مرحبا", "السلام عليكم", "أهلا", "صباح الخير"], "aucune", "Bonjour"),
        new("merci", "", "Remerciement", ["merci", "thanks", "thank you", "parfait", "شكرا"], "aucune", "Merci"),
        new("aide", "", "Ce que l'assistant sait faire",
            ["aide", "help", "que peux tu", "que sais tu", "tu peux faire", "quelles questions", "comment ca marche", "exemples", "مساعدة", "ماذا يمكنك"], "aucune",
            "Que peux-tu faire ?"),
    ];

    static readonly string[] MotsVides =
    [
        "le", "la", "les", "de", "du", "des", "un", "une", "et", "ou", "a", "au", "aux", "en", "pour", "sur", "par", "avec", "est", "sont", "quel", "quelle",
        "quels", "quelles", "combien", "qui", "que", "quoi", "on", "nous", "mon", "ma", "mes", "notre", "nos", "donne", "moi", "montre", "affiche", "liste",
        "situation", "etat", "fiche", "client", "clients", "fournisseur", "fournisseurs", "article", "articles", "produit", "produits", "stock", "chantier",
        "the", "of", "for", "what", "is", "are", "show", "me", "list", "how", "much", "many", "customer", "supplier", "item", "product", "de l", "d", "l", "s",
        "ce", "cet", "cette", "mois", "semaine", "annee", "jour", "aujourd", "hui", "hier", "dernier", "derniere", "en cours", "actuel", "?", "quelle est",
    ];

    /// <summary>Minuscules, sans accents, apostrophes et ponctuation remplacées par des espaces (l'arabe est conservé).</summary>
    public static string Normaliser(string texte)
    {
        var d = (texte ?? "").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length + 2);
        sb.Append(' ');
        foreach (var c in d)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        sb.Append(' ');
        return Regex.Replace(sb.ToString(), @"\s+", " ");
    }

    static readonly string[] MotsPeriode = ["aujourd", "hui", "hier", "semaine", "derniere", "dernier", "passee", "precedent", "mois", "annee", "an", "trimestre",
        "today", "yesterday", "week", "month", "year", "last", "this", "ytd", "depuis", "janvier", "cours"];
    static readonly string[] MoisFr = ["janvier", "fevrier", "mars", "avril", "mai", "juin", "juillet", "aout", "septembre", "octobre", "novembre", "decembre"];
    static readonly string[] MoisEn = ["january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"];

    /// <summary>Période exprimée dans la question ; sinon la période par défaut de l'outil (« aucune » = sans borne, depuis 2000).</summary>
    public static (DateOnly Du, DateOnly Au, bool Explicite) Periode(string n, DateOnly auj, string defaut = "mois")
    {
        bool A(params string[] m) => m.Any(x => n.Contains(" " + x + " ") || n.Contains(x + " "));
        var debutMois = new DateOnly(auj.Year, auj.Month, 1);
        var lundi = auj.AddDays(-(((int)auj.DayOfWeek + 6) % 7));
        if (A("aujourd hui", "today", "اليوم")) return (auj, auj, true);
        if (A("hier", "yesterday", "أمس", "امس")) return (auj.AddDays(-1), auj.AddDays(-1), true);
        if (A("semaine derniere", "semaine passee", "last week", "الأسبوع الماضي")) return (lundi.AddDays(-7), lundi.AddDays(-1), true);
        if (A("cette semaine", "this week", "هذا الأسبوع", "الأسبوع")) return (lundi, auj, true);
        if (A("mois dernier", "mois precedent", "last month", "الشهر الماضي")) return (debutMois.AddMonths(-1), debutMois.AddDays(-1), true);
        if (A("ce mois", "this month", "mois en cours", "هذا الشهر")) return (debutMois, auj, true);
        if (A("annee derniere", "an dernier", "last year", "السنة الماضية", "العام الماضي")) return (new(auj.Year - 1, 1, 1), new(auj.Year - 1, 12, 31), true);
        if (A("cette annee", "this year", "depuis janvier", "year to date", "ytd", "هذه السنة", "هذا العام")) return (new(auj.Year, 1, 1), auj, true);
        var an = Regex.Match(n, @" (20\d\d) ");
        var annee = an.Success ? int.Parse(an.Groups[1].Value) : auj.Year;
        var t = Regex.Match(n, @" (?:t|q|trimestre )([1-4]) ");
        if (t.Success)
        {
            var q = int.Parse(t.Groups[1].Value);
            var d = new DateOnly(annee, (q - 1) * 3 + 1, 1);
            return (d, d.AddMonths(3).AddDays(-1), true);
        }
        for (var i = 0; i < 12; i++)
            if (n.Contains(" " + MoisFr[i] + " ") || n.Contains(" " + MoisEn[i] + " "))
            {
                var a = an.Success ? annee : (i + 1 > auj.Month ? auj.Year - 1 : auj.Year);
                var d = new DateOnly(a, i + 1, 1);
                return (d, d.AddMonths(1).AddDays(-1), true);
            }
        if (an.Success) return (new(annee, 1, 1), annee == auj.Year ? auj : new(annee, 12, 31), true);
        return defaut switch
        {
            "jour" => (auj, auj, false),
            "semaine" => (lundi, auj, false),
            "annee" => (new(auj.Year, 1, 1), auj, false),
            "aucune" => (new(2000, 1, 1), auj, false),
            _ => (debutMois, auj, false),
        };
    }

    /// <summary>Texte recherché : entre guillemets, sinon les mots qui suivent « client », « article »… hors mots vides et période.</summary>
    public static string? Recherche(string question)
    {
        var g = Regex.Match(question ?? "", "[\"«“']([^\"»”']{2,80})[\"»”']");
        if (g.Success) return g.Groups[1].Value.Trim();
        var n = Normaliser(question ?? "");
        var m = Regex.Match(n, @" (?:client|fournisseur|article|produit|employe|salarie|chantier|customer|supplier|item|product|tiers|stock de|stock du|العميل|المورد|زبون) (.+)$");
        if (!m.Success) return null;
        var mots = m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !MotsVides.Contains(x) && !MoisFr.Contains(x) && !MoisEn.Contains(x) && !Regex.IsMatch(x, @"^(20\d\d|t[1-4])$")).Take(5).ToList();
        return mots.Count == 0 ? null : string.Join(' ', mots);
    }

    /// <summary>
    /// Mot-clé trouvé en début de mot ; une espace finale exige le mot entier (« ca ») ; « ~ » en tête marque un mot générique
    /// de poids 1 (« facture »), qui ne l'emporte que s'il est seul.
    /// </summary>
    /// <summary>Intentions de conversation (salutation, remerciement, aide) : réponses locales sans données.</summary>
    public static bool Conversation(string? outil) => outil is "salutation" or "merci" or "aide";

    /// <summary>
    /// Question de suite (« et le mois dernier ? », « et pour le client Atlas ») : aucune intention propre mais une période ou une entité,
    /// ou une question courte commençant par « et ». Elle reprend l'outil de l'échange précédent, sans IA.
    /// </summary>
    public static bool Suite(AnalyseQuestion a) =>
        a.Outil == null && (a.PeriodeExplicite || a.Recherche != null || Regex.IsMatch(a.Normalisee, @"^(et|and|و)\b"));

    public static bool Trouve(string normalisee, string motCle)
    {
        var c = Normaliser(motCle.TrimStart('~')).Trim();
        return c.Length > 0 && normalisee.Contains(" " + c + (motCle.EndsWith(' ') ? " " : ""));
    }

    /// <summary>
    /// Analyse locale : score = somme des longueurs des mots-clés trouvés (les expressions longues l'emportent). Confiant si un seul
    /// outil a le meilleur score et qu'il est suffisant. Les outils non autorisés pour l'utilisateur sont écartés en amont.
    /// </summary>
    public static AnalyseQuestion Analyser(string question, DateOnly auj, IEnumerable<IntentionAssistant>? autorises = null)
    {
        var n = Normaliser(question);
        var candidats = (autorises ?? Catalogue).Select(i => (i, Score: i.MotsCles.Where(k => Trouve(n, k))
            .Sum(k => k.StartsWith('~') ? 1 : Math.Max(k.EndsWith(' ') ? 4 : 2, k.Trim().Length)))).Where(x => x.Score > 0).OrderByDescending(x => x.Score).ToList();
        // Une question qui contient aussi une demande de données (« bonjour, quel est le CA ? ») n'est pas traitée comme une simple politesse
        if (candidats.Any(c => c.i.Module != "") && candidats.Any(c => c.i.Module == "")) candidats.RemoveAll(c => c.i.Module == "");
        var recherche = Recherche(question);
        // Une entité nommée (client X, article Y) oriente vers la fiche correspondante quand le score est proche
        if (recherche != null && candidats.Count > 0)
        {
            var entite = candidats.FirstOrDefault(c => c.i.Entite != null && c.Score >= candidats[0].Score - 6);
            if (entite.i != null && candidats[0].i.Entite == null && !candidats[0].i.Outil.StartsWith("stock") && entite.Score > 0
                && (n.Contains(" client ") || n.Contains(" fournisseur ") || n.Contains(" article ") || n.Contains(" produit ") || n.Contains(" stock de ")))
                candidats.Insert(0, entite);
        }
        // Clé d'apprentissage : la question sans mots vides ni période (« CA de ce mois » et « CA du mois dernier » partagent la clé « ca »)
        var cle = string.Join(' ', n.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !MotsVides.Contains(x) && !MotsPeriode.Contains(x) && !MoisFr.Contains(x) && !MoisEn.Contains(x) && !Regex.IsMatch(x, @"^(20\d\d|t[1-4]|q[1-4])$")));
        if (candidats.Count == 0)
        {
            var (d0, a0, e0) = Periode(n, auj);
            return new(null, d0, a0, recherche, 0, false, n.Trim(), cle, e0);
        }
        var best = candidats[0];
        // Confiant : meilleur score unique, suffisant ou seule intention reconnue (« facture » seul → liste des factures)
        var confiant = (best.Score >= 4 || candidats.Count == 1) && (candidats.Count == 1 || candidats[1].Score < best.Score);
        var (du, au, exp) = Periode(n, auj, best.i.PeriodeDefaut);
        return new(best.i.Outil, du, au, recherche, best.Score, confiant, n.Trim(), cle, exp);
    }
}
