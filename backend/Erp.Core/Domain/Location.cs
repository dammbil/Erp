namespace Erp.Core.Domain;

public enum UniteLocation { Jour, Semaine, Mois, Forfait }
public enum PeriodiciteLocation { Mensuelle, Hebdomadaire, Quotidienne, FinDeContrat, Manuelle }
public enum StatutContratLocation { Brouillon, EnCours, Termine, Annule }

/// <summary>
/// Contrat de location : client, période prévue, matériel et tarifs. Le matériel sort par des bons de location
/// (dépôt de location → dépôt virtuel « chez les clients ») et revient par des bons de retour ; la facturation se fait par période
/// sur la durée réelle de présence chez le client (dates des bons), au prorata de l'unité de tarif.
/// </summary>
public class ContratLocation : Entity
{
    public string? Numero { get; set; }
    public StatutContratLocation Statut { get; set; } = StatutContratLocation.Brouillon;
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public int DepotId { get; set; }
    public Depot? Depot { get; set; }
    public DateOnly DateDebut { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    /// <summary>Fin prévue (vide = durée indéterminée).</summary>
    public DateOnly? DateFin { get; set; }
    public PeriodiciteLocation Periodicite { get; set; } = PeriodiciteLocation.Mensuelle;
    /// <summary>Facturé jusqu'à cette date incluse (la prochaine période commence le lendemain).</summary>
    public DateOnly? FactureJusquau { get; set; }
    public string? AdresseChantier { get; set; }
    public string? Reference { get; set; }
    public decimal Caution { get; set; }
    public DateOnly? CautionRecueLe { get; set; }
    public string? CautionMode { get; set; }
    public DateOnly? CautionRestitueeLe { get; set; }
    public decimal RemisePct { get; set; }
    public int? ModePaiementId { get; set; }
    public string? Conditions { get; set; }
    public string? Notes { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? ClotureLe { get; set; }
    public List<LigneContratLocation> Lignes { get; set; } = new();
}

public class LigneContratLocation : Entity
{
    public int ContratLocationId { get; set; }
    public int Ordre { get; set; }
    public int? ArticleId { get; set; }
    public Article? Article { get; set; }
    public string? CodeArticle { get; set; }
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; } = 1;
    public UniteLocation Unite { get; set; } = UniteLocation.Jour;
    /// <summary>Prix HT par unité de tarif (jour, semaine, mois…) et par article loué ; forfait = prix de la période.</summary>
    public decimal PrixUnitaireHt { get; set; }
    public decimal RemisePct { get; set; }
    public int? TauxTvaId { get; set; }
    /// <summary>Non récupérable : vendu (facturé une fois, au prix unitaire), jamais retourné.</summary>
    public bool NonRecuperable { get; set; }
    public string? NumerosSerie { get; set; }
}

/// <summary>Période facturée d'un contrat (empêche une double facturation ; supprimée avec le brouillon de facture).</summary>
public class FactureLocation : Entity
{
    public int ContratLocationId { get; set; }
    public int DocumentId { get; set; }
    public DateOnly Du { get; set; }
    public DateOnly Au { get; set; }
    public decimal MontantHt { get; set; }
}
