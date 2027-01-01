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
            ["رقم معاملات", "chiffre d affaire", "ca ", "ventes", "vente total", "revenue", "sales", "turnover", "المبيعات", "رقم المعاملات", "مبيعات"], "mois",
            "Quel est le chiffre d'affaires de ce mois ?"),
        new("factures_liste", "factures", "Liste des factures et avoirs clients d'une période (numéro, client, montant, état de paiement)",
            ["قائمة فواتير", "list of invoices", "~facture", "~avoir", "factures du", "factures de", "factures pour", "liste des factures", "liste de factures", "dernieres factures", "invoices", "invoice list", "~invoice", "الفواتير", "~فاتورة"], "mois",
            "Liste des factures de ce mois", "tiers"),
        new("impayes_clients", "factures", "Factures clients non soldées : reste à encaisser, échues, plus anciennes",
            ["invoices are unpaid", "are unpaid", "unpaid invoices", "customer invoices unpaid", "invoices unpaid", "فواتير العملاء غير المدفوعة", "impaye", "non paye", "non regle", "reste a encaisser", "encours client", "creance", "echu", "echeance depassee", "retard de paiement", "unpaid", "overdue", "receivable", "الذمم المدينة", "غير مدفوعة", "مستحقات"], "aucune",
            "Quelles factures clients sont impayées ?"),
        new("tiers_fiche", "tiers", "Fiche d'un client ou fournisseur : coordonnées, encours, dernières factures",
            ["fiche client", "fiche fournisseur", "client ", "fournisseur ", "customer", "supplier", "العميل", "زبون", "المورد"], "annee",
            "Situation du client Dupont ?", "tiers"),
        new("dettes_fournisseurs", "factures-fournisseurs", "Factures fournisseurs non réglées : reste à payer, échéances",
            ["owe suppliers", "owe", "payables", "ندين", "ديون الموردين", "dette", "a payer", "reste a payer", "doit on", "devons", "aux fournisseurs", "facture fournisseur", "factures fournisseurs", "payable", "owe", "الذمم الدائنة", "ديون", "مستحقات الموردين"], "aucune",
            "Combien doit-on aux fournisseurs ?"),
        new("achats", "factures-fournisseurs", "Total des achats (factures fournisseurs) sur une période, principaux fournisseurs",
            ["achat", "achats", "purchase", "purchases", "spend", "المشتريات", "مشتريات"], "mois",
            "Total des achats du mois dernier ?"),
        new("commandes_fournisseurs", "commandes", "Bons de commande fournisseurs en attente de réception",
            ["purchase orders", "طلبيات الموردين", "bon de commande", "bons de commande", "commande fournisseur", "commandes fournisseurs", "purchase order", "أوامر الشراء", "طلبيات"], "aucune",
            "Quelles commandes fournisseurs sont en attente ?"),
        new("devis_ouverts", "devis", "Devis validés non transformés en facture",
            ["devis", "quote", "quotation", "proposal", "عروض الأسعار", "عرض سعر"], "aucune",
            "Quels devis sont en cours ?"),
        new("stock_alertes", "stock", "Articles en rupture ou sous le stock minimum",
            ["out of stock", "النافدة", "نافدة", "rupture", "stock minimum", "sous le minimum", "alerte stock", "reapprovision", "manque de stock", "out of stock", "low stock", "نفاد", "نقص المخزون"], "aucune",
            "Quels articles sont en rupture ?"),
        new("stock_article", "stock", "Stock d'un article par dépôt et sa valeur",
            ["stock de", "stock du", "stock d ", "quantite en stock", "disponible", "inventaire de", "in stock", "~stock", "مخزون", "الكمية"], "aucune",
            "Quel est le stock de l'article ciment ?", "article"),
        new("valeur_stock", "stock", "Valeur totale du stock au coût moyen, par dépôt",
            ["valeur du stock", "valeur stock", "valorisation", "stock value", "قيمة المخزون"], "aucune",
            "Quelle est la valeur du stock ?"),
        new("top_articles", "factures", "Articles les plus vendus (quantité et montant HT) sur une période",
            ["best selling", "best-selling", "top selling", "الاكثر مبيعا", "plus vendu", "meilleures ventes", "top article", "top produit", "best seller", "top selling", "الأكثر مبيعا"], "mois",
            "Quels sont les articles les plus vendus cette année ?"),
        new("marges", "marges", "Marge brute sur les ventes (prix de vente − coût) sur une période",
            ["marge", "margin", "rentabilite", "profit", "benefice", "هامش", "الربح"], "mois",
            "Quelle est la marge de ce mois ?"),
        new("tresorerie", "banque", "Soldes des comptes bancaires et des caisses",
            ["tresorerie", "~solde", "~banque", "liquidite", "disponible", "cash", "balance", "الخزينة", "~رصيد", "سيولة"], "aucune",
            "Quel est le solde de la trésorerie ?"),
        new("compte_courant", "banque", "Compte courant bancaire : solde, entrées et sorties, derniers mouvements, mouvements à pointer",
            ["compte courant", "comptes courants", "compte bancaire", "comptes bancaires", "releve bancaire", "mouvements bancaires", "mouvement bancaire",
             "solde bancaire", "solde de la banque", "solde banque", "solde en banque", "decouvert", "rapprochement", "bank account", "bank statement", "current account",
             "الحساب الجاري", "الحساب البنكي", "كشف بنكي", "البنك", "~bank"], "mois",
            "Quel est le solde du compte courant ?"),
        new("etat_caisse", "caisse", "État de caisse : solde de chaque caisse, entrées et sorties, dernière clôture et écart",
            ["etat de caisse", "solde de caisse", "solde caisse", "solde de la caisse", "solde des caisses", "caisse du jour", "fond de caisse", "fonds de caisse",
             "situation de caisse", "cloture de caisse", "especes en caisse", "caisse", "petty cash", "cash register", "cash box", "رصيد الصندوق", "الصندوق", "الكاش"], "jour",
            "État de la caisse aujourd'hui"),
        new("encaissements", "reglements", "Règlements clients encaissés sur une période, par mode de paiement",
            ["did we collect", "collected", "payments received", "حصلنا", "المقبوضات", "التحصيل", "encaissement", "encaisse", "reglement", "recouvrement", "paiement recu", "collections", "payments received", "التحصيلات", "مقبوضات"], "mois",
            "Combien a-t-on encaissé cette semaine ?"),
        new("pos_ventes", "pos", "Ventes du point de vente (tickets) sur une période, par dépôt",
            ["point of sale", "pos sales", "نقطة البيع", "ticket", "point de vente", "pos", "caisse enregistreuse", "comptoir", "نقطة البيع", "تذاكر"], "jour",
            "Ventes du point de vente aujourd'hui ?"),
        new("rh_effectif", "rh", "Effectif actif par service et contrats arrivant à échéance",
            ["how many employees", "headcount", "عدد موظفينا", "موظفينا", "عدد الموظفين", "effectif", "employe", "salarie", "personnel", "headcount", "staff", "employees", "الموظفين", "العمال", "عدد الموظفين"], "aucune",
            "Combien d'employés avons-nous ?"),
        new("rh_absences", "rh-conges", "Absences et congés approuvés ou en attente sur une période",
            ["absence", "absent", "conge", "vacances", "leave", "holiday", "الغياب", "إجازة", "عطلة"], "jour",
            "Qui est en congé aujourd'hui ?"),
        new("rh_presence", "rh-presence", "Présence du jour : présents, retards, absents",
            ["presence", "retard", "pointage", "attendance", "late", "الحضور", "التأخير"], "jour",
            "Combien de retards aujourd'hui ?"),
        new("paie_masse", "rh-paie", "Masse salariale : brut, net, charges patronales et coût employeur par mois",
            ["payroll", "كتلة اجور", "كتلة الاجور", "الاجور", "masse salariale", "paie", "salaire", "bulletin", "payroll", "salary", "الرواتب", "كشف الرواتب", "الأجور"], "mois",
            "Quelle est la masse salariale du mois ?"),
        new("fabrication_of", "fabrication", "Ordres de fabrication en cours, planifiés ou terminés sur une période",
            ["fabrication", "ordre de fabrication", "ordres de fabrication", "production", "of en cours", "manufacturing", "manufacturing order", "production order", "الإنتاج", "التصنيع", "أوامر التصنيع"], "aucune",
            "Quels ordres de fabrication sont en cours ?"),
        new("location", "location", "Contrats de location en cours et matériel chez les clients",
            ["location", "contrat de location", "loue", "rental", "lease", "الإيجار", "تأجير"], "aucune",
            "Quels contrats de location sont en cours ?"),
        new("restauration", "restauration", "Commandes de restauration actives, tables occupées et ventes du service",
            ["restaurant", "restauration", "table", "cuisine", "commande en salle", "traiteur", "couvert", "مطعم", "الطاولات", "المطبخ"], "jour",
            "Combien de tables sont occupées ?"),
        new("btp_chantiers", "btp", "Chantiers : avancement, budget, coûts réels et retards",
            ["sites", "الاوراش", "ورشة", "chantier", "btp", "travaux", "construction", "site", "project", "ورشة", "المشاريع", "مشروع"], "aucune",
            "Où en sont les chantiers en cours ?"),
        new("analytique", "analytique", "Résultat analytique (charges, produits) par centre sur une période",
            ["analytical result", "النتيجة التحليلية", "التحليلية", "analytique", "centre de cout", "centre", "cost center", "تحليلي", "مراكز التكلفة"], "annee",
            "Résultat analytique par centre cette année ?"),
        new("efacture", "jofotara", "Factures électroniques JoFotara à déclarer, envoyées, acceptées ou refusées",
            ["e invoices", "e invoice", "electronic invoices", "jofotara invoices", "الفواتير الالكترونية", "الفوترة الالكترونية", "facture electronique", "factures electroniques", "efacture", "e-facture", "el fatoora", "ttn", "jofotara", "e-invoice", "الفوترة الإلكترونية", "جوفوترة"], "mois",
            "Quelles factures électroniques sont refusées ?"),
        // ---- Maintenance (GMAO) et supervision des équipements connectés
        new("gmao_demandes", "gmao-demandes", "Demandes d'intervention à traiter (pannes signalées, dont celles ouvertes automatiquement par la supervision)",
            ["demande d intervention", "demandes d intervention", "pannes signalees", "panne signalee", "signalements", "signalement de panne", "demandes de maintenance",
             "maintenance requests", "maintenance request", "breakdown reports", "reported breakdowns", "reported failures", "طلبات التدخل", "طلب تدخل", "الأعطال المبلغ عنها"], "aucune",
            "Quelles demandes d'intervention sont à traiter ?", "equipement"),
        new("gmao_ordres", "gmao", "Ordres de travail de maintenance ouverts : en retard, urgents, en cours, par technicien",
            ["ordre de travail", "ordres de travail", "bon d intervention", "bons d intervention", "interventions en cours", "maintenance en cours", "travaux de maintenance",
             "ot en retard", "ot en cours", "maintenance work orders", "work orders", "maintenance orders", "أوامر العمل", "أمر عمل", "تدخلات الصيانة", "أشغال الصيانة"], "aucune",
            "Quels ordres de travail de maintenance sont en retard ?", "equipement"),
        new("gmao_preventif", "gmao", "Maintenance préventive : plans en retard, ordres à lancer et prochaines échéances (30 jours)",
            ["maintenance preventive", "preventif", "preventive", "entretien", "entretiens", "revision", "vidange", "plans de maintenance", "plan de maintenance",
             "preventive maintenance", "servicing", "maintenance plan", "maintenance schedule", "الصيانة الوقائية", "الصيانة الدورية", "خطط الصيانة"], "aucune",
            "Quels entretiens préventifs sont en retard ?", "equipement"),
        new("gmao_equipements", "gmao", "Équipements : état du parc (en service, en panne, en maintenance), criticité, garanties ; fiche d'un équipement",
            ["~equipement", "~equipements", "~machine", "~machines", "parc machine", "parc materiel", "etat du parc", "en panne", "materiel en panne", "~equipment", "machinery", "assets", "equipment status", "equipment list",
             "broken down", "out of order", "~المعدات", "~معدات", "~الآلات", "معطلة", "عاطلة", "حالة المعدات"], "aucune",
            "Quels équipements sont en panne ?", "equipement"),
        new("gmao_indicateurs", "gmao", "Indicateurs de maintenance : disponibilité, MTBF, MTTR, défaillances, coûts et équipements les plus défaillants",
            ["mtbf", "mttr", "disponibilite", "taux de disponibilite", "fiabilite", "cout de maintenance", "couts de maintenance", "temps d arret", "heures d arret",
             "taux de panne", "pannes", "availability", "uptime", "reliability", "maintenance cost", "maintenance costs", "downtime", "failures", "الجاهزية", "الموثوقية",
             "تكلفة الصيانة", "تكاليف الصيانة", "مدة التوقف", "الأعطال"], "annee",
            "Quelle est la disponibilité des équipements cette année ?", "equipement"),
        new("gmao_alarmes", "gmao", "Supervision : alarmes actives des équipements connectés et connexions en défaut",
            ["alarme", "alarmes", "supervision", "equipements connectes", "equipement connecte", "hors ligne", "capteur", "capteurs", "automate", "alarms", "alarm",
             "connected equipment", "monitoring", "offline", "sensor", "sensors", "الإنذارات", "إنذار", "المراقبة", "المعدات المتصلة", "غير متصل", "الحساسات"], "aucune",
            "Quelles alarmes sont actives sur les équipements ?", "equipement"),

        // ---- Immobilisations
        new("immo_registre", "immobilisations", "Registre des immobilisations : nombre de biens, valeur brute, amortissements et valeur nette par catégorie ; fiche d'un bien",
            ["immobilisation", "immobilisations", "registre des immobilisations", "valeur nette comptable", "vnc", "biens immobilises", "actifs immobilises", "fixed assets", "fixed asset",
             "asset register", "net book value", "الأصول الثابتة", "سجل الأصول", "القيمة المحاسبية الصافية", "~الأصول"], "aucune",
            "Quelle est la valeur nette des immobilisations ?", "immobilisation"),
        new("immo_dotations", "immobilisations", "Dotations aux amortissements générées sur une période, dernière génération et biens non encore mis en service",
            ["dotation", "dotations", "amortissement", "amortissements", "plan d amortissement", "depreciation", "amortization", "amortisation", "الإهلاك", "الاهتلاك", "اهتلاك", "مخصصات الإهلاك"], "annee",
            "Dotations aux amortissements de cette année"),

        // ---- Parc automobile
        new("parc_vehicules", "parc", "Parc automobile : véhicules en service, disponibles, en panne, affectés, en pool ou loués ; fiche d'un véhicule (kilométrage, conducteur, échéances)",
            ["vehicule", "vehicules", "parc automobile", "parc auto", "flotte", "voiture", "voitures", "camion", "camions", "immatriculation", "vehicle", "vehicles", "fleet", "cars",
             "car fleet", "السيارات", "سيارة", "المركبات", "مركبة", "الأسطول", "أسطول السيارات"], "aucune",
            "Quels véhicules sont disponibles ?", "vehicule"),
        new("parc_echeances", "parc", "Échéances du parc : assurances, vignettes, visites techniques, fins de location et permis de conduire expirés ou à renouveler",
            ["vignette", "vignettes", "visite technique", "visites techniques", "assurance auto", "assurance des vehicules", "assurances des vehicules", "assurance vehicule",
             "echeances des vehicules", "echeances du parc", "echeance vehicule", "carte grise", "permis de conduire", "permis", "fin de location", "~assurance", "~assurances",
             "vehicle insurance", "car insurance", "road tax", "technical inspection", "driving licence", "driving license", "تأمين السيارات", "تأمين السيارة", "الفحص الفني",
             "رخصة السياقة", "رخصة القيادة", "معلوم الجولان"], "aucune",
            "Quelles assurances et vignettes sont à renouveler ?", "vehicule"),
        new("parc_carburant", "parc", "Carburant des véhicules sur une période : pleins, litres, montant, consommation moyenne et anomalies",
            ["carburant", "gasoil", "gazole", "essence", "plein", "pleins", "consommation de carburant", "consommation", "fuel", "fuel consumption", "refuel", "refuelling",
             "diesel", "الوقود", "المحروقات", "استهلاك الوقود", "البنزين", "المازوت"], "mois",
            "Consommation de carburant de ce mois", "vehicule"),
        new("parc_couts", "parc", "Coût de possession des véhicules : carburant, entretien, assurances, taxes, loyers, sinistres, amortissement et coût au km",
            ["cout du parc", "couts du parc", "cout des vehicules", "couts des vehicules", "cout de possession", "cout au km", "cout par vehicule", "cout du vehicule", "tco",
             "cout du parc automobile", "cout du parc auto", "cout au km des vehicules", "fleet cost", "fleet costs", "cost per km", "vehicle costs", "vehicle cost", "total cost of ownership", "تكلفة الأسطول", "تكلفة السيارات", "تكلفة الكيلومتر"], "annee",
            "Coût du parc automobile cette année", "vehicule"),
        new("parc_sinistres", "parc", "Sinistres des véhicules : en cours, accidents de la période, dégâts, indemnités et responsabilités",
            ["sinistre", "sinistres", "accident", "accidents", "constat", "accrochage", "accident de voiture", "indemnite d assurance", "claims", "insurance claim", "car accident",
             "accident report", "حادث", "حوادث", "الحوادث", "حوادث السيارات", "مطالبات التأمين"], "annee",
            "Quels sinistres sont en cours ?", "vehicule"),
        new("parc_reservations", "parc", "Réservations de véhicules : demandes à traiter, réservations du jour, véhicules sortis et retours en retard",
            ["reservation de vehicule", "reservations de vehicules", "reservation", "reservations", "demande de vehicule", "demandes de vehicules", "vehicule de pool",
             "vehicules de pool", "booking", "bookings", "vehicle booking", "car booking", "حجز سيارة", "حجوزات السيارات", "حجز", "الحجوزات"], "aucune",
            "Quelles demandes de véhicules sont à traiter ?"),

        // ---- Listes et comptages (« ~ » : mot générique de poids 1)
        new("liste_clients", "tiers", "Clients : nombre, nouveaux clients du mois, liste",
            ["how many customers", "عملائنا", "عدد العملاء", "liste des clients", "nombre de clients", "nouveaux clients", "nos clients", "mes clients", "~clients", "customers", "العملاء", "الزبائن"], "aucune",
            "Combien de clients avons-nous ?"),
        new("liste_fournisseurs", "tiers", "Fournisseurs : nombre et liste",
            ["liste des fournisseurs", "nombre de fournisseurs", "nos fournisseurs", "~fournisseurs", "suppliers", "vendors", "الموردين", "الموردون"], "aucune",
            "Liste des fournisseurs"),
        new("liste_articles", "articles", "Articles : nombre d'articles actifs, derniers créés, recherche par nom",
            ["liste des articles", "nombre d articles", "catalogue", "~articles", "~produits", "products", "items", "المنتجات", "الأصناف"], "aucune",
            "Combien d'articles sont actifs ?"),
        new("liste_employes", "rh", "Liste des employés actifs (matricule, service, fonction, embauche)",
            ["list of employees", "employee list", "employees list", "قائمة الموظفين", "liste des employes", "liste du personnel", "nos employes", "~employes", "employee list", "قائمة الموظفين"], "aucune",
            "Liste des employés"),
        new("paiements_fournisseurs", "paiements-fournisseurs", "Paiements aux fournisseurs d'une période, par mode",
            ["supplier payments", "مدفوعات الموردين", "paiement fournisseur", "paiements fournisseurs", "decaissement", "reglement fournisseur", "paye aux fournisseurs", "supplier payments", "المدفوعات للموردين"], "mois",
            "Paiements fournisseurs du mois"),
        new("receptions", "receptions", "Réceptions fournisseurs d'une période et réceptions non facturées",
            ["receipts not invoiced", "goods receipts", "goods receipt", "الاستلامات", "reception", "bon de reception", "receptions a facturer", "livraison fournisseur", "goods received", "الاستلام"], "mois",
            "Réceptions non facturées"),
        new("mouvements_stock", "stock", "Mouvements de stock (entrées, sorties) d'une période par type",
            ["stock movements", "حركات المخزون", "mouvement", "entree de stock", "sortie de stock", "entrees en stock", "sorties de stock", "stock movements", "حركة المخزون"], "semaine",
            "Mouvements de stock cette semaine"),
        new("lots_expiration", "stock", "Lots qui expirent dans les 60 jours ou sont périmés",
            ["lots expire", "expiring lots", "الدفعات", "الصلاحية", "expir", "perime", "peremption", "date limite", "dlc", "expiry", "expired", "انتهاء الصلاحية"], "aucune",
            "Quels lots expirent bientôt ?"),
        new("traites", "reglements", "Traites et effets en circulation et à échéance",
            ["bills due", "bills of exchange", "bill of exchange", "الكمبيالات", "كمبيالة", "traite", "effet", "lettre de change", "kambiala", "bill of exchange", "كمبيالة", "الكمبيالات"], "aucune",
            "Traites à échéance ce mois"),
        new("contrats_commerciaux", "contrats", "Contrats clients et fournisseurs : en vigueur, échéances et préavis à venir, expirés, en attente d'approbation",
            ["contrats clients arrivent a echeance", "contrats clients", "contrats fournisseurs", "contrats commerciaux", "contrats en vigueur", "contrat client", "contrat fournisseur", "preavis", "tacite reconduction",
             "avenant", "avenants", "customer contracts are ending", "customer contracts ending", "supplier contracts ending", "customer contracts", "supplier contracts", "commercial contracts", "contracts in force", "notice period", "العقود التجارية",
             "عقود العملاء", "عقود الموردين", "العقود السارية"], "aucune",
            "Quels contrats clients arrivent à échéance ?"),
        new("contrats_echeance", "rh", "Contrats de travail arrivant à échéance et fins de période d'essai",
            ["contrats arrivent a echeance", "contrats de travail", "contrat de travail", "contracts are ending", "contracts ending soon", "contracts ending", "contracts expiring", "contract end", "العقود التي تنتهي", "العقود المنتهية", "fin de contrat", "contrat qui expire", "contrats qui expirent", "periode d essai", "renouvellement", "contract end", "انتهاء العقد"], "aucune",
            "Quels contrats arrivent à échéance ?"),
        new("resume", "tableau-de-bord", "Synthèse : CA du mois et de l'année, encours clients, échus, dettes, devis, commandes",
            ["resume", "synthese", "tableau de bord", "situation generale", "comment va", "bilan", "indicateurs", "kpi", "overview", "summary", "dashboard", "ملخص", "لوحة القيادة"], "aucune",
            "Résumé de l'activité"),
        new("releve_tiers", "tiers", "Relevé (compte courant) d'un client ou fournisseur : solde, échu, factures, règlements et impayés",
            ["releve", "releve du client", "releve client", "releve du fournisseur", "releve fournisseur", "releve de compte", "compte courant du client", "compte courant client", "compte courant du fournisseur", "compte courant fournisseur", "compte client", "compte du client",
             "compte fournisseur", "compte du fournisseur", "solde client", "solde du client", "solde fournisseur", "solde du fournisseur", "extrait de compte",
             "situation du compte", "statement of account", "customer statement", "كشف حساب", "حساب العميل", "رصيد العميل"], "aucune",
            "Relevé du compte courant du client …", "tiers"),
        new("previsions_tresorerie", "banque", "Prévision de trésorerie à 30 jours : disponible + à encaisser − à payer",
            ["توقع الخزينة", "الخزينة التقديرية", "prevision", "previsionnel", "previsionnelle", "prevision de tresorerie", "previsions de tresorerie", "tresorerie previsionnelle", "plan de tresorerie", "tresorerie a venir", "cash flow", "cashflow", "forecast", "توقعات", "التدفق النقدي"], "aucune",
            "Prévision de trésorerie à 30 jours"),
        new("tva_periode", "factures", "Taxe générale sur les ventes de la période : collectée, déductible, à payer ou crédit",
            ["vat payable", "vat is payable", "vat to pay", "gst payable", "sales tax payable", "الضريبة", "ضريبة المبيعات", "tva", "taxe sur les ventes", "taxe generale", "gst a payer", "tva a payer", "tva du mois", "tva collectee", "tva deductible", "credit de tva", "taxe sur la valeur", "taxe a payer", "vat", "gst", "sales tax", "timbre fiscal", "droit de timbre", "ضريبة القيمة المضافة", "الضريبة", "ضريبة المبيعات"], "mois",
            "Combien de taxe sur les ventes à payer ce mois ?"),
        new("cheques_impayes", "bordereaux-cheques", "Chèques et traites revenus impayés à recouvrer",
            ["revenus impayes", "cheques revenus", "الشيكات التي عادت", "عادت غير مدفوعة", "الشيكات", "bounced cheques", "bounced", "cheque impaye", "cheques impayes", "cheque rejete", "cheques rejetes", "cheque sans provision", "cheques sans provision", "impaye bancaire", "rejet bancaire",
             "bounced", "returned cheque", "شيك بدون رصيد", "شيكات مرتجعة"], "aucune",
            "Quels chèques sont revenus impayés ?"),
        new("comparaison_ca", "factures", "Évolution du chiffre d'affaires : période précédente et même période l'an dernier",
            ["تطور رقم المعاملات", "revenue trend", "evolution", "comparaison", "comparer", "compare", "progression", "par rapport", "versus", "vs ", "croissance", "tendance", "growth", "trend", "مقارنة", "تطور", "نمو"], "mois",
            "Évolution du CA par rapport au mois dernier"),
        new("echeances_clients", "factures", "Factures clients arrivant à échéance dans les 30 jours (encaissements attendus)",
            ["falling due", "due soon", "upcoming due", "تستحق قريبا", "تستحق", "echeances clients", "echeance client", "a encaisser", "encaissements prevus", "encaissements a venir", "factures a echeance", "arrivent a echeance", "a venir",
             "due soon", "upcoming", "الاستحقاقات", "مستحقة قريبا"], "aucune",
            "Quelles factures arrivent à échéance ?"),
        new("alertes", "tableau-de-bord", "Points d'attention du jour : échus, ruptures, lots, impayés, devis à relancer, commandes en retard",
            ["points of attention", "alerts", "نقاط الانتباه", "تنبيهات", "alerte", "points d attention", "point d attention", "a surveiller", "urgent", "a faire", "priorite", "que dois je", "quoi de neuf", "quoi faire",
             "problemes", "risques", "anomalies", "alerts", "to do", "todo", "what s new", "تنبيه", "تنبيهات", "ماذا أفعل"], "aucune",
            "Quels sont les points d'attention aujourd'hui ?"),
        new("resultat_comptable", "comptabilite", "Résultat comptable (produits − charges) d'après la comptabilité générale",
            ["accounting result", "profit and loss", "النتيجة المحاسبية", "resultat comptable", "resultat net", "benefice net", "compte de resultat", "etat de resultat", "perte", "net income", "profit and loss", "p&l",
             "النتيجة الصافية", "قائمة الدخل"], "annee",
            "Quel est le résultat comptable de l'année ?"),

        // ---- Modules complémentaires : commandes clients, livraisons, inventaires, transferts, retenues, ordres de paiement
        new("commandes_clients", "commandes-clients", "Commandes clients en cours : à livrer, livrées en partie, livrées à facturer",
            ["commande client", "commandes client", "commandes clients", "bon de commande client", "bons de commande client", "commandes a livrer", "commandes en cours", "customer orders", "sales orders",
             "طلبيات العملاء", "طلبات العملاء"], "aucune",
            "Quelles commandes clients sont à livrer ?", "tiers"),
        new("livraisons", "livraisons", "Bons de livraison de la période et bons livrés non encore facturés",
            ["bon de livraison", "bons de livraison", "livraisons", "livraisons non facturees", "bl non factures", "delivery notes", "deliveries", "وصولات التسليم", "وصل تسليم"], "mois",
            "Quels bons de livraison ne sont pas encore facturés ?", "tiers"),
        new("inventaires", "inventaires", "Inventaires en comptage et écarts valorisés des inventaires validés",
            ["inventaires", "inventaire en cours", "ecart d inventaire", "ecarts d inventaire", "ecarts inventaire", "comptage", "stock count", "stocktaking", "physical inventory", "الجرد"], "annee",
            "Quels inventaires sont en cours ?"),
        new("demandes_transfert", "demandes-transfert", "Demandes de transfert entre dépôts à accepter ou à transférer",
            ["demande de transfert", "demandes de transfert", "transfert entre depots", "transferts a traiter", "transfer requests", "stock transfer requests", "طلبات التحويل"], "aucune",
            "Quelles demandes de transfert sont à traiter ?"),
        new("retenues_source", "tej", "Retenues à la source de la période : montant retenu, certificats, déclarations TEJ en attente",
            ["retenue a la source", "retenues a la source", "certificat de retenue", "certificats de retenue", "tej", "withholding tax", "withholding", "الخصم من المورد", "الخصم على المورد", "الاقتطاع من المورد"], "mois",
            "Total des retenues à la source de ce mois ?"),
        new("ordres_paiement", "ordres-paiement", "Ordres de paiement à payer (avances, prêts, salaires, demandes) et payés sur la période",
            ["ordre de paiement", "ordres de paiement", "ordres a payer", "payment orders", "أوامر الدفع", "أمر دفع"], "mois",
            "Quels ordres de paiement sont à payer ?"),
        // ---- Comptabilité générale
        new("compta_a_valider", "comptabilite", "Comptabilité : pièces à comptabiliser et écritures en brouillard à valider",
            ["a comptabiliser", "pieces a comptabiliser", "ecritures en brouillard", "brouillard", "brouillards", "ecritures a valider", "draft entries", "entries to post", "to post",
             "القيود المسودة", "قيود للمصادقة", "قيود غير مرحلة"], "annee",
            "Combien d'écritures sont en brouillard ?"),
        new("balance_comptable", "comptabilite", "Balance générale par classe de comptes : débit, crédit, solde, équilibre",
            ["balance comptable", "balance generale", "balance des comptes", "trial balance", "ميزان المراجعة"], "annee",
            "Balance générale de cette année"),
        new("solde_compte", "comptabilite", "Solde et mouvements d'un compte comptable (numéro ou libellé), grand livre",
            ["grand livre", "compte comptable", "solde du compte comptable", "general ledger", "ledger", "دفتر الأستاذ"], "annee",
            "Solde du compte comptable 512"),
        new("comptes_auxiliaires", "comptabilite", "Comptes auxiliaires de tiers non soldés : soldes débiteurs et créditeurs",
            ["comptes auxiliaires", "compte auxiliaire", "balance auxiliaire", "auxiliaires non soldes", "subsidiary accounts", "sub ledger", "subledger", "الحسابات الفرعية", "الحسابات المساعدة"], "annee",
            "Quels comptes auxiliaires ne sont pas soldés ?"),
        // ---- BTP et référentiels
        new("situations_btp", "btp", "Situations de travaux validées sur la période et situations restant à facturer",
            ["situation de travaux", "situations de travaux", "situations a facturer", "decompte", "decomptes", "progress billing", "progress claims", "مستخلصات", "المستخلصات"], "annee",
            "Quelles situations de travaux sont à facturer ?"),
        new("tiers_bloques", "tiers", "Tiers bloqués (aucune nouvelle pièce) et tiers inactifs",
            ["bloque", "sont bloques", "clients sont inactifs", "fournisseurs sont inactifs", "tiers sont inactifs", "tiers bloque", "tiers bloques", "clients bloques", "fournisseurs bloques", "tiers inactifs", "clients inactifs", "fournisseurs inactifs", "blocked customers", "blocked suppliers", "blocked", "are blocked",
             "العملاء المحظورون", "الموردون المحظورون"], "aucune",
            "Quels clients sont bloqués ?"),
        new("articles_inactifs", "articles", "Articles et prestations inactifs, avec le stock restant",
            ["inactif", "sont inactifs", "articles sont inactifs", "produits sont inactifs", "articles inactifs", "produits inactifs", "prestations inactives", "articles desactives", "inactive items", "inactive products", "are inactive", "الأصناف غير النشطة", "المنتجات غير النشطة"], "aucune",
            "Quels articles sont inactifs ?"),

        // ---- Conversation : réponses locales, sans données ni IA
        new("salutation", "", "Salutation", ["bonjour", "bonsoir", "salut", "hello", "hi ", "hey ", "salam", "marhaba", "مرحبا", "السلام عليكم", "أهلا", "صباح الخير"], "aucune", "Bonjour"),
        new("merci", "", "Remerciement", ["merci", "thanks", "thank you", "parfait", "شكرا"], "aucune", "Merci"),
        new("ca_va", "", "Prise de nouvelles", ["ca va", "comment vas tu", "comment allez vous", "how are you", "كيف حالك", "لاباس"], "aucune", "Ça va ?"),
        new("qui_es_tu", "", "Présentation de l'assistant", ["qui es tu", "tu es qui", "c est quoi", "qui etes vous", "presente toi", "who are you", "من أنت"], "aucune", "Qui es-tu ?"),
        new("au_revoir", "", "Au revoir", ["au revoir", "a bientot", "bonne journee", "bonne soiree", "bye", "goodbye", "see you", "مع السلامة", "إلى اللقاء"], "aucune", "Au revoir"),
        new("date_heure", "", "Date et heure", ["quelle date", "quel jour sommes", "on est quel jour", "quelle heure", "date du jour", "what day", "what time", "ما هو التاريخ", "كم الساعة"], "aucune", "Quelle date sommes-nous ?"),
        new("aide", "", "Ce que l'assistant sait faire",
            ["aide", "help", "que peux tu", "que sais tu", "tu peux faire", "quelles questions", "comment ca marche", "exemples", "مساعدة", "ماذا يمكنك"], "aucune",
            "Que peux-tu faire ?"),
    ];

    static readonly string[] MotsVides =
    [
        "le", "la", "les", "de", "du", "des", "un", "une", "et", "ou", "a", "au", "aux", "en", "pour", "sur", "par", "avec", "est", "sont", "quel", "quelle",
        "quels", "quelles", "combien", "qui", "que", "quoi", "on", "nous", "mon", "ma", "mes", "notre", "nos", "donne", "moi", "montre", "affiche", "liste",
        "situation", "etat", "fiche", "client", "clients", "equipement", "equipements", "machine", "machines", "fournisseur", "fournisseurs", "article", "articles", "produit", "produits", "stock", "chantier",
        "the", "of", "for", "what", "is", "are", "show", "me", "list", "how", "much", "many", "customer", "supplier", "item", "product", "de l", "d", "l", "s",
        "ce", "cet", "cette", "courant", "compte", "solde", "releve", "mois", "semaine", "annee", "jour", "aujourd", "hui", "hier", "dernier", "derniere", "en cours", "actuel", "?", "quelle est",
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
        var m = Regex.Match(n, @" (?:client|fournisseur|article|produit|employe|salarie|chantier|equipement|machine|customer|supplier|item|product|equipment|tiers|stock de|stock du|banque|caisse|vehicule|voiture|immatriculation|immobilisation|vehicle|compte comptable|grand livre|ledger|العميل|المورد|زبون|المعدة|الآلة|السيارة|دفتر الأستاذ) (.+)$");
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
    public static bool Conversation(string? outil) => outil is "salutation" or "merci" or "aide" or "ca_va" or "qui_es_tu" or "au_revoir" or "date_heure";

    /// <summary>Questions de suite proposées après une réponse : outils voisins (les non autorisés sont écartés par le service).</summary>
    public static readonly Dictionary<string, string[]> Suites = new()
    {
        ["tresorerie"] = ["compte_courant", "etat_caisse", "previsions_tresorerie"],
        ["compte_courant"] = ["etat_caisse", "previsions_tresorerie", "cheques_impayes"],
        ["etat_caisse"] = ["compte_courant", "encaissements", "pos_ventes"],
        ["previsions_tresorerie"] = ["impayes_clients", "dettes_fournisseurs", "echeances_clients"],
        ["ventes_ca"] = ["comparaison_ca", "top_articles", "marges"],
        ["comparaison_ca"] = ["ventes_ca", "top_articles", "liste_clients"],
        ["factures_liste"] = ["impayes_clients", "ventes_ca", "tva_periode"],
        ["impayes_clients"] = ["echeances_clients", "cheques_impayes", "encaissements"],
        ["echeances_clients"] = ["impayes_clients", "previsions_tresorerie"],
        ["cheques_impayes"] = ["impayes_clients", "compte_courant"],
        ["tiers_fiche"] = ["releve_tiers", "impayes_clients"],
        ["releve_tiers"] = ["tiers_fiche", "impayes_clients", "cheques_impayes"],
        ["dettes_fournisseurs"] = ["paiements_fournisseurs", "previsions_tresorerie", "achats"],
        ["achats"] = ["dettes_fournisseurs", "commandes_fournisseurs"],
        ["tva_periode"] = ["ventes_ca", "achats", "resultat_comptable"],
        ["marges"] = ["top_articles", "resultat_comptable"],
        ["resultat_comptable"] = ["marges", "tva_periode", "comparaison_ca"],
        ["stock_alertes"] = ["commandes_fournisseurs", "lots_expiration", "valeur_stock"],
        ["valeur_stock"] = ["stock_alertes", "mouvements_stock"],
        ["encaissements"] = ["impayes_clients", "etat_caisse", "compte_courant"],
        ["resume"] = ["alertes", "comparaison_ca", "previsions_tresorerie"],
        ["alertes"] = ["impayes_clients", "stock_alertes", "cheques_impayes"],
        ["paie_masse"] = ["rh_effectif", "rh_absences"],
        ["gmao_demandes"] = ["gmao_ordres", "gmao_alarmes", "gmao_equipements"],
        ["gmao_ordres"] = ["gmao_demandes", "gmao_preventif", "gmao_indicateurs"],
        ["gmao_preventif"] = ["gmao_ordres", "gmao_equipements"],
        ["gmao_equipements"] = ["gmao_indicateurs", "gmao_ordres", "gmao_alarmes"],
        ["gmao_indicateurs"] = ["gmao_equipements", "gmao_preventif"],
        ["gmao_alarmes"] = ["gmao_demandes", "gmao_equipements"],
        ["immo_registre"] = ["immo_dotations"],
        ["immo_dotations"] = ["immo_registre"],
        ["parc_vehicules"] = ["parc_echeances", "parc_carburant", "parc_couts"],
        ["parc_echeances"] = ["parc_vehicules", "parc_sinistres"],
        ["parc_carburant"] = ["parc_couts", "parc_vehicules"],
        ["parc_couts"] = ["parc_carburant", "parc_sinistres"],
        ["parc_sinistres"] = ["parc_couts", "parc_echeances"],
        ["parc_reservations"] = ["parc_vehicules"],
        ["commandes_clients"] = ["livraisons", "devis_ouverts", "stock_alertes"],
        ["livraisons"] = ["commandes_clients", "factures_liste"],
        ["inventaires"] = ["valeur_stock", "mouvements_stock"],
        ["demandes_transfert"] = ["stock_alertes", "mouvements_stock"],
        ["retenues_source"] = ["paiements_fournisseurs", "dettes_fournisseurs"],
        ["ordres_paiement"] = ["tresorerie", "etat_caisse"],
        ["compta_a_valider"] = ["balance_comptable", "resultat_comptable"],
        ["balance_comptable"] = ["resultat_comptable", "comptes_auxiliaires", "compta_a_valider"],
        ["solde_compte"] = ["balance_comptable", "comptes_auxiliaires"],
        ["comptes_auxiliaires"] = ["impayes_clients", "dettes_fournisseurs", "balance_comptable"],
        ["situations_btp"] = ["btp_chantiers", "impayes_clients"],
        ["tiers_bloques"] = ["impayes_clients", "liste_clients"],
        ["articles_inactifs"] = ["liste_articles", "valeur_stock"],
    };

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
        // (sauf si la formule de politesse l'emporte nettement : « ça va ? » n'est pas le chiffre d'affaires)
        if (candidats.Any(c => c.i.Module != "") && candidats.Any(c => c.i.Module == ""))
        {
            var data = candidats.Where(c => c.i.Module != "").Max(c => c.Score);
            var conv = candidats.Where(c => c.i.Module == "").Max(c => c.Score);
            candidats.RemoveAll(c => data >= conv ? c.i.Module == "" : c.i.Module != "");
        }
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

    /// <summary>Description courte d'un outil (avant « : » ou la parenthèse), pour la liste envoyée à l'IA.</summary>
    public static string DescriptionCourte(string description)
    {
        var d = description;
        var i = d.IndexOf(" : ", StringComparison.Ordinal);
        if (i > 0) d = d[..i];
        i = d.IndexOf(" (", StringComparison.Ordinal);
        if (i > 0) d = d[..i];
        return d.Length <= 90 ? d : d[..89] + "…";
    }

    /// <summary>
    /// Outils proposés à l'IA, pour économiser les jetons : si l'analyse locale a trouvé plusieurs pistes sans pouvoir trancher,
    /// seulement ces pistes (12 au plus, description complète) ; sinon tous les outils autorisés, avec leur description courte.
    /// </summary>
    public static List<IntentionAssistant> OutilsPourIa(string question, IReadOnlyList<IntentionAssistant> autorises, int max = 12)
    {
        var n = Normaliser(question);
        var pistes = autorises.Where(i => i.Module != "").Select(i => (i, Score: i.MotsCles.Where(k => Trouve(n, k))
            .Sum(k => k.StartsWith('~') ? 1 : Math.Max(k.EndsWith(' ') ? 4 : 2, k.Trim().Length)))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Take(max).Select(x => x.i).ToList();
        if (pistes.Count >= 2) return pistes;
        return autorises.Where(i => i.Module != "").Select(i => i with { Description = DescriptionCourte(i.Description) }).ToList();
    }
}
