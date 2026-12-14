using System.Text.RegularExpressions;
using Erp.Core.Domain;

namespace Erp.Core.Services;

public record PleinCalcul(DateTime Date, decimal Kilometrage, decimal Litres, bool PleinComplet);
public enum EtatEcheance { Valide, Proche, Expiree }

/// <summary>Règles du parc automobile sans dépendance : immatriculation, VIN, consommation, anomalies, échéances, permis.</summary>
public static partial class ParcCalculs
{
    [GeneratedRegex(@"\s+")] private static partial Regex Espaces();
    [GeneratedRegex(@"^(\d{1,3})\s*(TU|TN|تونس)\s*(\d{1,4})$")] private static partial Regex Tunisie();
    [GeneratedRegex(@"^(RS|NT|TRAC|CMD|CD|PAT|AA|ES|MD)\s*-?\s*(\d{1,6})$")] private static partial Regex Serie();
    [GeneratedRegex(@"^[A-HJ-NPR-Z0-9]{17}$")] private static partial Regex Vin17();

    /// <summary>
    /// Immatriculation en majuscules et espaces simples. Les formats tunisiens sont normalisés : « 123TU4567 » ou « 123 تونس 4567 »
    /// → « 123 TU 4567 », « RS123456 » → « RS 123456 » (régime suspendu, tracteurs…). Les autres formats (Jordanie, étranger) sont gardés.
    /// </summary>
    public static string NormaliserImmatriculation(string? saisie)
    {
        var t = Espaces().Replace((saisie ?? "").Trim().ToUpperInvariant(), " ");
        var m = Tunisie().Match(t.Replace("-", " "));
        if (m.Success) return $"{int.Parse(m.Groups[1].Value)} TU {int.Parse(m.Groups[3].Value)}";
        var s = Serie().Match(t);
        if (s.Success) return $"{s.Groups[1].Value} {int.Parse(s.Groups[2].Value)}";
        return t;
    }

    /// <summary>VIN (ISO 3779) : 17 caractères, chiffres et lettres sauf I, O et Q.</summary>
    public static bool VinValide(string? vin) => vin != null && Vin17().IsMatch(vin.Trim().ToUpperInvariant());

    /// <summary>
    /// Consommation (L/100 km) mesurée de plein complet à plein complet : les pleins partiels entre deux pleins complets s'ajoutent
    /// aux litres de l'intervalle. Renvoie, pour chaque plein, la consommation de l'intervalle qu'il clôt (null sinon).
    /// </summary>
    public static List<decimal?> Consommations(IReadOnlyList<PleinCalcul> pleins)
    {
        var r = new List<decimal?>();
        decimal? kmRef = null; decimal litres = 0;
        foreach (var p in pleins)
        {
            decimal? c = null;
            if (kmRef != null) litres += p.Litres;
            if (p.PleinComplet)
            {
                if (kmRef != null && p.Kilometrage > kmRef) c = Math.Round(litres * 100m / (p.Kilometrage - kmRef.Value), 2);
                kmRef = p.Kilometrage; litres = 0;
            }
            r.Add(c);
        }
        return r;
    }

    /// <summary>Consommation moyenne sur la période : litres entre le premier et le dernier plein complet / kilomètres parcourus.</summary>
    public static decimal? ConsommationMoyenne(IReadOnlyList<PleinCalcul> pleins)
    {
        var premier = -1; var dernier = -1;
        for (var i = 0; i < pleins.Count; i++) if (pleins[i].PleinComplet) { if (premier < 0) premier = i; dernier = i; }
        if (premier < 0 || dernier <= premier) return null;
        var km = pleins[dernier].Kilometrage - pleins[premier].Kilometrage;
        if (km <= 0) return null;
        var litres = pleins.Skip(premier + 1).Take(dernier - premier).Sum(p => p.Litres);
        return Math.Round(litres * 100m / km, 2);
    }

    /// <summary>Anomalies d'un plein : kilométrage en recul, quantité supérieure au réservoir, surconsommation par rapport à la référence.</summary>
    public static List<string> Anomalies(decimal? kmPrecedent, decimal km, decimal litres, decimal? reservoir, decimal? consommation, decimal? reference, decimal ecartPourcent)
    {
        var a = new List<string>();
        if (kmPrecedent != null && km < kmPrecedent) a.Add($"Kilométrage inférieur au précédent ({kmPrecedent:0} km)");
        if (reservoir is > 0 && litres > reservoir.Value * 1.05m) a.Add($"Quantité supérieure au réservoir ({reservoir:0.#} L)");
        if (consommation != null && reference is > 0 && consommation > reference.Value * (1 + ecartPourcent / 100m))
            a.Add($"Surconsommation : {consommation:0.##} L/100 km pour {reference:0.##} de référence");
        if (kmPrecedent != null && km - kmPrecedent > 3000) a.Add($"Plus de 3 000 km depuis le plein précédent");
        return a;
    }

    public static EtatEcheance Etat(DateOnly fin, DateOnly aujourdhui, int alerteJours) =>
        fin < aujourdhui ? EtatEcheance.Expiree : fin <= aujourdhui.AddDays(alerteJours) ? EtatEcheance.Proche : EtatEcheance.Valide;

    /// <summary>Deux périodes se chevauchent (fin nulle = en cours).</summary>
    public static bool Chevauche(DateTime d1, DateTime? f1, DateTime d2, DateTime? f2) =>
        d1 < (f2 ?? DateTime.MaxValue) && d2 < (f1 ?? DateTime.MaxValue);

    /// <summary>Catégorie de permis exigée : A (moto), B (tourisme, utilitaire ≤ 3,5 t), C (camion, utilitaire lourd), D (bus), E (remorque lourde).</summary>
    public static string? PermisExige(CategorieVehicule c, int? ptac) => c switch
    {
        CategorieVehicule.Moto => "A",
        CategorieVehicule.Tourisme => "B",
        CategorieVehicule.Utilitaire => ptac is > 3500 ? "C" : "B",
        CategorieVehicule.Camion => "C",
        CategorieVehicule.Bus => "D",
        CategorieVehicule.Remorque => ptac is > 750 ? "E" : "B",
        _ => null,
    };

    /// <summary>Le permis couvre la catégorie exigée (C ou D incluent B dans la pratique des entreprises ; E se combine : BE, CE…).</summary>
    public static bool PermisCouvre(string? categories, string? exige)
    {
        if (exige == null) return true;
        var c = (categories ?? "").ToUpperInvariant().Split([',', ';', ' ', '/'], StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (c.Contains(exige)) return true;
        return exige switch
        {
            "B" => c.Overlaps(["C", "C1", "D", "D1", "BE", "CE", "DE"]),
            "C" => c.Overlaps(["CE"]),
            "D" => c.Overlaps(["DE"]),
            "E" => c.Overlaps(["BE", "CE", "DE", "C1E", "D1E"]),
            _ => false,
        };
    }

    public static decimal? CoutKm(decimal cout, decimal km) => km > 0 ? Math.Round(cout / km, 3) : null;
}
