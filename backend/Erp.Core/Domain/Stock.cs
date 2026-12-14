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
    /// <summary>Dépôt d'où sort le matériel loué.</summary>
    public bool Location { get; set; }
    /// <summary>Dépôt technique (matériel chez les clients) : non saisissable, accessible à tous.</summary>
    public bool Virtuel { get; set; }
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
/// <summary>Fournisseur d'un article (plusieurs possibles, un seul favori = fournisseur principal).</summary>
public class ArticleFournisseur : Entity
{
    public int ArticleId { get; set; }
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public string? Reference { get; set; }
    public decimal PrixAchatHt { get; set; }
    public decimal RemisePct { get; set; }
    public int DelaiJours { get; set; }
    public decimal QuantiteMinimum { get; set; }
    public bool Favori { get; set; }
}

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
    AjustementEntree, AjustementSortie, Inventaire, StockInitial, LocationSortie, LocationRetour,
    ConsommationFabrication, ProductionFabrication, ConsommationChantier, RetourChantier, ConsommationMaintenance, RetourMaintenance, SortieImmobilisation, RetourImmobilisation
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
    public int? BonStockId { get; set; }
    public int? TicketPosId { get; set; }
    public int? OrdreFabricationId { get; set; }
    public int? ConsommationChantierId { get; set; }
    /// <summary>Ordre de travail de maintenance (pièces consommées ou retournées).</summary>
    public int? ImmobilisationId { get; set; }
    public int? OrdreTravailId { get; set; }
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
/// <summary>Envoyee / Transformee : statuts propres aux demandes de prix (jamais en attente de réception).</summary>
public enum StatutBonCommande { Brouillon, Valide, PartiellementRecu, Recu, Cloture, Annule, Envoyee, Transformee }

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
    /// <summary>Demande de prix (devis fournisseur) : numérotée DP, ne se réceptionne pas ; se transforme en bon de commande.</summary>
    public bool EstDemandePrix { get; set; }
    /// <summary>Bon de commande : demande de prix dont il est issu.</summary>
    public int? DemandePrixId { get; set; }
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
    /// <summary>Réception annulée : son stock est ressorti, les quantités reçues du bon de commande sont rétablies.</summary>
    public bool Annulee { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string? MotifAnnulation { get; set; }
    /// <summary>Réception corrigée qui remplace celle-ci (modification = annulation + nouvelle réception).</summary>
    public int? RemplaceeParId { get; set; }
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

// ------------------------------------------------------------------ Demandes de transfert entre dépôts
public enum StatutDemandeTransfert { Brouillon, Envoyee, Acceptee, Refusee, Transferee, Annulee }

/// <summary>
/// Demande de réapprovisionnement d'un dépôt par un autre : le demandeur (dépôt destination) l'envoie ;
/// un responsable du dépôt source l'accepte (quantités accordées → bon de transfert) ou la refuse ;
/// elle est « transférée » quand le bon de transfert est validé.
/// </summary>
public class DemandeTransfert : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateSouhaitee { get; set; }
    /// <summary>Dépôt qui demande (destination de la marchandise).</summary>
    public int DepotDemandeurId { get; set; }
    public Depot? DepotDemandeur { get; set; }
    /// <summary>Dépôt sollicité (source).</summary>
    public int DepotSourceId { get; set; }
    public Depot? DepotSource { get; set; }
    public StatutDemandeTransfert Statut { get; set; } = StatutDemandeTransfert.Brouillon;
    public string? Demandeur { get; set; }
    public DateTime? EnvoyeeLe { get; set; }
    public string? Valideur { get; set; }
    public DateTime? DecideeLe { get; set; }
    public string? MotifRefus { get; set; }
    public int? BonStockId { get; set; }
    public string? Notes { get; set; }
    public List<LigneDemandeTransfert> Lignes { get; set; } = new();
}

public class LigneDemandeTransfert : Entity
{
    public int DemandeId { get; set; }
    public int Ordre { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public decimal QuantiteDemandee { get; set; }
    public decimal? QuantiteAccordee { get; set; }
    public string? Commentaire { get; set; }
}

// ------------------------------------------------------------------ Bons de stock (seuls documents qui mouvementent le stock,
// avec les réceptions fournisseurs et les inventaires) : le stock bouge à la validation, jamais à la saisie.
public enum TypeBonStock { Transfert, Livraison, RetourClient, Correction, LocationSortie, LocationRetour }
public enum StatutBonStock { Brouillon, Valide, Facture, Annule }

public class BonStock : Entity
{
    public TypeBonStock Type { get; set; }
    public string? Numero { get; set; }
    public StatutBonStock Statut { get; set; } = StatutBonStock.Brouillon;
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Dépôt source (transfert, livraison, correction) ou de réintégration (retour client).</summary>
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public int? ZoneId { get; set; }
    /// <summary>Transfert : dépôt et zone de destination.</summary>
    public int? DepotCibleId { get; set; }
    public Depot? DepotCible { get; set; }
    /// <summary>Demande de transfert à l'origine de ce bon (accès ponctuel au dépôt destination).</summary>
    public int? DemandeTransfertId { get; set; }
    public int? ZoneCibleId { get; set; }
    /// <summary>Livraison / retour : client.</summary>
    public int? TierId { get; set; }
    public Tier? Tier { get; set; }
    public string? AdresseLivraison { get; set; }
    /// <summary>Correction : motif obligatoire (casse, péremption, erreur…) ; transfert : motif facultatif.</summary>
    public string? Motif { get; set; }
    /// <summary>Correction de reprise : les coûts saisis recalculent le coût moyen.</summary>
    public bool StockInitial { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    /// <summary>Devis d'origine (livraison) ou bon de livraison d'origine (retour).</summary>
    public int? DocumentOrigineId { get; set; }
    public int? BonOrigineId { get; set; }
    /// <summary>Facture qui reprend ce bon de livraison.</summary>
    public int? FactureId { get; set; }
    /// <summary>Bon de location (sortie / retour) : contrat concerné.</summary>
    public int? ContratLocationId { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? ValidePar { get; set; }
    public DateTime? ValideLe { get; set; }
    public List<LigneBonStock> Lignes { get; set; } = new();
}

public class LigneBonStock : Entity
{
    public int BonStockId { get; set; }
    public int Ordre { get; set; }
    public int? ArticleId { get; set; }
    public Article? Article { get; set; }
    public string? CodeArticle { get; set; }
    public string Designation { get; set; } = "";
    public string? Unite { get; set; }
    public decimal Quantite { get; set; } = 1;
    /// <summary>Correction : +1 ajout, −1 diminution.</summary>
    public int Sens { get; set; } = 1;
    /// <summary>
    /// Livraison / retour client : dépôt de la ligne quand il diffère du dépôt du bon (livraison depuis plusieurs dépôts).
    /// Vide = dépôt du bon.
    /// </summary>
    public int? DepotId { get; set; }
    public int? ZoneId { get; set; }
    /// <summary>Sortie : lot imposé (vide = FEFO/FIFO). Entrée : lot existant.</summary>
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    /// <summary>Entrée : nouveau lot et sa date d'expiration.</summary>
    public string? NumeroLot { get; set; }
    public DateOnly? DateExpiration { get; set; }
    public string? NumerosSerie { get; set; }
    /// <summary>Entrée : coût unitaire (vide = coût actuel). Sortie : coût de revient constaté à la validation.</summary>
    public decimal? CoutUnitaire { get; set; }
    // Livraison : éléments de facturation
    public decimal PrixUnitaireHt { get; set; }
    public decimal RemisePct { get; set; }
    public int? TauxTvaId { get; set; }
    public string? Motif { get; set; }
    // Location
    /// <summary>Article non récupérable (consommable, accessoire cédé) : sorti définitivement et facturé une fois au prix de vente.</summary>
    public bool NonRecuperable { get; set; }
    public int? LigneContratId { get; set; }
    /// <summary>Non récupérable : facture qui l'a repris.</summary>
    public int? FactureId { get; set; }
}
