namespace Erp.Core.Domain;

public enum TypeSuivi { Aucun, Lot, Serie }
/// <summary>Méthode de valorisation des sorties de stock.</summary>
public enum ModeValorisation { Cmup, PrixLot, DernierPrixAchat, Standard }
/// <summary>Détermination du prix de vente.</summary>
public enum ModePrixVente { Fixe, MargeSurCout, ParLot }

// ------------------------------------------------------------------ Variantes
public class Attribut : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
    public List<AttributValeur> Valeurs { get; set; } = new();
}

public class AttributValeur : Entity
{
    public int AttributId { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Ordre { get; set; }
}

/// <summary>Attribut utilisé par un article modèle (ex. Taille, Couleur).</summary>
public class ArticleAttribut : Entity
{
    public int ArticleId { get; set; }
    public int AttributId { get; set; }
    public Attribut? Attribut { get; set; }
}

/// <summary>Valeur d'attribut portée par une variante (ex. Taille = M).</summary>
public class ArticleVarianteValeur : Entity
{
    public int ArticleId { get; set; }
    public int AttributId { get; set; }
    public Attribut? Attribut { get; set; }
    public int AttributValeurId { get; set; }
    public AttributValeur? AttributValeur { get; set; }
}

// ------------------------------------------------------------------ Dépôts
public class Depot : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string? Adresse { get; set; }
    public string? Responsable { get; set; }
    public bool ParDefaut { get; set; }
    public bool AutoriserStockNegatif { get; set; }
    public bool Actif { get; set; } = true;
    public List<Zone> Zones { get; set; } = new();
}

/// <summary>Zone / emplacement d'un dépôt (allée, rayon, chambre froide…).</summary>
public class Zone : Entity
{
    public int DepotId { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
}

public class UtilisateurDepot : Entity
{
    public int UtilisateurId { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
}

/// <summary>Paramètres d'un article dans un dépôt : seuils de réapprovisionnement, zone par défaut.</summary>
public class ArticleDepot : Entity
{
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public decimal StockMin { get; set; }
    public decimal StockMax { get; set; }
    public int? ZoneParDefautId { get; set; }
}

// ------------------------------------------------------------------ Traçabilité
public class Lot : Entity
{
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public string Numero { get; set; } = "";
    public DateOnly? DateFabrication { get; set; }
    public DateOnly? DateExpiration { get; set; }
    public DateOnly DateReception { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Coût d'achat unitaire du lot (valorisation « par lot »).</summary>
    public decimal CoutUnitaire { get; set; }
    /// <summary>Prix de vente HT propre au lot (null = calculé : coût du lot + marge de l'article).</summary>
    public decimal? PrixVenteHt { get; set; }
    public int? FournisseurId { get; set; }
    public bool Bloque { get; set; }
    public string? Notes { get; set; }
}

public enum StatutSerie { EnStock, Vendu, RetourneFournisseur, Rebut }

public class NumeroSerie : Entity
{
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public string Numero { get; set; } = "";
    public int? LotId { get; set; }
    public StatutSerie Statut { get; set; } = StatutSerie.EnStock;
    public int? DepotId { get; set; }
    public int? ZoneId { get; set; }
    public decimal CoutUnitaire { get; set; }
    public DateOnly? DateExpiration { get; set; }
    public int? DocumentVenteId { get; set; }
    public DateOnly? DateGarantieFin { get; set; }
}

/// <summary>Quantité en stock par article / dépôt / zone / lot.</summary>
public class StockLigne : Entity
{
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public int? ZoneId { get; set; }
    public Zone? Zone { get; set; }
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    public decimal Quantite { get; set; }
}

public enum TypeMouvement
{
    Reception, Vente, RetourClient, RetourFournisseur, TransfertSortie, TransfertEntree,
    AjustementEntree, AjustementSortie, Inventaire, StockInitial
}

public class MouvementStock : Entity
{
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public TypeMouvement Type { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public int? ZoneId { get; set; }
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    public int? NumeroSerieId { get; set; }
    public NumeroSerie? NumeroSerie { get; set; }
    /// <summary>Quantité signée : positive en entrée, négative en sortie.</summary>
    public decimal Quantite { get; set; }
    public decimal CoutUnitaire { get; set; }
    /// <summary>Coût moyen de l'article après le mouvement.</summary>
    public decimal CoutMoyenApres { get; set; }
    public string? Reference { get; set; }
    public string? Motif { get; set; }
    public int? DocumentId { get; set; }
    public int? ReceptionId { get; set; }
    public int? InventaireId { get; set; }
    public string? Utilisateur { get; set; }
}

public class MotifAjustement : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
}

// ------------------------------------------------------------------ Inventaire
public enum StatutInventaire { EnComptage, Valide, Annule }

public class Inventaire : Entity
{
    public string Numero { get; set; } = "";
    public string? Libelle { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    /// <summary>Restreint l'inventaire à une zone (inventaire tournant) ; null = tout le dépôt.</summary>
    public int? ZoneId { get; set; }
    public Zone? Zone { get; set; }
    public int? FamilleId { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public StatutInventaire Statut { get; set; } = StatutInventaire.EnComptage;
    public DateTime? ValideLe { get; set; }
    public string? ValidePar { get; set; }
    public List<InventaireLigne> Lignes { get; set; } = new();
}

public class InventaireLigne : Entity
{
    public int InventaireId { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int? ZoneId { get; set; }
    public Zone? Zone { get; set; }
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    /// <summary>Lot découvert au comptage, absent du stock théorique.</summary>
    public string? NouveauLot { get; set; }
    public DateOnly? NouveauLotExpiration { get; set; }
    public int? NumeroSerieId { get; set; }
    public NumeroSerie? NumeroSerie { get; set; }
    public string? NouvelleSerie { get; set; }
    public decimal QuantiteTheorique { get; set; }
    /// <summary>Null = pas encore compté.</summary>
    public decimal? QuantiteComptee { get; set; }
    public decimal CoutUnitaire { get; set; }
    public decimal Ecart => (QuantiteComptee ?? QuantiteTheorique) - QuantiteTheorique;
}

// ------------------------------------------------------------------ Achats
public enum StatutBonCommande { Brouillon, Valide, PartiellementRecu, Recu, Cloture, Annule }

public class BonCommande : Entity
{
    public string? Numero { get; set; }
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateLivraisonPrevue { get; set; }
    public StatutBonCommande Statut { get; set; } = StatutBonCommande.Brouillon;
    public bool GenereAutomatiquement { get; set; }
    public string? Notes { get; set; }
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalTtc { get; set; }
    public string? CreePar { get; set; }
    public List<LigneBonCommande> Lignes { get; set; } = new();
}

public class LigneBonCommande : Entity
{
    public int BonCommandeId { get; set; }
    public int Ordre { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; }
    public decimal QuantiteRecue { get; set; }
    public decimal PrixUnitaireHt { get; set; }
    public decimal RemisePct { get; set; }
    public decimal TauxTvaValeur { get; set; }
    public decimal MontantHt { get; set; }
    public decimal Reliquat => Math.Max(0, Quantite - QuantiteRecue);
}

public class Reception : Entity
{
    public string Numero { get; set; } = "";
    public int? BonCommandeId { get; set; }
    public BonCommande? BonCommande { get; set; }
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public string? ReferenceBl { get; set; }
    public decimal TotalHt { get; set; }
    public string? Notes { get; set; }
    public string? CreePar { get; set; }
    /// <summary>Facture fournisseur qui a repris cette réception (null = à facturer).</summary>
    public int? FactureAchatId { get; set; }
    public List<LigneReception> Lignes { get; set; } = new();
}

public class LigneReception : Entity
{
    public int ReceptionId { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int? LigneBonCommandeId { get; set; }
    public int? ZoneId { get; set; }
    public decimal Quantite { get; set; }
    public decimal CoutUnitaire { get; set; }
    public string? NumeroLot { get; set; }
    public DateOnly? DateFabrication { get; set; }
    public DateOnly? DateExpiration { get; set; }
    public decimal? PrixVenteLot { get; set; }
    /// <summary>Numéros de série reçus, séparés par des virgules ou retours à la ligne.</summary>
    public string? NumerosSerie { get; set; }
    public int? LotId { get; set; }
}
