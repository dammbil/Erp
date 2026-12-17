namespace Erp.Core.Domain;

/// <summary>
/// Paramètres de la paie (une ligne). Branche Jordanie : sécurité sociale (SSC, loi 1/2014 modifiée), impôt sur le revenu
/// (loi 34/2014 modifiée par la loi 38/2018), contribution nationale, salaire minimum 290 JOD (2025 – 2027), Code du travail
/// (loi 8/1996 : 48 h, heures sup. +25 %, jours de repos et fériés +50 %). Le moteur tunisien reste disponible (Pays = « TN »).
/// </summary>
public class ParametresPaie : Entity
{
    /// <summary>Législation appliquée : « JO » Jordanie (défaut de la branche), « TN » Tunisie.</summary>
    public string Pays { get; set; } = "JO";

    // Sécurité sociale — SSC jordanienne : salarié 7,5 % (vieillesse 6,5 % + chômage 1 %),
    // employeur 14,25 % (vieillesse 11 % + accident du travail 2 % + maternité 0,75 % + chômage 0,5 %)
    public decimal TauxCnssSalarie { get; set; } = 6.5m;
    public decimal TauxPerteEmploiSalarie { get; set; } = 1m;
    public decimal TauxCnssPatronal { get; set; } = 13.75m;
    public decimal TauxPerteEmploiPatronal { get; set; } = 0.5m;
    /// <summary>Plafond mensuel du salaire soumis à la sécurité sociale (0 = aucun). SSC 2026 : 3 733 JOD, indexé chaque année.</summary>
    public decimal PlafondCnssMensuel { get; set; } = 3733m;
    /// <summary>Taxe de formation professionnelle (Tunisie ; 0 en Jordanie).</summary>
    public decimal TauxTfp { get; set; }
    public decimal TauxFoprolos { get; set; }
    /// <summary>Contrats sans cotisation sociale (salarié et employeur), codes séparés par des virgules.</summary>
    public string? ContratsSansCnss { get; set; } = "Stage";
    /// <summary>Contrats dont la part patronale est prise en charge par l'État.</summary>
    public string? ContratsSansCnssPatronale { get; set; }
    /// <summary>Contrats exonérés de taxes patronales.</summary>
    public string? ContratsSansTaxes { get; set; } = "Stage";

    // Impôt
    /// <summary>
    /// Barème annuel « seuil:taux » séparés par « ; ». Jordanie (loi 38/2018) : 5 % jusqu'à 5 000, 10 %, 15 %, 20 % par tranche
    /// de 5 000, 25 % jusqu'à 1 000 000, 30 % au-delà.
    /// </summary>
    public string BaremeIrpp { get; set; } = "0:5;5000:10;10000:15;15000:20;20000:25;1000000:30";
    /// <summary>Tunisie : contribution sociale de solidarité. Jordanie : contribution nationale (1 % au-delà de 200 000 JOD imposables).</summary>
    public decimal TauxCss { get; set; } = 1m;
    public decimal SeuilExonerationAnnuel { get; set; } = 200000m;
    /// <summary>Les cotisations salariales sont déduites du revenu imposable (oui en Tunisie ; non en Jordanie).</summary>
    public bool DeduireCotisationsImposable { get; set; }
    public decimal TauxFraisProfessionnels { get; set; }
    public decimal PlafondFraisProfessionnels { get; set; }
    /// <summary>Jordanie : exonération personnelle annuelle du contribuable.</summary>
    public decimal ExonerationPersonnelle { get; set; } = 9000m;
    /// <summary>Jordanie : exonération annuelle pour les personnes à charge (conjoint, enfants, parents), une seule fois par famille.</summary>
    public decimal ExonerationPersonnesACharge { get; set; } = 9000m;
    /// <summary>Jordanie : exonérations supplémentaires sur justificatifs (santé, études, loyer, intérêts du logement), plafond annuel.</summary>
    public decimal PlafondExonerationsSupplementaires { get; set; } = 3000m;
    public decimal DeductionChefFamille { get; set; }
    public decimal DeductionEnfant { get; set; }
    public int NbEnfantsMax { get; set; } = 4;
    public decimal DeductionEtudiant { get; set; }
    public decimal DeductionHandicape { get; set; }
    public decimal TauxDeductionParent { get; set; }
    public decimal PlafondDeductionParent { get; set; }

    // Salaire minimum et durée — Jordanie : 290 JOD par mois pour tous les secteurs (décision du 01/01/2025, gelé jusqu'à fin 2027)
    public decimal SmigMensuel48 { get; set; } = 290m;
    public decimal SmigMensuel40 { get; set; } = 290m;
    public decimal SmigHoraire48 { get; set; } = 1.394m;
    public decimal SmigHoraire40 { get; set; } = 1.673m;
    /// <summary>Jours du mois servant de base au salaire journalier (Jordanie : salaire mensuel / 30).</summary>
    public decimal JoursMois { get; set; } = 30m;

    // Majorations (en %) — Code du travail jordanien, art. 59
    public decimal MajorationHeuresSup { get; set; } = 25m;
    public decimal MajorationHeuresComplementaires { get; set; } = 25m;
    public decimal MajorationFerieTravaille { get; set; } = 50m;
    public decimal MajorationNuit { get; set; } = 0m;

    /// <summary>Arrondi du net à payer (0 = au fils, 0,1, 1…).</summary>
    public decimal ArrondiNet { get; set; }
    /// <summary>Les retenues pour absences injustifiées et absences non payées sont calculées depuis la présence.</summary>
    public bool RetenirAbsences { get; set; } = true;
    /// <summary>Les heures supplémentaires de la présence sont payées automatiquement.</summary>
    public bool PayerHeuresSup { get; set; } = true;

    /// <summary>Valeurs de la législation tunisienne (LF 2026, décret n° 67-2026) : à appliquer quand Pays = « TN ».</summary>
    public void AppliquerTunisie()
    {
        Pays = "TN"; TauxCnssSalarie = 9.18m; TauxPerteEmploiSalarie = 0.5m; TauxCnssPatronal = 16.57m; TauxPerteEmploiPatronal = 0.5m;
        PlafondCnssMensuel = 0; TauxTfp = 2m; TauxFoprolos = 1m; ContratsSansCnss = "Sivp,Stage"; ContratsSansCnssPatronale = "Karama";
        ContratsSansTaxes = "Sivp,Stage,Karama"; BaremeIrpp = "0:0;5000:15;10000:25;20000:30;30000:33;40000:36;50000:38;70000:40";
        TauxCss = 0.5m; SeuilExonerationAnnuel = 5000m; DeduireCotisationsImposable = true; TauxFraisProfessionnels = 10m; PlafondFraisProfessionnels = 2000m;
        ExonerationPersonnelle = 0; ExonerationPersonnesACharge = 0; PlafondExonerationsSupplementaires = 0;
        DeductionChefFamille = 300m; DeductionEnfant = 100m; NbEnfantsMax = 4; DeductionEtudiant = 1000m; DeductionHandicape = 2000m;
        TauxDeductionParent = 5m; PlafondDeductionParent = 150m; SmigMensuel48 = 554.736m; SmigMensuel40 = 470.251m; SmigHoraire48 = 2.667m;
        SmigHoraire40 = 2.713m; JoursMois = 26m; MajorationHeuresSup = 75m; MajorationHeuresComplementaires = 25m; MajorationFerieTravaille = 100m;
    }

    /// <summary>
    /// Les heures sup. de la présence ne sont payées qu'après approbation : elles sont reprises en saisies « à approuver »
    /// (Heures supplémentaires › Reprendre la présence) et seules les heures approuvées vont en paie.
    /// </summary>
    public bool ValiderHeuresSup { get; set; }
    /// <summary>Majoration des heures faites le jour de repos hebdomadaire (en %).</summary>
    public decimal MajorationReposHebdo { get; set; } = 100m;
    /// <summary>Alerte au-delà de ce nombre d'heures sup. dans l'année (0 = pas d'alerte).</summary>
    public decimal PlafondHeuresSupAnnuel { get; set; }

    // Cessions et saisies
    /// <summary>Plafond des cessions, saisies et oppositions en % du net (les pensions alimentaires ne sont pas plafonnées).</summary>
    public decimal QuotiteCessible { get; set; } = 50m;
    /// <summary>Net minimum laissé au salarié après toutes les retenues de cessions (0 = aucun).</summary>
    public decimal NetMinimumProtege { get; set; }
}

public enum TypeRubrique { Gain, Retenue, Cotisation }
public enum ModeRubrique { Montant, PourcentageBase, QuantiteTaux }

/// <summary>Rubrique de paie : prime, indemnité, avantage, retenue (avance, prêt, opposition…).</summary>
public class RubriquePaie : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public TypeRubrique Type { get; set; }
    public ModeRubrique Mode { get; set; }
    /// <summary>Montant par défaut, taux en % du salaire de base, ou taux unitaire selon le mode.</summary>
    public decimal Valeur { get; set; }
    public bool SoumisCnss { get; set; } = true;
    public bool SoumisIrpp { get; set; } = true;
    /// <summary>Prime non mensuelle (13e mois, fin d'année, bilan) : impôt calculé sans annualisation.</summary>
    public bool Exceptionnelle { get; set; }
    /// <summary>Proratisée selon les jours de présence (prime de présence, transport, panier).</summary>
    public bool Proratisee { get; set; }
    public bool AvantageNature { get; set; }
    public string? CompteComptable { get; set; }
    public int Ordre { get; set; } = 100;
    public bool Actif { get; set; } = true;
}

/// <summary>Élément permanent d'un employé (prime mensuelle fixe, indemnité, retenue récurrente).</summary>
public class ElementFixePaie : Entity
{
    public int EmployeId { get; set; }
    public int RubriqueId { get; set; }
    public RubriquePaie? Rubrique { get; set; }
    public decimal Montant { get; set; }
    public decimal? Quantite { get; set; }
    public DateOnly? Du { get; set; }
    public DateOnly? Au { get; set; }
    public string? Note { get; set; }
}

/// <summary>Élément variable d'un mois (prime exceptionnelle, commission, heures saisies, retenue ponctuelle).</summary>
public class ElementVariablePaie : Entity
{
    public int EmployeId { get; set; }
    public int Annee { get; set; }
    public int Mois { get; set; }
    public int RubriqueId { get; set; }
    public RubriquePaie? Rubrique { get; set; }
    public decimal Montant { get; set; }
    public decimal? Quantite { get; set; }
    public string? Note { get; set; }
    public string? Utilisateur { get; set; }
}

/// <summary>
/// Historique des salaires : chaque changement de salaire de base (ou de type de rémunération) avec sa date d'effet.
/// La paie prend, jour par jour, le salaire en vigueur ; les bulletins validés gardent le salaire de leur calcul.
/// </summary>
public class HistoriqueSalaire : Entity
{
    public int EmployeId { get; set; }
    public DateOnly DateEffet { get; set; }
    public decimal SalaireBase { get; set; }
    public string? TypeSalaire { get; set; }
    public decimal TauxHoraire { get; set; }
    public string? Motif { get; set; }
    public int? ContratTravailId { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

public enum TypePret { Avance, Pret }

/// <summary>Avance sur salaire ou prêt, remboursé par retenue mensuelle sur les bulletins.</summary>
public class PretSalarie : Entity
{
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public TypePret Type { get; set; }
    public DateOnly Date { get; set; }
    public decimal Montant { get; set; }
    public decimal Mensualite { get; set; }
    /// <summary>Premier mois de retenue (année * 100 + mois).</summary>
    public int DebutRetenue { get; set; }
    public decimal Rembourse { get; set; }
    public string? Motif { get; set; }
    public bool Solde { get; set; }
    /// <summary>Mois sans retenue (report d'échéance), « aaaamm » séparés par des virgules.</summary>
    public string? MoisReportes { get; set; }
    /// <summary>Remise des fonds à l'employé (exécution de l'ordre de paiement).</summary>
    public DateOnly? VerseLe { get; set; }
    public string? ModeVersement { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    public bool EstReporte(int cle) => (MoisReportes ?? "").Split(',', ';', ' ').Any(x => x.Trim() == cle.ToString());
}

public enum StatutPeriodePaie { Ouverte, Cloturee }

public class PeriodePaie : Entity
{
    public int Annee { get; set; }
    public int Mois { get; set; }
    public StatutPeriodePaie Statut { get; set; }
    public DateOnly? DatePaiement { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? ClotureLe { get; set; }
    public string? CloturePar { get; set; }
}

public enum StatutBulletin { Brouillon, Valide }

/// <summary>Bulletin de paie : situation de l'employé figée au calcul, totaux et lignes.</summary>
public class BulletinPaie : Entity
{
    public string Numero { get; set; } = "";
    public int PeriodePaieId { get; set; }
    public int Annee { get; set; }
    public int Mois { get; set; }
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public StatutBulletin Statut { get; set; }

    // Situation figée
    public string Matricule { get; set; } = "";
    public string NomComplet { get; set; } = "";
    public string? Cin { get; set; }
    public string? NumeroCnss { get; set; }
    public string? Service { get; set; }
    public string? Fonction { get; set; }
    public string? Categorie { get; set; }
    public string? Echelon { get; set; }
    public string? TypeContrat { get; set; }
    public string? SituationFamiliale { get; set; }
    public int EnfantsACharge { get; set; }
    public bool ChefDeFamille { get; set; }
    public DateOnly? DateEmbauche { get; set; }
    public string? TypeSalaire { get; set; }
    public decimal SalaireBase { get; set; }
    public decimal TauxHoraire { get; set; }
    public decimal HeuresHebdomadaires { get; set; }
    public string? ModePaiement { get; set; }
    public string? Rib { get; set; }

    // Temps
    public decimal JoursTravailles { get; set; }
    public decimal JoursAbsence { get; set; }
    public decimal JoursConges { get; set; }
    public decimal HeuresTravaillees { get; set; }
    public decimal HeuresSup { get; set; }
    public decimal HeuresNuit { get; set; }

    // Totaux
    public decimal Brut { get; set; }
    public decimal BaseCnss { get; set; }
    public decimal CnssSalarie { get; set; }
    public decimal BrutImposable { get; set; }
    public decimal FraisProfessionnels { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetImposable { get; set; }
    public decimal Irpp { get; set; }
    public decimal Css { get; set; }
    public decimal AutresRetenues { get; set; }
    public decimal NetAPayer { get; set; }
    public decimal CnssPatronal { get; set; }
    public decimal AccidentTravail { get; set; }
    public decimal Tfp { get; set; }
    public decimal Foprolos { get; set; }
    public decimal CoutEmployeur { get; set; }

    public bool Paye { get; set; }
    public DateOnly? PayeLe { get; set; }
    public string? Note { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CalculeLe { get; set; } = DateTime.UtcNow;
    public List<LigneBulletin> Lignes { get; set; } = [];
}

public class LigneBulletin : Entity
{
    public int BulletinPaieId { get; set; }
    public int Ordre { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public TypeRubrique Type { get; set; }
    public decimal? Base { get; set; }
    public decimal? Taux { get; set; }
    public decimal? Quantite { get; set; }
    public decimal Gain { get; set; }
    public decimal Retenue { get; set; }
    public decimal Patronal { get; set; }
    public bool SoumisCnss { get; set; }
    public bool SoumisIrpp { get; set; }
    public int? PretSalarieId { get; set; }
    public int? CessionSalaireId { get; set; }
    public int? SanctionDisciplinaireId { get; set; }
}
