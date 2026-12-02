using Erp.Core.Domain;

namespace Erp.Core.Services;

public record CompteType(string Code, string Libelle, NatureCompte Nature, string Rubrique, bool Lettrable = false, string? Arabe = null)
{
    /// <summary>Compte de regroupement (classe ou compte à 1 ou 2 chiffres).</summary>
    /// <summary>Compte de regroupement (classe) : non imputable directement.</summary>
    public bool Titre => Code.Length == 1;
}

/// <summary>
/// Plans comptables livrés : Tunisie — système comptable des entreprises (loi 96-112), nomenclature de la norme générale NC 01 ;
/// Jordanie — plan usuel conforme aux IFRS (obligatoires en Jordanie, sans plan imposé), libellés arabes.
/// Les rubriques suivent les modèles d'états financiers : bilan et état de résultat (NC 01) ou état de la situation financière
/// et état du résultat (IAS 1).
/// </summary>
public static class PlansComptables
{
    const NatureCompte A = NatureCompte.Actif, P = NatureCompte.Passif, K = NatureCompte.CapitauxPropres, C = NatureCompte.Charge, R = NatureCompte.Produit;

    // Rubriques NC 01
    const string CP = "Capitaux propres", PNC = "Passifs non courants", PC_F = "Passifs courants — Fournisseurs et comptes rattachés",
        PC_A = "Passifs courants — Autres passifs courants", PC_B = "Passifs courants — Concours bancaires et autres passifs financiers",
        ANC_I = "Actifs non courants — Immobilisations incorporelles", ANC_C = "Actifs non courants — Immobilisations corporelles",
        ANC_F = "Actifs non courants — Immobilisations financières", ANC_A = "Actifs non courants — Autres actifs non courants",
        AC_S = "Actifs courants — Stocks", AC_C = "Actifs courants — Clients et comptes rattachés", AC_A = "Actifs courants — Autres actifs courants",
        AC_P = "Actifs courants — Placements et autres actifs financiers", AC_L = "Actifs courants — Liquidités et équivalents de liquidités",
        R_REV = "1. Produits d'exploitation — Revenus", R_APE = "1. Produits d'exploitation — Autres produits d'exploitation",
        R_PI = "1. Produits d'exploitation — Production immobilisée", R_VS = "2. Charges d'exploitation — Variation des stocks",
        R_AM = "2. Charges d'exploitation — Achats de marchandises consommés", R_AA = "2. Charges d'exploitation — Achats d'approvisionnements consommés",
        R_PE = "2. Charges d'exploitation — Charges de personnel", R_DA = "2. Charges d'exploitation — Dotations aux amortissements et aux provisions",
        R_ACE = "2. Charges d'exploitation — Autres charges d'exploitation", R_CF = "3. Charges financières nettes", R_PP = "4. Produits des placements",
        R_AG = "5. Autres gains ordinaires", R_AP = "6. Autres pertes ordinaires", R_IS = "7. Impôt sur les bénéfices", R_EX = "8. Éléments extraordinaires";

    public static readonly CompteType[] Tunisie =
    [
        new("1", "Capitaux propres et passifs non courants", K, CP),
        new("10", "Capital", K, CP), new("101", "Capital social", K, CP), new("1013", "Capital souscrit - appelé, versé", K, CP),
        new("11", "Réserves et primes liées au capital", K, CP), new("111", "Réserve légale", K, CP), new("112", "Réserves statutaires", K, CP),
        new("117", "Primes liées au capital", K, CP), new("118", "Autres réserves", K, CP),
        new("12", "Résultats reportés", K, CP), new("121", "Résultats reportés", K, CP), new("128", "Modifications comptables affectant les résultats reportés", K, CP),
        new("13", "Résultat de l'exercice", K, CP), new("131", "Résultat bénéficiaire", K, CP), new("135", "Résultat déficitaire", K, CP),
        new("14", "Autres capitaux propres", K, CP), new("141", "Subventions d'investissement", K, CP),
        new("15", "Provisions pour risques et charges", P, PNC), new("151", "Provisions pour risques", P, PNC), new("155", "Provisions pour charges", P, PNC),
        new("16", "Emprunts et dettes assimilées", P, PNC), new("163", "Emprunts auprès des établissements financiers", P, PNC), new("168", "Autres emprunts et dettes", P, PNC),
        new("2", "Actifs non courants", A, ANC_C),
        new("21", "Immobilisations incorporelles", A, ANC_I), new("212", "Concessions de marques, brevets, licences", A, ANC_I),
        new("213", "Logiciels", A, ANC_I), new("214", "Fonds commercial", A, ANC_I),
        new("22", "Immobilisations corporelles", A, ANC_C), new("221", "Terrains", A, ANC_C), new("222", "Constructions", A, ANC_C),
        new("223", "Installations techniques, matériel et outillage industriels", A, ANC_C), new("224", "Matériel de transport", A, ANC_C),
        new("228", "Autres immobilisations corporelles (mobilier, matériel de bureau et informatique)", A, ANC_C),
        new("23", "Immobilisations en cours", A, ANC_C), new("232", "Immobilisations corporelles en cours", A, ANC_C),
        new("25", "Participations et créances liées à des participations", A, ANC_F), new("26", "Autres immobilisations financières", A, ANC_F),
        new("265", "Dépôts et cautionnements versés", A, ANC_F), new("27", "Autres actifs non courants", A, ANC_A),
        new("28", "Amortissements des immobilisations", A, ANC_C), new("281", "Amortissements des immobilisations incorporelles", A, ANC_I),
        new("282", "Amortissements des immobilisations corporelles", A, ANC_C), new("29", "Provisions pour dépréciation des immobilisations", A, ANC_F),
        new("3", "Stocks et en-cours", A, AC_S), new("31", "Matières premières et fournitures liées", A, AC_S), new("32", "Autres approvisionnements", A, AC_S),
        new("33", "En-cours de production de biens", A, AC_S), new("35", "Stocks de produits", A, AC_S), new("37", "Stocks de marchandises", A, AC_S),
        new("39", "Provisions pour dépréciation des stocks", A, AC_S),
        new("4", "Comptes de tiers", P, PC_A),
        new("40", "Fournisseurs et comptes rattachés", P, PC_F), new("401", "Fournisseurs d'exploitation", P, PC_F, true),
        new("403", "Fournisseurs d'exploitation - effets à payer", P, PC_F, true), new("404", "Fournisseurs d'immobilisations", P, PC_F, true),
        new("408", "Fournisseurs - factures non parvenues", P, PC_F), new("409", "Fournisseurs débiteurs (avances et acomptes)", A, AC_A),
        new("41", "Clients et comptes rattachés", A, AC_C), new("411", "Clients", A, AC_C, true), new("413", "Clients - effets à recevoir", A, AC_C, true),
        new("416", "Clients douteux ou litigieux", A, AC_C, true), new("418", "Clients - produits non encore facturés", A, AC_C),
        new("419", "Clients créditeurs (avances et acomptes reçus)", P, PC_A),
        new("42", "Personnel et comptes rattachés", P, PC_A), new("421", "Personnel - avances et acomptes", A, AC_A),
        new("425", "Personnel - rémunérations dues", P, PC_A), new("428", "Personnel - charges à payer", P, PC_A),
        new("43", "État et collectivités publiques", P, PC_A),
        new("432", "État, impôts et taxes retenus à la source", P, PC_A), new("434", "État, impôts sur les bénéfices", P, PC_A),
        new("4341", "Retenues à la source subies", A, AC_A), new("4342", "Acomptes provisionnels", A, AC_A), new("4343", "Impôt sur les bénéfices à liquider", P, PC_A),
        new("436", "État, taxes sur le chiffre d'affaires", P, PC_A), new("43651", "TVA à payer", P, PC_A),
        new("4366", "Taxes sur le chiffre d'affaires déductibles", A, AC_A), new("43662", "TVA sur immobilisations", A, AC_A),
        new("43666", "TVA sur autres biens et services", A, AC_A), new("43667", "Crédit de TVA à reporter", A, AC_A),
        new("43671", "TVA collectée", P, PC_A), new("43678", "Autres taxes sur le chiffre d'affaires collectées (FODEC…)", P, PC_A),
        new("437", "Autres impôts, taxes et versements assimilés (timbre, TFP, FOPROLOS)", P, PC_A),
        new("44", "Sociétés du groupe et associés", P, PC_A), new("442", "Associés - comptes courants", P, PC_A),
        new("45", "Débiteurs divers et créditeurs divers", P, PC_A), new("453", "Sécurité sociale et autres organismes sociaux", P, PC_A),
        new("45311", "CNSS", P, PC_A), new("46", "Comptes transitoires ou d'attente", A, AC_A), new("47", "Comptes de régularisation", A, AC_A),
        new("471", "Charges constatées d'avance", A, AC_A), new("472", "Produits constatés d'avance", P, PC_A),
        new("49", "Provisions pour dépréciation des comptes de tiers", A, AC_C),
        new("5", "Comptes financiers", A, AC_L),
        new("50", "Emprunts et autres dettes financières courants", P, PC_B), new("505", "Échéances à moins d'un an sur emprunts non courants", P, PC_B),
        new("506", "Concours bancaires courants", P, PC_B), new("52", "Placements courants", A, AC_P),
        new("53", "Banques, établissements financiers et assimilés", A, AC_L), new("531", "Valeurs à l'encaissement", A, AC_L),
        new("532", "Banques", A, AC_L), new("5321", "Banques - comptes en dinars", A, AC_L), new("5324", "Banques - comptes en devises", A, AC_L),
        new("534", "CCP", A, AC_L), new("54", "Caisse", A, AC_L), new("5411", "Caisse en dinars", A, AC_L), new("58", "Virements internes", A, AC_L),
        new("6", "Comptes de charges", C, R_ACE),
        new("60", "Achats", C, R_AA), new("601", "Achats stockés - matières premières et fournitures liées", C, R_AA),
        new("602", "Achats stockés - autres approvisionnements", C, R_AA), new("604", "Achats d'études et de prestations de services", C, R_AA),
        new("605", "Achats de matériel, équipements et travaux", C, R_AA), new("606", "Achats non stockés de matières et fournitures", C, R_AA),
        new("607", "Achats de marchandises", C, R_AM), new("609", "Rabais, remises et ristournes obtenus sur achats", C, R_AA),
        new("61", "Services extérieurs", C, R_ACE), new("611", "Sous-traitance générale", C, R_ACE), new("613", "Locations", C, R_ACE),
        new("614", "Charges locatives et de copropriété", C, R_ACE), new("615", "Entretien et réparations", C, R_ACE), new("616", "Primes d'assurances", C, R_ACE),
        new("62", "Autres services extérieurs", C, R_ACE), new("622", "Rémunérations d'intermédiaires et honoraires", C, R_ACE),
        new("623", "Publicité, publications, relations publiques", C, R_ACE), new("624", "Transports de biens et transports collectifs du personnel", C, R_ACE),
        new("625", "Déplacements, missions et réceptions", C, R_ACE), new("626", "Frais postaux et de télécommunications", C, R_ACE),
        new("627", "Services bancaires et assimilés", C, R_ACE),
        new("63", "Charges diverses ordinaires", C, R_AP), new("634", "Pertes sur créances irrécouvrables", C, R_AP),
        new("64", "Charges de personnel", C, R_PE), new("640", "Salaires et compléments de salaires", C, R_PE),
        new("645", "Rémunérations des administrateurs, gérants et associés", C, R_PE), new("647", "Charges sociales légales", C, R_PE),
        new("649", "Autres charges de personnel et autres charges sociales", C, R_PE),
        new("65", "Charges financières", C, R_CF), new("651", "Charges d'intérêts", C, R_CF), new("654", "Escomptes accordés", C, R_CF),
        new("655", "Pertes de change", C, R_CF),
        new("66", "Impôts, taxes et versements assimilés", C, R_ACE), new("661", "Impôts, taxes et versements assimilés sur rémunérations (TFP, FOPROLOS)", C, R_ACE),
        new("665", "Autres impôts, taxes et versements assimilés", C, R_ACE), new("6654", "Droits d'enregistrement et de timbre", C, R_ACE),
        new("67", "Pertes extraordinaires", C, R_EX),
        new("68", "Dotations aux amortissements et aux provisions", C, R_DA), new("681", "Dotations aux amortissements et aux provisions - charges ordinaires", C, R_DA),
        new("69", "Impôts sur les bénéfices", C, R_IS), new("691", "Impôts sur les bénéfices calculés sur le résultat des activités ordinaires", C, R_IS),
        new("7", "Comptes de produits", R, R_REV),
        new("70", "Ventes de produits fabriqués, prestations de services, marchandises", R, R_REV), new("701", "Ventes de produits finis", R, R_REV),
        new("704", "Travaux", R, R_REV), new("705", "Études et prestations de services", R, R_REV), new("706", "Produits des activités annexes", R, R_REV),
        new("707", "Ventes de marchandises", R, R_REV), new("709", "Rabais, remises et ristournes accordés par l'entreprise", R, R_REV),
        new("71", "Production stockée (ou déstockage)", R, R_VS), new("72", "Production immobilisée", R, R_PI),
        new("73", "Produits divers ordinaires", R, R_AG), new("736", "Produits nets sur cessions d'immobilisations", R, R_AG),
        new("74", "Subventions d'exploitation et d'équilibre", R, R_APE),
        new("75", "Produits financiers", R, R_PP), new("755", "Escomptes obtenus", R, R_PP), new("756", "Gains de change", R, R_PP),
        new("77", "Gains extraordinaires", R, R_EX), new("78", "Reprises sur amortissements et provisions", R, R_APE),
    ];

    // Rubriques IAS 1 (Jordanie)
    const string J_PPE = "Actifs non courants — Immobilisations corporelles", J_INT = "Actifs non courants — Immobilisations incorporelles",
        J_ANC = "Actifs non courants — Autres actifs non courants", J_STK = "Actifs courants — Stocks", J_CLI = "Actifs courants — Clients et effets à recevoir",
        J_AAC = "Actifs courants — Autres actifs courants", J_TRE = "Actifs courants — Trésorerie et équivalents", J_KP = "Capitaux propres",
        J_PNC = "Passifs non courants", J_FOU = "Passifs courants — Fournisseurs et effets à payer", J_APC = "Passifs courants — Autres passifs courants",
        J_EMP = "Passifs courants — Emprunts à court terme", J_REV = "1. Chiffre d'affaires", J_COS = "2. Coût des ventes", J_PE = "3. Frais de personnel",
        J_ADM = "4. Charges administratives et générales", J_DOT = "5. Amortissements", J_FIN = "6. Charges financières", J_AUT = "7. Autres produits et charges",
        J_IS = "8. Impôt sur le revenu et contribution nationale";

    public static readonly CompteType[] Jordanie =
    [
        new("1", "Actifs", A, J_ANC, false, "الموجودات"),
        new("11", "Actifs non courants", A, J_PPE, false, "الموجودات غير المتداولة"), new("111", "Immobilisations corporelles", A, J_PPE, false, "الممتلكات والمعدات"),
        new("1111", "Terrains", A, J_PPE, false, "أراضي"), new("1112", "Bâtiments", A, J_PPE, false, "مباني"), new("1113", "Matériel et équipements", A, J_PPE, false, "آلات ومعدات"),
        new("1114", "Véhicules", A, J_PPE, false, "سيارات"), new("1115", "Mobilier et matériel informatique", A, J_PPE, false, "أثاث وأجهزة حاسوب"),
        new("112", "Immobilisations incorporelles", A, J_INT, false, "موجودات غير ملموسة"), new("1121", "Logiciels", A, J_INT, false, "برمجيات"),
        new("119", "Amortissements cumulés", A, J_PPE, false, "مجمع الاستهلاك"), new("113", "Dépôts et garanties versés", A, J_ANC, false, "تأمينات مستردة"),
        new("12", "Actifs courants", A, J_AAC, false, "الموجودات المتداولة"), new("121", "Stocks", A, J_STK, false, "المخزون"),
        new("122", "Clients et effets à recevoir", A, J_CLI, false, "الذمم المدينة"), new("1221", "Clients", A, J_CLI, true, "ذمم العملاء"),
        new("1222", "Chèques en portefeuille (à encaisser)", A, J_CLI, true, "شيكات برسم التحصيل"), new("1229", "Provision pour créances douteuses", A, J_CLI, false, "مخصص ديون مشكوك في تحصيلها"),
        new("123", "Taxe générale sur les ventes - déductible", A, J_AAC, false, "ضريبة المبيعات المدفوعة على المشتريات"),
        new("124", "Retenues à la source subies (ISTD)", A, J_AAC, false, "ضريبة دخل مقتطعة من الغير"), new("125", "Charges payées d'avance", A, J_AAC, false, "مصاريف مدفوعة مقدماً"),
        new("126", "Avances au personnel", A, J_AAC, false, "سلف الموظفين"), new("127", "Avances aux fournisseurs", A, J_AAC, false, "دفعات مقدمة للموردين"),
        new("13", "Trésorerie", A, J_TRE, false, "النقد وما في حكمه"), new("131", "Caisse", A, J_TRE, false, "الصندوق"), new("132", "Banques", A, J_TRE, false, "البنوك"),
        new("2", "Passifs", P, J_APC, false, "المطلوبات"),
        new("21", "Passifs courants", P, J_APC, false, "المطلوبات المتداولة"), new("211", "Fournisseurs", P, J_FOU, true, "ذمم الموردين"),
        new("212", "Chèques postdatés à payer", P, J_FOU, true, "شيكات آجلة الدفع"), new("213", "Taxe générale sur les ventes", P, J_APC, false, "ضريبة المبيعات"),
        new("2132", "Taxe générale sur les ventes - collectée", P, J_APC, false, "ضريبة المبيعات المستحقة"),
        new("2131", "Taxe générale sur les ventes à payer", P, J_APC, false, "أمانات ضريبة المبيعات"), new("214", "Impôt sur le revenu à payer", P, J_APC, false, "مخصص ضريبة الدخل"),
        new("215", "Retenues à la source à reverser (salaires et tiers)", P, J_APC, false, "أمانات ضريبة الدخل"), new("216", "Sécurité sociale à payer (SSC)", P, J_APC, false, "أمانات الضمان الاجتماعي"),
        new("217", "Salaires à payer", P, J_APC, false, "رواتب مستحقة"), new("218", "Charges à payer", P, J_APC, false, "مصاريف مستحقة"),
        new("219", "Clients - avances reçues", P, J_APC, false, "دفعات مقدمة من العملاء"), new("2141", "Contribution nationale à payer", P, J_APC, false, "المساهمة الوطنية"),
        new("22", "Passifs non courants", P, J_PNC, false, "المطلوبات غير المتداولة"), new("221", "Emprunts à long terme", P, J_PNC, false, "قروض طويلة الأجل"),
        new("222", "Provision pour indemnités de fin de service", P, J_PNC, false, "مخصص تعويض نهاية الخدمة"), new("23", "Emprunts à court terme et découverts", P, J_EMP, false, "بنوك دائنة"),
        new("3", "Capitaux propres", K, J_KP, false, "حقوق الملكية"), new("31", "Capital", K, J_KP, false, "رأس المال"),
        new("32", "Réserve légale (10 % du bénéfice)", K, J_KP, false, "احتياطي إجباري"), new("33", "Réserve facultative", K, J_KP, false, "احتياطي اختياري"),
        new("34", "Bénéfices non distribués (pertes)", K, J_KP, false, "أرباح مدورة (خسائر متراكمة)"), new("35", "Résultat de l'exercice", K, J_KP, false, "ربح (خسارة) السنة"),
        new("36", "Compte courant des associés", K, J_KP, false, "جاري الشركاء"),
        new("4", "Produits", R, J_REV, false, "الإيرادات"), new("41", "Ventes", R, J_REV, false, "المبيعات"), new("411", "Ventes de marchandises", R, J_REV, false, "مبيعات بضاعة"),
        new("412", "Prestations de services", R, J_REV, false, "إيرادات خدمات"), new("413", "Retours et remises sur ventes", R, J_REV, false, "مردودات ومسموحات المبيعات"),
        new("42", "Autres produits", R, J_AUT, false, "إيرادات أخرى"), new("421", "Produits financiers", R, J_AUT, false, "إيرادات فوائد"), new("422", "Gains de change", R, J_AUT, false, "أرباح فروقات عملة"),
        new("5", "Charges", C, J_ADM, false, "المصاريف"), new("51", "Coût des ventes", C, J_COS, false, "تكلفة المبيعات"), new("511", "Achats", C, J_COS, false, "المشتريات"),
        new("512", "Retours et remises sur achats", C, J_COS, false, "مردودات ومسموحات المشتريات"), new("513", "Frais d'achat et de dédouanement", C, J_COS, false, "مصاريف شراء وتخليص"),
        new("514", "Achats non stockés et fournitures", C, J_ADM, false, "لوازم ومستهلكات"),
        new("52", "Frais de personnel", C, J_PE, false, "رواتب وأجور"), new("521", "Salaires et traitements", C, J_PE, false, "رواتب وأجور"),
        new("522", "Sécurité sociale - part employeur", C, J_PE, false, "مساهمة الشركة في الضمان الاجتماعي"), new("523", "Indemnités de fin de service", C, J_PE, false, "تعويض نهاية الخدمة"),
        new("53", "Charges administratives et générales", C, J_ADM, false, "مصاريف إدارية وعمومية"), new("531", "Loyers", C, J_ADM, false, "إيجارات"),
        new("532", "Eau, électricité, carburant", C, J_ADM, false, "مياه وكهرباء ومحروقات"), new("533", "Télécommunications", C, J_ADM, false, "اتصالات"),
        new("534", "Entretien et réparations", C, J_ADM, false, "صيانة وتصليحات"), new("535", "Honoraires et services professionnels", C, J_ADM, false, "أتعاب مهنية"),
        new("536", "Frais bancaires", C, J_ADM, false, "عمولات بنكية"), new("537", "Taxes, timbres et licences", C, J_ADM, false, "رسوم ورخص وطوابع"),
        new("538", "Assurances", C, J_ADM, false, "تأمين"), new("539", "Autres charges", C, J_ADM, false, "مصاريف أخرى"),
        new("54", "Amortissements", C, J_DOT, false, "الاستهلاكات"), new("55", "Charges financières", C, J_FIN, false, "مصاريف تمويل"),
        new("56", "Pertes de change et autres charges", C, J_AUT, false, "خسائر فروقات عملة"), new("57", "Provision pour créances douteuses", C, J_ADM, false, "مخصص ديون مشكوك فيها"),
        new("58", "Impôt sur le revenu et contribution nationale", C, J_IS, false, "ضريبة الدخل والمساهمة الوطنية"),
    ];

    /// <summary>Un compte du plan est de regroupement s'il est une classe ou s'il a des sous-comptes dans le plan.</summary>
    public static bool EstTitre(string code, IEnumerable<string> plan) => code.Length == 1 || plan.Any(c => c.Length > code.Length && c.StartsWith(code));

    public static CompteType[] Pour(string? pays) => string.Equals(pays, "JO", StringComparison.OrdinalIgnoreCase) ? Jordanie : Tunisie;

    /// <summary>Comptes de la comptabilisation automatique selon le plan.</summary>
    public static ParametresComptables Parametres(string? pays) => string.Equals(pays, "JO", StringComparison.OrdinalIgnoreCase)
        ? new ParametresComptables
        {
            Plan = "JO", Clients = "1221", Fournisseurs = "211", VentesMarchandises = "411", VentesServices = "412", Achats = "511", AchatsNonStockes = "514",
            TvaCollectee = "2132", TvaDeductible = "123", TvaAPayer = "2131", CreditTva = "123", TimbreVentes = "218", TimbreAchats = "537",
            RetenueSubie = "124", RetenueOperee = "215", Banque = "132", Caisse = "131", ValeursEncaissement = "1222",
            Salaires = "521", ChargesSociales = "522", TaxesSalaires = "522", PersonnelRemunerations = "217", PersonnelAvances = "126",
            OrganismesSociaux = "216", ImpotsRetenusSalaires = "215", TaxesSalairesAPayer = "216",
            ResultatBeneficiaire = "35", ResultatDeficitaire = "35", ResultatsReportes = "34",
        }
        : new ParametresComptables();

    /// <summary>Nature et rubrique d'un nouveau compte : celles de son plus proche parent (préfixe le plus long).</summary>
    public static (NatureCompte Nature, string Rubrique)? Parent(string code, IEnumerable<CompteComptable> plan)
    {
        var p = plan.Where(c => c.Code.Length < code.Length && code.StartsWith(c.Code)).OrderByDescending(c => c.Code.Length).FirstOrDefault();
        return p == null ? null : (p.Nature, p.Rubrique);
    }
}

/// <summary>Contrôles et calculs comptables purs (testés dans Erp.Core.Checks).</summary>
public static class ComptaCalculs
{
    public static decimal A3(decimal v) => Montant.A3(v);

    /// <summary>Une écriture : au moins deux lignes, montants positifs, une seule colonne par ligne, totaux égaux.</summary>
    public static string? Erreur(IReadOnlyList<LigneEcriture> lignes)
    {
        if (lignes.Count < 2) return "Une écriture compte au moins deux lignes.";
        if (lignes.Any(l => l.Debit < 0 || l.Credit < 0)) return "Les montants sont positifs : utilisez la colonne débit ou crédit.";
        if (lignes.Any(l => l.Debit != 0 && l.Credit != 0)) return "Une ligne porte un débit ou un crédit, pas les deux.";
        if (lignes.Any(l => l.Debit == 0 && l.Credit == 0)) return "Une ligne est vide.";
        if (lignes.Any(l => A3(l.Debit) != l.Debit || A3(l.Credit) != l.Credit)) return "Trois décimales au plus.";
        var d = lignes.Sum(l => l.Debit); var c = lignes.Sum(l => l.Credit);
        return d != c ? $"Écriture déséquilibrée : débit {d:0.000}, crédit {c:0.000}." : null;
    }

    /// <summary>Ajoute une ligne au débit (montant positif) ou au crédit (négatif) ; ignore les montants nuls.</summary>
    public static void Ajouter(List<LigneEcriture> lignes, string compte, decimal montant, string libelle, int? tierId = null, DateOnly? echeance = null)
    {
        montant = A3(montant);
        if (montant == 0) return;
        lignes.Add(new LigneEcriture
        {
            CompteCode = compte, Libelle = libelle, TierId = tierId, Echeance = echeance, Debit = montant > 0 ? montant : 0, Credit = montant < 0 ? -montant : 0,
        });
    }

    /// <summary>Regroupe les lignes de même compte, tiers et sens ; numérote dans l'ordre (débits puis crédits).</summary>
    public static List<LigneEcriture> Regrouper(IEnumerable<LigneEcriture> lignes)
    {
        var res = lignes.GroupBy(l => (l.CompteCode, l.TierId, Sens: l.Debit > 0, l.Libelle, l.Echeance))
            .Select(g => new LigneEcriture
            {
                CompteCode = g.Key.CompteCode, TierId = g.Key.TierId, Libelle = g.Key.Libelle, Echeance = g.Key.Echeance,
                Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit),
            })
            .OrderByDescending(l => l.Debit > 0).ThenBy(l => l.CompteCode).ToList();
        for (var i = 0; i < res.Count; i++) res[i].Ordre = i + 1;
        return res;
    }

    /// <summary>Répartit un total sur des poids, sans écart d'arrondi (le reste va au poids le plus fort).</summary>
    public static Dictionary<TKey, decimal> Repartir<TKey>(decimal total, IReadOnlyDictionary<TKey, decimal> poids) where TKey : notnull
    {
        var somme = poids.Values.Sum();
        var res = poids.ToDictionary(p => p.Key, p => somme == 0 ? 0 : A3(total * p.Value / somme));
        if (res.Count > 0)
        {
            var ecart = A3(total - res.Values.Sum());
            var max = poids.OrderByDescending(p => Math.Abs(p.Value)).First().Key;
            res[max] += ecart;
        }
        return res;
    }

    /// <summary>Compte hérité d'une famille : le sien, sinon celui de la famille parente la plus proche (arborescence sans boucle).</summary>
    public static string? Herite(int? familleId, IReadOnlyDictionary<int, (int? Parent, string? Compte)> familles)
    {
        var vus = new HashSet<int>();
        while (familleId is { } id && vus.Add(id) && familles.TryGetValue(id, out var f))
        {
            if (!string.IsNullOrWhiteSpace(f.Compte)) return f.Compte.Trim();
            familleId = f.Parent;
        }
        return null;
    }

    /// <summary>Contrôle d'un compte d'affectation : il doit se rattacher au plan et à une des natures attendues. Null si correct.</summary>
    public static string? ErreurAffectation(string? code, IEnumerable<CompteComptable> plan, string usage, params NatureCompte[] natures)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        code = code.Trim();
        if (code.Length > 20 || !code.All(char.IsLetterOrDigit)) return $"{usage} : code de compte invalide ({code}).";
        var liste = plan as IList<CompteComptable> ?? plan.ToList();
        var nature = liste.FirstOrDefault(c => c.Code == code)?.Nature ?? PlansComptables.Parent(code, liste)?.Nature;
        if (nature == null) return $"{usage} : le compte {code} ne se rattache à aucune classe du plan comptable.";
        return natures.Contains(nature.Value) ? null : $"{usage} : le compte {code} est un compte de {nature} (attendu : {string.Join(" ou ", natures)}).";
    }

    /// <summary>Solde dans le sens naturel de la nature (actif et charges : débiteur ; passif, capitaux et produits : créditeur).</summary>
    public static decimal SoldeNaturel(NatureCompte n, decimal debit, decimal credit) =>
        n is NatureCompte.Actif or NatureCompte.Charge ? debit - credit : credit - debit;
}
