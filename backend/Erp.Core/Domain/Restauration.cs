namespace Erp.Core.Domain;

public enum ModeCommandeRestauration { SurPlace, Emporter, Traiteur }
// Les valeurs sont utilisées par l'index filtré qui réserve une table pour une commande active.
public enum StatutCommandeRestauration { Brouillon = 0, Envoyee = 1, EnPreparation = 2, Prete = 3, Servie = 4, Encaissee = 5, Annulee = 6 }
public enum PosteRestauration { Cuisine, Bar, Dessert }

public class TableRestauration : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string Salle { get; set; } = "";
    public int Places { get; set; } = 2;
    public int DepotId { get; set; }
    public bool Actif { get; set; } = true;
    public int Version { get; set; } = 1;
}

/// <summary>Présentation d'un article existant dans la carte d'un dépôt. Aucun stock distinct.</summary>
public class CarteRestauration : Entity
{
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int DepotId { get; set; }
    public string Categorie { get; set; } = "";
    public PosteRestauration Poste { get; set; }
    public string? Allergenes { get; set; }
    public bool Disponible { get; set; } = true;
    public bool Actif { get; set; } = true;
    /// <summary>Null : prix catalogue calculé à l'ajout dans une commande.</summary>
    public decimal? PrixTtc { get; set; }
    public int? NomenclatureId { get; set; }
    public int Version { get; set; } = 1;
}

/// <summary>Commande de salle, à emporter ou événement traiteur ; le seul encaissement est son ticket POS.</summary>
public class CommandeRestauration : Entity
{
    public string Numero { get; set; } = "";
    public ModeCommandeRestauration Mode { get; set; }
    public StatutCommandeRestauration Statut { get; set; }
    public int DepotId { get; set; }
    public int? TableId { get; set; }
    public TableRestauration? Table { get; set; }
    public int? TierId { get; set; }
    public string ClientNom { get; set; } = "";
    public int Couverts { get; set; } = 1;
    /// <summary>Date et heure locales de l'événement (sans conversion de fuseau).</summary>
    public DateTime? DateEvenement { get; set; }
    public string? LieuEvenement { get; set; }
    public string? Contact { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public DateTime? EnvoyeeLe { get; set; }
    public DateTime? PreteLe { get; set; }
    public DateTime? ServieLe { get; set; }
    public DateTime? EncaisseeLe { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string? MotifAnnulation { get; set; }
    public int? TicketPosId { get; set; }
    public TicketPos? TicketPos { get; set; }
    public int Version { get; set; } = 1;
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalTtc { get; set; }
    public List<LigneCommandeRestauration> Lignes { get; set; } = new();
}

/// <summary>Identité commerciale, prix TTC et TVA figés à l'ajout, indépendants des évolutions de la carte.</summary>
public class LigneCommandeRestauration : Entity
{
    public int CommandeId { get; set; }
    public int CarteId { get; set; }
    public int ArticleId { get; set; }
    public int Ordre { get; set; }
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Categorie { get; set; } = "";
    public PosteRestauration Poste { get; set; }
    public string? Allergenes { get; set; }
    public int? NomenclatureId { get; set; }
    public decimal Quantite { get; set; }
    public decimal PrixUnitaireTtc { get; set; }
    public decimal TauxTva { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    public decimal MontantTtc { get; set; }
    public string? Notes { get; set; }
}
