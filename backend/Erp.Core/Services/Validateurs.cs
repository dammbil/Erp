using System.Numerics;
using System.Text.RegularExpressions;

namespace Erp.Core.Services;

/// <summary>Contrôles tunisiens : matricule fiscal, RIB 20 chiffres, IBAN.</summary>
public static partial class Validateurs
{
    // 1234567A/A/M/000 : identifiant + clé / code TVA / catégorie / n° établissement secondaire
    [GeneratedRegex(@"^(\d{7})([A-Z])(?:/?([ABDNP])/?([CEMNP])/?(\d{3}))?$")]
    private static partial Regex MfRegex();

    static string Nettoyer(string? v) => (v ?? "").ToUpperInvariant().Replace(" ", "").Replace("-", "/");

    public static bool MatriculeFiscalValide(string? mf) => MfRegex().IsMatch(Nettoyer(mf));

    public static string NormaliserMatriculeFiscal(string? mf)
    {
        var v = Nettoyer(mf);
        var m = MfRegex().Match(v);
        if (!m.Success) return v;
        return m.Groups[3].Success
            ? $"{m.Groups[1].Value}{m.Groups[2].Value}/{m.Groups[3].Value}/{m.Groups[4].Value}/{m.Groups[5].Value}"
            : $"{m.Groups[1].Value}{m.Groups[2].Value}";
    }

    /// <summary>Forme compacte (sans « / ») utilisée dans le XML TEIF.</summary>
    public static string MatriculeCompact(string? mf) => Nettoyer(mf).Replace("/", "");

    public static int CleRib(string rib18) => 97 - (int)(BigInteger.Parse(rib18) * 100 % 97);

    public static string? ErreurRib(string? rib, bool verifierCle)
    {
        var v = Regex.Replace(rib ?? "", @"\s", "");
        if (v.Length == 0) return null;
        if (!Regex.IsMatch(v, @"^\d{20}$")) return "Le RIB doit comporter 20 chiffres.";
        if (verifierCle && CleRib(v[..18]) != int.Parse(v[18..])) return "Clé RIB incorrecte.";
        return null;
    }

    static BigInteger IbanNum(string s) =>
        BigInteger.Parse(string.Concat(s.Select(c => char.IsDigit(c) ? c.ToString() : (c - 'A' + 10).ToString())));

    public static bool IbanValide(string? iban)
    {
        var v = Regex.Replace(iban ?? "", @"\s", "").ToUpperInvariant();
        if (!Regex.IsMatch(v, @"^[A-Z]{2}\d{2}[A-Z0-9]{10,30}$")) return false;
        return IbanNum(v[4..] + v[..4]) % 97 == 1;
    }

    public static string IbanDepuisRib(string rib)
    {
        var r = Regex.Replace(rib, @"\s", "");
        var cle = 98 - (int)(IbanNum(r + "TN00") % 97);
        return $"TN{cle:00}{r}";
    }
}
