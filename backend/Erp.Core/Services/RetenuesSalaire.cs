using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Retenue de cession due ce mois : montant demandé (mensualité ou % du net) et reste dû (null = sans limite).</summary>
public record CessionDue(int Id, TypeCession Type, DateOnly DateActe, decimal Demande, decimal? Reste);

/// <summary>Montant retenu pour une cession et montant non retenu faute de quotité disponible.</summary>
public record CessionRetenue(int Id, decimal Montant, decimal NonRetenu);

/// <summary>
/// Règles de retenue sur salaire : répartition des cessions et saisies dans la quotité cessible, jours ouvrables d'une mise à pied,
/// majoration des heures supplémentaires selon leur catégorie.
/// </summary>
public static class RetenuesSalaire
{
    /// <summary>
    /// Répartit les retenues dans le net disponible : pensions alimentaires d'abord (hors plafond), puis saisies-arrêts et
    /// oppositions par date d'acte, puis cessions volontaires ; ces dernières limitées ensemble à <paramref name="quotite"/> % du net.
    /// Le net laissé au salarié ne descend jamais sous <paramref name="netMinimum"/> ni sous zéro.
    /// </summary>
    public static List<CessionRetenue> Repartir(decimal netAvant, decimal quotite, decimal netMinimum, IEnumerable<CessionDue> dues)
    {
        var res = new List<CessionRetenue>();
        var disponible = Math.Max(0, netAvant - Math.Max(0, netMinimum));
        var plafond = Montant.A3(Math.Max(0, netAvant) * Math.Clamp(quotite, 0, 100) / 100m);
        static int Rang(TypeCession t) => t switch { TypeCession.PensionAlimentaire => 0, TypeCession.SaisieArret => 1, TypeCession.Opposition => 1, _ => 2 };
        foreach (var d in dues.OrderBy(x => Rang(x.Type)).ThenBy(x => x.DateActe).ThenBy(x => x.Id))
        {
            var voulu = Montant.A3(Math.Max(0, d.Reste is decimal r ? Math.Min(d.Demande, r) : d.Demande));
            var limite = d.Type == TypeCession.PensionAlimentaire ? disponible : Math.Min(disponible, plafond);
            var m = Montant.A3(Math.Min(voulu, limite));
            disponible -= m;
            if (d.Type != TypeCession.PensionAlimentaire) plafond -= m;
            res.Add(new CessionRetenue(d.Id, m, voulu - m));
        }
        return res;
    }

    /// <summary>Jours ouvrables entre deux dates incluses : hors jour de repos hebdomadaire et jours fériés.</summary>
    public static int JoursOuvrables(DateOnly du, DateOnly au, ISet<DateOnly>? feries = null, DayOfWeek repos = DayOfWeek.Sunday)
    {
        var n = 0;
        for (var d = du; d <= au; d = d.AddDays(1))
            if (d.DayOfWeek != repos && (feries == null || !feries.Contains(d))) n++;
        return n;
    }

    /// <summary>Majoration en % d'une catégorie d'heures sup. (régime de moins de 48 h : heures complémentaires à 25 %).</summary>
    public static decimal Majoration(ParametresPaie p, CategorieHeuresSup c, decimal heuresHebdo, decimal? propre = null) =>
        propre ?? c switch
        {
            CategorieHeuresSup.Complementaires => p.MajorationHeuresComplementaires,
            CategorieHeuresSup.ReposHebdomadaire => p.MajorationReposHebdo,
            CategorieHeuresSup.Ferie => p.MajorationFerieTravaille,
            CategorieHeuresSup.Nuit => p.MajorationHeuresSup + p.MajorationNuit,
            _ => p.MajorationHeuresSup,
        };

    public static string Libelle(CategorieHeuresSup c) => c switch
    {
        CategorieHeuresSup.Complementaires => "Heures complémentaires",
        CategorieHeuresSup.ReposHebdomadaire => "Heures sup. jour de repos",
        CategorieHeuresSup.Ferie => "Heures sup. jour férié",
        CategorieHeuresSup.Nuit => "Heures sup. de nuit",
        _ => "Heures supplémentaires",
    };

    public static string Libelle(TypeCession t) => t switch
    {
        TypeCession.SaisieArret => "Saisie-arrêt",
        TypeCession.PensionAlimentaire => "Pension alimentaire",
        TypeCession.Opposition => "Opposition",
        _ => "Cession sur salaire",
    };

    public static string Libelle(TypeSanction t) => t switch
    {
        TypeSanction.Avertissement => "Avertissement",
        TypeSanction.Blame => "Blâme",
        TypeSanction.MiseAPiedConservatoire => "Mise à pied conservatoire",
        TypeSanction.MiseAPiedDisciplinaire => "Mise à pied disciplinaire",
        TypeSanction.Mutation => "Mutation disciplinaire",
        TypeSanction.Retrogradation => "Rétrogradation",
        _ => "Licenciement",
    };

    /// <summary>Mensualités restantes d'un prêt : liste (mois aaaamm, montant) à partir de <paramref name="depuis"/>, en sautant les mois reportés.</summary>
    public static List<(int Mois, decimal Montant)> Echeancier(decimal reste, decimal mensualite, int depuis, Func<int, bool> reporte, int max = 240)
    {
        var l = new List<(int, decimal)>();
        if (mensualite <= 0) return l;
        var a = depuis / 100; var m = depuis % 100;
        for (var i = 0; reste > 0 && i < max; i++)
        {
            var cle = a * 100 + m;
            if (!reporte(cle))
            {
                var x = Montant.A3(Math.Min(mensualite, reste));
                l.Add((cle, x)); reste -= x;
            }
            if (++m > 12) { m = 1; a++; }
        }
        return l;
    }
}
