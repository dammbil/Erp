namespace Erp.Core.Domain;

/// <summary>
/// Poste de travail (centre de charge) : machine, ligne ou atelier. Ses taux horaires valorisent le temps passé sur les opérations
/// (coût machine + coût de main-d'œuvre × nombre d'opérateurs).
/// </summary>
public class PosteTravail : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal CoutHoraireMachine { get; set; }
    public decimal CoutHoraireMainOeuvre { get; set; }
    public decimal NbOperateurs { get; set; } = 1;
    /// <summary>Heures disponibles par jour (charge / capacité).</summary>
    public decimal CapaciteHeuresJour { get; set; } = 8;
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
}

/// <summary>
/// Nomenclature (BOM) et gamme : composants consommés et opérations à réaliser pour fabriquer <see cref="Quantite"/> unités de l'article.
/// </summary>
public class Nomenclature : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    /// <summary>Quantité produite par la nomenclature (lot de fabrication de référence).</summary>
    public decimal Quantite { get; set; } = 1;
    /// <summary>Frais fixes par ordre (réglage, outillage…), repris dans les frais de l'OF.</summary>
    public decimal FraisFixes { get; set; }
    /// <summary>Frais variables par unité produite (énergie, emballage…).</summary>
    public decimal FraisUnitaires { get; set; }
    public bool ParDefaut { get; set; } = true;
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
    public List<ComposantNomenclature> Composants { get; set; } = new();
    public List<OperationNomenclature> Operations { get; set; } = new();
}

public class ComposantNomenclature : Entity
{
    public int NomenclatureId { get; set; }
    public int Ordre { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    /// <summary>Quantité pour la quantité de la nomenclature.</summary>
    public decimal Quantite { get; set; }
    /// <summary>Perte prévue (%) ajoutée à la quantité à consommer.</summary>
    public decimal PertePct { get; set; }
    public string? Notes { get; set; }
}

public class OperationNomenclature : Entity
{
    public int NomenclatureId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    public int PosteTravailId { get; set; }
    public PosteTravail? PosteTravail { get; set; }
    /// <summary>Temps de préparation (réglage) par ordre, en minutes.</summary>
    public decimal TempsPreparationMin { get; set; }
    /// <summary>Temps opératoire pour la quantité de la nomenclature, en minutes.</summary>
    public decimal TempsMin { get; set; }
    public string? Instructions { get; set; }
}

public enum StatutOrdreFabrication { Brouillon, Confirme, EnCours, Termine, Annule }
public enum StatutOperationOf { AFaire, EnCours, Terminee }

/// <summary>
/// Ordre de fabrication : consomme des composants en stock (dépôt des composants), mesure le temps réel par opération,
/// enregistre les frais réels et entre le produit fini (dépôt de production) à son coût de revient réel.
/// </summary>
public class OrdreFabrication : Entity
{
    public string Numero { get; set; } = "";
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int? NomenclatureId { get; set; }
    public Nomenclature? Nomenclature { get; set; }
    public decimal Quantite { get; set; }
    public decimal QuantiteProduite { get; set; }
    public decimal QuantiteRebut { get; set; }
    public int DepotComposantsId { get; set; }
    public int DepotProduitId { get; set; }
    public int? ZoneProduitId { get; set; }
    public DateOnly DatePrevue { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateTime? DateDebut { get; set; }
    public DateTime? DateFin { get; set; }
    public StatutOrdreFabrication Statut { get; set; } = StatutOrdreFabrication.Brouillon;
    public int Priorite { get; set; } = 1;
    public string? Responsable { get; set; }
    /// <summary>Commande ou document d'origine (référence libre).</summary>
    public string? Origine { get; set; }
    public string? NumeroLot { get; set; }
    public DateOnly? DateExpiration { get; set; }
    public string? NumerosSerie { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    /// <summary>Coût prévu (nomenclature valorisée au coût moyen, temps prévus, frais prévus).</summary>
    public decimal CoutPrevu { get; set; }
    public decimal CoutComposants { get; set; }
    public decimal CoutMachine { get; set; }
    public decimal CoutMainOeuvre { get; set; }
    public decimal CoutFrais { get; set; }
    public decimal CoutTotal { get; set; }
    public decimal CoutUnitaire { get; set; }

    public List<ComposantOf> Composants { get; set; } = new();
    public List<OperationOf> Operations { get; set; } = new();
    public List<TempsOf> Temps { get; set; } = new();
    public List<FraisOf> Frais { get; set; } = new();
}

public class ComposantOf : Entity
{
    public int OrdreFabricationId { get; set; }
    public int Ordre { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public decimal QuantitePrevue { get; set; }
    public decimal QuantiteConsommee { get; set; }
    /// <summary>Lot imposé (sinon FEFO / FIFO) ; n° de série pour les composants suivis.</summary>
    public int? LotId { get; set; }
    public string? NumerosSerie { get; set; }
    public decimal CoutUnitaire { get; set; }
    public decimal CoutTotal { get; set; }
}

public class OperationOf : Entity
{
    public int OrdreFabricationId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    public int PosteTravailId { get; set; }
    public PosteTravail? PosteTravail { get; set; }
    public decimal TempsPrevuMin { get; set; }
    /// <summary>Temps réel saisi à la main (minutes) ; sinon somme des pointages.</summary>
    public decimal? TempsReelSaisiMin { get; set; }
    public StatutOperationOf Statut { get; set; } = StatutOperationOf.AFaire;
    /// <summary>Taux figés à la création de l'OF.</summary>
    public decimal CoutHoraireMachine { get; set; }
    public decimal CoutHoraireMainOeuvre { get; set; }
    public decimal NbOperateurs { get; set; } = 1;
    public decimal TempsReelMin { get; set; }
    public decimal CoutMachine { get; set; }
    public decimal CoutMainOeuvre { get; set; }
    public string? Instructions { get; set; }
}

/// <summary>Pointage : temps passé par un opérateur sur une opération (chronomètre démarré / arrêté, ou saisie).</summary>
public class TempsOf : Entity
{
    public int OrdreFabricationId { get; set; }
    public int OperationOfId { get; set; }
    public string Operateur { get; set; } = "";
    public DateTime Debut { get; set; }
    public DateTime? Fin { get; set; }
    public decimal Minutes { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Frais réels de l'ordre (énergie, sous-traitance, transport…).</summary>
public class FraisOf : Entity
{
    public int OrdreFabricationId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string Libelle { get; set; } = "";
    public decimal Montant { get; set; }
    public string? Reference { get; set; }
}
