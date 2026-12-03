using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Erp.Core.Services;

/// <summary>
/// Traduction des textes produits par le serveur pour l'assistant (français → anglais / arabe).
/// Le français est la langue source : le texte, ou le gabarit d'une chaîne interpolée (« {0} facture(s) {1} »), sert de clé
/// dans Ressources/assistant-en.json et assistant-ar.json. La langue est celle de la requête en cours (<see cref="Langue"/>),
/// les valeurs insérées (montants, dates) sont mises en forme avec leur format d'origine, puis placées dans le gabarit traduit.
/// Un texte sans traduction reste en français.
/// </summary>
public static partial class Traduction
{
    static readonly AsyncLocal<string?> courante = new();
    static readonly ConcurrentDictionary<string, Dictionary<string, string>> dicos = new();

    public static readonly string[] Langues = ["fr", "en", "ar"];

    /// <summary>Langue de la requête en cours (fr par défaut).</summary>
    public static string Langue { get => courante.Value ?? "fr"; set => courante.Value = Langues.Contains(value) ? value : "fr"; }

    /// <summary>Culture des nombres et des dates (chiffres latins dans toutes les langues).</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Langue == "en" ? "en-GB" : "fr-FR");

    /// <summary>Nom de la langue, pour la consigne donnée au modèle d'IA.</summary>
    public static string NomLangue(string l) => l switch { "en" => "anglais", "ar" => "arabe", _ => "français" };

    /// <summary>Dictionnaire d'une langue (clé française → traduction), lu une fois dans les ressources de l'assemblage.</summary>
    public static IReadOnlyDictionary<string, string> Dictionnaire(string langue) => dicos.GetOrAdd(langue, l =>
    {
        using var s = typeof(Traduction).Assembly.GetManifestResourceStream($"Erp.Core.Ressources.assistant-{l}.json");
        if (s == null) return [];
        var d = JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? [];
        return d.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => Normaliser(x.Key), x => x.Value);
    });

    [GeneratedRegex(@"\{(\d+)(,[^}:]*)?(:[^}]*)?\}")] private static partial Regex Emplacement();
    [GeneratedRegex(@"\s+")] private static partial Regex Espaces();

    /// <summary>Clé d'un gabarit : emplacements sans format (« {0:dd/MM/yyyy} » → « {0} »), espaces simplifiés.</summary>
    public static string Normaliser(string s) => Espaces().Replace(Emplacement().Replace(s, "{$1}"), " ").Trim();

    static string Chercher(string langue, string texte)
    {
        if (langue == "fr" || string.IsNullOrWhiteSpace(texte)) return texte;
        var cle = Normaliser(texte);
        if (!Dictionnaire(langue).TryGetValue(cle, out var t)) return texte;
        // espaces de début et de fin conservés (textes assemblés par morceaux)
        var debut = texte[..(texte.Length - texte.TrimStart().Length)];
        var fin = texte[texte.TrimEnd().Length..];
        return debut + t + fin;
    }

    /// <summary>Traduit un texte fixe.</summary>
    public static string T(string texte) => Chercher(Langue, texte);

    /// <summary>Traduit un texte fixe vers une langue donnée.</summary>
    public static string T(string texte, string langue) => Chercher(langue, texte);

    /// <summary>Traduit une chaîne interpolée : gabarit traduit, valeurs mises en forme selon leur format d'origine.</summary>
    public static string F(FormattableString f)
    {
        var args = f.GetArguments();
        var formats = new string?[args.Length];
        foreach (Match m in Emplacement().Matches(f.Format))
        {
            var i = int.Parse(m.Groups[1].Value);
            if (i < formats.Length && m.Groups[3].Success) formats[i] = m.Groups[3].Value[1..];
        }
        var culture = Culture;
        var valeurs = args.Select((a, i) => a switch
        {
            null => "",
            IFormattable x => x.ToString(formats[i], culture),
            _ => a.ToString() ?? "",
        }).ToArray();
        var gabarit = Langue == "fr" ? f.Format : Chercher(Langue, Emplacement().Replace(f.Format, "{$1}"));
        return Remplir(gabarit, valeurs);
    }

    /// <summary>Remplace {0}, {1}… (avec ou sans format) par les valeurs, et {{ }} par des accolades.</summary>
    public static string Remplir(string gabarit, string[] valeurs)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < gabarit.Length; i++)
        {
            var c = gabarit[i];
            if (c == '{' && i + 1 < gabarit.Length && gabarit[i + 1] == '{') { sb.Append('{'); i++; continue; }
            if (c == '}' && i + 1 < gabarit.Length && gabarit[i + 1] == '}') { sb.Append('}'); i++; continue; }
            if (c == '{')
            {
                var fin = gabarit.IndexOf('}', i);
                var m = fin > 0 ? Emplacement().Match(gabarit, i, fin - i + 1) : Match.Empty;
                if (m.Success && m.Index == i)
                {
                    var n = int.Parse(m.Groups[1].Value);
                    sb.Append(n < valeurs.Length ? valeurs[n] : m.Value);
                    i = fin;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    static readonly HashSet<string> MotsAnglais = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "of", "what", "whats", "what's", "is", "are", "show", "list", "my", "how", "many", "much", "me", "give", "which", "who", "please", "and",
        "this", "last", "month", "year", "week", "today", "yesterday", "sales", "invoices", "invoice", "customers", "customer", "suppliers", "supplier",
        "employees", "employee", "names", "name", "products", "product", "items", "unpaid", "cash", "balance", "hello", "hi", "thanks", "thank",
        "you", "for", "in", "on", "with", "top", "best", "orders", "order", "purchases", "payments", "due", "overdue", "report", "all", "can",
        "do", "does", "where", "when", "why", "tell", "about", "get", "find", "current", "account", "accounts", "revenue", "profit", "margin", "bank",
        "salary", "payroll", "absences", "leave", "good", "morning", "evening", "bye", "help", "quotes", "quote", "deliveries", "delivery", "an", "to",
    };
    static readonly HashSet<string> MotsFrancais = new(StringComparer.OrdinalIgnoreCase)
    {
        "le", "la", "les", "des", "du", "de", "d", "l", "quel", "quelle", "quels", "quelles", "est", "sont", "liste", "montre", "affiche", "combien", "mes",
        "mon", "ma", "et", "ce", "cette", "mois", "année", "annee", "semaine", "aujourd", "hier", "ventes", "factures", "facture", "clients", "client",
        "fournisseurs", "fournisseur", "employés", "employes", "salariés", "noms", "nom", "articles", "article", "impayés", "impayes", "caisse", "solde",
        "bonjour", "bonsoir", "salut", "merci", "pour", "dans", "avec", "meilleurs", "commandes", "commande", "achats", "règlements", "reglements",
        "échus", "echus", "état", "etat", "tous", "toutes", "peux", "donne", "moi", "où", "quand", "pourquoi", "compte", "comptes", "chiffre", "affaires",
        "marge", "banque", "paie", "congés", "conges", "aide", "devis", "livraisons", "un", "une", "au", "aux", "en", "sur", "qui", "que", "quoi",
    };
    [GeneratedRegex(@"[؀-ۿ]")] private static partial Regex Arabe();
    [GeneratedRegex(@"[a-zA-ZÀ-ÿ']+")] private static partial Regex Mots();

    /// <summary>
    /// Langue de la réponse : celle de la question quand elle se reconnaît (écriture arabe, mots anglais ou français),
    /// sinon la langue de l'interface.
    /// </summary>
    public static string Detecter(string question, string? interfaceLangue)
    {
        var defaut = Langues.Contains(interfaceLangue ?? "") ? interfaceLangue! : "fr";
        if (Arabe().IsMatch(question)) return "ar";
        if (question.Any(c => "éèêàùçôîâûë".Contains(char.ToLowerInvariant(c)))) return "fr";
        int en = 0, fr = 0;
        foreach (Match m in Mots().Matches(question))
        {
            var mot = m.Value.Trim('\'');
            if (MotsAnglais.Contains(mot)) en++;
            if (MotsFrancais.Contains(mot)) fr++;
        }
        return en > fr ? "en" : fr > en ? "fr" : defaut;
    }
}
