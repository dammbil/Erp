using System.Text.RegularExpressions;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>
/// Référentiel des adresses (pays, gouvernorats et villes) et contrôles de format des coordonnées : téléphone, e-mail,
/// code postal selon le pays, identifiants (CIN, passeport…). Les mêmes règles sont appliquées à la saisie (écran) et à l'enregistrement.
/// </summary>
public static partial class Coordonnees
{
    public record Gouvernorat(string Nom, string[] Villes);

    /// <summary>Pays proposés à la saisie (code ISO 3166-1 alpha-2, nom).</summary>
    public static readonly (string Code, string Nom)[] Pays =
    [
        ("TN", "Tunisie"), ("JO", "Jordanie"), ("DZ", "Algérie"), ("MA", "Maroc"), ("LY", "Libye"), ("EG", "Égypte"),
        ("SA", "Arabie saoudite"), ("AE", "Émirats arabes unis"), ("QA", "Qatar"), ("KW", "Koweït"), ("BH", "Bahreïn"), ("OM", "Oman"),
        ("IQ", "Irak"), ("LB", "Liban"), ("SY", "Syrie"), ("PS", "Palestine"), ("TR", "Turquie"),
        ("FR", "France"), ("IT", "Italie"), ("DE", "Allemagne"), ("ES", "Espagne"), ("PT", "Portugal"), ("BE", "Belgique"),
        ("NL", "Pays-Bas"), ("CH", "Suisse"), ("AT", "Autriche"), ("GB", "Royaume-Uni"), ("IE", "Irlande"), ("PL", "Pologne"),
        ("SE", "Suède"), ("DK", "Danemark"), ("NO", "Norvège"), ("GR", "Grèce"), ("RO", "Roumanie"),
        ("US", "États-Unis"), ("CA", "Canada"), ("CN", "Chine"), ("IN", "Inde"), ("JP", "Japon"), ("KR", "Corée du Sud"),
        ("SN", "Sénégal"), ("CI", "Côte d'Ivoire"), ("ML", "Mali"), ("MR", "Mauritanie"), ("NE", "Niger"), ("BF", "Burkina Faso"),
        ("CM", "Cameroun"), ("NG", "Nigeria"), ("ZA", "Afrique du Sud"), ("BR", "Brésil"), ("RU", "Russie"), ("UA", "Ukraine"),
    ];

    /// <summary>Gouvernorats et délégations / villes, par pays. Les autres pays restent en saisie libre.</summary>
    public static readonly Dictionary<string, Gouvernorat[]> Geographie = new()
    {
        ["TN"] =
        [
            new("Tunis", ["Tunis", "Bab El Bhar", "Bab Souika", "Carthage", "Cité El Khadra", "Djebel Jelloud", "El Kabaria", "El Menzah", "El Omrane",
                "El Omrane Supérieur", "El Ouardia", "Ettahrir", "Ezzouhour", "Hraïria", "La Goulette", "La Marsa", "La Médina", "Le Bardo", "Le Kram",
                "Séjoumi", "Sidi El Béchir", "Sidi Hassine"]),
            new("Ariana", ["Ariana", "Ettadhamen", "Kalâat el-Andalous", "La Soukra", "Mnihla", "Raoued", "Sidi Thabet"]),
            new("Ben Arous", ["Ben Arous", "Bou Mhel el-Bassatine", "El Mourouj", "Ezzahra", "Fouchana", "Hammam Chott", "Hammam Lif", "Médina Jedida",
                "Mégrine", "Mohamedia", "Mornag", "Radès"]),
            new("Manouba", ["Manouba", "Borj El Amri", "Djedeida", "Douar Hicher", "El Batan", "Mornaguia", "Oued Ellil", "Tebourba"]),
            new("Nabeul", ["Nabeul", "Béni Khalled", "Béni Khiar", "Bou Argoub", "Dar Chaâbane El Fehri", "El Haouaria", "El Mida", "Grombalia",
                "Hammam Ghezèze", "Hammamet", "Kélibia", "Korba", "Menzel Bouzelfa", "Menzel Temime", "Soliman", "Takelsa"]),
            new("Zaghouan", ["Zaghouan", "Bir Mcherga", "El Fahs", "Nadhour", "Saouaf", "Zriba"]),
            new("Bizerte", ["Bizerte", "Bizerte Nord", "Bizerte Sud", "Djoumine", "El Alia", "Ghar El Melh", "Ghezala", "Mateur", "Menzel Bourguiba",
                "Menzel Jemil", "Ras Jebel", "Sejnane", "Tinja", "Utique", "Zarzouna"]),
            new("Béja", ["Béja", "Béja Nord", "Béja Sud", "Amdoun", "Goubellat", "Medjez El Bab", "Nefza", "Téboursouk", "Testour", "Thibar"]),
            new("Jendouba", ["Jendouba", "Jendouba Nord", "Aïn Draham", "Balta-Bou Aouane", "Bou Salem", "Fernana", "Ghardimaou", "Oued Meliz", "Tabarka"]),
            new("Le Kef", ["Le Kef", "Le Kef Est", "Le Kef Ouest", "Dahmani", "El Ksour", "Jérissa", "Kalâat Khasba", "Kalâat Senan", "Nebeur",
                "Sakiet Sidi Youssef", "Sers", "Tajerouine", "Touiref"]),
            new("Siliana", ["Siliana", "Siliana Nord", "Siliana Sud", "Bargou", "Bou Arada", "El Aroussa", "El Krib", "Gaâfour", "Kesra", "Makthar",
                "Rouhia", "Sidi Bou Rouis"]),
            new("Sousse", ["Sousse", "Sousse Médina", "Sousse Riadh", "Sousse Jawhara", "Sousse Sidi Abdelhamid", "Akouda", "Bouficha", "Enfida",
                "Hammam Sousse", "Hergla", "Kalâa Kebira", "Kalâa Seghira", "Kondar", "M'saken", "Sidi Bou Ali", "Sidi El Hani", "Zaouiet Ksibet Thrayet"]),
            new("Monastir", ["Monastir", "Bekalta", "Bembla", "Beni Hassen", "Jemmal", "Ksar Hellal", "Ksibet el-Médiouni", "Moknine", "Ouerdanine",
                "Sahline", "Sayada-Lamta-Bou Hajar", "Téboulba", "Zéramdine"]),
            new("Mahdia", ["Mahdia", "Bou Merdes", "Chebba", "Chorbane", "El Djem", "Essouassi", "Hebira", "Ksour Essef", "Melloulèche",
                "Ouled Chamekh", "Sidi Alouane"]),
            new("Sfax", ["Sfax", "Sfax Ville", "Sfax Ouest", "Sfax Sud", "Agareb", "Bir Ali Ben Khalifa", "El Amra", "El Hencha", "Ghraïba", "Jebiniana",
                "Kerkennah", "Mahrès", "Menzel Chaker", "Sakiet Eddaïer", "Sakiet Ezzit", "Skhira", "Thyna"]),
            new("Kairouan", ["Kairouan", "Kairouan Nord", "Kairouan Sud", "Aïn Djeloula", "Bou Hajla", "Chebika", "Echrarda", "El Alâa", "Haffouz",
                "Hajeb El Ayoun", "Menzel Mehiri", "Nasrallah", "Oueslatia", "Sbikha"]),
            new("Kasserine", ["Kasserine", "Kasserine Nord", "Kasserine Sud", "El Ayoun", "Ezzouhour", "Fériana", "Foussana", "Haïdra", "Hassi El Ferid",
                "Jedelienne", "Majel Bel Abbès", "Sbeïtla", "Sbiba", "Thala"]),
            new("Sidi Bouzid", ["Sidi Bouzid", "Sidi Bouzid Est", "Sidi Bouzid Ouest", "Bir El Hafey", "Cebbala Ouled Asker", "Jilma", "Meknassy",
                "Menzel Bouzaiane", "Mezzouna", "Ouled Haffouz", "Regueb", "Sidi Ali Ben Aoun", "Souk Jedid"]),
            new("Gabès", ["Gabès", "Gabès Médina", "Gabès Ouest", "Gabès Sud", "El Hamma", "Ghannouch", "Mareth", "Matmata", "Nouvelle Matmata",
                "Menzel El Habib", "Métouia"]),
            new("Médenine", ["Médenine", "Médenine Nord", "Médenine Sud", "Ben Gardane", "Beni Khedache", "Djerba Ajim", "Djerba Houmt Souk",
                "Djerba Midoun", "Sidi Makhlouf", "Zarzis"]),
            new("Tataouine", ["Tataouine", "Tataouine Nord", "Tataouine Sud", "Bir Lahmar", "Dehiba", "Ghomrassen", "Remada", "Smâr"]),
            new("Gafsa", ["Gafsa", "Gafsa Nord", "Gafsa Sud", "Belkhir", "El Guettar", "El Ksar", "Mdhilla", "Métlaoui", "Moularès", "Redeyef", "Sened", "Sidi Aïch"]),
            new("Tozeur", ["Tozeur", "Degache", "Hazoua", "Nefta", "Tameghza"]),
            new("Kébili", ["Kébili", "Kébili Nord", "Kébili Sud", "Douz", "Douz Nord", "Douz Sud", "Faouar", "Souk Lahad"]),
        ],
        // Mêmes noms de gouvernorats que l'édition jordanienne (JoFotara) ; villes : chefs-lieux et districts (liwa)
        ["JO"] =
        [
            new("Amman", ["Amman", "Marka", "Al-Quwaysimah", "Al-Jami'ah", "Wadi Al-Seer", "Sahab", "Na'ur", "Al-Jizah", "Al-Muwaqqar", "Tla' Al-Ali", "Khalda", "Abu Nseir"]),
            new("Irbid", ["Irbid", "Ramtha", "Bani Obeid", "Al-Koura", "Bani Kinanah", "Al-Aghwar Al-Shamaliyah", "Al-Mazar Al-Shamali", "Al-Taybeh", "Al-Wasatiyah", "Al-Husn"]),
            new("Zarqa", ["Zarqa", "Russeifa", "Al-Hashimiyah", "Azraq", "Dhlail"]),
            new("Balqa", ["Al-Salt", "Ain Al-Basha", "Deir Alla", "Al-Shouneh Al-Janoubiyah", "Fuheis", "Mahis"]),
            new("Mafraq", ["Mafraq", "Al-Badiah Al-Shamaliyah", "Al-Badiah Al-Shamaliyah Al-Gharbiyah", "Al-Ruwaished"]),
            new("Jerash", ["Jerash", "Souf"]),
            new("Ajloun", ["Ajloun", "Kufranjah"]),
            new("Madaba", ["Madaba", "Dhiban"]),
            new("Karak", ["Al-Karak", "Al-Mazar Al-Janoubi", "Al-Qasr", "Ayy", "Faqqu", "Al-Aghwar Al-Janoubiyah", "Al-Qatraneh"]),
            new("Tafilah", ["Tafilah", "Busayra", "Al-Hasa"]),
            new("Ma'an", ["Ma'an", "Wadi Musa (Petra)", "Al-Shobak", "Al-Husseiniyah"]),
            new("Aqaba", ["Aqaba", "Al-Quwayrah"]),
        ],
    };

    /// <summary>Codes postaux usuels des chefs-lieux et grandes villes tunisiennes (repris à l'initialisation, modifiables).</summary>
    public static readonly Dictionary<string, string> CodesPostauxTn = new()
    {
        ["Tunis"] = "1000", ["Ariana"] = "2080", ["Ben Arous"] = "2013", ["Manouba"] = "2010", ["Nabeul"] = "8000", ["Zaghouan"] = "1100",
        ["Bizerte"] = "7000", ["Béja"] = "9000", ["Jendouba"] = "8100", ["Le Kef"] = "7100", ["Siliana"] = "6100", ["Sousse"] = "4000",
        ["Monastir"] = "5000", ["Mahdia"] = "5100", ["Sfax"] = "3000", ["Kairouan"] = "3100", ["Kasserine"] = "1200", ["Sidi Bouzid"] = "9100",
        ["Gabès"] = "6000", ["Médenine"] = "4100", ["Tataouine"] = "3200", ["Gafsa"] = "2100", ["Tozeur"] = "2200", ["Kébili"] = "4200",
        ["La Marsa"] = "2070", ["Carthage"] = "2016", ["La Goulette"] = "2060", ["Le Bardo"] = "2000", ["El Mourouj"] = "2074", ["Ezzahra"] = "2034",
        ["Radès"] = "2040", ["Hammam Lif"] = "2050", ["Mégrine"] = "2033", ["Hammamet"] = "8050", ["Kélibia"] = "8090", ["Menzel Bourguiba"] = "7050",
        ["M'saken"] = "4070", ["Hammam Sousse"] = "4011", ["Moknine"] = "5050", ["Ksar Hellal"] = "5070", ["El Djem"] = "5160",
        ["Djerba Houmt Souk"] = "4180", ["Zarzis"] = "4170",
    };

    static string Chiffres(string v) => Regex.Replace(v, @"[\s\.\-/()]", "");

    // ------------------------------------------------------------------ Téléphone
    /// <summary>
    /// Numéro national selon le pays (TN : 8 chiffres ; JO : 07X XXX XXXX ou 0X XXX XXXX) ou international
    /// (+ ou 00, indicatif puis 6 à 14 chiffres). Espaces, points, tirets et parenthèses sont acceptés.
    /// </summary>
    public static string? ErreurTelephone(string? tel, string? pays, string libelle = "Téléphone")
    {
        if (string.IsNullOrWhiteSpace(tel)) return null;
        var v = Chiffres(tel.Trim());
        if (v.StartsWith("00")) v = "+" + v[2..];
        if (!Regex.IsMatch(v, @"^\+?\d+$")) return $"{libelle} « {tel} » invalide : seuls les chiffres, espaces, tirets, points et le préfixe + sont admis.";
        if (v.StartsWith("+216")) return Regex.IsMatch(v[4..], @"^[2-9]\d{7}$") ? null : $"{libelle} « {tel} » invalide : un numéro tunisien comporte 8 chiffres après +216.";
        if (v.StartsWith("+962")) return Regex.IsMatch(v[4..], @"^(7[789]\d{7}|[2-6]\d{7})$") ? null : $"{libelle} « {tel} » invalide : après +962, 9 chiffres pour un mobile (7X…) ou 8 pour un fixe.";
        if (v.StartsWith('+')) return v.Length is >= 8 and <= 16 ? null : $"{libelle} « {tel} » invalide : un numéro international comporte de 7 à 15 chiffres après le +.";
        return (pays ?? "").ToUpperInvariant() switch
        {
            "TN" => Regex.IsMatch(v, @"^[2-9]\d{7}$") ? null : $"{libelle} « {tel} » invalide : un numéro tunisien comporte 8 chiffres (ex. 71 234 567, 98 765 432) ; sinon commencez par l'indicatif (+33…).",
            "JO" => Regex.IsMatch(v, @"^(07[789]\d{7}|0[2-6]\d{7}|7[789]\d{7})$") ? null : $"{libelle} « {tel} » invalide : un numéro jordanien s'écrit 07X XXX XXXX (mobile) ou 0X XXX XXXX (fixe) ; sinon commencez par l'indicatif (+…).",
            _ => v.Length is >= 6 and <= 15 ? null : $"{libelle} « {tel} » invalide : de 6 à 15 chiffres attendus, ou le format international (+indicatif…).",
        };
    }

    // ------------------------------------------------------------------ E-mail
    [GeneratedRegex(@"^[A-Za-z0-9._%+\-']+@[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?)*\.[A-Za-z]{2,}$")]
    private static partial Regex EmailRegex();

    public static string? ErreurEmail(string? email, string libelle = "E-mail")
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var v = email.Trim();
        if (!EmailRegex().IsMatch(v) || v.Contains("..")) return $"{libelle} « {email} » invalide : format attendu nom@domaine.tn.";
        return null;
    }

    // ------------------------------------------------------------------ Code postal
    static readonly Dictionary<string, (string Regex, string Exemple)> FormatsCodePostal = new()
    {
        ["TN"] = (@"^\d{4}$", "4 chiffres, ex. 1002"), ["JO"] = (@"^\d{5}$", "5 chiffres, ex. 11118"),
        ["DZ"] = (@"^\d{5}$", "5 chiffres"), ["MA"] = (@"^\d{5}$", "5 chiffres"), ["EG"] = (@"^\d{5}$", "5 chiffres"),
        ["SA"] = (@"^\d{5}(-\d{4})?$", "5 chiffres"), ["KW"] = (@"^\d{5}$", "5 chiffres"), ["IQ"] = (@"^\d{5}$", "5 chiffres"),
        ["LB"] = (@"^\d{4}( ?\d{4})?$", "4 ou 8 chiffres"), ["TR"] = (@"^\d{5}$", "5 chiffres"), ["OM"] = (@"^\d{3}$", "3 chiffres"),
        ["BH"] = (@"^\d{3,4}$", "3 ou 4 chiffres"), ["FR"] = (@"^\d{5}$", "5 chiffres, ex. 75008"), ["IT"] = (@"^\d{5}$", "5 chiffres"),
        ["DE"] = (@"^\d{5}$", "5 chiffres"), ["ES"] = (@"^\d{5}$", "5 chiffres"), ["GR"] = (@"^\d{3} ?\d{2}$", "5 chiffres"),
        ["PT"] = (@"^\d{4}-\d{3}$", "1234-567"), ["BE"] = (@"^\d{4}$", "4 chiffres"), ["CH"] = (@"^\d{4}$", "4 chiffres"),
        ["AT"] = (@"^\d{4}$", "4 chiffres"), ["DK"] = (@"^\d{4}$", "4 chiffres"), ["NO"] = (@"^\d{4}$", "4 chiffres"),
        ["SE"] = (@"^\d{3} ?\d{2}$", "123 45"), ["PL"] = (@"^\d{2}-\d{3}$", "12-345"), ["RO"] = (@"^\d{6}$", "6 chiffres"),
        ["NL"] = (@"^\d{4} ?[A-Za-z]{2}$", "1234 AB"), ["GB"] = (@"^[A-Za-z]{1,2}\d[A-Za-z\d]? ?\d[A-Za-z]{2}$", "SW1A 1AA"),
        ["US"] = (@"^\d{5}(-\d{4})?$", "12345 ou 12345-6789"), ["CA"] = (@"^[A-Za-z]\d[A-Za-z] ?\d[A-Za-z]\d$", "K1A 0B1"),
        ["CN"] = (@"^\d{6}$", "6 chiffres"), ["IN"] = (@"^\d{6}$", "6 chiffres"), ["RU"] = (@"^\d{6}$", "6 chiffres"),
        ["JP"] = (@"^\d{3}-?\d{4}$", "123-4567"), ["KR"] = (@"^\d{5}$", "5 chiffres"), ["BR"] = (@"^\d{5}-?\d{3}$", "12345-678"),
        ["SN"] = (@"^\d{5}$", "5 chiffres"), ["ZA"] = (@"^\d{4}$", "4 chiffres"), ["UA"] = (@"^\d{5}$", "5 chiffres"),
    };

    public static string? ErreurCodePostal(string? cp, string? pays)
    {
        if (string.IsNullOrWhiteSpace(cp)) return null;
        var p = (pays ?? "").ToUpperInvariant();
        if (FormatsCodePostal.TryGetValue(p, out var f))
            return Regex.IsMatch(cp.Trim(), f.Regex) ? null : $"Code postal « {cp} » invalide pour {NomPays(p)} : {f.Exemple}.";
        return Regex.IsMatch(cp.Trim(), @"^[A-Za-z0-9][A-Za-z0-9 \-]{1,9}$") ? null : $"Code postal « {cp} » invalide.";
    }

    public static string NomPays(string? code) => Pays.FirstOrDefault(p => p.Code == (code ?? "").ToUpperInvariant()).Nom ?? code ?? "";

    // ------------------------------------------------------------------ Gouvernorat / ville
    /// <summary>Gouvernorat et ville du référentiel (pays couverts seulement) ; renvoie aussi le nom de gouvernorat officiel.</summary>
    public static string? ErreurLocalite(string? pays, string? gouvernorat, string? ville) =>
        ErreurLocalite(Geographie.GetValueOrDefault((pays ?? "").ToUpperInvariant()), gouvernorat, ville);

    /// <summary>Contrôle d'après le référentiel du pays (vide ou absent : saisie libre).</summary>
    public static string? ErreurLocalite(Gouvernorat[]? gouv, string? gouvernorat, string? ville)
    {
        if (gouv is not { Length: > 0 }) return null;
        Gouvernorat? g = null;
        if (!string.IsNullOrWhiteSpace(gouvernorat))
        {
            g = gouv.FirstOrDefault(x => Egal(x.Nom, gouvernorat));
            if (g == null) return $"Gouvernorat « {gouvernorat} » inconnu : choisissez-le dans la liste.";
        }
        if (!string.IsNullOrWhiteSpace(ville))
        {
            var dans = g != null ? g.Villes.Any(v => Egal(v, ville)) : gouv.Any(x => x.Villes.Any(v => Egal(v, ville)));
            if (!dans) return g != null ? $"La ville « {ville} » n'appartient pas au gouvernorat {g.Nom} : choisissez-la dans la liste." : $"Ville « {ville} » inconnue : choisissez-la dans la liste.";
        }
        return null;
    }

    /// <summary>Orthographe du référentiel pour un gouvernorat ou une ville saisis sans accents ni majuscules.</summary>
    public static (string? Gouvernorat, string? Ville) Normaliser(string? pays, string? gouvernorat, string? ville) =>
        Normaliser(Geographie.GetValueOrDefault((pays ?? "").ToUpperInvariant()), gouvernorat, ville);

    public static (string? Gouvernorat, string? Ville) Normaliser(Gouvernorat[]? gouv, string? gouvernorat, string? ville)
    {
        if (gouv is not { Length: > 0 }) return (gouvernorat?.Trim(), ville?.Trim());
        var g = gouv.FirstOrDefault(x => Egal(x.Nom, gouvernorat));
        var v = (g?.Villes ?? gouv.SelectMany(x => x.Villes).ToArray()).FirstOrDefault(x => Egal(x, ville));
        if (g == null && v != null) g = gouv.First(x => x.Villes.Contains(v));
        return (g?.Nom ?? gouvernorat?.Trim(), v ?? ville?.Trim());
    }

    public static bool Egal(string a, string? b) => b != null && string.Compare(a, b.Trim(), System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0;

    // ------------------------------------------------------------------ Identifiants des personnes
    /// <summary>CIN (TN : 8 chiffres ; JO : n° national à 10 chiffres), passeport, carte de séjour, autre.</summary>
    public static string? ErreurIdentifiant(TypeIdentifiant type, string? valeur, string? pays)
    {
        if (string.IsNullOrWhiteSpace(valeur) || type == TypeIdentifiant.MatriculeFiscal) return null;
        var v = Regex.Replace(valeur.Trim().ToUpperInvariant(), @"[\s\-\.]", "");
        var p = (pays ?? "").ToUpperInvariant();
        return type switch
        {
            TypeIdentifiant.Cin when p == "JO" => Regex.IsMatch(v, @"^\d{10}$") ? null : $"Numéro national « {valeur} » invalide : 10 chiffres attendus.",
            TypeIdentifiant.Cin when p is "TN" or "" => Regex.IsMatch(v, @"^\d{8}$") ? null : $"CIN « {valeur} » invalide : la carte d'identité tunisienne comporte 8 chiffres.",
            TypeIdentifiant.Cin => Regex.IsMatch(v, @"^[A-Z0-9]{5,20}$") ? null : $"N° d'identité « {valeur} » invalide : 5 à 20 lettres ou chiffres.",
            TypeIdentifiant.Passeport => Regex.IsMatch(v, @"^[A-Z0-9]{6,12}$") ? null : $"Passeport « {valeur} » invalide : 6 à 12 lettres ou chiffres.",
            TypeIdentifiant.CarteSejour => Regex.IsMatch(v, @"^[A-Z0-9]{5,20}$") ? null : $"Carte de séjour « {valeur} » invalide : 5 à 20 lettres ou chiffres.",
            _ => v.Length >= 3 ? null : $"Identifiant « {valeur} » trop court.",
        };
    }

    /// <summary>Civilités proposées pour les contacts.</summary>
    public static readonly string[] Civilites = ["M.", "Mme", "Mlle", "Dr", "Pr", "Me"];

    /// <summary>Fonctions courantes proposées pour les contacts (saisie libre possible).</summary>
    public static readonly string[] Fonctions =
    [
        "Gérant", "Directeur général", "Directeur administratif et financier", "Comptable", "Responsable financier", "Responsable achats",
        "Acheteur", "Responsable commercial", "Commercial", "Responsable logistique", "Magasinier", "Responsable technique",
        "Responsable qualité", "Responsable RH", "Assistant de direction", "Secrétaire", "Chef de projet", "Responsable informatique",
    ];
}
