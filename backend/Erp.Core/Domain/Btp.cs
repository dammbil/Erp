namespace Erp.Core.Domain;

public enum StatutChantier { Brouillon, Planifie, EnCours, Suspendu, Termine, Annule }
public enum StatutTacheChantier { AFaire, EnCours, Bloquee, Terminee }
public enum CategorieDepenseChantier { MainOeuvre, SousTraitance, LocationMateriel, FraisGeneraux, Autre }
public enum StatutCoutChantier { Brouillon, Validee, Annulee }
public enum TypePieceChantier { Devis, FactureClient, FactureFournisseur, CommandeFournisseur }

/// <summary>Dossier analytique : les ventes, achats et règlements restent dans leurs modules d'origine.</summary>
public class Chantier : Entity
{
    public string Numero { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int ClientId { get; set; }
    public string ClientNom { get; set; } = "";
    public int DepotId { get; set; }
    public string? Responsable { get; set; }
    public string? Adresse { get; set; }
    public DateOnly DateDebut { get; set; }
    public DateOnly DateFinPrevue { get; set; }
    public decimal MontantMarcheHt { get; set; }
    public string? Notes { get; set; }
    public StatutChantier Statut { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public string? ModifiePar { get; set; }
    public DateTime? TermineLe { get; set; }
    public DateTime? AnnuleLe { get; set; }
    public string? AnnulePar { get; set; }
    public string? MotifAnnulation { get; set; }
}

public class LotChantier : Entity
{
    public int ChantierId { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal BudgetHt { get; set; }
    public decimal AvancementPct { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

public class TacheChantier : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public string Libelle { get; set; } = "";
    public string? Responsable { get; set; }
    public DateOnly DateDebut { get; set; }
    public DateOnly DateFin { get; set; }
    public StatutTacheChantier Statut { get; set; }
    public decimal AvancementPct { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

public class JournalChantier : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public DateOnly Date { get; set; }
    public string? Meteo { get; set; }
    public int Effectif { get; set; }
    public decimal Heures { get; set; }
    public string Travaux { get; set; } = "";
    public string? Incidents { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public string? ModifiePar { get; set; }
}

/// <summary>Coût analytique HT hors articles stockés ; ne déclenche ni paiement ni écriture comptable.</summary>
public class DepenseChantier : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public DateOnly Date { get; set; }
    public CategorieDepenseChantier Categorie { get; set; }
    public int? FournisseurId { get; set; }
    public string? Reference { get; set; }
    public string Libelle { get; set; } = "";
    public string? Notes { get; set; }
    public decimal MontantHt { get; set; }
    public StatutCoutChantier Statut { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string? AnnuleePar { get; set; }
    public string? MotifAnnulation { get; set; }
}

/// <summary>Sortie de matériaux valorisée par le moteur de stock ; les coûts sont figés à la validation.</summary>
public class ConsommationChantier : Entity
{
    public int ChantierId { get; set; }
    public string Numero { get; set; } = "";
    public int DepotId { get; set; }
    public int? LotId { get; set; }
    public DateOnly Date { get; set; }
    public string? Notes { get; set; }
    public StatutCoutChantier Statut { get; set; }
    public decimal CoutTotalHt { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string? AnnuleePar { get; set; }
    public string? MotifAnnulation { get; set; }
    public List<LigneConsommationChantier> Lignes { get; set; } = new();
}

public class LigneConsommationChantier : Entity
{
    public int ConsommationId { get; set; }
    public int ArticleId { get; set; }
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; }
    public int? LotStockId { get; set; }
    public int? ZoneId { get; set; }
    public string? NumerosSerie { get; set; }
    public decimal CoutUnitaire { get; set; }
    public decimal CoutTotalHt { get; set; }
}

/// <summary>Lien unique vers une pièce d'origine. Informatif : aucun ajout automatique aux coûts réels.</summary>
public class PieceChantier : Entity
{
    public int ChantierId { get; set; }
    public TypePieceChantier Type { get; set; }
    public int? DocumentId { get; set; }
    public int? FactureAchatId { get; set; }
    public int? BonCommandeId { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
}
