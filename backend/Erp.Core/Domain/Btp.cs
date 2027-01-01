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
    // Conditions financières du marché
    /// <summary>TVA facturée sur les situations (taux du paramétrage).</summary>
    public int? TauxTvaId { get; set; }
    /// <summary>Retenue de garantie (% du TTC de chaque situation), restituée à la réception définitive.</summary>
    public decimal RetenueGarantiePct { get; set; } = 10;
    /// <summary>Avance forfaitaire de démarrage (% du marché), remboursée au prorata des situations.</summary>
    public decimal AvancePct { get; set; }
    public decimal AvanceMontantHt { get; set; }
    public int? AvanceDocumentId { get; set; }
    /// <summary>Pénalité de retard HT par jour calendaire au-delà de la fin prévue, plafonnée (% du marché).</summary>
    /// <summary>Délai d'exécution contractuel en jours calendaires à compter de l'ordre de service de démarrage (0 : fin prévue du chantier).</summary>
    public int DelaiContractuelJours { get; set; }
    /// <summary>Révision des prix : P = P0 × (part fixe + Σ coefficient × In / I0), In au mois d'exécution, I0 au mois de base.</summary>
    public bool RevisionActive { get; set; }
    public decimal RevisionPartFixe { get; set; } = 0.15m;
    public DateOnly? RevisionMoisBase { get; set; }
    public decimal PenaliteJourHt { get; set; }
    public decimal PenalitePlafondPct { get; set; } = 10;
    // Réception des travaux
    public DateOnly? DateReceptionProvisoire { get; set; }
    public bool ReceptionAvecReserves { get; set; }
    public DateOnly? DateReceptionDefinitive { get; set; }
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

public enum StatutSituation { Brouillon, Validee, Annulee }
public enum TypeCautionChantier { Soumission, Definitive, RestitutionAvance, RetenueGarantie, Autre }

/// <summary>
/// Poste du bordereau des prix (BPU / DQE) : quantité du marché × prix unitaire HT. Les postes d'un avenant
/// (travaux supplémentaires) portent l'avenant ; le montant du marché du chantier est la somme des postes.
/// </summary>
public class PosteMarche : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public int? AvenantId { get; set; }
    public int Ordre { get; set; }
    public string Numero { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "";
    public decimal QuantiteMarche { get; set; }
    public decimal PrixUnitaireHt { get; set; }
    public decimal MontantHt { get; set; }
    /// <summary>Ouvrage de la bibliothèque d'où vient le poste (étude de prix).</summary>
    public int? OuvrageId { get; set; }
    /// <summary>Déboursé sec unitaire HT (coût prévu : main-d'œuvre, matériaux, matériel, frais) : budget du poste = quantité × déboursé.</summary>
    public decimal DebourseUnitaireHt { get; set; }
    public int Version { get; set; } = 1;
}

/// <summary>Avenant au marché : travaux supplémentaires ou modificatifs (ses postes s'ajoutent au bordereau).</summary>
public class AvenantChantier : Entity
{
    public int ChantierId { get; set; }
    public int Numero { get; set; }
    public DateOnly Date { get; set; }
    public string Objet { get; set; } = "";
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
}

/// <summary>
/// Situation de travaux (décompte) : quantités cumulées exécutées par poste, montant du mois par différence avec la
/// situation précédente, remboursement de l'avance, pénalités, TVA et retenue de garantie. Figée à la validation ;
/// la facture client se crée depuis la situation validée.
/// </summary>
public class SituationTravaux : Entity
{
    public int ChantierId { get; set; }
    public int Numero { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly Au { get; set; }
    public StatutSituation Statut { get; set; }
    public decimal CumulHt { get; set; }
    public decimal PrecedentHt { get; set; }
    public decimal TravauxHt { get; set; }
    public decimal RemboursementAvanceHt { get; set; }
    public decimal PenalitesHt { get; set; }
    /// <summary>Coefficient de révision K appliqué aux travaux du mois (1 sans révision) ; provisoire si un index du mois manque.</summary>
    public decimal CoefficientRevision { get; set; } = 1;
    public decimal RevisionHt { get; set; }
    public bool RevisionProvisoire { get; set; }
    public decimal NetHt { get; set; }
    public decimal TauxTva { get; set; }
    public decimal TvaMontant { get; set; }
    public decimal Ttc { get; set; }
    public decimal RetenueGarantiePct { get; set; }
    public decimal RetenueGarantie { get; set; }
    public decimal NetAPayer { get; set; }
    public int? DocumentId { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public string? MotifAnnulation { get; set; }
    public List<LigneSituation> Lignes { get; set; } = new();
}

public class LigneSituation : Entity
{
    public int SituationId { get; set; }
    public int PosteId { get; set; }
    public decimal QuantiteCumulee { get; set; }
    public decimal QuantitePrecedente { get; set; }
    public decimal PrixUnitaireHt { get; set; }
    public decimal MontantCumuleHt { get; set; }
    public decimal MontantPrecedentHt { get; set; }
    public decimal MontantMoisHt { get; set; }
}

/// <summary>Réserve formulée à la réception : levée par l'entreprise ou le sous-traitant concerné.</summary>
public class ReserveChantier : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public string Description { get; set; } = "";
    public string? Localisation { get; set; }
    public string? Intervenant { get; set; }
    public DateOnly ConstateeLe { get; set; }
    public DateOnly? Echeance { get; set; }
    public DateOnly? LeveeLe { get; set; }
    public string? LeveePar { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
}

/// <summary>Caution bancaire du marché (provisoire, définitive, restitution d'avance, retenue de garantie).</summary>
public class CautionChantier : Entity
{
    public int ChantierId { get; set; }
    public TypeCautionChantier Type { get; set; }
    public string Banque { get; set; } = "";
    public string? Numero { get; set; }
    public decimal Montant { get; set; }
    public DateOnly DateEmission { get; set; }
    public DateOnly? DateEcheance { get; set; }
    public DateOnly? RestitueeLe { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
}

// ───────────── Exécution du marché : ordres de service, révision des prix ─────────────

/// <summary>Ordre de service : démarrage, arrêt, reprise, prolongation de délai, ou ordre sans effet sur le délai.</summary>
public enum TypeOrdreService { Demarrage, Arret, Reprise, Prolongation, Autre }

public class OrdreServiceChantier : Entity
{
    public int ChantierId { get; set; }
    public int Numero { get; set; }
    public TypeOrdreService Type { get; set; }
    /// <summary>Date d'effet de l'ordre.</summary>
    public DateOnly Date { get; set; }
    public string Objet { get; set; } = "";
    /// <summary>Jours calendaires ajoutés au délai (prolongation seulement).</summary>
    public int JoursProlongation { get; set; }
    public string? Notes { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
}

/// <summary>Index de prix servant à la révision (index BT, matériaux, salaires…), avec ses valeurs mensuelles publiées.</summary>
public class IndexPrix : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
    public List<ValeurIndexPrix> Valeurs { get; set; } = new();
}

public class ValeurIndexPrix : Entity
{
    public int IndexPrixId { get; set; }
    /// <summary>Premier jour du mois de la valeur.</summary>
    public DateOnly Mois { get; set; }
    public decimal Valeur { get; set; }
}

/// <summary>Terme de la formule de révision d'un chantier : coefficient de pondération d'un index.</summary>
public class TermeRevision : Entity
{
    public int ChantierId { get; set; }
    public int IndexPrixId { get; set; }
    public IndexPrix? Index { get; set; }
    public decimal Coefficient { get; set; }
}

// ───────────── Étude de prix : bibliothèque d'ouvrages ─────────────

public enum NatureComposant { MainOeuvre, Materiau, Materiel, SousTraitance, Frais }

/// <summary>Ouvrage type (ex. « Béton armé pour poteaux, m³ ») : sous-détail de prix par unité et coefficient de vente.</summary>
public class OuvrageBtp : Entity
{
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "U";
    public string? Famille { get; set; }
    /// <summary>Prix de vente HT = déboursé sec × coefficient (frais de chantier, frais généraux, bénéfice).</summary>
    public decimal CoefficientVente { get; set; } = 1.25m;
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
    public List<ComposantOuvrage> Composants { get; set; } = new();
}

public class ComposantOuvrage : Entity
{
    public int OuvrageId { get; set; }
    public int Ordre { get; set; }
    public NatureComposant Nature { get; set; }
    public int? ArticleId { get; set; }
    public string Designation { get; set; } = "";
    public string Unite { get; set; } = "U";
    /// <summary>Quantité pour une unité d'ouvrage (ex. 0,35 m³ de béton par m², 8 h de main-d'œuvre).</summary>
    public decimal Quantite { get; set; }
    public decimal CoutUnitaireHt { get; set; }
}

// ───────────── Pointage de la main-d'œuvre et du matériel ─────────────

public enum TypePointage { MainOeuvre, Materiel }

/// <summary>Heures d'un salarié ou d'un engin sur le chantier, valorisées au coût horaire ; le pointage validé entre dans le coût réel.</summary>
public class PointageChantier : Entity
{
    public int ChantierId { get; set; }
    public int? LotId { get; set; }
    public DateOnly Date { get; set; }
    public TypePointage Type { get; set; }
    public int? EmployeId { get; set; }
    /// <summary>Engin ou véhicule (équipement de la maintenance ; un véhicule du parc y est rattaché).</summary>
    public int? EquipementId { get; set; }
    /// <summary>Nom du salarié ou de l'engin (figé à la saisie).</summary>
    public string Ressource { get; set; } = "";
    public decimal Heures { get; set; }
    public decimal CoutHoraireHt { get; set; }
    public decimal MontantHt { get; set; }
    public StatutCoutChantier Statut { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public string? MotifAnnulation { get; set; }
}

// ───────────── Planning : dépendances entre tâches ─────────────

/// <summary>FD : le successeur commence après la fin du prédécesseur ; DD : ils commencent ensemble ; FF : ils finissent ensemble (décalage en jours).</summary>
public enum TypeDependance { FinDebut, DebutDebut, FinFin }

public class DependanceTache : Entity
{
    public int ChantierId { get; set; }
    public int PredecesseurId { get; set; }
    public int SuccesseurId { get; set; }
    public TypeDependance Type { get; set; }
    /// <summary>Décalage (jours calendaires) : positif = délai d'attente (séchage…), négatif = chevauchement.</summary>
    public int DecalageJours { get; set; }
}

// ───────────── Sous-traitance ─────────────

public enum StatutContratSousTraitance { Brouillon, Actif, Solde, Resilie }

/// <summary>Contrat de sous-traitance d'un lot ou d'une partie des travaux (agrément du maître d'ouvrage, paiement direct éventuel).</summary>
public class ContratSousTraitance : Entity
{
    public int ChantierId { get; set; }
    public string Numero { get; set; } = "";
    public int SousTraitantId { get; set; }
    public string SousTraitantNom { get; set; } = "";
    public int? LotId { get; set; }
    public string Objet { get; set; } = "";
    public decimal MontantHt { get; set; }
    public decimal RetenueGarantiePct { get; set; }
    public DateOnly DateSignature { get; set; }
    /// <summary>Date d'agrément du sous-traitant et de ses conditions de paiement par le maître d'ouvrage.</summary>
    public DateOnly? AgreeLe { get; set; }
    /// <summary>Le maître d'ouvrage paie directement le sous-traitant (le décompte reste suivi ici).</summary>
    public bool PaiementDirect { get; set; }
    public StatutContratSousTraitance Statut { get; set; }
    public string? Notes { get; set; }
    public string? MotifResiliation { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

/// <summary>Situation (décompte) du sous-traitant : avancement cumulé ; la validation crée la dépense de sous-traitance du chantier.</summary>
public class SituationSousTraitance : Entity
{
    public int ContratId { get; set; }
    public int Numero { get; set; }
    public DateOnly Date { get; set; }
    public decimal AvancementCumulePct { get; set; }
    public decimal MontantCumuleHt { get; set; }
    public decimal MontantPeriodeHt { get; set; }
    public decimal RetenueGarantieHt { get; set; }
    public decimal NetHt { get; set; }
    public string? Reference { get; set; }
    public StatutCoutChantier Statut { get; set; }
    public int? DepenseId { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public string? MotifAnnulation { get; set; }
}

// ───────────── Attachements et métrés ─────────────

public enum StatutAttachement { Brouillon, Valide, Annule }

/// <summary>Attachement (constat contradictoire des travaux exécutés) : lignes de métré par poste du bordereau ; validé, il alimente les situations.</summary>
public class AttachementChantier : Entity
{
    public int ChantierId { get; set; }
    public int Numero { get; set; }
    public DateOnly Date { get; set; }
    public string Objet { get; set; } = "";
    /// <summary>Représentant du maître d'œuvre / maître d'ouvrage ayant signé l'attachement contradictoire.</summary>
    public string? SignePar { get; set; }
    public StatutAttachement Statut { get; set; }
    public string? Notes { get; set; }
    public string? MotifAnnulation { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime? ValideLe { get; set; }
    public string? ValidePar { get; set; }
    public List<LigneMetre> Lignes { get; set; } = new();
}

/// <summary>Ligne de métré : quantité = nombre × longueur × largeur × hauteur (dimensions vides ignorées) ; un nombre négatif déduit (ouvertures…).</summary>
public class LigneMetre : Entity
{
    public int AttachementId { get; set; }
    public int PosteId { get; set; }
    public int Ordre { get; set; }
    public string? Localisation { get; set; }
    public decimal Nombre { get; set; } = 1;
    public decimal? Longueur { get; set; }
    public decimal? Largeur { get; set; }
    public decimal? Hauteur { get; set; }
    public decimal Quantite { get; set; }
}

