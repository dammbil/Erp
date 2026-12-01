namespace Erp.Core.Domain;

public enum NatureAnalytique { Charge, Produit }
public enum StatutPieceAnalytique { Brouillon, Validee }
public enum StatutPeriodeAnalytique { Ouverte, Cloturee }
public enum TypeSourceAnalytique { Manuelle, FactureVente, FactureAchat, ConsommationBtp }

public class AxeAnalytique : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
    public int Version { get; set; } = 1;
}

public class CentreAnalytique : Entity
{
    public int AxeId { get; set; }
    public int DepotId { get; set; }
    public int? ChantierId { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
    public int Version { get; set; } = 1;
}

/// <summary>Référence de charge (classe 6) ou produit (classe 7), sans grand livre général.</summary>
public class CompteAnalytique : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public NatureAnalytique Nature { get; set; }
    public bool Actif { get; set; } = true;
    public int Version { get; set; } = 1;
}

public class CleAnalytique : Entity
{
    public int AxeId { get; set; }
    public int DepotId { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
    public int Version { get; set; } = 1;
    public List<LigneCleAnalytique> Repartition { get; set; } = new();
}

public class LigneCleAnalytique : Entity
{
    public int CleId { get; set; }
    public int CentreId { get; set; }
    public decimal Pourcentage { get; set; }
}

public class PeriodeAnalytique : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public DateOnly Debut { get; set; }
    public DateOnly Fin { get; set; }
    public StatutPeriodeAnalytique Statut { get; set; }
    public int Version { get; set; } = 1;
    public DateTime? ClotureeLe { get; set; }
    public string? ClotureePar { get; set; }
}

/// <summary>
/// Pièce de gestion analytique. Après validation, montants et libellés sont figés.
/// Une extourne est une autre pièce de signe opposé ; les deux restent agrégées.
/// </summary>
public class PieceAnalytique : Entity
{
    public string? Numero { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DateOperation { get; set; }
    public int PeriodeId { get; set; }
    public int AxeId { get; set; }
    public int DepotId { get; set; }
    public int CompteId { get; set; }
    public string AxeCode { get; set; } = "";
    public string AxeLibelle { get; set; } = "";
    public string CompteCode { get; set; } = "";
    public string CompteLibelle { get; set; } = "";
    public NatureAnalytique Nature { get; set; }
    public string Libelle { get; set; } = "";
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public decimal Montant { get; set; }
    public StatutPieceAnalytique Statut { get; set; }
    public TypeSourceAnalytique TypeSource { get; set; }
    public int? SourceId { get; set; }
    public string? SourceNumero { get; set; }
    public int? SourceChantierId { get; set; }
    /// <summary>Réservation unique type/source/axe, libérée uniquement à l'extourne ou suppression du brouillon.</summary>
    public string? CleSource { get; set; }
    public int? ExtourneDeId { get; set; }
    public int? ExtourneeParId { get; set; }
    public string? MotifExtourne { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ModifieLe { get; set; }
    public string? ModifiePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public List<LignePieceAnalytique> Repartition { get; set; } = new();
}

public class LignePieceAnalytique : Entity
{
    public int PieceId { get; set; }
    public int CentreId { get; set; }
    public string CentreCode { get; set; } = "";
    public string CentreLibelle { get; set; } = "";
    public decimal Pourcentage { get; set; }
    public decimal Montant { get; set; }
}

public class BudgetAnalytique : Entity
{
    public int PeriodeId { get; set; }
    public int CentreId { get; set; }
    public NatureAnalytique Nature { get; set; }
    public decimal Montant { get; set; }
    public int Version { get; set; } = 1;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}
