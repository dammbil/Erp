using Erp.Core.Domain;

namespace Erp.Core.Services;

public class ErreurBtp(string message) : Exception(message);

public record SyntheseChantier(decimal BudgetHt, decimal CoutDepensesHt, decimal CoutMateriauxHt,
    decimal CoutReelHt, decimal ResteBudgetHt, decimal MargePrevisionnelleHt, decimal MargeCouranteHt,
    decimal AvancementPct, int TachesTotal, int TachesTerminees, int TachesEnRetard);

public record PosteCumul(int PosteId, string Numero, decimal QuantiteMarche, decimal PrixUnitaireHt, decimal QuantiteCumulee, decimal QuantitePrecedente);
public record LigneDecompte(int PosteId, decimal CumulHt, decimal PrecedentHt, decimal MoisHt);
public record DecompteSituation(List<LigneDecompte> Lignes, decimal CumulHt, decimal PrecedentHt, decimal TravauxHt, decimal RemboursementAvanceHt,
    decimal PenalitesHt, decimal NetHt, decimal Tva, decimal Ttc, decimal RetenueGarantie, decimal NetAPayer);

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

    // ───────────── Marché et situations de travaux ─────────────

    /// <summary>Montant d'un poste du bordereau : quantité × prix unitaire HT, au millime.</summary>
    public static decimal MontantPoste(decimal quantite, decimal prixUnitaireHt) => Montant.A3(quantite * prixUnitaireHt);

    /// <summary>
    /// Pénalités de retard cumulées à la date de la situation : jours calendaires au-delà de la fin prévue × pénalité
    /// journalière, plafonnées à un pourcentage du marché.
    /// </summary>
    public static decimal PenalitesCumulees(DateOnly finPrevue, DateOnly au, decimal parJourHt, decimal plafondPct, decimal marcheHt)
    {
        var jours = au.DayNumber - finPrevue.DayNumber;
        if (jours <= 0 || parJourHt <= 0) return 0;
        var brut = jours * parJourHt;
        return Montant.A3(plafondPct > 0 ? Math.Min(brut, marcheHt * plafondPct / 100) : brut);
    }

    /// <summary>
    /// Décompte d'une situation : travaux du mois par différence des cumuls, remboursement de l'avance au prorata du cumul
    /// exécuté (avance × cumul / marché, moins ce qui est déjà remboursé), pénalités, TVA, puis retenue de garantie sur le TTC.
    /// </summary>
    public static DecompteSituation Decompte(IEnumerable<PosteCumul> postes, decimal marcheHt, decimal avanceHt, decimal avanceRembourseeHt,
        decimal penalitesHt, decimal tauxTva, decimal retenuePct)
    {
        var lignes = postes.Select(p =>
        {
            if (p.QuantiteCumulee < 0) throw new ErreurBtp($"Poste {p.Numero} : la quantité cumulée ne peut pas être négative.");
            if (p.QuantiteCumulee > p.QuantiteMarche)
                throw new ErreurBtp($"Poste {p.Numero} : {p.QuantiteCumulee} dépasse la quantité du marché ({p.QuantiteMarche}) ; passez un avenant.");
            var cumul = MontantPoste(p.QuantiteCumulee, p.PrixUnitaireHt);
            var prec = MontantPoste(p.QuantitePrecedente, p.PrixUnitaireHt);
            return new LigneDecompte(p.PosteId, cumul, prec, Montant.A3(cumul - prec));
        }).ToList();
        var cumulHt = Montant.A3(lignes.Sum(l => l.CumulHt));
        var precedentHt = Montant.A3(lignes.Sum(l => l.PrecedentHt));
        var travaux = Montant.A3(cumulHt - precedentHt);
        decimal remb = 0;
        if (avanceHt > 0 && marcheHt > 0)
        {
            var cible = Montant.A3(avanceHt * Math.Min(1, cumulHt / marcheHt));
            remb = Math.Clamp(Montant.A3(cible - avanceRembourseeHt), -avanceRembourseeHt, Montant.A3(avanceHt - avanceRembourseeHt));
        }
        if (penalitesHt < 0) throw new ErreurBtp("Les pénalités ne peuvent pas être négatives.");
        var net = Montant.A3(travaux - remb - penalitesHt);
        var tva = Montant.A3(net * tauxTva / 100);
        var ttc = Montant.A3(net + tva);
        var retenue = Montant.A3(Math.Max(0, ttc) * retenuePct / 100);
        return new DecompteSituation(lignes, cumulHt, precedentHt, travaux, remb, Montant.A3(penalitesHt), net, tva, ttc, retenue, Montant.A3(ttc - retenue));
    }
}
