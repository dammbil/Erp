namespace Erp.Core.Domain;

public enum CanalMessage { Email, Sms }

/// <summary>Brouillon : préparé (assistant), pas encore envoyé ; EnAttente : à envoyer ou à réessayer par la tâche de fond.</summary>
public enum StatutMessage { Brouillon, EnAttente, Envoye, Echec, Annule }

/// <summary>Raison du message : choisit le modèle et les données (document, relance) reprises dans le texte.</summary>
public enum ObjetMessage
{
    Libre, Devis, CommandeClient, Facture, Avoir, RappelPaiement, ConfirmationReglement, BonLivraison,
    BonCommandeFournisseur, DemandePrix, Prospection, Contrat,
}

/// <summary>Modèle de message (email ou SMS) avec variables {{…}}, par objet et par langue.</summary>
public class ModeleMessage : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public ObjetMessage Objet { get; set; }
    public CanalMessage Canal { get; set; }
    /// <summary>fr, en ou ar.</summary>
    public string Langue { get; set; } = "fr";
    /// <summary>Objet de l'email (vide pour un SMS).</summary>
    public string? Sujet { get; set; }
    public string Corps { get; set; } = "";
    /// <summary>Modèle proposé d'office pour cet objet, ce canal et cette langue.</summary>
    public bool ParDefaut { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Message envoyé (ou à envoyer) : journal de toutes les communications avec les tiers.</summary>
public class MessageCommunication : Entity
{
    public CanalMessage Canal { get; set; }
    public ObjetMessage Objet { get; set; }
    public StatutMessage Statut { get; set; } = StatutMessage.EnAttente;
    public int? TierId { get; set; }
    public Tier? Tier { get; set; }
    /// <summary>Adresse email ou numéro de téléphone (international, +216…) ; plusieurs séparés par des virgules.</summary>
    public string Destinataire { get; set; } = "";
    public string? NomDestinataire { get; set; }
    /// <summary>Copie (emails seulement).</summary>
    public string? Copie { get; set; }
    public string? Sujet { get; set; }
    public string Corps { get; set; } = "";
    /// <summary>Email : détail du document (lignes, totaux) ajouté sous le texte.</summary>
    public bool AvecDocument { get; set; }
    /// <summary>Pièce concernée : Document (ventes), BonCommande (achats), BonStock (livraisons), ContratCommercial.</summary>
    public string? SourceType { get; set; }
    public int? SourceId { get; set; }
    public string? Reference { get; set; }
    public string? ModeleCode { get; set; }
    public string Langue { get; set; } = "fr";
    /// <summary>manuel, assistant ou automatique (relances, renvois).</summary>
    public string Origine { get; set; } = "manuel";
    public int Tentatives { get; set; }
    public string? Erreur { get; set; }
    /// <summary>Identifiant rendu par la passerelle (SMS Gate, API) ou Message-ID de l'email.</summary>
    public string? IdExterne { get; set; }
    public int NbSegments { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? EnvoyeLe { get; set; }
    public List<PieceJointeMessage> PiecesJointes { get; set; } = new();
}

/// <summary>Pièce jointe d'un email (conservée pour les renvois).</summary>
public class PieceJointeMessage : Entity
{
    public int MessageId { get; set; }
    public string Nom { get; set; } = "";
    public string TypeMime { get; set; } = "application/octet-stream";
    public string ContenuBase64 { get; set; } = "";
    public int Taille { get; set; }
}
