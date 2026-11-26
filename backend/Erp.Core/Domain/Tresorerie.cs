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
    public decimal SoldeOuverture { get; set; }
    public bool Actif { get; set; } = true;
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
    public int? TransfertId { get; set; }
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
