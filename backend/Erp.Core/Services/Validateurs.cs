using System.Numerics;
using System.Text.RegularExpressions;

namespace Erp.Core.Services;

/// <summary>Contrôles tunisiens : matricule fiscal, RIB 20 chiffres, IBAN.</summary>
public static partial class Validateurs
{
    // 1234567A/A/M/000 : identifiant (7 chiffres) + clé / code TVA (A, B, D, N, P) / catégorie (C, E, M, N, P) / n° d'établissement secondaire
    [GeneratedRegex(@"^(\d{6,7})([A-Z])(?:([A-Z])([A-Z])(\d{3})?)?$")]
    private static partial Regex MfRegex();

    const string CodesTva = "ABDNP", Categories = "CEMNP";

    /// <summary>Saisie débarrassée des séparateurs (/, -, ., espaces), en majuscules.</summary>
    static string Nettoyer(string? v) => Regex.Replace((v ?? "").ToUpperInvariant(), @"[\s/\-\.\\_]", "");

    /// <summary>
    /// Décompose un matricule fiscal saisi librement : « 1850617R/A/M/000 », « 1850617 R A M 000 », « 1850617/R/A/M/000 »,
    /// « 1850617RAM000 », identifiant à 6 chiffres (complété d'un zéro), établissement absent (000), et code TVA / catégorie
    /// saisis dans l'ordre inverse (« R/M/A ») quand il n'y a pas d'ambiguïté.
    /// </summary>
    static (string Id, string Cle, string? Tva, string? Cat, string Etab)? Parties(string? mf)
    {
        var m = MfRegex().Match(Nettoyer(mf));
        if (!m.Success) return null;
        var id = m.Groups[1].Value.PadLeft(7, '0');
        var cle = m.Groups[2].Value;
        if (!m.Groups[3].Success) return (id, cle, null, null, "000");
        var (t, c) = (m.Groups[3].Value[0], m.Groups[4].Value[0]);
        if (!(CodesTva.Contains(t) && Categories.Contains(c)))
        {
            if (CodesTva.Contains(c) && Categories.Contains(t)) (t, c) = (c, t);
            else return null;
        }
        return (id, cle, t.ToString(), c.ToString(), m.Groups[5].Success ? m.Groups[5].Value : "000");
    }

    public static bool MatriculeFiscalValide(string? mf) => Parties(mf) != null;

    /// <summary>Explication d'un matricule refusé (vide s'il est valide).</summary>
    public static string? ErreurMatriculeFiscal(string? mf)
    {
        if (string.IsNullOrWhiteSpace(mf) || Parties(mf) != null) return null;
        var v = Nettoyer(mf);
        var m = Regex.Match(v, @"^(\d+)([A-Z]?)([A-Z]?)([A-Z]?)(\d*)$");
        if (!m.Success) return $"Matricule fiscal « {mf} » invalide : attendu 7 chiffres, la clé (lettre), le code TVA, la catégorie et le n° d'établissement, ex. 1234567A/A/M/000.";
        if (m.Groups[1].Value.Length is < 6 or > 7) return $"Matricule fiscal « {mf} » invalide : l'identifiant comporte 7 chiffres (ici {m.Groups[1].Value.Length}).";
        if (m.Groups[2].Value == "") return $"Matricule fiscal « {mf} » invalide : la lettre clé manque après les 7 chiffres.";
        if (m.Groups[3].Value != "" && m.Groups[4].Value == "") return $"Matricule fiscal « {mf} » invalide : code TVA et catégorie attendus (ex. A/M).";
        if (m.Groups[3].Value != "")
            return $"Matricule fiscal « {mf} » invalide : code TVA « {m.Groups[3].Value} » ou catégorie « {m.Groups[4].Value} » inconnus (code TVA : A, B, D, N ou P ; catégorie : M, P, C, N ou E).";
        if (m.Groups[5].Value.Length is > 0 and not 3) return $"Matricule fiscal « {mf} » invalide : le n° d'établissement comporte 3 chiffres (000 pour le siège).";
        return $"Matricule fiscal « {mf} » invalide (format 1234567A/A/M/000).";
    }

    /// <summary>Forme normalisée « 1234567A/A/M/000 » (ou « 1234567A » si seuls l'identifiant et la clé sont saisis).</summary>
    public static string NormaliserMatriculeFiscal(string? mf)
    {
        var p = Parties(mf);
        if (p == null) return (mf ?? "").Trim().ToUpperInvariant();
        var (id, cle, tva, cat, etab) = p.Value;
        return tva == null ? $"{id}{cle}" : $"{id}{cle}/{tva}/{cat}/{etab}";
    }

    // ---------------------------------------------------------------- Identifiant fiscal selon le pays
    public static bool Tunisie(string? pays) => string.Equals((pays ?? "").Trim(), "TN", StringComparison.OrdinalIgnoreCase);
    public static bool Jordanie(string? pays) => string.IsNullOrWhiteSpace(pays) || string.Equals(pays.Trim(), "JO", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Numéro fiscal jordanien (TIN de l'ISTD, رقم ضريبي) : chiffres seulement, de 6 à 15 (8 ou 9 en pratique).
    /// Les séparateurs saisis (espaces, tirets, points, barres) sont retirés.
    /// </summary>
    public static string? ErreurNumeroFiscalJo(string? tin)
    {
        if (string.IsNullOrWhiteSpace(tin)) return null;
        var v = Nettoyer(tin);
        if (!Regex.IsMatch(v, @"^\d+$")) return $"Numéro fiscal « {tin} » invalide : le numéro fiscal jordanien (TIN) ne comporte que des chiffres.";
        if (v.Length is < 6 or > 15) return $"Numéro fiscal « {tin} » invalide : 6 à 15 chiffres attendus (ici {v.Length}).";
        return null;
    }

    /// <summary>Contrôle de l'identifiant fiscal selon le pays du tiers ou de la société (TN matricule, JO TIN, autres pays libres).</summary>
    public static string? ErreurIdentifiantFiscal(string? valeur, string? pays) =>
        Tunisie(pays) ? ErreurMatriculeFiscal(valeur) : Jordanie(pays) ? ErreurNumeroFiscalJo(valeur) : null;

    public static bool IdentifiantFiscalValide(string? valeur, string? pays) =>
        !string.IsNullOrWhiteSpace(valeur) && ErreurIdentifiantFiscal(valeur, pays) == null;

    public static string NormaliserIdentifiantFiscal(string? valeur, string? pays) =>
        Tunisie(pays) ? NormaliserMatriculeFiscal(valeur) : Jordanie(pays) ? Nettoyer(valeur) : (valeur ?? "").Trim().ToUpperInvariant();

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
