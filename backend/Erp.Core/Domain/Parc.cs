namespace Erp.Core.Domain;

// Parc automobile : chaque véhicule est un équipement GMAO (compteur en km, entretien préventif et correctif, réforme, immobilisation)
// complété par ses données propres : immatriculation, carte grise, propriété ou location, affectations, carburant, échéances
// réglementaires, assurances, sinistres, dépenses et réservations.

public enum CategorieVehicule { Tourisme, Utilitaire, Camion, Bus, Moto, Engin, Remorque, Autre }
public enum EnergieVehicule { Essence, Diesel, Hybride, HybrideRechargeable, Electrique, Gpl, Gnv, Autre }
public enum ProprieteVehicule { Propriete, CreditBail, LocationLongueDuree, LocationCourteDuree, MiseADisposition }
public enum TypeAffectationVehicule { Nominative, Service, Pool }
public enum StatutVehicule { EnService, Reforme }
public enum TypeEcheanceVehicule { Vignette, VisiteTechnique, CarteGrise, AutorisationTransport, Tachygraphe, Extincteur, ControlePollution, Autre }
public enum FormuleAssurance { ResponsabiliteCivile, TiersEtendu, TousRisques, Flotte, Autre }
public enum TypeSinistre { Accident, BrisDeGlace, Vol, TentativeVol, Incendie, Vandalisme, EvenementNaturel, Autre }
public enum ResponsabiliteSinistre { Indeterminee, NonResponsable, Partagee, Responsable }
public enum StatutSinistre { Declare, EnExpertise, EnReparation, Indemnise, Clos, SansSuite }
public enum ModePaiementCarburant { Carte, Bon, Especes, Autre }
public enum TypeDepenseVehicule { Entretien, Reparation, Pneumatiques, Lavage, Peage, Parking, Amende, Taxe, Location, Accessoire, Autre }
public enum StatutReservationVehicule { Demandee, Acceptee, Refusee, EnCours, Terminee, Annulee }
public enum TypeEvenementVehicule { Creation, Affectation, FinAffectation, Releve, Reforme, Modification, Sinistre, Reservation }
public enum TypeReformeVehicule { Cession, Epave, Vol, Restitution, Autre }

/// <summary>Véhicule du parc : extension d'un équipement GMAO (code, site, marque, modèle, acquisition, compteur km, statut technique).</summary>
public class Vehicule : Entity
{
    public int EquipementId { get; set; }
    public Equipement? Equipement { get; set; }
    /// <summary>Immatriculation normalisée (ex. « 123 TU 4567 », « RS 123456 »), unique.</summary>
    public string Immatriculation { get; set; } = "";
    /// <summary>Numéro d'identification du véhicule (VIN, 17 caractères), unique s'il est renseigné.</summary>
    public string? Vin { get; set; }
    public CategorieVehicule Categorie { get; set; }
    public EnergieVehicule Energie { get; set; }
    public string? Finition { get; set; }
    public int? PuissanceFiscale { get; set; }
    public int? Cylindree { get; set; }
    public int? Places { get; set; }
    /// <summary>Poids total autorisé en charge (kg).</summary>
    public int? Ptac { get; set; }
    public string? Couleur { get; set; }
    public DateOnly? DatePremiereCirculation { get; set; }
    public string? NumeroCarteGrise { get; set; }
    public DateOnly? CarteGriseLe { get; set; }
    /// <summary>Capacité du réservoir (litres) : contrôle des pleins.</summary>
    public decimal? Reservoir { get; set; }
    /// <summary>Consommation de référence (L/100 km) : base des alertes de surconsommation.</summary>
    public decimal? ConsommationReference { get; set; }
    // Propriété ou location
    public ProprieteVehicule Propriete { get; set; }
    public int? LoueurId { get; set; }
    public Tier? Loueur { get; set; }
    public string? ContratLocation { get; set; }
    public DateOnly? DebutLocation { get; set; }
    public DateOnly? FinLocation { get; set; }
    public decimal LoyerMensuel { get; set; }
    /// <summary>Kilométrage prévu au contrat de location (dépassement facturé par le loueur).</summary>
    public decimal? KmContractuel { get; set; }
    /// <summary>Disponible à la réservation (véhicules de pool).</summary>
    public bool Pool { get; set; }
    public bool UsagePersonnel { get; set; }
    public StatutVehicule Statut { get; set; }
    public DateOnly? DateReforme { get; set; }
    public TypeReformeVehicule? TypeReforme { get; set; }
    public decimal? KmReforme { get; set; }
    public decimal? PrixCession { get; set; }
    public int? AcheteurId { get; set; }
    public string? MotifReforme { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

/// <summary>Affectation d'un véhicule : conducteur attitré (nominative), service ou pool, avec kilométrage et état à la remise et au retour.</summary>
public class AffectationVehicule : Entity
{
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public TypeAffectationVehicule Type { get; set; }
    public int? EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public int? ServiceId { get; set; }
    public DateTime Debut { get; set; }
    public DateTime? Fin { get; set; }
    public decimal? KmDebut { get; set; }
    public decimal? KmFin { get; set; }
    public string? EtatDepart { get; set; }
    public string? EtatRetour { get; set; }
    public string? Motif { get; set; }
    public string? Utilisateur { get; set; }
}

/// <summary>Permis de conduire d'un employé : contrôlé à l'affectation et à la réservation.</summary>
public class PermisConduire : Entity
{
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public string Numero { get; set; } = "";
    /// <summary>Catégories séparées par des virgules (A, B, C, D, E…).</summary>
    public string Categories { get; set; } = "B";
    public DateOnly? Delivrance { get; set; }
    public DateOnly? Expiration { get; set; }
    public string? Notes { get; set; }
}

public class CarteCarburant : Entity
{
    public string Numero { get; set; } = "";
    public string? Fournisseur { get; set; }
    public int? VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public int? EmployeId { get; set; }
    public decimal? PlafondMensuel { get; set; }
    public DateOnly? Expiration { get; set; }
    public bool Active { get; set; } = true;
}

public class PleinCarburant : Entity
{
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public DateTime Date { get; set; }
    public int? ConducteurId { get; set; }
    public Employe? Conducteur { get; set; }
    public decimal Kilometrage { get; set; }
    public decimal Litres { get; set; }
    public decimal PrixLitre { get; set; }
    public decimal Montant { get; set; }
    public bool PleinComplet { get; set; } = true;
    public EnergieVehicule Energie { get; set; }
    public string? Station { get; set; }
    public ModePaiementCarburant Mode { get; set; }
    public int? CarteId { get; set; }
    public CarteCarburant? Carte { get; set; }
    public string? Reference { get; set; }
    /// <summary>Anomalies détectées à la saisie (kilométrage, quantité, consommation).</summary>
    public string? Anomalies { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Échéance réglementaire : vignette, visite technique, carte grise, autorisation de transport, tachygraphe, extincteur…</summary>
public class EcheanceVehicule : Entity
{
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public TypeEcheanceVehicule Type { get; set; }
    public string? Libelle { get; set; }
    public DateOnly? Debut { get; set; }
    public DateOnly Fin { get; set; }
    public decimal Montant { get; set; }
    public string? Reference { get; set; }
    public string? Organisme { get; set; }
    /// <summary>Renouvelée par l'échéance suivante : plus d'alerte.</summary>
    public bool Renouvelee { get; set; }
    public string? Notes { get; set; }
}

public class AssuranceVehicule : Entity
{
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public int? AssureurId { get; set; }
    public Tier? Assureur { get; set; }
    public string? NomAssureur { get; set; }
    public string NumeroPolice { get; set; } = "";
    public FormuleAssurance Formule { get; set; }
    public DateOnly Debut { get; set; }
    public DateOnly Fin { get; set; }
    public decimal Prime { get; set; }
    public decimal Franchise { get; set; }
    public string? Garanties { get; set; }
    public string? Attestation { get; set; }
    public string? Intermediaire { get; set; }
    public bool Renouvelee { get; set; }
}

public class SinistreVehicule : Entity
{
    public string Numero { get; set; } = "";
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public DateTime Date { get; set; }
    public string? Lieu { get; set; }
    public TypeSinistre Type { get; set; }
    /// <summary>Conducteur au moment des faits (proposé d'après l'affectation en cours).</summary>
    public int? ConducteurId { get; set; }
    public Employe? Conducteur { get; set; }
    public string Description { get; set; } = "";
    public string? TiersImplique { get; set; }
    public bool ConstatAmiable { get; set; }
    public bool Blesses { get; set; }
    public bool VehiculeImmobilise { get; set; }
    public ResponsabiliteSinistre Responsabilite { get; set; }
    public int? AssuranceId { get; set; }
    public AssuranceVehicule? Assurance { get; set; }
    public DateOnly? DeclareLe { get; set; }
    public string? NumeroDossier { get; set; }
    public string? Expert { get; set; }
    public DateOnly? ExpertiseLe { get; set; }
    public decimal MontantDegats { get; set; }
    public decimal Franchise { get; set; }
    public decimal Indemnite { get; set; }
    public DateOnly? IndemniseLe { get; set; }
    /// <summary>Part retenue au conducteur responsable (si la politique de l'entreprise le prévoit).</summary>
    public decimal RetenueConducteur { get; set; }
    public StatutSinistre Statut { get; set; }
    /// <summary>Demande d'intervention GMAO pour la réparation.</summary>
    public int? DemandeInterventionId { get; set; }
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
}

/// <summary>Dépense directe hors carburant et hors ordres de travail GMAO : garage, pneus, lavage, péage, parking, amende, taxe…</summary>
public class DepenseVehicule : Entity
{
    public int VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public DateOnly Date { get; set; }
    public TypeDepenseVehicule Type { get; set; }
    public string Libelle { get; set; } = "";
    public decimal Montant { get; set; }
    public decimal? Kilometrage { get; set; }
    public int? FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public int? FactureAchatId { get; set; }
    public string? Reference { get; set; }
    /// <summary>Conducteur concerné (amende : identifié d'après l'affectation à la date de l'infraction).</summary>
    public int? ConducteurId { get; set; }
    public Employe? Conducteur { get; set; }
    /// <summary>Amende : imputée au conducteur (retenue ou remboursement).</summary>
    public bool ImputeeConducteur { get; set; }
    public string? Utilisateur { get; set; }
}

/// <summary>Demande de véhicule de pool : réservation, sortie et retour avec kilométrage.</summary>
public class ReservationVehicule : Entity
{
    public string Numero { get; set; } = "";
    public int? VehiculeId { get; set; }
    public Vehicule? Vehicule { get; set; }
    public int? ConducteurId { get; set; }
    public Employe? Conducteur { get; set; }
    public string Demandeur { get; set; } = "";
    public DateTime Debut { get; set; }
    public DateTime Fin { get; set; }
    public string? Destination { get; set; }
    public string Motif { get; set; } = "";
    public int? Passagers { get; set; }
    public StatutReservationVehicule Statut { get; set; }
    public string? MotifRefus { get; set; }
    public DateTime? SortieLe { get; set; }
    public decimal? KmDepart { get; set; }
    public DateTime? RetourLe { get; set; }
    public decimal? KmRetour { get; set; }
    public string? EtatRetour { get; set; }
    public string? TraitePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Journal des événements de la vie du véhicule (le carnet de vie y ajoute pleins, dépenses, échéances, sinistres et ordres de travail).</summary>
public class EvenementVehicule : Entity
{
    public int VehiculeId { get; set; }
    public DateTime Date { get; set; }
    public TypeEvenementVehicule Type { get; set; }
    public string Libelle { get; set; } = "";
    public decimal? Kilometrage { get; set; }
    public string? Utilisateur { get; set; }
}
