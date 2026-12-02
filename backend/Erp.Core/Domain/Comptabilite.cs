namespace Erp.Core.Domain;

/// <summary>Nature d'un compte : détermine sa place dans le bilan ou l'état de résultat et le sens de son solde.</summary>
public enum NatureCompte { Actif, Passif, CapitauxPropres, Charge, Produit }

/// <summary>Compte du plan comptable (NC 01 en Tunisie ; plan IFRS usuel en Jordanie). Les sous-comptes héritent de la nature et de la rubrique.</summary>
public class CompteComptable : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string? LibelleArabe { get; set; }
    public NatureCompte Nature { get; set; }
    /// <summary>Rubrique des états financiers (ex. « Actifs courants / Clients et comptes rattachés »).</summary>
    public string Rubrique { get; set; } = "";
    /// <summary>Compte de tiers (clients, fournisseurs) : lignes rattachées à un tiers et lettrables.</summary>
    public bool Lettrable { get; set; }
    /// <summary>Compte de regroupement (classe, compte à 2 ou 3 chiffres) : pas d'écriture directe.</summary>
    public bool Titre { get; set; }
    public bool Actif { get; set; } = true;
}

public enum TypeJournal { Ventes, Achats, Banque, Caisse, OperationsDiverses, Paie, ANouveaux }

public class JournalComptable : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public TypeJournal Type { get; set; }
    public bool Actif { get; set; } = true;
}

public enum StatutExercice { Ouvert, Cloture }

public class ExerciceComptable : Entity
{
    public string Code { get; set; } = "";
    public DateOnly Debut { get; set; }
    public DateOnly Fin { get; set; }
    public StatutExercice Statut { get; set; }
    /// <summary>Dernier jour dont les écritures sont verrouillées (clôture mensuelle) ; null = aucune.</summary>
    public DateOnly? VerrouilleJusquau { get; set; }
    public DateTime? ClotureLe { get; set; }
    public string? CloturePar { get; set; }
}

public enum StatutEcriture { Brouillard, Validee }

/// <summary>Écriture : pièce équilibrée (Σ débit = Σ crédit), saisie manuelle ou générée depuis une pièce de l'ERP (clé de source unique).</summary>
public class EcritureComptable : Entity
{
    public string? Numero { get; set; }
    public int JournalId { get; set; }
    public JournalComptable? Journal { get; set; }
    public int ExerciceId { get; set; }
    public DateOnly Date { get; set; }
    public string Libelle { get; set; } = "";
    public string? Reference { get; set; }
    public StatutEcriture Statut { get; set; }
    /// <summary>Origine : Manuelle, FactureVente, FactureAchat, Reglement, PaiementFournisseur, Paie, Pos, ANouveaux, Cloture.</summary>
    public string Source { get; set; } = "Manuelle";
    public int? SourceId { get; set; }
    /// <summary>Clé unique de la pièce d'origine (ex. FV:125) : une pièce n'est comptabilisée qu'une fois.</summary>
    public string? CleSource { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public List<LigneEcriture> Lignes { get; set; } = new();
}

public class LigneEcriture : Entity
{
    public int EcritureId { get; set; }
    public int Ordre { get; set; }
    public int CompteId { get; set; }
    public string CompteCode { get; set; } = "";
    public int? TierId { get; set; }
    /// <summary>Compte auxiliaire du tiers à la date de l'écriture (grand livre et balance auxiliaires, export).</summary>
    public string? Auxiliaire { get; set; }
    public string Libelle { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public DateOnly? Echeance { get; set; }
    /// <summary>Code de lettrage (comptes de tiers) : lignes qui se soldent entre elles.</summary>
    public string? Lettrage { get; set; }
}

/// <summary>Comptes utilisés par la comptabilisation automatique (codes du plan), réglables par l'utilisateur.</summary>
public class ParametresComptables : Entity
{
    public string Clients { get; set; } = "411";
    public string Fournisseurs { get; set; } = "401";
    public string VentesMarchandises { get; set; } = "707";
    public string VentesServices { get; set; } = "705";
    public string Achats { get; set; } = "607";
    public string AchatsNonStockes { get; set; } = "606";
    public string TvaCollectee { get; set; } = "43671";
    public string TvaDeductible { get; set; } = "43666";
    public string TvaAPayer { get; set; } = "43651";
    public string CreditTva { get; set; } = "43667";
    public string TimbreVentes { get; set; } = "437";
    public string TimbreAchats { get; set; } = "6654";
    public string RetenueSubie { get; set; } = "4341";
    public string RetenueOperee { get; set; } = "432";
    public string Banque { get; set; } = "5321";
    public string Caisse { get; set; } = "5411";
    public string ValeursEncaissement { get; set; } = "531";
    public string Salaires { get; set; } = "640";
    public string ChargesSociales { get; set; } = "647";
    public string TaxesSalaires { get; set; } = "661";
    public string PersonnelRemunerations { get; set; } = "425";
    public string PersonnelAvances { get; set; } = "421";
    public string OrganismesSociaux { get; set; } = "45311";
    public string ImpotsRetenusSalaires { get; set; } = "432";
    public string TaxesSalairesAPayer { get; set; } = "437";
    public string ResultatBeneficiaire { get; set; } = "131";
    public string ResultatDeficitaire { get; set; } = "135";
    public string ResultatsReportes { get; set; } = "121";
    /// <summary>Plan chargé : TN (NC 01) ou JO (plan IFRS jordanien).</summary>
    public string Plan { get; set; } = "TN";
}
