using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Mouvement de matériel loué : + sortie chez le client, − retour (quantités positives en entrée).</summary>
public record MouvementLocation(DateOnly Date, decimal Quantite, bool Retour);

public record PeriodeLocation(DateOnly Du, DateOnly Au);

public record CalculLigneLocation(decimal QuantiteJours, decimal Unites, decimal QuantiteMax, int Jours);

public static class LocationCalculs
{
    /// <summary>Quantité présente chez le client le jour <paramref name="d"/>.</summary>
    public static decimal QuantiteLe(IEnumerable<MouvementLocation> mvts, DateOnly d, bool jourRetourFacture) =>
        mvts.Sum(m => m.Retour
            ? (jourRetourFacture ? m.Date < d : m.Date <= d) ? -m.Quantite : 0
            : m.Date <= d ? m.Quantite : 0);

    /// <summary>
    /// Durée facturable d'une ligne sur la période : somme jour par jour de la quantité chez le client, convertie dans l'unité du tarif.
    /// Mois : chaque jour vaut 1 / (nombre de jours du mois calendaire), ou 1 / <paramref name="joursParMois"/> si renseigné.
    /// Forfait : 1 unité par article présent au moins un jour (quantité maximale de la période).
    /// </summary>
    public static CalculLigneLocation Calculer(IReadOnlyCollection<MouvementLocation> mvts, PeriodeLocation p, UniteLocation unite,
        bool jourRetourFacture = true, int joursParMois = 0, decimal minimum = 0)
    {
        decimal qj = 0, mois = 0, max = 0;
        var jours = 0;
        for (var d = p.Du; d <= p.Au; d = d.AddDays(1))
        {
            var q = Math.Max(0, QuantiteLe(mvts, d, jourRetourFacture));
            if (q <= 0) continue;
            jours++;
            qj += q;
            max = Math.Max(max, q);
            mois += q / (joursParMois > 0 ? joursParMois : DateTime.DaysInMonth(d.Year, d.Month));
        }
        var unites = unite switch
        {
            UniteLocation.Jour => qj,
            UniteLocation.Semaine => qj / 7m,
            UniteLocation.Mois => mois,
            _ => max,
        };
        unites = Math.Round(unites, 3, MidpointRounding.AwayFromZero);
        if (minimum > 0 && unites > 0 && max > 0 && unite != UniteLocation.Forfait && unites < minimum * max) unites = minimum * max;
        return new CalculLigneLocation(qj, unites, max, jours);
    }

    /// <summary>Période suivante à facturer selon la périodicité (la fin est plafonnée à <paramref name="finMax"/>).</summary>
    public static PeriodeLocation ProchainePeriode(DateOnly debut, PeriodiciteLocation per, DateOnly finMax)
    {
        var fin = per switch
        {
            PeriodiciteLocation.Mensuelle => new DateOnly(debut.Year, debut.Month, DateTime.DaysInMonth(debut.Year, debut.Month)),
            PeriodiciteLocation.Hebdomadaire => debut.AddDays(6),
            PeriodiciteLocation.Quotidienne => debut,
            _ => finMax,
        };
        return new PeriodeLocation(debut, fin < finMax ? fin : finMax);
    }

    public static string LibelleUnite(UniteLocation u, decimal n) => u switch
    {
        UniteLocation.Jour => n > 1 ? "jours" : "jour",
        UniteLocation.Semaine => n > 1 ? "semaines" : "semaine",
        UniteLocation.Mois => "mois",
        _ => "forfait",
    };

    public static decimal PrixArticle(Article a, UniteLocation u) => u switch
    {
        UniteLocation.Jour => a.PrixLocationJour,
        UniteLocation.Semaine => a.PrixLocationSemaine,
        UniteLocation.Mois => a.PrixLocationMois,
        _ => a.PrixLocationJour,
    };
}
