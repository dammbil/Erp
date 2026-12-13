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
    /// <summary>Timbre du ticket (paramétrage du POS), compris dans le total TTC.</summary>
    public decimal Timbre { get; set; }
    public decimal TotalTtc { get; set; }
    /// <summary>Total des paiements remis par le client (espèces comprises avant rendu).</summary>
    public decimal MontantRecu { get; set; }
    public decimal MontantRendu { get; set; }
    public string? Utilisateur { get; set; }
    public string? Notes { get; set; }
    public DateTime? AnnuleLe { get; set; }
    public string? MotifAnnulation { get; set; }
    /// <summary>Session de caisse du caissier pendant laquelle le ticket a été encaissé.</summary>
    public int? SessionPosId { get; set; }
    /// <summary>Remise globale du ticket (%), répartie sur les lignes après leurs remises propres.</summary>
    public decimal RemiseGlobalePct { get; set; }
    /// <summary>Modifications sur place (lignes changées, différence rendue ou encaissée).</summary>
    public int NbModifications { get; set; }
    public DateTime? ModifieLe { get; set; }
    /// <summary>Ancien mode de correction (annulation + nouveau ticket) : ticket de remplacement.</summary>
    public int? RemplaceParId { get; set; }
    public int? RemplaceId { get; set; }
    /// <summary>Facture établie pour ce ticket à la demande du client (le ticket ne se modifie ni ne s'annule tant qu'elle existe).</summary>
    public int? FactureId { get; set; }
    public List<LigneTicket> Lignes { get; set; } = new();
    public List<PaiementTicket> Paiements { get; set; } = new();
}

/// <summary>
/// Modification d'un ticket sans l'annuler : contenu avant, nouveau total et règlement de la différence —
/// dans la session POS encore ouverte du ticket, sinon (session clôturée) par une caisse ouverte.
/// </summary>
public class ModificationTicket : Entity
{
    public int TicketId { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string? Utilisateur { get; set; }
    public decimal AncienTotal { get; set; }
    public decimal NouveauTotal { get; set; }
    /// <summary>Nouveau − ancien : positive = complément encaissé, négative = rendu au client.</summary>
    public decimal Difference { get; set; }
    /// <summary>Lignes avant la modification (« 2 × CODE Désignation = 12,500 », une par ligne).</summary>
    public string AncienContenu { get; set; } = "";
    public string NouveauContenu { get; set; } = "";
    /// <summary>Où la différence a été réglée (session POS ou caisse) et comment.</summary>
    public string Reglement { get; set; } = "";
    public int? SessionPosId { get; set; }
    public int? CaisseId { get; set; }
    public string? Motif { get; set; }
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
    /// <summary>Part de la remise globale du ticket portée par cette ligne.</summary>
    public decimal MontantRemiseGlobale { get; set; }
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
    /// <summary>N° de chèque, n° d'autorisation de la carte, n° du ticket restaurant / bon cadeau.</summary>
    public string? Reference { get; set; }
    /// <summary>Chèque : banque tirée, tireur, échéance.</summary>
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    public string? Tireur { get; set; }
    public DateOnly? DateEcheance { get; set; }
    /// <summary>Carte bancaire (et autres modes encaissés en banque) : compte bancaire de la société crédité.</summary>
    public int? CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    /// <summary>Pointé à la réception de la session (chèque ou talon reçu) ; null = pas encore réceptionné.</summary>
    public bool? Recu { get; set; }
}

public enum StatutSessionPos { Ouverte, Cloturee, EnTransfert, Receptionnee }

/// <summary>
/// Session de caisse individuelle du point de vente : ouverte au lancement du POS par le caissier (fond de caisse),
/// clôturée par comptage de chaque mode de paiement, puis remise à une caisse au choix : le titulaire de cette caisse
/// la réceptionne en confirmant les montants (espèces, chèques, cartes, tickets resto / cadeaux…).
/// </summary>
public class SessionPos : Entity
{
    public string Numero { get; set; } = "";
    public int UtilisateurId { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime Ouverture { get; set; } = DateTime.UtcNow;
    public DateTime? Fermeture { get; set; }
    public decimal FondInitial { get; set; }
    /// <summary>Caisse dont le fond a été prélevé (module Caisse actif).</summary>
    public int? CaisseFondId { get; set; }
    public StatutSessionPos Statut { get; set; } = StatutSessionPos.Ouverte;
    public int NbTickets { get; set; }
    public decimal TotalVentes { get; set; }
    public string? NotesCloture { get; set; }
    /// <summary>Caisse destinataire de la remise de fin de session.</summary>
    public int? CaisseDestinationId { get; set; }
    public Caisse? CaisseDestination { get; set; }
    public DateTime? RemiseLe { get; set; }
    public string? ReceptionneePar { get; set; }
    public DateTime? ReceptionneeLe { get; set; }
    public string? MotifRefus { get; set; }
    public string? NotesReception { get; set; }
    public List<SessionPosMode> Modes { get; set; } = new();
}

/// <summary>Par mode de paiement : montant attendu, compté par le caissier, reçu par le réceptionnaire.</summary>
public class SessionPosMode : Entity
{
    public int SessionId { get; set; }
    public int ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    public decimal Theorique { get; set; }
    public decimal Compte { get; set; }
    public decimal? Recu { get; set; }
    public int Nombre { get; set; }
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
