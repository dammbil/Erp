using System.Globalization;
using Erp.Core.Domain;

namespace Erp.Core.Services;

public class ErreurAnalytique(string message) : Exception(message);
public record PartAnalytique(int CentreId, decimal Pourcentage);
public record AllocationAnalytique(int CentreId, decimal Pourcentage, decimal Montant);

public static class AnalytiqueCalculs
{
    public static void VerifierMontant(decimal montant, bool zeroAutorise = false, bool positifSeulement = false)
    {
        if (montant < -999999999999m || montant > 999999999999m || (!zeroAutorise && montant == 0) || (positifSeulement && montant < 0)
            || Montant.A3(montant) != montant)
            throw new ErreurAnalytique("Le montant doit être valide, limité à trois décimales" + (positifSeulement ? " et positif ou nul." : "."));
    }

    public static void VerifierCompte(string code, NatureAnalytique nature)
    {
        if (!Enum.IsDefined(nature) || code.Length is < 2 or > 12 || code.Any(c => c < '0' || c > '9')
            || code[0] != (nature == NatureAnalytique.Charge ? '6' : '7'))
            throw new ErreurAnalytique("Le compte doit être numérique, de classe 6 pour une charge ou 7 pour un produit.");
    }

    public static void VerifierRepartition(IEnumerable<PartAnalytique>? repartition)
    {
        var parts = repartition?.ToList() ?? [];
        if (parts.Count is < 1 or > 100 || parts.Any(p => p is null || p.CentreId <= 0 || p.Pourcentage <= 0 || p.Pourcentage > 100 || Montant.A3(p.Pourcentage) != p.Pourcentage)
            || parts.Select(p => p.CentreId).Distinct().Count() != parts.Count || parts.Sum(p => p.Pourcentage) != 100m)
            throw new ErreurAnalytique("Choisissez des centres distincts avec des pourcentages positifs à trois décimales, dont la somme vaut exactement 100 %.");
    }

    /// <summary>Plus forts restes en millimes entiers, égalités départagées par centre. Aucune perte, y compris sur un avoir.</summary>
    public static IReadOnlyList<AllocationAnalytique> Repartir(decimal montant, IEnumerable<PartAnalytique> repartition)
    {
        VerifierMontant(montant);
        var saisie = repartition?.ToList() ?? [];
        VerifierRepartition(saisie);
        var parts = saisie.OrderBy(p => p.CentreId).ToList();
        var millimes = Math.Abs(montant) * 1000m;
        var lignes = parts.Select(p => new { Part = p, Exact = millimes * p.Pourcentage / 100m }).ToList();
        var entiers = lignes.ToDictionary(p => p.Part.CentreId, p => decimal.Floor(p.Exact));
        var reste = (int)(millimes - entiers.Values.Sum());
        foreach (var ligne in lignes.OrderByDescending(p => p.Exact - decimal.Floor(p.Exact)).ThenBy(p => p.Part.CentreId).Take(reste))
            entiers[ligne.Part.CentreId]++;
        var signe = Math.Sign(montant);
        return parts.Select(p => new AllocationAnalytique(p.CentreId, p.Pourcentage, signe * entiers[p.CentreId] / 1000m)).ToList();
    }

    public static string CelluleCsv(string? texte)
    {
        var t = texte ?? "";
        var debut = t.TrimStart();
        if (debut.Length > 0 && "=+-@".Contains(debut[0])) t = "'" + t;
        return "\"" + t.Replace("\"", "\"\"") + "\"";
    }

    public static string MontantCsv(decimal montant) => montant.ToString("0.000", CultureInfo.InvariantCulture);
}
