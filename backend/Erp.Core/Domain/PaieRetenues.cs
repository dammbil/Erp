namespace Erp.Core.Domain;

// ====================================================================== Cessions et saisies sur salaire

public enum TypeCession { CessionVolontaire, SaisieArret, PensionAlimentaire, Opposition }
public enum StatutCession { Active, Suspendue, Soldee, Levee }

/// <summary>
/// Cession sur salaire (volontaire, au profit d'une banque ou d'un organisme), saisie-arrêt ou opposition (décision de justice),
/// pension alimentaire : retenue mensuelle (montant fixe ou % du net) versée au bénéficiaire jusqu'au total dû.
/// Les pensions alimentaires passent en premier et hors plafond ; les autres retenues sont limitées à la quotité cessible du net.
/// </summary>
public class CessionSalaire : Entity
{
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public TypeCession Type { get; set; }
    public string Beneficiaire { get; set; } = "";
    public string? BeneficiaireRib { get; set; }
    public string? BeneficiaireAdresse { get; set; }
    /// <summary>N° de l'acte, du jugement ou du dossier.</summary>
    public string? Reference { get; set; }
    public string? Juridiction { get; set; }
    public DateOnly DateActe { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Total à retenir (vide : sans limite de montant, ex. pension alimentaire).</summary>
    public decimal? MontantTotal { get; set; }
    /// <summary>Retenue mensuelle fixe (ignorée si un pourcentage est saisi).</summary>
    public decimal Mensualite { get; set; }
    /// <summary>Retenue en % du net à payer avant cessions (0 = montant fixe).</summary>
    public decimal Pourcentage { get; set; }
    /// <summary>Premier mois de retenue (année * 100 + mois), dernier mois facultatif.</summary>
    public int DebutRetenue { get; set; }
    public int? FinRetenue { get; set; }
    public decimal Retenu { get; set; }
    public StatutCession Statut { get; set; }
    public DateOnly? DateLevee { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Remboursement d'un prêt ou d'une avance hors paie (espèces, chèque, virement, déduction du solde de tout compte).</summary>
public class RemboursementPret : Entity
{
    public int PretSalarieId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public decimal Montant { get; set; }
    public string? Mode { get; set; }
    public string? Note { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

// ====================================================================== Heures supplémentaires

public enum CategorieHeuresSup { Supplementaires, Complementaires, ReposHebdomadaire, Ferie, Nuit }
public enum StatutHeuresSup { Demandee, Approuvee, Refusee }

/// <summary>
/// Heures supplémentaires saisies (ou reprises de la présence) puis approuvées : seules les heures approuvées sont payées,
/// au taux majoré de leur catégorie (ou au taux propre saisi).
/// </summary>
public class HeuresSupSaisie : Entity
{
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public DateOnly Date { get; set; }
    public decimal Heures { get; set; }
    public CategorieHeuresSup Categorie { get; set; }
    /// <summary>Majoration propre en % (vide : celle des paramètres de paie pour la catégorie).</summary>
    public decimal? Majoration { get; set; }
    public string? Motif { get; set; }
    public StatutHeuresSup Statut { get; set; }
    /// <summary>« Saisie » ou « Presence » (reprise des heures sup. calculées par la présence).</summary>
    public string Source { get; set; } = "Saisie";
    public string? DecidePar { get; set; }
    public DateTime? DecideLe { get; set; }
    public string? CommentaireDecision { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

// ====================================================================== Discipline

public enum TypeSanction { Avertissement, Blame, MiseAPiedConservatoire, MiseAPiedDisciplinaire, Mutation, Retrogradation, Licenciement }
public enum StatutSanction { Brouillon, Notifiee, Annulee }

/// <summary>
/// Sanction disciplinaire et procédure (faits, convocation, entretien, décision, notification). Une mise à pied sans salaire
/// est retenue sur la paie pour ses jours ouvrables ; ces jours ne sont pas comptés en absence. Une mise à pied annulée
/// après paie est remboursée en rappel sur le mois ouvert suivant.
/// </summary>
public class SanctionDisciplinaire : Entity
{
    public string Numero { get; set; } = "";
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public TypeSanction Type { get; set; }
    public DateOnly DateFaits { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Faits { get; set; } = "";
    public DateOnly? DateConvocation { get; set; }
    public DateOnly? DateEntretien { get; set; }
    public string? CompteRenduEntretien { get; set; }
    public DateOnly DateDecision { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateNotification { get; set; }
    /// <summary>Mise à pied : du … au … (inclus).</summary>
    public DateOnly? Du { get; set; }
    public DateOnly? Au { get; set; }
    public bool SansSalaire { get; set; } = true;
    public string? Decision { get; set; }
    public StatutSanction Statut { get; set; }
    public string? MotifAnnulation { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    public bool EstMiseAPied => Type is TypeSanction.MiseAPiedConservatoire or TypeSanction.MiseAPiedDisciplinaire;
}
