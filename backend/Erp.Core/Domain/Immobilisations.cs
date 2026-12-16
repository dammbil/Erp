namespace Erp.Core.Domain;

// Immobilisations : NCT 5 / IAS 16 (corporelles), NCT 6 / IAS 38 (incorporelles), IAS 36 (dépréciation), IAS 16.67-72 (décomptabilisation).

public enum NatureImmobilisation { Corporelle, Incorporelle, Financiere }

/// <summary>Mode d'amortissement : reflète le rythme de consommation des avantages économiques (IAS 16.60).</summary>
public enum MethodeAmortissement { Lineaire, Degressif, UnitesOeuvre, NonAmortissable }

/// <summary>En cours : acquise ou en construction, pas encore prête à l'emploi (non amortie). En service : amortie. Sortie : cédée, mise au rebut, perdue.</summary>
public enum StatutImmobilisation { EnCours, EnService, Sortie }

public enum ModeAcquisition { Achat, ProductionPropre, Apport, Don, Reprise, LocationFinancement }

public enum TypeSortie { Cession, MiseAuRebut, PerteOuVol }

public enum OrigineCout { Saisie, FactureAchat, OrdreTravail, Reprise, Stock }

public enum TypeEvenementImmobilisation
{
    Creation, MiseEnService, Affectation, AjoutCout, Depreciation, RepriseDepreciation, RevisionPlan, Dotation, Sortie, Inventaire, AnnulationSortie,
    AnnulationMiseEnService,
}

public enum ConstatInventaire { NonVerifie, Present, Deplace, Absent, Endommage }

public enum StatutInventaireImmo { EnCours, Cloture }

/// <summary>Catégorie (classe d'actifs, IAS 16.37) : comptes, mode et durée d'amortissement proposés.</summary>
public class CategorieImmobilisation : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public NatureImmobilisation Nature { get; set; }
    public MethodeAmortissement Methode { get; set; }
    /// <summary>Durée d'utilité proposée (mois).</summary>
    public int DureeMois { get; set; } = 60;
    /// <summary>Coefficient du dégressif (1,5 · 2 · 2,5 selon la durée).</summary>
    public decimal? Coefficient { get; set; }
    public string CompteImmobilisation { get; set; } = "";
    public string CompteAmortissement { get; set; } = "";
    /// <summary>Vide : compte de dotation par défaut du plan.</summary>
    public string? CompteDotation { get; set; }
    public string? CompteDepreciation { get; set; }
    /// <summary>Famille d'équipements GMAO proposée quand l'immobilisation crée son équipement.</summary>
    public int? FamilleEquipementId { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Immobilisation (fiche du registre) : de l'acquisition à la sortie.</summary>
public class Immobilisation : Entity
{
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public int CategorieId { get; set; }
    public CategorieImmobilisation? Categorie { get; set; }
    /// <summary>Composant d'une immobilisation (IAS 16.43 : durée d'utilité propre).</summary>
    public int? ParentId { get; set; }
    public StatutImmobilisation Statut { get; set; }
    public ModeAcquisition ModeAcquisition { get; set; }
    public DateOnly DateAcquisition { get; set; }
    public DateOnly? DateMiseEnService { get; set; }
    public int? FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public int? FactureAchatId { get; set; }
    public string? ReferencePiece { get; set; }
    /// <summary>Coût d'entrée = somme des éléments de coût (prix d'achat, frais directement attribuables, dépenses ultérieures capitalisées).</summary>
    public decimal ValeurBrute { get; set; }
    public decimal ValeurResiduelle { get; set; }
    public MethodeAmortissement Methode { get; set; }
    public int DureeMois { get; set; }
    public decimal? Coefficient { get; set; }
    /// <summary>Unités d'œuvre totales attendues (heures, km, cycles) : amortissement selon l'usage relevé sur l'équipement GMAO.</summary>
    public decimal? UnitesTotales { get; set; }
    /// <summary>Compteur de l'équipement à la mise en service (unités d'œuvre).</summary>
    public decimal? CompteurInitial { get; set; }
    /// <summary>Reprise d'un bien déjà amorti avant l'ERP : cumul à la date de reprise.</summary>
    public DateOnly? DateReprise { get; set; }
    public decimal AmortissementsAnterieurs { get; set; }
    /// <summary>Amortissements comptabilisés (dotations générées).</summary>
    public decimal CumulAmortissements { get; set; }
    /// <summary>Dépréciations nettes des reprises (IAS 36).</summary>
    public decimal CumulDepreciations { get; set; }
    // Affectation
    public int DepotId { get; set; }
    public int? ServiceId { get; set; }
    public int? ResponsableId { get; set; }
    public string? Localisation { get; set; }
    // Identification
    public string? NumeroSerie { get; set; }
    public string? Marque { get; set; }
    public string? Modele { get; set; }
    public DateOnly? FinGarantie { get; set; }
    public int? EquipementId { get; set; }
    public string? Notes { get; set; }
    // Sortie
    public DateOnly? DateSortie { get; set; }
    public TypeSortie? TypeSortie { get; set; }
    public decimal? PrixCession { get; set; }
    public int? AcheteurId { get; set; }
    public string? MotifSortie { get; set; }
    public decimal? ValeurNetteSortie { get; set; }
    public decimal? ResultatSortie { get; set; }
    public int? EcritureSortieId { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
    public List<ElementCoutImmobilisation> Couts { get; set; } = new();
}

/// <summary>Élément du coût : ligne de facture d'achat, frais accessoire, dépense capitalisée, ordre de travail amélioratif.</summary>
public class ElementCoutImmobilisation : Entity
{
    public int ImmobilisationId { get; set; }
    public DateOnly Date { get; set; }
    public string Libelle { get; set; } = "";
    public decimal Montant { get; set; }
    public OrigineCout Origine { get; set; }
    public int? FactureAchatId { get; set; }
    public int? LigneFactureAchatId { get; set; }
    public int? OrdreTravailId { get; set; }
    /// <summary>Bien ou pièce prélevé dans le stock d'un dépôt (sortie de type « Immobilisation », remise en stock si la fiche est supprimée).</summary>
    public int? ArticleId { get; set; }
    public int? DepotStockId { get; set; }
    public decimal? QuantiteStock { get; set; }
    /// <summary>Écriture de reclassement (facture déjà comptabilisée en charges) ou de production immobilisée.</summary>
    public int? EcritureId { get; set; }
}

/// <summary>Historique de la fiche : affectations, dépréciations, révisions du plan, sorties, inventaires.</summary>
public class EvenementImmobilisation : Entity
{
    public int ImmobilisationId { get; set; }
    public DateOnly Date { get; set; }
    public TypeEvenementImmobilisation Type { get; set; }
    public string Libelle { get; set; } = "";
    public decimal? Montant { get; set; }
    public int? DepotId { get; set; }
    public int? ServiceId { get; set; }
    public int? ResponsableId { get; set; }
    public string? Localisation { get; set; }
    /// <summary>Révision du plan (IAS 16.51) : nouvelle durée totale et valeur résiduelle, à compter de la date.</summary>
    public int? NouvelleDureeMois { get; set; }
    public decimal? NouvelleValeurResiduelle { get; set; }
    public int? EcritureId { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Génération des dotations d'une période : une écriture d'opérations diverses.</summary>
public class LotDotations : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Du { get; set; }
    public DateOnly Au { get; set; }
    public decimal Total { get; set; }
    public int Nombre { get; set; }
    public int? EcritureId { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
}

public class DotationImmobilisation : Entity
{
    public int ImmobilisationId { get; set; }
    public int? LotDotationsId { get; set; }
    public DateOnly Au { get; set; }
    public decimal Montant { get; set; }
    /// <summary>Dotation complémentaire de la sortie (jusqu'à la date de sortie).</summary>
    public bool Sortie { get; set; }
}

/// <summary>Inventaire physique des immobilisations (rapprochement registre / terrain).</summary>
public class InventaireImmobilisations : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Libelle { get; set; } = "";
    public int? DepotId { get; set; }
    public int? ServiceId { get; set; }
    public StatutInventaireImmo Statut { get; set; }
    public DateTime? ClotureLe { get; set; }
    public string? CloturePar { get; set; }
    public string? CreePar { get; set; }
    public List<LigneInventaireImmobilisation> Lignes { get; set; } = new();
}

public class LigneInventaireImmobilisation : Entity
{
    public int InventaireImmobilisationsId { get; set; }
    public int ImmobilisationId { get; set; }
    public Immobilisation? Immobilisation { get; set; }
    public ConstatInventaire Constat { get; set; }
    public int? DepotConstateId { get; set; }
    public int? ServiceConstateId { get; set; }
    public string? LocalisationConstatee { get; set; }
    public string? Commentaire { get; set; }
    public DateTime? VerifieLe { get; set; }
    public string? VerifiePar { get; set; }
}
