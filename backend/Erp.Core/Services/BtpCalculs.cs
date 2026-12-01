using Erp.Core.Domain;

namespace Erp.Core.Services;

public class ErreurBtp(string message) : Exception(message);

public record SyntheseChantier(decimal BudgetHt, decimal CoutDepensesHt, decimal CoutMateriauxHt,
    decimal CoutReelHt, decimal ResteBudgetHt, decimal MargePrevisionnelleHt, decimal MargeCouranteHt,
    decimal AvancementPct, int TachesTotal, int TachesTerminees, int TachesEnRetard);

public static class BtpCalculs
{
    public static bool EstClos(StatutChantier statut) => statut is StatutChantier.Termine or StatutChantier.Annule;

    public static void VerifierTransition(StatutChantier actuel, StatutChantier cible)
    {
        var permis = (actuel, cible) switch
        {
            (StatutChantier.Brouillon, StatutChantier.Planifie) => true,
            (StatutChantier.Planifie, StatutChantier.EnCours) => true,
            (StatutChantier.EnCours, StatutChantier.Suspendu) => true,
            (StatutChantier.Suspendu, StatutChantier.EnCours) => true,
            (StatutChantier.EnCours, StatutChantier.Termine) => true,
            _ => false
        };
        if (!permis) throw new ErreurBtp("Ce changement d'état n'est pas autorisé pour le chantier.");
    }

    public static void VerifierAvancement(decimal pourcentage)
    {
        if (pourcentage < 0 || pourcentage > 100 || Montant.A3(pourcentage) != pourcentage)
            throw new ErreurBtp("L'avancement doit être compris entre 0 et 100, avec trois décimales au maximum.");
    }

    public static void VerifierTache(StatutTacheChantier statut, decimal pourcentage)
    {
        VerifierAvancement(pourcentage);
        if (!Enum.IsDefined(statut) || (statut == StatutTacheChantier.AFaire && pourcentage != 0)
            || (statut == StatutTacheChantier.Terminee && pourcentage != 100)
            || (statut is StatutTacheChantier.EnCours or StatutTacheChantier.Bloquee && pourcentage >= 100))
            throw new ErreurBtp("L'état et l'avancement de la tâche sont incohérents : à faire = 0 %, terminée = 100 %.");
    }

    /// <summary>Pondération par budget ; sans aucun budget, moyenne des lots. Sans lot, avancement nul.</summary>
    public static decimal Avancement(IEnumerable<LotChantier> lots)
    {
        var liste = lots.ToList();
        if (liste.Count == 0) return 0;
        var budget = liste.Sum(l => l.BudgetHt);
        return Montant.A3(budget > 0 ? liste.Sum(l => l.BudgetHt * l.AvancementPct) / budget : liste.Average(l => l.AvancementPct));
    }

    public static SyntheseChantier Synthese(Chantier chantier, IEnumerable<LotChantier> lots,
        IEnumerable<TacheChantier> taches, IEnumerable<DepenseChantier> depenses,
        IEnumerable<ConsommationChantier> consommations, DateOnly aujourdHui)
    {
        var l = lots.ToList(); var t = taches.ToList();
        var budget = Montant.A3(l.Sum(x => x.BudgetHt));
        var dep = Montant.A3(depenses.Where(x => x.Statut == StatutCoutChantier.Validee).Sum(x => x.MontantHt));
        var mat = Montant.A3(consommations.Where(x => x.Statut == StatutCoutChantier.Validee).Sum(x => x.CoutTotalHt));
        var reel = Montant.A3(dep + mat);
        return new(budget, dep, mat, reel, Montant.A3(budget - reel), Montant.A3(chantier.MontantMarcheHt - budget),
            Montant.A3(chantier.MontantMarcheHt - reel), Avancement(l), t.Count,
            t.Count(x => x.Statut == StatutTacheChantier.Terminee),
            EstClos(chantier.Statut) ? 0 : t.Count(x => x.Statut != StatutTacheChantier.Terminee && x.DateFin < aujourdHui));
    }
}
