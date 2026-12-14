using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Événement qui modifie la base amortissable à partir de sa date (IAS 16.51, IAS 36.63) : coût ajouté, dépréciation (+) ou reprise (−), révision de la durée ou de la valeur résiduelle, cumul imposé (reprise d'un bien déjà amorti).</summary>
public record AjustementAmortissement(DateOnly Date, decimal AjoutBrut = 0, decimal Depreciation = 0, int? NouvelleDureeMois = null,
    decimal? NouvelleResiduelle = null, decimal? CumulImpose = null);

/// <summary>Données d'amortissement d'une immobilisation. <c>Unites</c> : unités d'œuvre consommées depuis la mise en service, à la fin d'un jour.</summary>
public record ParametresAmortissement(MethodeAmortissement Methode, DateOnly Debut, decimal Brut, decimal Residuelle, int DureeMois, decimal? Coefficient,
    IReadOnlyList<AjustementAmortissement> Ajustements, decimal? UnitesTotales = null, Func<DateOnly, decimal>? Unites = null);

/// <summary>Ligne du plan d'amortissement (un exercice civil).</summary>
public record LignePlanAmortissement(int Annee, DateOnly Du, DateOnly Au, decimal ValeurDebut, decimal Dotation, decimal Cumul, decimal Depreciations, decimal ValeurNette);

/// <summary>Résultat d'une sortie (IAS 16.71 : résultat = produit net de cession − valeur comptable).</summary>
public record CalculSortie(decimal Brut, decimal Amortissements, decimal Depreciations, decimal ValeurNette, decimal Prix, decimal Resultat);

/// <summary>
/// Amortissement des immobilisations : linéaire au prorata des jours depuis la mise en service, dégressif (coefficient, prorata en mois
/// depuis le mois d'acquisition, bascule en linéaire), unités d'œuvre (compteur de l'équipement), non amortissable (terrains).
/// Les ajustements ouvrent un nouveau segment : la valeur amortissable restante est étalée sur la durée restante.
/// </summary>
public static class ImmoCalculs
{
    static decimal A3(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
    static int Jours(DateOnly du, DateOnly au) => au.DayNumber - du.DayNumber + 1;
    static int Mois(DateOnly du, DateOnly au) => (au.Year - du.Year) * 12 + au.Month - du.Month + 1;

    /// <summary>Dernier jour d'utilité : début + durée (mois) − 1 jour.</summary>
    public static DateOnly Fin(DateOnly debut, int dureeMois) => debut.AddMonths(Math.Max(1, dureeMois)).AddDays(-1);

    /// <summary>Coefficient fiscal usuel du dégressif selon la durée : 3-4 ans 1,5 ; 5-6 ans 2 ; plus de 6 ans 2,5 ; null en dessous de 3 ans.</summary>
    public static decimal? CoefficientDegressif(int dureeMois) => dureeMois < 36 ? null : dureeMois <= 48 ? 1.5m : dureeMois <= 72 ? 2m : 2.5m;

    /// <summary>Erreur de cohérence des données d'amortissement, ou null.</summary>
    public static string? Erreur(MethodeAmortissement m, decimal brut, decimal residuelle, int dureeMois, decimal? coefficient, decimal? unitesTotales)
    {
        if (brut < 0) return "La valeur brute ne peut pas être négative.";
        if (residuelle < 0 || residuelle > brut) return "La valeur résiduelle doit être comprise entre 0 et la valeur brute.";
        if (m == MethodeAmortissement.NonAmortissable) return null;
        if (dureeMois is < 1 or > 1200) return "Durée d'utilité : de 1 à 1 200 mois.";
        if (m == MethodeAmortissement.Degressif)
        {
            if (dureeMois < 36) return "Le dégressif demande une durée d'au moins 3 ans.";
            if (coefficient is not (> 1 and <= 5)) return "Coefficient du dégressif : supérieur à 1 (1,5 · 2 · 2,5).";
        }
        if (m == MethodeAmortissement.UnitesOeuvre && unitesTotales is not > 0) return "Indiquez les unités d'œuvre totales attendues (heures, km, cycles).";
        return null;
    }

    sealed record Segment(DateOnly Debut, decimal Base, DateOnly Fin, decimal UnitesDebut, int DureeTotaleMois);

    /// <summary>Amortissement d'un segment à la fin du jour <paramref name="x"/> (x ≥ début du segment).</summary>
    static decimal Segmente(ParametresAmortissement p, Segment s, DateOnly x, decimal? coefficient)
    {
        if (s.Base <= 0 || x < s.Debut) return 0;
        switch (p.Methode)
        {
            case MethodeAmortissement.NonAmortissable:
                return 0;
            case MethodeAmortissement.UnitesOeuvre:
            {
                var restantes = (p.UnitesTotales ?? 0) - s.UnitesDebut;
                if (restantes <= 0) return s.Base;
                var conso = (p.Unites?.Invoke(x) ?? 0) - s.UnitesDebut;
                return s.Base * Math.Clamp(conso / restantes, 0, 1);
            }
            case MethodeAmortissement.Degressif:
                return Degressif(s, x, (coefficient ?? 2m) * 12m / Math.Max(1, s.DureeTotaleMois));
            default:
                if (x >= s.Fin || s.Debut > s.Fin) return s.Base;
                return s.Base * Jours(s.Debut, x) / Jours(s.Debut, s.Fin);
        }
    }

    /// <summary>Dégressif : annuités par exercice civil (prorata en mois, mois d'acquisition compté), puis linéaire quand il devient supérieur.</summary>
    static decimal Degressif(Segment s, DateOnly x, decimal taux)
    {
        if (x >= s.Fin || s.Debut > s.Fin) return s.Base;
        var cumul = 0m;
        var vnc = s.Base;
        for (var a = s.Debut; a <= s.Fin; a = new DateOnly(a.Year + 1, 1, 1))
        {
            var b = new DateOnly(a.Year, 12, 31) < s.Fin ? new DateOnly(a.Year, 12, 31) : s.Fin;
            var m = Mois(a, b);
            var restants = Mois(a, s.Fin);
            var dot = b == s.Fin ? vnc : Math.Min(vnc, Math.Max(vnc * taux * m / 12m, vnc * m / restants));
            if (x <= b) return cumul + dot * Jours(a, x) / Jours(a, b);
            cumul += dot; vnc -= dot;
        }
        return s.Base;
    }

    /// <summary>État à la fin du jour : amortissement cumulé, brut et dépréciations (hors arrondi).</summary>
    public static (decimal Cumul, decimal Brut, decimal Depreciations) Etat(ParametresAmortissement p, DateOnly date)
    {
        if (date < p.Debut)
        {
            var avant = p.Ajustements.Where(a => a.Date <= date).ToList();
            return (avant.LastOrDefault(a => a.CumulImpose != null)?.CumulImpose ?? 0, p.Brut + avant.Sum(a => a.AjoutBrut), avant.Sum(a => a.Depreciation));
        }
        var brut = p.Brut; var resid = p.Residuelle; var cumul = 0m; var dep = 0m;
        var duree = p.DureeMois; var fin = Fin(p.Debut, duree);
        decimal U(DateOnly d) => p.Unites?.Invoke(d) ?? 0;
        // Ajustements antérieurs ou égaux au début : intégrés à la base initiale
        foreach (var a in p.Ajustements.Where(a => a.Date <= p.Debut).OrderBy(a => a.Date))
        {
            brut += a.AjoutBrut; dep += a.Depreciation;
            if (a.NouvelleDureeMois is { } nd) { duree = nd; fin = Fin(p.Debut, nd); }
            if (a.NouvelleResiduelle is { } nr) resid = nr;
            if (a.CumulImpose is { } ci) cumul = ci;
        }
        var seg = new Segment(p.Debut, Math.Max(0, brut - resid - cumul - dep), fin, 0, duree);
        var depart = cumul;
        foreach (var a in p.Ajustements.Where(a => a.Date > p.Debut && a.Date <= date).OrderBy(a => a.Date))
        {
            cumul = depart + Segmente(p, seg, a.Date.AddDays(-1), p.Coefficient);
            brut += a.AjoutBrut; dep += a.Depreciation;
            if (a.NouvelleDureeMois is { } nd) { duree = nd; fin = Fin(p.Debut, nd); }
            if (a.NouvelleResiduelle is { } nr) resid = nr;
            if (a.CumulImpose is { } ci) cumul = ci;
            var restant = Math.Max(0, brut - resid - cumul - dep);
            // Le dégressif reprend sur la durée restante avec le même coefficient (taux recalculé sur cette durée)
            seg = new Segment(a.Date, restant, fin, U(a.Date.AddDays(-1)), p.Methode == MethodeAmortissement.Degressif ? Math.Max(1, Mois(a.Date, fin)) : duree);
            depart = cumul;
        }
        cumul = depart + Segmente(p, seg, date, p.Coefficient);
        return (cumul, brut, dep);
    }

    /// <summary>Amortissement cumulé à la fin du jour, arrondi au millième.</summary>
    public static decimal Cumul(ParametresAmortissement p, DateOnly date) => A3(Etat(p, date).Cumul);

    /// <summary>Valeur nette comptable à la fin du jour : brut − amortissements − dépréciations.</summary>
    public static decimal ValeurNette(ParametresAmortissement p, DateOnly date)
    {
        var e = Etat(p, date);
        return A3(e.Brut - e.Cumul - e.Depreciations);
    }

    /// <summary>Dernier jour d'amortissement prévu (révisions comprises).</summary>
    public static DateOnly FinPrevue(ParametresAmortissement p)
    {
        var duree = p.Ajustements.Where(a => a.NouvelleDureeMois != null).OrderBy(a => a.Date).LastOrDefault()?.NouvelleDureeMois ?? p.DureeMois;
        return Fin(p.Debut, duree);
    }

    /// <summary>Plan par exercice civil, de la mise en service à la fin d'utilité (unités d'œuvre : jusqu'à l'exercice <paramref name="jusquA"/>).</summary>
    public static List<LignePlanAmortissement> Plan(ParametresAmortissement p, int? jusquA = null)
    {
        var l = new List<LignePlanAmortissement>();
        if (p.Methode == MethodeAmortissement.NonAmortissable) return l;
        var fin = FinPrevue(p);
        var derniere = p.Methode == MethodeAmortissement.UnitesOeuvre ? (jusquA ?? fin.Year) : Math.Min(fin.Year, jusquA ?? fin.Year);
        for (var an = p.Debut.Year; an <= derniere && an <= p.Debut.Year + 120; an++)
        {
            var du = an == p.Debut.Year ? p.Debut : new DateOnly(an, 1, 1);
            var au = new DateOnly(an, 12, 31);
            if (p.Methode != MethodeAmortissement.UnitesOeuvre && au > fin) au = fin;
            var avant = Etat(p, du.AddDays(-1));
            var apres = Etat(p, au);
            var dot = A3(apres.Cumul) - A3(avant.Cumul);
            l.Add(new(an, du, au, A3(avant.Brut - avant.Cumul - avant.Depreciations), A3(dot), A3(apres.Cumul), A3(apres.Depreciations),
                A3(apres.Brut - apres.Cumul - apres.Depreciations)));
        }
        return l;
    }

    /// <summary>Dotation d'une période : cumul théorique à la fin de la période − amortissements déjà comptabilisés.</summary>
    public static decimal Dotation(ParametresAmortissement p, DateOnly au, decimal dejaComptabilise) => Math.Max(0, Cumul(p, au) - dejaComptabilise);

    /// <summary>Résultat de sortie (méthode nette : plus-value en produit, moins-value en charge, IAS 16.68 / NC 01).</summary>
    public static CalculSortie Sortie(decimal brut, decimal amortissements, decimal depreciations, decimal prix)
    {
        var vnc = A3(brut - amortissements - depreciations);
        return new(A3(brut), A3(amortissements), A3(depreciations), vnc, A3(prix), A3(prix - vnc));
    }

    /// <summary>Unités consommées à une date à partir des relevés de compteur (dernier relevé connu), moins le compteur initial.</summary>
    public static decimal UnitesConsommees(IReadOnlyList<(DateOnly Date, decimal Valeur)> releves, decimal compteurInitial, DateOnly date)
    {
        var r = releves.Where(x => x.Date <= date).OrderBy(x => x.Date).LastOrDefault();
        return r == default ? 0 : Math.Max(0, r.Valeur - compteurInitial);
    }

    /// <summary>Répartition d'un montant en parts égales au millième (le dernier absorbe l'écart).</summary>
    public static List<decimal> Repartir(decimal montant, int parts)
    {
        var p = Math.Max(1, parts);
        var unite = Math.Floor(montant * 1000m / p) / 1000m;
        var r = Enumerable.Repeat(unite, p).ToList();
        r[^1] = A3(montant - unite * (p - 1));
        return r;
    }
}

/// <summary>Comptes par défaut des immobilisations selon le plan (TN : NC 01 ; JO : plan IFRS), réglables par catégorie.</summary>
public record ComptesImmo(string Dotations, string DotationsDepreciations, string ReprisesDepreciations, string ProduitsCessions, string ChargesCessions,
    string CreancesCessions, string EnCours, string ProductionImmobilisee);

public record CategorieImmoType(string Code, string Libelle, NatureImmobilisation Nature, MethodeAmortissement Methode, int DureeMois, string Compte, string Amortissement,
    string? Depreciation = null);

public static class PlansImmo
{
    public static ComptesImmo Comptes(string? plan) => string.Equals(plan, "JO", StringComparison.OrdinalIgnoreCase)
        ? new("541", "542", "429", "423", "561", "128", "116", "424")
        : new("6811", "6816", "7816", "736", "636", "467", "232", "722");

    public static CategorieImmoType[] Categories(string? plan) => string.Equals(plan, "JO", StringComparison.OrdinalIgnoreCase)
        ?
        [
            new("TER", "Terrains", NatureImmobilisation.Corporelle, MethodeAmortissement.NonAmortissable, 0, "1111", "1191"),
            new("BAT", "Bâtiments", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 600, "1112", "1192"),
            new("MAT", "Matériel et équipements", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 120, "1113", "1193"),
            new("VEH", "Véhicules", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 60, "1114", "1194"),
            new("MOB", "Mobilier et agencements", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 120, "1115", "1195"),
            new("INF", "Matériel informatique", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 48, "1116", "1196"),
            new("LOG", "Logiciels", NatureImmobilisation.Incorporelle, MethodeAmortissement.Lineaire, 36, "1121", "1197"),
        ]
        :
        [
            new("TER", "Terrains", NatureImmobilisation.Corporelle, MethodeAmortissement.NonAmortissable, 0, "221", "2821"),
            new("CON", "Constructions", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 240, "222", "2822", "2922"),
            new("ITM", "Installations techniques, matériel et outillage", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 120, "223", "2823", "2923"),
            new("TRA", "Matériel de transport", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 60, "224", "2824", "2924"),
            new("MOB", "Mobilier et matériel de bureau", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 120, "2281", "28281", "29281"),
            new("INF", "Matériel informatique", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 84, "2282", "28282", "29282"),
            new("AAI", "Agencements, aménagements, installations", NatureImmobilisation.Corporelle, MethodeAmortissement.Lineaire, 120, "2283", "28283", "29283"),
            new("LOG", "Logiciels", NatureImmobilisation.Incorporelle, MethodeAmortissement.Lineaire, 36, "213", "2813", "2913"),
        ];
}
