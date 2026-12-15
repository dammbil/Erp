namespace Erp.Core.Domain;

/// <summary>
/// Paramètres de la paie tunisienne (une ligne) : taux CNSS, barème IRPP, CSS, déductions familiales, SMIG,
/// majorations, taxes patronales. Valeurs par défaut : loi de finances 2026 et décret n° 67-2026.
/// </summary>
public class ParametresPaie : Entity
{
    // Sécurité sociale (régime général non agricole)
    public decimal TauxCnssSalarie { get; set; } = 9.18m;
    public decimal TauxPerteEmploiSalarie { get; set; } = 0.5m;
    public decimal TauxCnssPatronal { get; set; } = 16.57m;
    public decimal TauxPerteEmploiPatronal { get; set; } = 0.5m;
    /// <summary>Taxe de formation professionnelle (1 % industries manufacturières, 2 % autres).</summary>
    public decimal TauxTfp { get; set; } = 2m;
    public decimal TauxFoprolos { get; set; } = 1m;
    /// <summary>Contrats sans cotisation CNSS (salarié et employeur), codes séparés par des virgules.</summary>
    public string? ContratsSansCnss { get; set; } = "Sivp,Stage";
    /// <summary>Contrats dont la part patronale est prise en charge par l'État.</summary>
    public string? ContratsSansCnssPatronale { get; set; } = "Karama";
    /// <summary>Contrats exonérés de TFP et FOPROLOS.</summary>
    public string? ContratsSansTaxes { get; set; } = "Sivp,Stage,Karama";

    // Impôt
    /// <summary>Barème annuel IRPP « seuil:taux » séparés par « ; » (LF 2025, en vigueur en 2026).</summary>
    public string BaremeIrpp { get; set; } = "0:0;5000:15;10000:25;20000:30;30000:33;40000:36;50000:38;70000:40";
    /// <summary>Contribution sociale de solidarité (0,5 % en 2026, 1 % de droit commun).</summary>
    public decimal TauxCss { get; set; } = 0.5m;
    public decimal SeuilExonerationAnnuel { get; set; } = 5000m;
    public decimal TauxFraisProfessionnels { get; set; } = 10m;
    public decimal PlafondFraisProfessionnels { get; set; } = 2000m;
    public decimal DeductionChefFamille { get; set; } = 300m;
    public decimal DeductionEnfant { get; set; } = 100m;
    public int NbEnfantsMax { get; set; } = 4;
    public decimal DeductionEtudiant { get; set; } = 1000m;
    public decimal DeductionHandicape { get; set; } = 2000m;
    public decimal TauxDeductionParent { get; set; } = 5m;
    public decimal PlafondDeductionParent { get; set; } = 150m;

    // Salaire minimum et durée
    public decimal SmigMensuel48 { get; set; } = 554.736m;
    public decimal SmigMensuel40 { get; set; } = 470.251m;
    public decimal SmigHoraire48 { get; set; } = 2.667m;
    public decimal SmigHoraire40 { get; set; } = 2.713m;
    /// <summary>Jours ouvrables d'un mois (base des retenues pour absence d'un salarié mensuel).</summary>
    public decimal JoursMois { get; set; } = 26m;

    // Majorations (en %)
    public decimal MajorationHeuresSup { get; set; } = 75m;
    public decimal MajorationHeuresComplementaires { get; set; } = 25m;
    public decimal MajorationFerieTravaille { get; set; } = 100m;
    public decimal MajorationNuit { get; set; } = 0m;

    /// <summary>Arrondi du net à payer (0 = au millime, 0,1, 1…).</summary>
    public decimal ArrondiNet { get; set; }
    /// <summary>Les retenues pour absences injustifiées et absences non payées sont calculées depuis la présence.</summary>
    public bool RetenirAbsences { get; set; } = true;
    /// <summary>Les heures supplémentaires de la présence sont payées automatiquement.</summary>
    public bool PayerHeuresSup { get; set; } = true;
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
