namespace Erp.Core.Domain;

public enum StatutTicket { Valide, Annule }

/// <summary>
/// Ticket du point de vente (POS) : vente au comptoir en TTC. Sa validation sort le stock du dépôt du POS
/// et passe la part en espèces dans la caisse (module Caisse actif).
/// </summary>
public class TicketPos : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateTime DateHeure { get; set; } = DateTime.UtcNow;
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public int? CaisseId { get; set; }
    public Caisse? Caisse { get; set; }
    public int? TierId { get; set; }
    public Tier? Tier { get; set; }
    public string ClientNom { get; set; } = "";
    public StatutTicket Statut { get; set; } = StatutTicket.Valide;
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalRemise { get; set; }
    public decimal TotalTtc { get; set; }
    /// <summary>Total des paiements remis par le client (espèces comprises avant rendu).</summary>
    public decimal MontantRecu { get; set; }
    public decimal MontantRendu { get; set; }
    public string? Utilisateur { get; set; }
    public string? Notes { get; set; }
    public DateTime? AnnuleLe { get; set; }
    public string? MotifAnnulation { get; set; }
    public List<LigneTicket> Lignes { get; set; } = new();
    public List<PaiementTicket> Paiements { get; set; } = new();
}

public class LigneTicket : Entity
{
    public int TicketId { get; set; }
    public int Ordre { get; set; }
    public int ArticleId { get; set; }
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; }
    public decimal PrixUnitaireTtc { get; set; }
    public decimal RemisePct { get; set; }
    public decimal TauxTva { get; set; }
    public decimal MontantRemise { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    public decimal MontantTtc { get; set; }
    public string? NumerosSerie { get; set; }
    public decimal CoutUnitaire { get; set; }
}

/// <summary>Règlement d'un ticket ; pour les espèces, montant net (après rendu de monnaie).</summary>
public class PaiementTicket : Entity
{
    public int TicketId { get; set; }
    public int ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    public decimal Montant { get; set; }
    public string? Reference { get; set; }
}

public enum SupportEtiquette { Planche, Rouleau }
public enum TypeCodeBarre { Aucun, Ean13, Code128, Qr }

/// <summary>Modèle d'étiquette article : planche A4 (grille) ou rouleau (imprimante d'étiquettes), contenu et mise en page.</summary>
public class ModeleEtiquette : Entity
{
    public string Nom { get; set; } = "";
    public SupportEtiquette Support { get; set; } = SupportEtiquette.Planche;
    public decimal LargeurMm { get; set; } = 63.5m;
    public decimal HauteurMm { get; set; } = 38.1m;
    /// <summary>Planche : colonnes et lignes par page A4, marges et espacements.</summary>
    public int Colonnes { get; set; } = 3;
    public int Lignes { get; set; } = 7;
    public decimal MargeHautMm { get; set; } = 15.1m;
    public decimal MargeGaucheMm { get; set; } = 7.2m;
    public decimal EcartHorizontalMm { get; set; } = 2.5m;
    public decimal EcartVerticalMm { get; set; }
    public bool AfficherSociete { get; set; }
    public bool AfficherDesignation { get; set; } = true;
    public bool AfficherCode { get; set; } = true;
    public bool AfficherPrixTtc { get; set; } = true;
    public bool AfficherPrixHt { get; set; }
    public bool AfficherFamille { get; set; }
    public bool AfficherUnite { get; set; }
    public TypeCodeBarre CodeBarre { get; set; } = TypeCodeBarre.Code128;
    /// <summary>Code-barres sur le code article quand l'article n'a pas de code-barres.</summary>
    public bool CodeBarreSurCode { get; set; } = true;
    public decimal TaillePolice { get; set; } = 9;
    public decimal TaillePrix { get; set; } = 14;
    public bool Bordure { get; set; }
    public bool ParDefaut { get; set; }
    public bool Actif { get; set; } = true;
}
