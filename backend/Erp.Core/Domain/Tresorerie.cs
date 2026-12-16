namespace Erp.Core.Domain;

/// <summary>
/// Caisse (espèces). Elle a un titulaire et peut être partagée par d'autres utilisateurs (Paramétrage › Caisses).
/// Son solde = solde d'ouverture + somme des mouvements.
/// </summary>
public class Caisse : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    /// <summary>Utilisateur titulaire : sa caisse proposée par défaut.</summary>
    public int? ResponsableId { get; set; }
    public Utilisateur? Responsable { get; set; }
    public List<CaisseUtilisateur> Utilisateurs { get; set; } = new();
    public decimal SoldeOuverture { get; set; }
    public DateOnly DateOuverture { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Plafond d'encaisse au-delà duquel un versement en banque est conseillé (0 = aucun).</summary>
    public decimal Plafond { get; set; }
    /// <summary>Autoriser un solde négatif (déconseillé).</summary>
    public bool AutoriserNegatif { get; set; }
    /// <summary>Comptabilité : compte de caisse propre (ex. 5412 caisse magasin) ; vide = caisse des paramètres comptables.</summary>
    public string? CompteComptable { get; set; }
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
}

/// <summary>Utilisateur avec qui la caisse est partagée.</summary>
public class CaisseUtilisateur : Entity
{
    public int CaisseId { get; set; }
    public int UtilisateurId { get; set; }
}

/// <summary>Compte bancaire de la société (destination des versements, origine des retraits).</summary>
public class CompteBanque : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    public string? Agence { get; set; }
    public string? Rib { get; set; }
    public string? Iban { get; set; }
    /// <summary>Solde du compte à la date d'ouverture (report du relevé bancaire).</summary>
    public decimal SoldeOuverture { get; set; }
    public DateOnly DateOuverture { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Découvert autorisé (0 = aucun) : signalé quand le solde passe en dessous.</summary>
    public decimal Decouvert { get; set; }
    /// <summary>Comptabilité : compte de banque propre (ex. 53201 BIAT) ; vide = compte du mode de paiement ou banque des paramètres comptables.</summary>
    public string? CompteComptable { get; set; }
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
}

public enum TypeMouvementBanque
{
    /// <summary>Versement d'espèces depuis une caisse.</summary>
    Versement,
    /// <summary>Retrait pour alimenter une caisse.</summary>
    Retrait,
    /// <summary>Remise de chèques créditée (bordereau).</summary>
    RemiseCheques,
    /// <summary>Remise de traites créditée (bordereau).</summary>
    RemiseTraites,
    /// <summary>Crédit divers saisi (virement reçu, intérêts…).</summary>
    Credit,
    /// <summary>Débit divers saisi (frais bancaires, prélèvement, agios…).</summary>
    Debit,
    /// <summary>Paiement fournisseur par chèque, virement ou traite.</summary>
    PaiementFournisseur,
    /// <summary>Paiements par carte bancaire du point de vente, crédités à la réception de la session.</summary>
    EncaissementCarte,
    /// <summary>Exécution d'un ordre de paiement (avance, salaire, remboursement…) par virement ou chèque.</summary>
    OrdrePaiement,
    /// <summary>Virement (ou versement direct) d'un client crédité sur le compte de la société : règlement client.</summary>
    VirementRecu,
}

/// <summary>
/// Écriture sur un compte bancaire de la société. Montant signé : positif = crédit (entrée), négatif = débit (sortie).
/// Les écritures automatiques (versements, retraits, remises créditées) sont liées à leur origine et contre-passées à son annulation.
/// </summary>
public class MouvementBanque : Entity
{
    public string Numero { get; set; } = "";
    public int CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TypeMouvementBanque Type { get; set; }
    public decimal Montant { get; set; }
    public string Libelle { get; set; } = "";
    public string? Reference { get; set; }
    public int? TransfertId { get; set; }
    public int? BordereauId { get; set; }
    public int? PaiementFournisseurId { get; set; }
    /// <summary>Session du point de vente dont les paiements par carte sont crédités.</summary>
    public int? SessionPosId { get; set; }
    public int? OrdrePaiementId { get; set; }
    /// <summary>Règlement client reçu par virement.</summary>
    public int? ReglementId { get; set; }
    /// <summary>Pointée sur le relevé de la banque (rapprochement).</summary>
    public bool Pointe { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

public enum TypeMouvementCaisse
{
    /// <summary>Règlement client en espèces.</summary>
    Encaissement,
    /// <summary>Paiement fournisseur en espèces.</summary>
    Decaissement,
    /// <summary>Entrée diverse (apport, remboursement…).</summary>
    Entree,
    /// <summary>Sortie diverse (petite dépense, avance…).</summary>
    Sortie,
    TransfertEntrant,
    TransfertSortant,
    /// <summary>Écart constaté à la clôture.</summary>
    Ecart,
}

/// <summary>Mouvement de caisse. Montant signé : positif = entrée, négatif = sortie.</summary>
public class MouvementCaisse : Entity
{
    public string Numero { get; set; } = "";
    public int CaisseId { get; set; }
    public Caisse? Caisse { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TypeMouvementCaisse Type { get; set; }
    public decimal Montant { get; set; }
    public string Libelle { get; set; } = "";
    public string? Reference { get; set; }
    public int? TierId { get; set; }
    public Tier? Tier { get; set; }
    public int? CategorieChargeId { get; set; }
    public int? ReglementId { get; set; }
    public int? PaiementFournisseurId { get; set; }
    public int? TicketPosId { get; set; }
    public int? SessionPosId { get; set; }
    public int? TransfertId { get; set; }
    public int? OrdrePaiementId { get; set; }
    /// <summary>Clôture qui a arrêté ce mouvement : il ne peut plus être modifié ni supprimé.</summary>
    public int? ClotureId { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

public enum TypeTransfert { CaisseVersBanque, BanqueVersCaisse, CaisseVersCaisse }

/// <summary>Versement d'une caisse en banque, retrait bancaire alimentant une caisse, ou transfert entre caisses.</summary>
public class TransfertTresorerie : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public TypeTransfert Type { get; set; }
    public int? CaisseSourceId { get; set; }
    public Caisse? CaisseSource { get; set; }
    public int? CaisseCibleId { get; set; }
    public Caisse? CaisseCible { get; set; }
    public int? CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public decimal Montant { get; set; }
    /// <summary>N° de bordereau de versement, de chèque de retrait…</summary>
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public bool Annule { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Arrêté de caisse : comptage physique, écart, verrouillage des mouvements arrêtés.</summary>
public class ClotureCaisse : Entity
{
    public int CaisseId { get; set; }
    public Caisse? Caisse { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public decimal SoldeTheorique { get; set; }
    public decimal MontantCompte { get; set; }
    public decimal Ecart { get; set; }
    /// <summary>Billetage (JSON « valeur → nombre »), facultatif.</summary>
    public string? Billetage { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

public enum TypeBordereau { Cheques, Traites }
/// <summary>Préparé : pas encore déposé (modifiable, supprimable) ; Remis : déposé en banque ; Crédité : la banque a porté les montants au compte.</summary>
public enum StatutBordereau { Remis, Credite, Annule, Prepare }

/// <summary>Sort d'un chèque ou d'une traite d'un bordereau : impayé puis représenté (nouveau dépôt) ou régularisé (clos).</summary>
public enum EtatRemise { Remis, Credite, Impaye, Represente, Regularise }

/// <summary>
/// Bordereau de remise en banque : chèques reçus des clients (règlements par chèque) ou traites à l'encaissement,
/// déposés sur un compte bancaire de la société. « Crédité » quand la banque a porté le montant au compte.
/// </summary>
public class BordereauRemise : Entity
{
    public string Numero { get; set; } = "";
    public TypeBordereau Type { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public StatutBordereau Statut { get; set; } = StatutBordereau.Remis;
    public DateOnly? DateCredit { get; set; }
    /// <summary>Date du dépôt à la banque (bordereau préparé puis remis).</summary>
    public DateOnly? DateRemise { get; set; }
    public decimal Total { get; set; }
    /// <summary>Montant effectivement crédité par la banque (impayés exclus).</summary>
    public decimal MontantCredite { get; set; }
    public int Nombre { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public List<LigneBordereau> Lignes { get; set; } = new();
}

public class LigneBordereau : Entity
{
    public int BordereauId { get; set; }
    public int Ordre { get; set; }
    public int? ReglementId { get; set; }
    public int? TraiteId { get; set; }
    /// <summary>Chèque encaissé au point de vente (paiement de ticket).</summary>
    public int? PaiementTicketId { get; set; }
    /// <summary>N° du chèque ou de la traite.</summary>
    public string Numero { get; set; } = "";
    public string Tireur { get; set; } = "";
    public string? Banque { get; set; }
    public string? Rib { get; set; }
    public DateOnly? DateEcheance { get; set; }
    public decimal Montant { get; set; }
    /// <summary>Statut de la traite avant la remise (rétabli si le bordereau est annulé).</summary>
    public StatutTraite? StatutAvant { get; set; }
    /// <summary>Suivi : crédité, impayé, représenté sur un autre bordereau ou régularisé.</summary>
    public EtatRemise Etat { get; set; }
    public DateOnly? DateImpaye { get; set; }
    public string? MotifImpaye { get; set; }
    /// <summary>Date de la représentation ou de la régularisation de l'impayé.</summary>
    public DateOnly? DateSuite { get; set; }
    public string? NoteSuite { get; set; }
}

// ====================================================================== Ordres de paiement (demandes de règlement)
public enum ModeOrdrePaiement { Especes, Virement, Cheque }
public enum StatutOrdrePaiement { APayer, Paye, Rejete, Annule }
public enum OrigineOrdrePaiement { Avance, Pret, Salaire, DemandeEmploye, Autre }

/// <summary>
/// Ordre de paiement : un service (paie, RH…) demande à une caisse (espèces) ou à un compte bancaire (virement, chèque) de régler
/// un bénéficiaire. Le caissier ou le trésorier l'exécute (mouvement de caisse ou écriture bancaire) ou le rejette ;
/// l'origine (avance, bulletin, demande) est mise à jour au paiement.
/// </summary>
public class OrdrePaiement : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Date à laquelle le paiement est attendu.</summary>
    public DateOnly? DateSouhaitee { get; set; }
    public OrigineOrdrePaiement Origine { get; set; }
    public StatutOrdrePaiement Statut { get; set; }
    public string Beneficiaire { get; set; } = "";
    public int? EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public int? TierId { get; set; }
    public string? Rib { get; set; }
    public decimal Montant { get; set; }
    public ModeOrdrePaiement Mode { get; set; }
    public int? CaisseId { get; set; }
    public Caisse? Caisse { get; set; }
    public int? CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public string Motif { get; set; } = "";
    /// <summary>Compte débité en comptabilité (vide : selon l'origine — avances au personnel, rémunérations dues…).</summary>
    public string? CompteComptable { get; set; }
    public int? PretSalarieId { get; set; }
    public int? BulletinPaieId { get; set; }
    public int? DemandeEmployeId { get; set; }
    public string? Demandeur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    // Exécution
    public DateOnly? PayeLe { get; set; }
    /// <summary>N° de chèque, référence du virement, n° de pièce de caisse…</summary>
    public string? Reference { get; set; }
    public int? MouvementCaisseId { get; set; }
    public int? MouvementBanqueId { get; set; }
    public string? PayePar { get; set; }
    public DateTime? TraiteA { get; set; }
    public string? MotifRejet { get; set; }
    public string? TraitePar { get; set; }
    public string? Notes { get; set; }
}
