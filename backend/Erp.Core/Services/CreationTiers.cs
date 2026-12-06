using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Erp.Core.Services;

/// <summary>Fiche tiers décrite en langage naturel à l'assistant (« crée le client X mf … contact … mobile … »).</summary>
public record DemandeTiers(bool Client, bool Fournisseur, bool Prospect, string? Nom, string? MatriculeFiscal, string? Cin, string? FormeJuridique,
    string? Contact, string? Mobile, string? Telephone, string? Email, string? Adresse, string? Ville, decimal? RetenuePct, bool Actif);

/// <summary>
/// Reconnaissance d'une demande de création de client, fournisseur ou prospect (français, anglais, arabe, fautes de frappe
/// courantes comprises) et lecture des champs : nom, matricule fiscal, forme juridique, contact, mobile, email, adresse,
/// ville, taux de retenue à la source, actif. Rien n'est créé ici : l'assistant prépare une fiche que l'utilisateur valide.
/// </summary>
public static partial class CreationTiers
{
    static string Normaliser(string s)
    {
        var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC).Replace('أ', 'ا').Replace('إ', 'ا').Replace('ة', 'ه');
    }

    /// <summary>Lettres doublées réduites (« crrer », « creer » → « crer ») pour tolérer les fautes de frappe.</summary>
    static string Compacter(string s) => Regex.Replace(s, @"(\p{L})\1+", "$1");

    static readonly string[] Verbes =
        ["crer", "cre", "ajout", "ajoute", "nouveau", "nouvel", "nouvele", "enregistr", "cree", "create", "add", "new", "register", "انشى", "انشئ", "اضف", "سجل", "جديد"];
    static readonly (string Mot, int Role)[] Roles =
    [
        ("client", 1), ("clients", 1), ("customer", 1), ("fournisseur", 2), ("fournisseurs", 2), ("frs", 2), ("supplier", 2), ("vendor", 2),
        ("prospect", 3), ("prospects", 3), ("lead", 3), ("tiers", 0), ("عميل", 1), ("حريف", 1), ("زبون", 1), ("مورد", 2), ("مزود", 2),
    ];

    // Étiquettes qui terminent le nom ou la valeur précédente
    const string Etiquettes = @"m\.?\s?f\.?|matricule(?:\s+fiscal)?|identifiant\s+fiscal|code\s+tva|cin|contact|interlocuteur|responsable|mobile|gsm|portable|t[eé]l(?:[eé]phone)?|tel|phone|fax|e-?mail|courriel|mail|st[eé]|soci[eé]t[eé]|forme(?:\s+juridique)?|retenue|r\.?s\.?\s|adresse|address|ville|city|actif|active|inactif|inactive|bloqu[eé]";
    [GeneratedRegex(@"\b(?:" + Etiquettes + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex EtiquetteRegex();
    [GeneratedRegex(@"\b(\d{7}\s*[A-Za-z])(?:\s*[/.\- ]\s*([A-Za-z])\s*[/.\- ]\s*([A-Za-z])\s*[/.\- ]\s*(\d{3}))?\b")]
    private static partial Regex MfRegex();
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();
    [GeneratedRegex(@"\b(SUARL|SARL|SAS|SA|SNC|SCS|EURL|GIE|ETS|LLC|PLC|SPRL)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FormeRegex();

    /// <summary>Initiale en majuscule pour les mots tout en minuscules (« oxypro tunisie » → « Oxypro Tunisie », « MedSupply » inchangé).</summary>
    static string Majuscules(string s) => Regex.Replace(s, @"\b(\p{Ll})(\p{Ll}*)\b", m => m.Groups[1].Value.ToUpperInvariant() + m.Groups[2].Value);

    /// <summary>Demande de création reconnue, ou null (la question suit alors le routage habituel).</summary>
    public static DemandeTiers? Analyser(string question)
    {
        if (string.IsNullOrWhiteSpace(question)) return null;
        var n = Compacter(Normaliser(question));
        var mots = Regex.Split(n, @"[^\p{L}\p{N}]+").Where(m => m.Length > 0).ToList();
        // Un verbe de création avant un mot de rôle, dans les 4 mots qui précèdent
        int iRole = -1, role = -1;
        for (var i = 0; i < mots.Count && iRole < 0; i++)
        {
            var r = Roles.FirstOrDefault(x => Compacter(Normaliser(x.Mot)) == mots[i]);
            if (r.Mot == null) continue;
            if (mots.Skip(Math.Max(0, i - 4)).Take(Math.Min(i, 4)).Any(m => Verbes.Any(v => m.StartsWith(Compacter(v)))))
            { iRole = i; role = r.Role; }
        }
        if (iRole < 0) return null;
        // Questions (« combien de clients ai-je créés ») exclues
        if (Regex.IsMatch(n, @"\b(combien|quels?|quelles?|liste|how many|which|list|كم)\b")) return null;

        var mf = MfRegex().Match(question);
        string? matricule = null;
        if (mf.Success)
            matricule = (mf.Groups[1].Value.Replace(" ", "") + (mf.Groups[2].Success ? $"/{mf.Groups[2].Value}/{mf.Groups[3].Value}/{mf.Groups[4].Value}" : "")).ToUpperInvariant();
        var email = EmailRegex().Match(question) is { Success: true } e ? e.Value.ToLowerInvariant() : null;

        // Nom : après le mot de rôle (dans le texte d'origine), jusqu'à la première étiquette, au matricule ou à l'email
        string? nom = null;
        var roleOrig = Regex.Match(question, @"\b(" + string.Join("|", Roles.Select(r => Regex.Escape(r.Mot))) + @")\b", RegexOptions.IgnoreCase);
        if (roleOrig.Success)
        {
            var reste = question[(roleOrig.Index + roleOrig.Length)..];
            var fins = new List<int> { reste.Length };
            if (EtiquetteRegex().Match(reste) is { Success: true } et) fins.Add(et.Index);
            if (MfRegex().Match(reste) is { Success: true } m2) fins.Add(m2.Index);
            if (EmailRegex().Match(reste) is { Success: true } m3) fins.Add(m3.Index);
            if (Regex.Match(reste, @"[,;:\n]") is { Success: true } m4) fins.Add(m4.Index);
            nom = Regex.Replace(reste[..fins.Min()], @"^\s*(?:nomm[eé]e?|appel[eé]e?|named|called|:|-)\s*", "", RegexOptions.IgnoreCase).Trim(' ', '"', '«', '»', '\'', '.');
            nom = nom.Length < 2 ? null : Majuscules(nom);
        }

        string? Apres(string etiquettes, string valeur = @"[^\n,;]+?")
        {
            var m = Regex.Match(question, @"\b(?:" + etiquettes + @")\b\s*[:=]?\s*(" + valeur + @")(?=\s*\b(?:" + Etiquettes + @")\b|[,;\n]|$)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim(' ', '.', '"') : null;
        }
        string? Tel(string etiquettes) => Apres(etiquettes, @"\+?[\d][\d .\-]{6,18}\d") is { } t ? Regex.Replace(t, @"[^\d+]", "") : null;

        var contact = Apres("contact|interlocuteur|responsable");
        if (contact != null)
        {
            contact = Regex.Replace(contact, @"^(?:m\.|mr|mme|mlle|monsieur|madame)\s+", "", RegexOptions.IgnoreCase).Trim();
            if (contact.Length < 2 || EmailRegex().IsMatch(contact) || Regex.IsMatch(contact, @"^\+?\d")) contact = null;
            else contact = Majuscules(contact);
        }
        var forme = Apres(@"st[eé]|soci[eé]t[eé]|forme(?:\s+juridique)?", @"[A-Za-z]{2,6}") is { } f && FormeRegex().IsMatch(f) ? f.ToUpperInvariant()
            : FormeRegex().Match(question) is { Success: true } fr ? fr.Value.ToUpperInvariant() : null;
        if (nom != null && forme != null) nom = Regex.Replace(nom, @"\s+\b" + forme + @"\b$", "", RegexOptions.IgnoreCase).Trim();
        var cin = Apres("cin", @"\d{8}");

        decimal? retenue = null;
        var rs = Regex.Match(question, @"\b(?:retenue|r\.?s\.?|withholding|اقتطاع|خصم)\b[^\d%]{0,40}(\d{1,2}(?:[.,]\d{1,2})?)\s*%", RegexOptions.IgnoreCase);
        if (!rs.Success) rs = Regex.Match(question, @"(\d{1,2}(?:[.,]\d{1,2})?)\s*%\s*(?:de\s+)?(?:retenue|r\.?s\b)", RegexOptions.IgnoreCase);
        if (rs.Success && decimal.TryParse(rs.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var taux)) retenue = taux;

        var actif = !Regex.IsMatch(n, @"\b(inactif|inactive|desactive|bloque|blocked|غير نشط)\b");
        return new DemandeTiers(role is 1 or 0, role == 2, role == 3, nom, matricule, cin, forme, contact,
            Tel("mobile|gsm|portable|cell"), Tel(@"t[eé]l(?:[eé]phone)?|tel|phone|fixe"), email, Apres("adresse|address"), Apres("ville|city"), retenue, actif);
    }

    /// <summary>Simple confirmation (« créer », « oui crée-le ») sans autre information.</summary>
    public static bool EstConfirmation(string question)
    {
        var n = Compacter(Normaliser(question)).Trim(' ', '.', '!', '?');
        return Regex.IsMatch(n, @"^(oui|ok|d'?acord|valide[rz]?|confirme[rz]?|go|yes|نعم)?\s*(crer|cre|cree|creez|enregistre[rz]?|valide[rz]?|confirme[rz]?|create( it)?|save|انشئ|سجل)?\s*(le|la|it)?$")
               && n.Length > 0 && n.Length < 30;
    }
}
