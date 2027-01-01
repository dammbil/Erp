using Erp.Core.Domain;

namespace Erp.Core.Services;

public class ErreurBtp(string message) : Exception(message);

public record SyntheseChantier(decimal BudgetHt, decimal CoutDepensesHt, decimal CoutMateriauxHt,
    decimal CoutReelHt, decimal ResteBudgetHt, decimal MargePrevisionnelleHt, decimal MargeCouranteHt,
    decimal AvancementPct, int TachesTotal, int TachesTerminees, int TachesEnRetard, decimal CoutMainOeuvreHt = 0, decimal CoutMaterielHt = 0);

/// <summary>Suivi budgétaire : budget, réalisé, avancement, reste à faire estimé, coût et marge à terminaison.</summary>
public record TerminaisonBudget(decimal BudgetHt, decimal RealiseHt, decimal AvancementPct, decimal ResteAFaireHt, decimal CoutTerminaisonHt, decimal EcartHt);

public record PosteCumul(int PosteId, string Numero, decimal QuantiteMarche, decimal PrixUnitaireHt, decimal QuantiteCumulee, decimal QuantitePrecedente);
public record LigneDecompte(int PosteId, decimal CumulHt, decimal PrecedentHt, decimal MoisHt);
public record DecompteSituation(List<LigneDecompte> Lignes, decimal CumulHt, decimal PrecedentHt, decimal TravauxHt, decimal RemboursementAvanceHt,
    decimal PenalitesHt, decimal NetHt, decimal Tva, decimal Ttc, decimal RetenueGarantie, decimal NetAPayer);

/// <summary>Délais d'exécution : démarrage, fin contractuelle (délai + arrêts + prolongations), suspension en cours, retard à la date.</summary>
public record DelaisChantier(DateOnly Demarrage, DateOnly FinContractuelle, int DelaiJours, int JoursArret, int JoursProlongation, bool Suspendu,
    DateOnly? SuspenduDepuis, int JoursRetard);

/// <summary>Ordre de service pour le calcul des délais.</summary>
public record OrdreDelai(TypeOrdreService Type, DateOnly Date, int JoursProlongation = 0);

/// <summary>Terme de révision : coefficient, valeur de l'index au mois de base (I0) et au mois d'exécution (In).</summary>
public record TermeIndex(string Code, decimal Coefficient, decimal I0, decimal In);

public static class BtpCalculs
{
    // ───────────── Ordres de service et délais ─────────────

    /// <summary>
    /// Enchaînement des ordres de service : un seul démarrage, en premier ; un arrêt seulement hors suspension, une reprise seulement
    /// pendant une suspension ; dates croissantes ; une prolongation ajoute au moins un jour.
    /// </summary>
    public static void VerifierOrdres(IReadOnlyList<OrdreDelai> ordres)
    {
        var demarre = false; var suspendu = false; DateOnly? precedente = null;
        foreach (var o in ordres)
        {
            if (precedente != null && o.Date < precedente) throw new ErreurBtp("Les ordres de service se suivent dans l'ordre chronologique : la date précède celle de l'ordre précédent.");
            switch (o.Type)
            {
                case TypeOrdreService.Demarrage:
                    if (demarre) throw new ErreurBtp("L'ordre de service de démarrage existe déjà.");
                    demarre = true; break;
                case TypeOrdreService.Arret:
                    if (!demarre) throw new ErreurBtp("Un arrêt suppose un ordre de service de démarrage.");
                    if (suspendu) throw new ErreurBtp("Les travaux sont déjà arrêtés : enregistrez d'abord l'ordre de reprise.");
                    suspendu = true; break;
                case TypeOrdreService.Reprise:
                    if (!suspendu) throw new ErreurBtp("Une reprise suppose un ordre d'arrêt en cours.");
                    suspendu = false; break;
                case TypeOrdreService.Prolongation:
                    if (o.JoursProlongation <= 0) throw new ErreurBtp("Une prolongation de délai ajoute au moins un jour.");
                    break;
            }
            if (o.Type != TypeOrdreService.Prolongation && o.JoursProlongation != 0) throw new ErreurBtp("Seule une prolongation modifie le nombre de jours du délai.");
            precedente = o.Date;
        }
    }

    /// <summary>
    /// Délais d'exécution au <paramref name="au"/> : démarrage (OS de démarrage, à défaut début du chantier) ; fin contractuelle =
    /// démarrage + délai (à défaut fin prévue) + jours d'arrêt (un arrêt en cours compte jusqu'à la date) + prolongations ;
    /// retard = jours au-delà de la fin contractuelle, hors suspension en cours.
    /// </summary>
    public static DelaisChantier Delais(DateOnly debutChantier, DateOnly finPrevue, int delaiJours, IEnumerable<OrdreDelai> ordres, DateOnly au)
    {
        if (delaiJours < 0) throw new ErreurBtp("Le délai contractuel ne peut pas être négatif.");
        var liste = ordres.OrderBy(o => o.Date).ToList();
        var demarrage = liste.FirstOrDefault(o => o.Type == TypeOrdreService.Demarrage)?.Date ?? debutChantier;
        var arret = 0; DateOnly? depuis = null; var prolongation = 0;
        foreach (var o in liste)
        {
            if (o.Type == TypeOrdreService.Arret) depuis = o.Date;
            else if (o.Type == TypeOrdreService.Reprise && depuis != null) { arret += o.Date.DayNumber - depuis.Value.DayNumber; depuis = null; }
            else if (o.Type == TypeOrdreService.Prolongation) prolongation += o.JoursProlongation;
        }
        if (depuis != null && au > depuis) arret += au.DayNumber - depuis.Value.DayNumber;
        var baseFin = delaiJours > 0 ? demarrage.AddDays(delaiJours) : finPrevue;
        var fin = baseFin.AddDays(arret + prolongation);
        var retard = depuis != null ? 0 : Math.Max(0, au.DayNumber - fin.DayNumber);
        return new(demarrage, fin, delaiJours > 0 ? delaiJours : Math.Max(0, finPrevue.DayNumber - demarrage.DayNumber), arret, prolongation, depuis != null, depuis, retard);
    }

    // ───────────── Révision des prix ─────────────

    /// <summary>
    /// Coefficient de révision K = a + Σ bi × In / I0 (arrondi à 4 décimales) ; la part fixe a et les coefficients bi totalisent 1.
    /// </summary>
    public static decimal CoefficientRevision(decimal partFixe, IReadOnlyList<TermeIndex> termes)
    {
        if (partFixe < 0 || partFixe > 1) throw new ErreurBtp("La part fixe de la formule de révision est comprise entre 0 et 1.");
        if (termes.Count == 0) throw new ErreurBtp("La formule de révision comporte au moins un index.");
        if (termes.Any(t => t.Coefficient <= 0)) throw new ErreurBtp("Chaque coefficient de la formule de révision est positif.");
        if (Math.Abs(partFixe + termes.Sum(t => t.Coefficient) - 1) > 0.0001m)
            throw new ErreurBtp($"La part fixe et les coefficients totalisent {partFixe + termes.Sum(t => t.Coefficient):0.####} au lieu de 1.");
        foreach (var t in termes.Where(t => t.I0 <= 0 || t.In <= 0)) throw new ErreurBtp($"Index {t.Code} : valeur manquante ou nulle.");
        return Math.Round(partFixe + termes.Sum(t => t.Coefficient * t.In / t.I0), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>Révision des travaux du mois : travaux HT × (K − 1), au millime.</summary>
    public static decimal RevisionHt(decimal travauxHt, decimal coefficient) => Montant.A3(travauxHt * (coefficient - 1));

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
        IEnumerable<ConsommationChantier> consommations, DateOnly aujourdHui, IEnumerable<PointageChantier>? pointages = null)
    {
        var l = lots.ToList(); var t = taches.ToList();
        var budget = Montant.A3(l.Sum(x => x.BudgetHt));
        var dep = Montant.A3(depenses.Where(x => x.Statut == StatutCoutChantier.Validee).Sum(x => x.MontantHt));
        var mat = Montant.A3(consommations.Where(x => x.Statut == StatutCoutChantier.Validee).Sum(x => x.CoutTotalHt));
        var pv = (pointages ?? []).Where(x => x.Statut == StatutCoutChantier.Validee).ToList();
        var mo = Montant.A3(pv.Where(x => x.Type == TypePointage.MainOeuvre).Sum(x => x.MontantHt));
        var engins = Montant.A3(pv.Where(x => x.Type == TypePointage.Materiel).Sum(x => x.MontantHt));
        var reel = Montant.A3(dep + mat + mo + engins);
        return new(budget, dep, mat, reel, Montant.A3(budget - reel), Montant.A3(chantier.MontantMarcheHt - budget),
            Montant.A3(chantier.MontantMarcheHt - reel), Avancement(l), t.Count,
            t.Count(x => x.Statut == StatutTacheChantier.Terminee),
            EstClos(chantier.Statut) ? 0 : t.Count(x => x.Statut != StatutTacheChantier.Terminee && x.DateFin < aujourdHui), mo, engins);
    }

    // ───────────── Étude de prix et budget ─────────────

    /// <summary>Déboursé sec d'une unité d'ouvrage : Σ quantité × coût unitaire des composants, au millime.</summary>
    public static decimal DebourseSec(IEnumerable<ComposantOuvrage> composants)
    {
        var liste = composants.ToList();
        if (liste.Any(c => c.Quantite < 0 || c.CoutUnitaireHt < 0)) throw new ErreurBtp("Quantités et coûts des composants sont positifs.");
        return Montant.A3(liste.Sum(c => c.Quantite * c.CoutUnitaireHt));
    }

    /// <summary>Prix de vente unitaire HT : déboursé sec × coefficient de vente (≥ 1 habituellement, jamais nul).</summary>
    public static decimal PrixVente(decimal debourseSec, decimal coefficient)
    {
        if (coefficient <= 0 || coefficient > 10) throw new ErreurBtp("Le coefficient de vente est compris entre 0 et 10.");
        return Montant.A3(debourseSec * coefficient);
    }

    /// <summary>
    /// Coût horaire chargé d'un salarié : taux horaire, ou salaire mensuel ÷ (heures hebdomadaires × 52 / 12),
    /// majoré des charges patronales (%).
    /// </summary>
    public static decimal CoutHoraireCharge(decimal salaireMensuel, bool horaire, decimal tauxHoraire, decimal heuresHebdomadaires, decimal chargesPct)
    {
        if (heuresHebdomadaires <= 0) heuresHebdomadaires = 40;
        var brut = horaire ? tauxHoraire : salaireMensuel / (heuresHebdomadaires * 52 / 12);
        return Montant.A3(brut * (1 + chargesPct / 100));
    }

    /// <summary>
    /// Terminaison : reste à faire = budget × (1 − avancement) ; coût à terminaison = réalisé + reste à faire ;
    /// écart = budget − coût à terminaison (négatif : dépassement prévisible).
    /// </summary>
    public static TerminaisonBudget Terminaison(decimal budgetHt, decimal realiseHt, decimal avancementPct)
    {
        var av = Math.Clamp(avancementPct, 0, 100);
        var raf = Montant.A3(budgetHt * (100 - av) / 100);
        var cat = Montant.A3(realiseHt + raf);
        return new(Montant.A3(budgetHt), Montant.A3(realiseHt), av, raf, cat, Montant.A3(budgetHt - cat));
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
        decimal penalitesHt, decimal tauxTva, decimal retenuePct, decimal revisionHt = 0)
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
        // Révision des prix : s'ajoute aux travaux du mois (hors remboursement de l'avance et pénalités)
        var net = Montant.A3(travaux + revisionHt - remb - penalitesHt);
        var tva = Montant.A3(net * tauxTva / 100);
        var ttc = Montant.A3(net + tva);
        var retenue = Montant.A3(Math.Max(0, ttc) * retenuePct / 100);
        return new DecompteSituation(lignes, cumulHt, precedentHt, travaux, remb, Montant.A3(penalitesHt), net, tva, ttc, retenue, Montant.A3(ttc - retenue));
    }

    // ───────────── Planning : chemin critique ─────────────

    /// <summary>
    /// Méthode du chemin critique (jours calendaires, dates inclusives). Une tâche sans prédécesseur garde son début prévu ;
    /// sinon elle commence au plus tôt à sa date prévue et après les contraintes de ses prédécesseurs. Marge totale = début au plus tard − au plus tôt ;
    /// les tâches à marge nulle forment le chemin critique. Lève une erreur si les liens forment une boucle.
    /// </summary>
    public static Dictionary<int, OrdonnancementTache> CheminCritique(IEnumerable<TacheOrdo> taches, IEnumerable<LienOrdo> liens)
    {
        var t = taches.ToDictionary(x => x.Id);
        var l = liens.Where(x => t.ContainsKey(x.Predecesseur) && t.ContainsKey(x.Successeur)).ToList();
        var ordre = OrdreTopologique(t.Keys, l);
        int Duree(int id) => Math.Max(1, t[id].Fin.DayNumber - t[id].Debut.DayNumber + 1);
        var es = new Dictionary<int, int>(); var ef = new Dictionary<int, int>();
        foreach (var id in ordre)
        {
            var d = Duree(id); var debut = t[id].Debut.DayNumber;
            foreach (var x in l.Where(x => x.Successeur == id))
                debut = Math.Max(debut, x.Type switch
                {
                    TypeDependance.FinDebut => ef[x.Predecesseur] + 1 + x.Decalage,
                    TypeDependance.DebutDebut => es[x.Predecesseur] + x.Decalage,
                    _ => ef[x.Predecesseur] + x.Decalage - d + 1,
                });
            es[id] = debut; ef[id] = debut + d - 1;
        }
        var finProjet = ef.Count == 0 ? 0 : ef.Values.Max();
        var ls = new Dictionary<int, int>(); var lf = new Dictionary<int, int>();
        foreach (var id in Enumerable.Reverse(ordre))
        {
            var d = Duree(id); var fin = finProjet;
            foreach (var x in l.Where(x => x.Predecesseur == id))
                fin = Math.Min(fin, x.Type switch
                {
                    TypeDependance.FinDebut => ls[x.Successeur] - 1 - x.Decalage,
                    TypeDependance.DebutDebut => ls[x.Successeur] - x.Decalage + d - 1,
                    _ => lf[x.Successeur] - x.Decalage,
                });
            lf[id] = fin; ls[id] = fin - d + 1;
        }
        return ordre.ToDictionary(id => id, id => new OrdonnancementTache(id, DateOnly.FromDayNumber(es[id]), DateOnly.FromDayNumber(ef[id]),
            DateOnly.FromDayNumber(ls[id]), DateOnly.FromDayNumber(lf[id]), ls[id] - es[id], ls[id] - es[id] <= 0, es[id] > t[id].Debut.DayNumber));
    }

    /// <summary>Tri topologique (Kahn) ; une boucle de dépendances est refusée.</summary>
    public static List<int> OrdreTopologique(IEnumerable<int> ids, IReadOnlyCollection<LienOrdo> liens)
    {
        var noeuds = ids.OrderBy(x => x).ToList();
        var entrants = noeuds.ToDictionary(x => x, x => liens.Count(l => l.Successeur == x));
        var file = new Queue<int>(noeuds.Where(x => entrants[x] == 0)); var r = new List<int>();
        while (file.Count > 0)
        {
            var x = file.Dequeue(); r.Add(x);
            foreach (var l in liens.Where(l => l.Predecesseur == x)) if (--entrants[l.Successeur] == 0) file.Enqueue(l.Successeur);
        }
        if (r.Count != noeuds.Count) throw new ErreurBtp("Les dépendances forment une boucle : une tâche ne peut pas dépendre, même indirectement, d'elle-même.");
        return r;
    }

    // ───────────── Métrés ─────────────

    /// <summary>Quantité d'une ligne de métré : nombre × dimensions renseignées, au millième.</summary>
    public static decimal QuantiteMetre(decimal nombre, decimal? longueur, decimal? largeur, decimal? hauteur)
    {
        if (nombre == 0) throw new ErreurBtp("Le nombre d'une ligne de métré ne peut pas être nul.");
        if (longueur < 0 || largeur < 0 || hauteur < 0) throw new ErreurBtp("Les dimensions sont positives (déduisez avec un nombre négatif).");
        return Montant.A3(nombre * (longueur ?? 1) * (largeur ?? 1) * (hauteur ?? 1));
    }

    // ───────────── Sous-traitance ─────────────

    /// <summary>Décompte d'une situation de sous-traitance : cumul = marché × avancement, période = cumul − cumul précédent, retenue de garantie sur la période.</summary>
    public static DecompteSousTraitance DecompteSousTraitance(decimal montantContratHt, decimal avancementCumulePct, decimal cumulPrecedentHt, decimal retenuePct)
    {
        if (avancementCumulePct < 0 || avancementCumulePct > 100) throw new ErreurBtp("L'avancement cumulé est compris entre 0 et 100 %.");
        if (retenuePct < 0 || retenuePct > 10) throw new ErreurBtp("La retenue de garantie est comprise entre 0 et 10 %.");
        var cumul = Montant.A3(montantContratHt * avancementCumulePct / 100);
        var periode = Montant.A3(cumul - cumulPrecedentHt);
        if (periode <= 0) throw new ErreurBtp("L'avancement cumulé doit dépasser celui de la situation précédente.");
        var retenue = Montant.A3(periode * retenuePct / 100);
        return new(cumul, periode, retenue, Montant.A3(periode - retenue));
    }
}

public record TacheOrdo(int Id, DateOnly Debut, DateOnly Fin);
public record LienOrdo(int Predecesseur, int Successeur, TypeDependance Type, int Decalage);
/// <summary>Dates au plus tôt / au plus tard, marge totale, tâche critique ; Decalee : les dépendances repoussent la tâche au-delà de son début prévu.</summary>
public record OrdonnancementTache(int Id, DateOnly DebutTot, DateOnly FinTot, DateOnly DebutTard, DateOnly FinTard, int MargeJours, bool Critique, bool Decalee);
public record DecompteSousTraitance(decimal CumulHt, decimal PeriodeHt, decimal RetenueHt, decimal NetHt);
