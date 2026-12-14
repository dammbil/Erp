using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Période d'arrêt d'un équipement due à une défaillance (ordre de travail correctif).</summary>
public record ArretEquipement(DateTime Debut, DateTime? Fin, bool Defaillance = true);

/// <summary>
/// Indicateurs de maintenance (EN 15341) sur une période :
/// temps requis, heures d'arrêt, nombre de défaillances, MTBF, MTTR et disponibilité opérationnelle.
/// </summary>
public record IndicateursMaintenance(int Defaillances, decimal HeuresRequises, decimal HeuresArret, decimal HeuresBonFonctionnement,
    decimal? Mtbf, decimal? Mttr, decimal Disponibilite);

/// <summary>Règles de calcul de la GMAO, sans accès à la base : échéances, transitions d'états, coûts, indicateurs.</summary>
public static class GmaoCalculs
{
    /// <summary>Date d'échéance suivante d'un plan calendaire.</summary>
    public static DateOnly Ajouter(DateOnly depuis, PeriodiciteMaintenance p, decimal intervalle)
    {
        var n = (int)Math.Max(1, Math.Round(intervalle));
        return p switch
        {
            PeriodiciteMaintenance.Jours => depuis.AddDays(n),
            PeriodiciteMaintenance.Semaines => depuis.AddDays(7 * n),
            PeriodiciteMaintenance.Mois => depuis.AddMonths(n),
            PeriodiciteMaintenance.Annees => depuis.AddYears(n),
            _ => throw new ArgumentException("Un plan au compteur n'a pas d'échéance calendaire."),
        };
    }

    /// <summary>
    /// Recalcule la prochaine échéance après une réalisation (ou à la création, depuis la mise en service) :
    /// date de réalisation + intervalle pour un plan calendaire ; compteur relevé + intervalle pour un plan à l'usage.
    /// </summary>
    public static void Replanifier(PlanMaintenance plan, DateOnly realiseLe, decimal? compteur)
    {
        plan.DerniereDate = realiseLe;
        if (plan.Periodicite == PeriodiciteMaintenance.Compteur)
        {
            plan.DernierCompteur = compteur ?? plan.DernierCompteur ?? 0;
            plan.ProchainCompteur = plan.DernierCompteur + plan.Intervalle;
            plan.ProchaineDate = null;
        }
        else
        {
            plan.ProchaineDate = Ajouter(realiseLe, plan.Periodicite, plan.Intervalle);
            plan.ProchainCompteur = null;
        }
    }

    /// <summary>Le plan doit donner lieu à un ordre de travail (échéance atteinte, anticipation comprise).</summary>
    public static bool AGenerer(PlanMaintenance plan, DateOnly aujourdHui, decimal compteurActuel)
    {
        if (!plan.Actif) return false;
        if (plan.Periodicite == PeriodiciteMaintenance.Compteur)
            return plan.ProchainCompteur != null && compteurActuel >= plan.ProchainCompteur.Value - Math.Max(0, plan.Anticipation);
        return plan.ProchaineDate != null && plan.ProchaineDate.Value.AddDays(-(int)Math.Max(0, Math.Round(plan.Anticipation))) <= aujourdHui;
    }

    /// <summary>Échéance dépassée (date passée ou compteur atteint) : l'intervention est en retard.</summary>
    public static bool EnRetard(PlanMaintenance plan, DateOnly aujourdHui, decimal compteurActuel) =>
        plan.Actif && (plan.Periodicite == PeriodiciteMaintenance.Compteur
            ? plan.ProchainCompteur != null && compteurActuel >= plan.ProchainCompteur.Value
            : plan.ProchaineDate != null && plan.ProchaineDate.Value < aujourdHui);

    public static bool EstPreventif(TypeMaintenance t) =>
        t is TypeMaintenance.PreventiveSystematique or TypeMaintenance.PreventiveConditionnelle or TypeMaintenance.Reglementaire;

    public static bool EstCorrectif(TypeMaintenance t) => t is TypeMaintenance.CorrectiveCurative or TypeMaintenance.CorrectivePalliative;

    public static bool EstOuvert(StatutOrdreTravail s) =>
        s is StatutOrdreTravail.Brouillon or StatutOrdreTravail.Planifie or StatutOrdreTravail.EnCours or StatutOrdreTravail.AttentePieces;

    /// <summary>Passages d'état autorisés d'un ordre de travail.</summary>
    public static bool TransitionPermise(StatutOrdreTravail de, StatutOrdreTravail vers) => (de, vers) switch
    {
        (StatutOrdreTravail.Brouillon, StatutOrdreTravail.Planifie) => true,
        (StatutOrdreTravail.Brouillon or StatutOrdreTravail.Planifie or StatutOrdreTravail.AttentePieces, StatutOrdreTravail.EnCours) => true,
        (StatutOrdreTravail.Planifie or StatutOrdreTravail.EnCours, StatutOrdreTravail.AttentePieces) => true,
        (StatutOrdreTravail.EnCours, StatutOrdreTravail.Termine) => true,
        (StatutOrdreTravail.Termine, StatutOrdreTravail.EnCours) => true,          // réouverture avant clôture
        (StatutOrdreTravail.Termine, StatutOrdreTravail.Cloture) => true,
        (StatutOrdreTravail.Brouillon or StatutOrdreTravail.Planifie or StatutOrdreTravail.EnCours or StatutOrdreTravail.AttentePieces, StatutOrdreTravail.Annule) => true,
        _ => false,
    };

    /// <summary>
    /// Réception des travaux : un ordre issu d'une demande d'un utilisateur (pas d'une alarme de supervision) se clôture une fois les travaux
    /// validés par le demandeur, ou tacitement après le délai réglé (0 = jamais) compté depuis la fin de l'intervention.
    /// </summary>
    public static bool ValidationRequise(string? demandeur, bool automatique) => !automatique && !string.IsNullOrWhiteSpace(demandeur);
    public static DateTime? ValidationTacite(DateTime? fin, int taciteJours) => taciteJours > 0 && fin != null ? fin.Value.AddDays(taciteJours) : null;
    public static bool ValidationAcquise(bool requise, DateTime? valideLe, DateTime? fin, int taciteJours, DateTime maintenant) =>
        !requise || valideLe != null || ValidationTacite(fin, taciteJours) is { } t && t <= maintenant;

    /// <summary>Coût d'un ordre de travail : main d'œuvre + pièces consommées + prestations externes.</summary>
    public static void Totaliser(OrdreTravail ot)
    {
        foreach (var m in ot.MainOeuvre) m.Montant = Montant.A3(m.Heures * m.TauxHoraire);
        ot.CoutMainOeuvre = Montant.A3(ot.MainOeuvre.Sum(m => m.Montant));
        ot.CoutPieces = Montant.A3(ot.Pieces.Where(p => p.Statut == StatutPieceMaintenance.Consommee).Sum(p => p.CoutTotal));
        ot.CoutExterne = Montant.A3(ot.CoutsExternes.Sum(c => c.MontantHt));
        ot.CoutTotal = ot.CoutMainOeuvre + ot.CoutPieces + ot.CoutExterne;
    }

    /// <summary>Durée en heures (au centième) entre deux instants, bornée à la période.</summary>
    public static decimal Heures(DateTime debut, DateTime fin, DateTime periodeDebut, DateTime periodeFin)
    {
        var d = debut < periodeDebut ? periodeDebut : debut;
        var f = fin > periodeFin ? periodeFin : fin;
        return f <= d ? 0 : Math.Round((decimal)(f - d).TotalHours, 2);
    }

    /// <summary>
    /// Indicateurs EN 15341 sur une période, pour un équipement (ou un parc : temps requis multiplié par le nombre de biens).
    /// Temps requis = jours × heures d'exploitation par jour ; un arrêt en cours compte jusqu'à la fin de la période.
    /// Les arrêts sont mesurés en heures calendaires puis ramenés aux heures d'exploitation (× heures par jour / 24).
    /// MTBF = temps de bon fonctionnement / défaillances ; MTTR = heures d'arrêt / défaillances ;
    /// disponibilité = temps de bon fonctionnement / temps requis. MTTR : arrêts dus aux défaillances seulement.
    /// </summary>
    public static IndicateursMaintenance Indicateurs(IEnumerable<ArretEquipement> arrets, DateTime debut, DateTime fin,
        decimal heuresParJour, int nombreEquipements = 1)
    {
        if (fin <= debut) throw new ArgumentException("La fin de la période doit suivre son début.");
        heuresParJour = Math.Clamp(heuresParJour, 1, 24);
        var jours = (decimal)(fin - debut).TotalDays;
        var requis = Math.Round(jours * heuresParJour * Math.Max(1, nombreEquipements), 2);
        var liste = arrets.Where(a => a.Debut < fin && (a.Fin ?? fin) > debut).ToList();
        var arret = Math.Round(liste.Sum(a => Heures(a.Debut, a.Fin ?? fin, debut, fin)) * heuresParJour / 24m, 2);
        arret = Math.Min(arret, requis);
        var n = liste.Count(a => a.Defaillance);
        // MTTR : arrêts dus aux défaillances seulement (un arrêt planifié de préventif n'est pas une réparation)
        var arretPannes = Math.Min(arret, Math.Round(liste.Where(a => a.Defaillance).Sum(a => Heures(a.Debut, a.Fin ?? fin, debut, fin)) * heuresParJour / 24m, 2));
        var bon = requis - arret;
        return new IndicateursMaintenance(n, requis, arret, bon,
            n == 0 ? null : Math.Round(bon / n, 2),
            n == 0 ? null : Math.Round(arretPannes / n, 2),
            requis == 0 ? 100 : Math.Round(bon / requis * 100, 2));
    }
}
