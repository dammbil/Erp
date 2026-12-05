using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Pièce jointe d'un email à construire.</summary>
public record PieceMime(string Nom, string TypeMime, byte[] Contenu);

/// <summary>
/// Outils du module Communication, sans base de données : variables {{…}} des modèles, numéros de téléphone internationaux,
/// longueur des SMS (GSM 7 bits ou Unicode), adresses email, construction d'un email MIME et modèles fournis.
/// </summary>
public static partial class Messagerie
{
    /// <summary>Variables disponibles dans les modèles de messages (clé, description).</summary>
    public static readonly (string Cle, string Description)[] Disponibles =
    [
        ("societe.nom", "Raison sociale de la société"),
        ("societe.telephone", "Téléphone de la société"),
        ("societe.email", "Email de la société"),
        ("societe.adresse", "Adresse de la société"),
        ("societe.site", "Site web de la société"),
        ("societe.rib", "RIB / IBAN de la société"),
        ("tiers.nom", "Nom ou raison sociale du destinataire"),
        ("tiers.code", "Code du tiers"),
        ("tiers.contact", "Interlocuteur (contact principal, sinon le nom du tiers)"),
        ("document.type", "Type de pièce (facture, devis, bon de commande…)"),
        ("document.numero", "Numéro de la pièce"),
        ("document.date", "Date de la pièce"),
        ("document.echeance", "Date d'échéance ou de livraison prévue"),
        ("document.montant_ht", "Montant HT"),
        ("document.montant_ttc", "Montant TTC"),
        ("document.reste", "Reste à payer"),
        ("document.objet", "Objet ou référence client de la pièce"),
        ("devise", "Devise"),
        ("relance.total", "Relance : total échu restant dû"),
        ("relance.nombre", "Relance : nombre de factures échues"),
        ("relance.liste", "Relance : liste des factures échues (numéro, date, échéance, reste)"),
        ("relance.retard_jours", "Relance : retard de la plus ancienne facture (jours)"),
        ("reglement.montant", "Règlement reçu : montant"),
        ("reglement.date", "Règlement reçu : date"),
        ("utilisateur.nom", "Nom de l'utilisateur qui envoie"),
        ("aujourd_hui", "Date du jour"),
    ];

    [GeneratedRegex(@"\{\{\s*([a-z_][a-z0-9_.]*)\s*\}\}", RegexOptions.IgnoreCase)]
    private static partial Regex VariableRegex();

    /// <summary>Variables citées dans un texte.</summary>
    public static List<string> Variables(string? texte) =>
        string.IsNullOrEmpty(texte) ? [] : VariableRegex().Matches(texte).Select(m => m.Groups[1].Value.ToLowerInvariant()).Distinct().ToList();

    /// <summary>Variables citées qui n'existent pas (faute de frappe dans un modèle).</summary>
    public static List<string> Inconnues(string? texte) => Variables(texte).Where(v => Disponibles.All(d => d.Cle != v)).ToList();

    /// <summary>Remplace les variables ; une valeur absente laisse un texte vide (et la clé est ajoutée à <paramref name="manquantes"/>).</summary>
    public static string Fusionner(string? texte, IReadOnlyDictionary<string, string?> valeurs, ICollection<string>? manquantes = null)
    {
        if (string.IsNullOrEmpty(texte)) return "";
        var r = VariableRegex().Replace(texte, m =>
        {
            var k = m.Groups[1].Value.ToLowerInvariant();
            if (valeurs.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
            if (manquantes != null && !manquantes.Contains(k)) manquantes.Add(k);
            return "";
        });
        // Espaces doublés ou ponctuation orpheline laissés par une valeur vide
        r = Regex.Replace(r, @"[ \t]{2,}", " ");
        r = Regex.Replace(r, @" +([,.;:)])", "$1");
        return r.Trim();
    }

    // ------------------------------------------------------------------ Téléphones

    /// <summary>
    /// Numéro au format international +XXX… : espaces, points, tirets et parenthèses retirés ; « 00 » devient « + » ;
    /// un numéro local reçoit l'indicatif (le 0 national est retiré). Null si le numéro n'a pas 8 à 15 chiffres.
    /// </summary>
    public static string? Telephone(string? numero, string indicatif)
    {
        if (string.IsNullOrWhiteSpace(numero)) return null;
        var s = new string(numero.Trim().Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (s.LastIndexOf('+') > 0) return null;
        indicatif = new string((indicatif ?? "").Where(char.IsDigit).ToArray());
        if (s.StartsWith("00")) s = "+" + s[2..];
        else if (!s.StartsWith('+'))
        {
            if (indicatif.Length > 0 && s.StartsWith(indicatif) && s.Length > indicatif.Length + 7) s = "+" + s;
            else s = "+" + indicatif + s.TrimStart('0');
        }
        var chiffres = s.Length - 1;
        return chiffres is >= 8 and <= 15 ? s : null;
    }

    /// <summary>Plusieurs numéros séparés par des virgules ou points-virgules ; ceux qui sont invalides sont rendus à part.</summary>
    public static (List<string> Valides, List<string> Invalides) Telephones(string? liste, string indicatif)
    {
        var ok = new List<string>(); var ko = new List<string>();
        foreach (var n in (liste ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var t = Telephone(n, indicatif);
            if (t == null) ko.Add(n); else if (!ok.Contains(t)) ok.Add(t);
        }
        return (ok, ko);
    }

    // Alphabet GSM 03.38 (caractères simples et étendus, ces derniers comptent double)
    const string Gsm = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
    const string GsmEtendu = "^{}\\[~]|€\f";

    /// <summary>Encodage, nombre de caractères comptés et de SMS nécessaires (160/153 en GSM 7 bits, 70/67 en Unicode, arabe compris).</summary>
    public static (bool Unicode, int Caracteres, int Segments) Sms(string? texte)
    {
        texte ??= "";
        var unicode = texte.Any(c => Gsm.IndexOf(c) < 0 && GsmEtendu.IndexOf(c) < 0);
        int n;
        if (unicode) n = texte.Length;
        else n = texte.Sum(c => GsmEtendu.IndexOf(c) >= 0 ? 2 : 1);
        if (n == 0) return (unicode, 0, 0);
        var (simple, multi) = unicode ? (70, 67) : (160, 153);
        return (unicode, n, n <= simple ? 1 : (int)Math.Ceiling(n / (double)multi));
    }

    [GeneratedRegex(@"^[^@\s,;<>()]+@[^@\s,;<>()]+\.[^@\s,;<>()]{2,}$")]
    private static partial Regex EmailRegex();

    public static bool EmailValide(string? s) => !string.IsNullOrWhiteSpace(s) && EmailRegex().IsMatch(s.Trim());

    /// <summary>Plusieurs adresses séparées par des virgules ou points-virgules.</summary>
    public static (List<string> Valides, List<string> Invalides) Emails(string? liste)
    {
        var ok = new List<string>(); var ko = new List<string>();
        foreach (var e in (liste ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (EmailValide(e)) { if (!ok.Contains(e, StringComparer.OrdinalIgnoreCase)) ok.Add(e); } else ko.Add(e);
        return (ok, ko);
    }

    // ------------------------------------------------------------------ API HTTP des opérateurs SMS

    /// <summary>Valeur insérée dans un corps JSON (entre guillemets du modèle) : échappée sans les guillemets extérieurs.</summary>
    static readonly JsonSerializerOptions JsonBrut = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string EchapperJson(string? s) { var j = JsonSerializer.Serialize(s ?? "", JsonBrut); return j[1..^1]; }

    /// <summary>Corps (ou adresse, pour GET) de la requête vers l'API SMS : variables échappées selon le format.</summary>
    public static string CorpsApi(string modele, string telephone, string message, string? expediteur, string? cle, string format)
    {
        Func<string, string> e = format switch
        {
            "json" => EchapperJson,
            "url" or "form" => Uri.EscapeDataString,
            _ => s => s,
        };
        var v = new Dictionary<string, string>
        {
            ["telephone"] = telephone, ["telephone_local"] = telephone.TrimStart('+'), ["message"] = message,
            ["expediteur"] = expediteur ?? "", ["cle"] = cle ?? "",
        };
        return VariableRegex().Replace(modele, m => v.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out var x) ? e(x) : m.Value);
    }

    /// <summary>En-têtes « Nom: valeur », un par ligne ({{cle}} remplacé).</summary>
    public static List<(string Nom, string Valeur)> Entetes(string? texte, string? cle)
    {
        var l = new List<(string, string)>();
        foreach (var ligne in (texte ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = ligne.IndexOf(':');
            if (i <= 0) continue;
            var valeur = ligne[(i + 1)..].Trim().Replace("{{cle}}", cle ?? "", StringComparison.OrdinalIgnoreCase);
            l.Add((ligne[..i].Trim(), valeur));
        }
        return l;
    }

    // ------------------------------------------------------------------ Email

    /// <summary>Texte brut vers HTML (paragraphes, retours à la ligne, liens).</summary>
    public static string Html(string texte)
    {
        var paragraphes = Regex.Split(texte.Replace("\r\n", "\n").Trim(), @"\n\s*\n");
        var sb = new StringBuilder();
        foreach (var p in paragraphes)
        {
            var h = WebUtility.HtmlEncode(p).Replace("\n", "<br>");
            h = Regex.Replace(h, @"(https?://[^\s<]+)", "<a href=\"$1\">$1</a>");
            sb.Append("<p style=\"margin:0 0 12px\">").Append(h).Append("</p>");
        }
        return sb.ToString();
    }

    /// <summary>En-tête encodé RFC 2047 si nécessaire (accents, arabe).</summary>
    public static string EnteteEncode(string s) =>
        s.All(c => c < 128 && c >= 32) ? s : "=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s)) + "?=";

    static string Adresse(string email, string? nom) =>
        string.IsNullOrWhiteSpace(nom) ? $"<{email}>" : $"{EnteteEncode(nom.Replace("\"", "'"))} <{email}>";

    static string Base64Lignes(byte[] b)
    {
        var s = Convert.ToBase64String(b);
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i += 76) sb.Append(s, i, Math.Min(76, s.Length - i)).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// Email MIME complet (multipart/alternative texte + HTML, multipart/mixed avec les pièces jointes), en UTF-8 base64,
    /// lignes terminées par CRLF. Les copies cachées ne figurent pas dans les en-têtes.
    /// </summary>
    public static string Mime(string de, string? nomDe, IEnumerable<string> a, IEnumerable<string>? cc, string? repondreA, string sujet,
        string texte, string html, IReadOnlyList<PieceMime>? pieces, string messageId, DateTimeOffset date)
    {
        var sb = new StringBuilder();
        void L(string s) => sb.Append(s).Append("\r\n");
        var frontiereAlt = "alt_" + Guid.NewGuid().ToString("N");
        var frontiereMix = "mix_" + Guid.NewGuid().ToString("N");
        L($"From: {Adresse(de, nomDe)}");
        L("To: " + string.Join(", ", a.Select(x => $"<{x}>")));
        var copies = cc?.ToList() ?? [];
        if (copies.Count > 0) L("Cc: " + string.Join(", ", copies.Select(x => $"<{x}>")));
        if (!string.IsNullOrWhiteSpace(repondreA)) L($"Reply-To: <{repondreA}>");
        L("Subject: " + EnteteEncode(sujet));
        L("Date: " + date.ToString("ddd, dd MMM yyyy HH:mm:ss ", CultureInfo.InvariantCulture) + date.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", ""));
        L($"Message-ID: <{messageId}>");
        L("MIME-Version: 1.0");
        var avecPieces = pieces is { Count: > 0 };
        if (avecPieces) { L($"Content-Type: multipart/mixed; boundary=\"{frontiereMix}\""); L(""); L($"--{frontiereMix}"); }
        L($"Content-Type: multipart/alternative; boundary=\"{frontiereAlt}\"");
        L("");
        L($"--{frontiereAlt}");
        L("Content-Type: text/plain; charset=utf-8");
        L("Content-Transfer-Encoding: base64");
        L("");
        sb.Append(Base64Lignes(Encoding.UTF8.GetBytes(texte.Replace("\r\n", "\n").Replace("\n", "\r\n"))));
        L($"--{frontiereAlt}");
        L("Content-Type: text/html; charset=utf-8");
        L("Content-Transfer-Encoding: base64");
        L("");
        sb.Append(Base64Lignes(Encoding.UTF8.GetBytes(html)));
        L($"--{frontiereAlt}--");
        if (avecPieces)
        {
            foreach (var p in pieces!)
            {
                var nom = EnteteEncode(p.Nom.Replace("\"", "'"));
                L($"--{frontiereMix}");
                L($"Content-Type: {p.TypeMime}; name=\"{nom}\"");
                L("Content-Transfer-Encoding: base64");
                L($"Content-Disposition: attachment; filename=\"{nom}\"");
                L("");
                sb.Append(Base64Lignes(p.Contenu));
            }
            L($"--{frontiereMix}--");
        }
        return sb.ToString();
    }

    /// <summary>Lignes commençant par un point doublées (transparence SMTP, RFC 5321 §4.5.2).</summary>
    public static string PointsSmtp(string mime) => Regex.Replace(mime, @"(?m)^\.", "..");

    // ------------------------------------------------------------------ Assistant : demande de message

    /// <summary>Demande reconnue dans une question à l'assistant : « envoie un rappel de paiement par SMS à X ».</summary>
    public record DemandeMessage(CanalMessage? Canal, ObjetMessage Objet, string? Numero, string Normalisee);

    static string Normaliser(string s)
    {
        var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        // Arabe : formes de l'alif et ta marbouta unifiées
        return sb.ToString().Normalize(NormalizationForm.FormC).Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ة', 'ه').Replace('’', '\'');
    }

    static readonly string[] Verbes =
    [
        "envoie", "envoyer", "envoyez", "envoi ", "prepare", "preparer", "preparez", "redige", "rediger", "redigez", "ecris", "ecrire", "ecrivez",
        "relance", "relancer", "relancez", "rappelle", "previens", "prevenir", "informe", "informer",
        "send", "write", "draft", "prepare", "remind", "notify", "email ", "text ",
        "ارسل", "اكتب", "حضر", "جهز", "ذكر", "بلغ", "راسل",
    ];
    static readonly string[] MotsSms = ["sms", "texto", "text message", "رساله نصيه", "رسالة نصية", "اس ام اس", "إس إم إس"];
    static readonly string[] MotsEmail = ["mail", "e-mail", "courriel", "email", "بريد", "ايميل", "إيميل"];
    static readonly string[] MotsMessage = ["message", "rappel", "relance", "reminder", "رساله", "تذكير"];

    /// <summary>
    /// Reconnaît une demande d'écriture de message (verbe d'envoi + canal ou mot « message »/« rappel ») et son objet.
    /// Null si la question n'en est pas une (elle suit alors le routage habituel des questions sur les données).
    /// </summary>
    public static DemandeMessage? Demande(string question)
    {
        var n = " " + Normaliser(question) + " ";
        var verbe = Verbes.Any(v => n.Contains(" " + v) || n.Contains(v.Trim() + " "));
        var sms = MotsSms.Any(m => n.Contains(Normaliser(m)));
        var email = MotsEmail.Any(m => n.Contains(Normaliser(m)));
        var message = MotsMessage.Any(m => n.Contains(Normaliser(m)));
        if (!verbe || !(sms || email || message)) return null;
        // Les questions sur les données (« combien de relances… ») ne sont pas des demandes d'envoi
        if (Regex.IsMatch(n, @"\b(combien|quels?|quelles?|liste|how many|which|list|كم)\b") && !Regex.IsMatch(n, @"\b(envoie|envoyer|send|ارسل)\b")) return null;
        CanalMessage? canal = sms && !email ? CanalMessage.Sms : email && !sms ? CanalMessage.Email : null;
        bool A(params string[] mots) => mots.Any(m => n.Contains(Normaliser(m)));
        var objet =
            A("rappel de paiement", "relance", "relancer", "impaye", "paiement en retard", "retard de paiement", "echue", "payment reminder", "overdue", "unpaid", "remind",
                "تذكير بالدفع", "تذكير بالسداد", "متاخر", "غير مدفوع", "مستحق") ? ObjetMessage.RappelPaiement
            : A("remerci", "paiement recu", "reglement recu", "payment received", "thank", "شكر", "استلام الدفع") ? ObjetMessage.ConfirmationReglement
            : A("demande de prix", "demande de cotation", "price request", "request for quotation", "طلب سعر", "طلب عرض سعر") ? ObjetMessage.DemandePrix
            : A("bon de commande fournisseur", "commande fournisseur", "purchase order", "امر شراء") ? ObjetMessage.BonCommandeFournisseur
            : A("devis", "offre de prix", "quote", "quotation", "عرض سعر", "عرض السعر") ? ObjetMessage.Devis
            : A("bon de livraison", "livraison", "delivery", "تسليم", "توصيل") ? ObjetMessage.BonLivraison
            : A("avoir", "credit note", "اشعار دائن") ? ObjetMessage.Avoir
            : A("facture", "invoice", "فاتوره") ? ObjetMessage.Facture
            : A("commande", "order", "طلبيه", "طلب شراء") ? ObjetMessage.CommandeClient
            : A("contrat", "contract", "عقد") ? ObjetMessage.Contrat
            : A("prospect", "presentation", "decouvrir nos", "offre commerciale", "introduce", "عرض تجاري") ? ObjetMessage.Prospection
            : ObjetMessage.Libre;
        var num = Regex.Match(question, @"\b([A-Z]{1,4}[-/]?\d{2,4}[-/]?\d{2,6}(?:-AV\d+)?)\b");
        return new(canal, objet, num.Success ? num.Groups[1].Value : null, n.Trim());
    }

    /// <summary>Le nom du tiers figure-t-il dans la question normalisée ? (mots de 3 lettres et plus, formes juridiques ignorées).</summary>
    public static int Correspondance(string questionNormalisee, string? nom)
    {
        if (string.IsNullOrWhiteSpace(nom)) return 0;
        var nn = Normaliser(nom);
        if (nn.Length >= 3 && questionNormalisee.Contains(nn)) return 100 + nn.Length;
        var ignores = new HashSet<string> { "sarl", "suarl", "sa", "llc", "ltd", "ste", "societe", "company", "co", "the", "les", "des", "and", "et", "شركه" };
        var mots = Regex.Split(nn, @"[^\p{L}\p{N}]+").Where(m => m.Length >= 3 && !ignores.Contains(m)).ToList();
        if (mots.Count == 0) return 0;
        var trouves = mots.Count(m => Regex.IsMatch(questionNormalisee, $@"(^|[^\p{{L}}\p{{N}}]){Regex.Escape(m)}($|[^\p{{L}}\p{{N}}])"));
        return trouves == 0 ? 0 : trouves * 10 + (trouves == mots.Count ? 20 : 0);
    }
}
