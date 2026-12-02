namespace Erp.Core.Services;

public static class Montant
{
    /// <summary>Arrondi au millième (dinar jordanien : 1 000 fils ; dinar tunisien : 1 000 millimes).</summary>
    public static decimal A3(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    /// <summary>Décimales des coûts unitaires stockés (CMUP, coûts de lot, de série, de mouvement).</summary>
    public const int DecimalesCout = 6;
    /// <summary>Propriétés de coût unitaire conservées avec <see cref="DecimalesCout"/> décimales.</summary>
    public static readonly HashSet<string> ProprietesCout = ["CoutMoyen", "CoutMoyenApres", "CoutUnitaire", "CoutReception"];

    /// <summary>
    /// Arrondi d'un coût unitaire calculé (moyenne pondérée, coût de revient) : 6 décimales, sans dérive d'un calcul à l'autre.
    /// Un résidu d'arrondi (moins d'un millionième de dinar par rapport au millime) est ramené au millime : 74,9999997 → 75.
    /// </summary>
    public static decimal Cout(decimal v)
    {
        var r = Math.Round(v, DecimalesCout, MidpointRounding.AwayFromZero);
        var m = A3(r);
        return Math.Abs(r - m) <= 0.000001m ? m : r;
    }
}

/// <summary>Conversion d'un montant en toutes lettres (français), ex. « Mille deux cent dinars et cinq cents millimes ».</summary>
public static class MontantEnLettres
{
    static readonly string[] Unites =
    {
        "zéro", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf",
        "dix", "onze", "douze", "treize", "quatorze", "quinze", "seize", "dix-sept", "dix-huit", "dix-neuf"
    };
    static readonly Dictionary<int, string> Dizaines = new()
    {
        [2] = "vingt", [3] = "trente", [4] = "quarante", [5] = "cinquante", [6] = "soixante"
    };

    static string MoinsDe100(int n)
    {
        if (n < 20) return Unites[n];
        int d = n / 10, u = n % 10;
        if (d == 7) return u == 1 ? "soixante et onze" : "soixante-" + Unites[10 + u];
        if (d == 9) return "quatre-vingt-" + Unites[10 + u];
        if (d == 8) return u == 0 ? "quatre-vingts" : "quatre-vingt-" + Unites[u];
        var b = Dizaines[d];
        return u switch { 0 => b, 1 => b + " et un", _ => b + "-" + Unites[u] };
    }

    static string MoinsDe1000(int n, bool final)
    {
        int c = n / 100, r = n % 100;
        var parts = new List<string>();
        if (c == 1) parts.Add("cent");
        else if (c > 1) parts.Add(Unites[c] + " cent" + (r == 0 && final ? "s" : ""));
        if (r > 0)
        {
            var t = MoinsDe100(r);
            if (!final && t.EndsWith("quatre-vingts")) t = t[..^1];
            parts.Add(t);
        }
        return string.Join(" ", parts);
    }

    public static string Nombre(long n)
    {
        if (n == 0) return "zéro";
        if (n < 0) return "moins " + Nombre(-n);
        var parts = new List<string>();
        foreach (var (val, s, p) in new[] { (1_000_000_000L, "milliard", "milliards"), (1_000_000L, "million", "millions") })
        {
            var q = n / val; n %= val;
            if (q > 0) parts.Add($"{Nombre(q)} {(q == 1 ? s : p)}");
        }
        var m = n / 1000; n %= 1000;
        if (m > 0) parts.Add(m == 1 ? "mille" : MoinsDe1000((int)m, false) + " mille");
        if (n > 0) parts.Add(MoinsDe1000((int)n, true));
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Montant en lettres selon la devise : JOD « Mille dinars jordaniens et cinq cents fils », TND « … dinars et … millimes ».
    /// </summary>
    public static string EnLettres(decimal montant, string? codeDevise)
    {
        if (!string.Equals(codeDevise, "JOD", StringComparison.OrdinalIgnoreCase)) return Convertir(montant);
        var m = Montant.A3(montant);
        var entier = (long)Math.Truncate(m);
        var frac = (int)Math.Round((m - entier) * 1000);
        var txt = $"{Nombre(entier)} {(entier > 1 ? "dinars jordaniens" : "dinar jordanien")}";
        if (frac > 0) txt += $" et {Nombre(frac)} fils";
        return char.ToUpper(txt[0]) + txt[1..];
    }

    public static string Convertir(decimal montant, string devise = "dinar", string sousUnite = "millime")
    {
        var m = Montant.A3(montant);
        var entier = (long)Math.Truncate(m);
        var frac = (int)Math.Round((m - entier) * 1000);
        var txt = $"{Nombre(entier)} {devise}{(entier > 1 ? "s" : "")}";
        if (frac > 0) txt += $" et {Nombre(frac)} {sousUnite}{(frac > 1 ? "s" : "")}";
        return char.ToUpper(txt[0]) + txt[1..];
    }
}
