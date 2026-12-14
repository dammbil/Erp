namespace Erp.Core.Domain;

/*
 * GMAO — gestion de la maintenance assistée par ordinateur.
 * Vocabulaire et classements : EN 13306 (types de maintenance, états d'un bien), ISO 14224 (hiérarchie des équipements,
 * codes de défaillance : mode, cause, mécanisme, action), EN 15341 (indicateurs : MTBF, MTTR, disponibilité, coûts),
 * ISO 55000 (cycle de vie : acquisition, exploitation, maintenance, réforme).
 */

/// <summary>État d'un équipement (EN 13306 : en fonctionnement, en panne, en maintenance, à l'arrêt, réformé).</summary>
public enum StatutEquipement { EnService, EnPanne, EnMaintenance, Arrete, Reforme }

/// <summary>Criticité : A = arrêt de production ou risque sécurité, B = gêne importante, C = faible impact.</summary>
public enum CriticiteEquipement { A, B, C }

/// <summary>Types de maintenance (EN 13306).</summary>
public enum TypeMaintenance
{
    /// <summary>Préventive systématique : à intervalle de temps ou d'usage fixe.</summary>
    PreventiveSystematique,
    /// <summary>Préventive conditionnelle : déclenchée par une mesure ou un seuil (vibration, température, usure).</summary>
    PreventiveConditionnelle,
    /// <summary>Corrective palliative : dépannage provisoire.</summary>
    CorrectivePalliative,
    /// <summary>Corrective curative : réparation définitive après défaillance.</summary>
    CorrectiveCurative,
    /// <summary>Améliorative : modification pour supprimer une cause de défaillance ou améliorer le bien.</summary>
    Ameliorative,
    /// <summary>Réglementaire : contrôles et inspections obligatoires (levage, pression, électricité, incendie).</summary>
    Reglementaire,
}

public enum PrioriteMaintenance { Urgente, Haute, Normale, Basse }
public enum StatutDemandeIntervention { Nouvelle, Acceptee, Rejetee, Annulee }
public enum StatutOrdreTravail { Brouillon, Planifie, EnCours, AttentePieces, Termine, Cloture, Annule }
public enum PeriodiciteMaintenance { Jours, Semaines, Mois, Annees, Compteur }
/// <summary>Codes de défaillance (ISO 14224, annexe B) : mode, cause, mécanisme, action corrective.</summary>
public enum TypeCodeDefaillance { Mode, Cause, Mecanisme, Action }
public enum StatutPieceMaintenance { Prevue, Consommee, Retournee }

/// <summary>Famille ou classe d'équipements (ISO 14224 : classe d'équipement), avec plan préventif type.</summary>
public class FamilleEquipement : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string? Description { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Équipement (bien maintenu) : fiche technique, acquisition, garantie, compteur, hiérarchie et état.</summary>
public class Equipement : Entity
{
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public int? FamilleId { get; set; }
    public FamilleEquipement? Famille { get; set; }
    /// <summary>Équipement parent (ligne, installation) : hiérarchie ISO 14224 site › installation › équipement › sous-ensemble.</summary>
    public int? ParentId { get; set; }
    public Equipement? Parent { get; set; }
    /// <summary>Site (dépôt) où se trouve l'équipement.</summary>
    public int DepotId { get; set; }
    public string? Localisation { get; set; }
    public CriticiteEquipement Criticite { get; set; } = CriticiteEquipement.B;
    public StatutEquipement Statut { get; set; }
    // Fiche technique
    public string? Fabricant { get; set; }
    public string? Modele { get; set; }
    public string? NumeroSerie { get; set; }
    public int? AnneeFabrication { get; set; }
    public string? CaracteristiquesTechniques { get; set; }
    // Acquisition (ISO 55000 : début du cycle de vie)
    public DateOnly? DateAcquisition { get; set; }
    public int? FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    /// <summary>Facture fournisseur d'achat du bien (lien vers les achats de l'ERP).</summary>
    public int? FactureAchatId { get; set; }
    public string? ReferenceAcquisition { get; set; }
    public decimal CoutAcquisition { get; set; }
    public DateOnly? DateMiseEnService { get; set; }
    public DateOnly? FinGarantie { get; set; }
    public int? DureeVieAnnees { get; set; }
    public decimal ValeurRemplacement { get; set; }
    // Usage
    /// <summary>Unité du compteur d'usage (heures, km, cycles…) ; vide = pas de compteur.</summary>
    public string? UniteCompteur { get; set; }
    public decimal Compteur { get; set; }
    public DateTime? CompteurLe { get; set; }
    /// <summary>Technicien ou responsable de l'équipement (employé RH).</summary>
    public int? ResponsableId { get; set; }
    public Employe? Responsable { get; set; }
    public string? Notes { get; set; }
    // Fin de vie
    public DateOnly? DateReforme { get; set; }
    public string? MotifReforme { get; set; }
    public decimal? ValeurCession { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

/// <summary>Pièce de rechange recommandée pour un équipement (article du stock).</summary>
public class PieceRechangeEquipement : Entity
{
    public int EquipementId { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public decimal Quantite { get; set; } = 1;
    public string? Notes { get; set; }
}

/// <summary>Relevé du compteur d'usage (déclenche les plans préventifs à l'usage).</summary>
public class ReleveCompteur : Entity
{
    public int EquipementId { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public decimal Valeur { get; set; }
    public int? OrdreTravailId { get; set; }
    public string? Utilisateur { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Code de défaillance (ISO 14224) : mode, cause, mécanisme ou action.</summary>
public class CodeDefaillance : Entity
{
    public TypeCodeDefaillance Type { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; } = true;
}

/// <summary>Plan de maintenance préventive (systématique, conditionnelle ou réglementaire) d'un équipement.</summary>
public class PlanMaintenance : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int EquipementId { get; set; }
    public Equipement? Equipement { get; set; }
    public TypeMaintenance Type { get; set; } = TypeMaintenance.PreventiveSystematique;
    public PeriodiciteMaintenance Periodicite { get; set; } = PeriodiciteMaintenance.Mois;
    /// <summary>Intervalle en jours, semaines, mois ou années ; ou en unités de compteur.</summary>
    public decimal Intervalle { get; set; } = 1;
    public DateOnly? DerniereDate { get; set; }
    public decimal? DernierCompteur { get; set; }
    public DateOnly? ProchaineDate { get; set; }
    public decimal? ProchainCompteur { get; set; }
    /// <summary>Ordre de travail créé ce nombre de jours avant l'échéance (ou d'unités avant, pour un compteur).</summary>
    public decimal Anticipation { get; set; } = 7;
    public decimal DureeEstimeeHeures { get; set; } = 1;
    public PrioriteMaintenance Priorite { get; set; } = PrioriteMaintenance.Normale;
    public int? TechnicienId { get; set; }
    public string? Instructions { get; set; }
    public bool Actif { get; set; } = true;
    public List<TachePlanMaintenance> Taches { get; set; } = new();
    public List<PiecePlanMaintenance> Pieces { get; set; } = new();
    public int Version { get; set; } = 1;
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

public class TachePlanMaintenance : Entity
{
    public int PlanMaintenanceId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    /// <summary>Mesure attendue (ex. « 4,5 bar ± 0,2 ») ; le technicien saisit la valeur relevée.</summary>
    public string? ValeurAttendue { get; set; }
    public bool Obligatoire { get; set; } = true;
}

public class PiecePlanMaintenance : Entity
{
    public int PlanMaintenanceId { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public decimal Quantite { get; set; } = 1;
}

/// <summary>Demande d'intervention : signalement d'une panne ou d'une anomalie par n'importe quel utilisateur.</summary>
public class DemandeIntervention : Entity
{
    public string Numero { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public int EquipementId { get; set; }
    public Equipement? Equipement { get; set; }
    public string Description { get; set; } = "";
    public PrioriteMaintenance Priorite { get; set; } = PrioriteMaintenance.Normale;
    /// <summary>L'équipement est arrêté (panne bloquante) : il passe « en panne » et l'arrêt est chronométré.</summary>
    public bool EquipementArrete { get; set; }
    public StatutDemandeIntervention Statut { get; set; }
    public string? Demandeur { get; set; }
    public int? OrdreTravailId { get; set; }
    public string? TraiteePar { get; set; }
    public DateTime? TraiteeLe { get; set; }
    public string? MotifRejet { get; set; }
    /// <summary>Demande ouverte automatiquement par la supervision (alarme d'un équipement connecté).</summary>
    public bool Automatique { get; set; }
    public int? ModeDefaillanceId { get; set; }
}

/// <summary>Ordre de travail (bon d'intervention) : préventif, correctif, amélioratif ou réglementaire.</summary>
public class OrdreTravail : Entity
{
    public string Numero { get; set; } = "";
    public string Titre { get; set; } = "";
    public TypeMaintenance Type { get; set; } = TypeMaintenance.CorrectiveCurative;
    public PrioriteMaintenance Priorite { get; set; } = PrioriteMaintenance.Normale;
    public StatutOrdreTravail Statut { get; set; }
    public int EquipementId { get; set; }
    public Equipement? Equipement { get; set; }
    public int? DemandeId { get; set; }
    public int? PlanId { get; set; }
    public PlanMaintenance? Plan { get; set; }
    public string? Description { get; set; }
    public DateOnly DatePrevue { get; set; }
    /// <summary>Échéance du plan préventif à l'origine de l'ordre (conformité du préventif).</summary>
    public DateOnly? Echeance { get; set; }
    public decimal? CompteurEcheance { get; set; }
    public decimal DureeEstimeeHeures { get; set; }
    public int? TechnicienId { get; set; }
    public Employe? Technicien { get; set; }
    public DateTime? Debut { get; set; }
    public DateTime? Fin { get; set; }
    /// <summary>Arrêt de l'équipement (indisponibilité) : base du MTTR et de la disponibilité.</summary>
    public DateTime? ArretDebut { get; set; }
    public DateTime? ArretFin { get; set; }
    /// <summary>Ordre correctif dû à une défaillance (compte dans le MTBF).</summary>
    public bool Defaillance { get; set; }
    public int? ModeDefaillanceId { get; set; }
    public int? CauseDefaillanceId { get; set; }
    public int? MecanismeDefaillanceId { get; set; }
    public int? ActionId { get; set; }
    public string? Diagnostic { get; set; }
    public string? TravauxRealises { get; set; }
    public decimal? CompteurReleve { get; set; }
    public decimal CoutMainOeuvre { get; set; }
    public decimal CoutPieces { get; set; }
    public decimal CoutExterne { get; set; }
    public decimal CoutTotal { get; set; }
    public List<TacheOrdreTravail> Taches { get; set; } = new();
    public List<MainOeuvreOrdreTravail> MainOeuvre { get; set; } = new();
    public List<PieceOrdreTravail> Pieces { get; set; } = new();
    public List<CoutExterneOrdreTravail> CoutsExternes { get; set; } = new();
    public string? Notes { get; set; }
    public int Version { get; set; } = 1;
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public string? CreePar { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
    public DateTime? ClotureLe { get; set; }
    public string? CloturePar { get; set; }
    public string? MotifAnnulation { get; set; }
    /// <summary>Réception des travaux par le demandeur (utilisateur final) : préalable à la clôture d'un ordre issu d'une demande.</summary>
    public DateTime? ValideLe { get; set; }
    public string? ValidePar { get; set; }
    /// <summary>Satisfaction du demandeur, de 1 à 5.</summary>
    public int? Satisfaction { get; set; }
    public string? AvisDemandeur { get; set; }
    /// <summary>Refus des travaux par le demandeur : l'ordre est rouvert.</summary>
    public int RefusDemandeur { get; set; }
    public DateTime? RefuseLe { get; set; }
    public string? MotifRefusDemandeur { get; set; }
}

public class TacheOrdreTravail : Entity
{
    public int OrdreTravailId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    public string? ValeurAttendue { get; set; }
    public bool Obligatoire { get; set; } = true;
    public bool Faite { get; set; }
    /// <summary>Valeur relevée ou observation.</summary>
    public string? Resultat { get; set; }
    /// <summary>Contrôle non conforme : à traiter (ordre correctif ou amélioratif).</summary>
    public bool NonConforme { get; set; }
    public DateTime? FaiteLe { get; set; }
    public string? FaitePar { get; set; }
}

public class MainOeuvreOrdreTravail : Entity
{
    public int OrdreTravailId { get; set; }
    public int? EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public string Intervenant { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal Heures { get; set; }
    public decimal TauxHoraire { get; set; }
    public decimal Montant { get; set; }
}

/// <summary>Pièce prévue ou consommée sur un ordre de travail (sortie du stock du dépôt choisi).</summary>
public class PieceOrdreTravail : Entity
{
    public int OrdreTravailId { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    public int DepotId { get; set; }
    public decimal Quantite { get; set; }
    public int? LotStockId { get; set; }
    public int? ZoneId { get; set; }
    public string? NumerosSerie { get; set; }
    public StatutPieceMaintenance Statut { get; set; }
    public decimal CoutUnitaire { get; set; }
    public decimal CoutTotal { get; set; }
    public DateTime? ConsommeeLe { get; set; }
    public string? ConsommeePar { get; set; }
}

/// <summary>Coût externe : sous-traitance, intervention du constructeur, location d'outillage.</summary>
public class CoutExterneOrdreTravail : Entity
{
    public int OrdreTravailId { get; set; }
    public int? FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public string Libelle { get; set; } = "";
    public string? Reference { get; set; }
    public decimal MontantHt { get; set; }
    public DateOnly Date { get; set; }
}

// ───────────── Supervision des équipements connectés ─────────────

/// <summary>Moyen par lequel l'ERP reçoit l'état ou les alarmes d'un équipement.</summary>
public enum ProtocoleConnexion
{
    /// <summary>L'équipement (ou sa passerelle, automate, SCADA, Node-RED…) envoie ses alarmes à l'ERP en HTTP, avec un jeton.</summary>
    Webhook,
    /// <summary>L'ERP interroge périodiquement une adresse HTTP de l'équipement qui renvoie son état (JSON ou texte).</summary>
    HttpInterrogation,
    /// <summary>L'ERP lit périodiquement des registres ou des bits d'un automate ou d'un appareil Modbus TCP.</summary>
    ModbusTcp,
    /// <summary>L'ERP vérifie périodiquement que l'équipement répond sur le réseau (ICMP).</summary>
    Ping,
    /// <summary>L'équipement envoie ses journaux syslog (UDP) à l'ERP : imprimantes, onduleurs, switchs, NAS, caméras…</summary>
    Syslog,
    /// <summary>L'ERP s'abonne à un sujet d'un serveur MQTT (objets connectés, capteurs, passerelles IoT).</summary>
    Mqtt,
}

/// <summary>Gravité d'une alarme : une information est seulement journalisée ; un avertissement ou une panne ouvre une demande d'intervention.</summary>
public enum NiveauAlarme { Information, Avertissement, Panne }

public enum OperateurRegle { Egal, Different, Superieur, SuperieurOuEgal, Inferieur, InferieurOuEgal, Contient, Expression, Toujours }

/// <summary>Connexion d'un équipement à l'ERP (supervision) : réception ou lecture de son état, détection des alarmes.</summary>
public class ConnexionEquipement : Entity
{
    public int EquipementId { get; set; }
    public Equipement? Equipement { get; set; }
    public string Libelle { get; set; } = "";
    public ProtocoleConnexion Protocole { get; set; }
    public bool Actif { get; set; } = true;
    /// <summary>Adresse IP ou nom d'hôte (Modbus, ping, syslog, serveur MQTT).</summary>
    public string? Hote { get; set; }
    public int? Port { get; set; }
    /// <summary>Adresse interrogée (HTTP).</summary>
    public string? Url { get; set; }
    /// <summary>Sujet MQTT (jokers + et # permis).</summary>
    public string? Sujet { get; set; }
    /// <summary>Numéro d'esclave Modbus (unit id).</summary>
    public int UniteModbus { get; set; } = 1;
    public bool Tls { get; set; }
    public string? Utilisateur { get; set; }
    /// <summary>Mot de passe ou jeton d'accès à l'équipement, chiffré.</summary>
    public string? MotDePasse { get; set; }
    /// <summary>Jeton que l'équipement présente à l'ERP (webhook).</summary>
    public string? Jeton { get; set; }
    public int IntervalleSecondes { get; set; } = 60;
    /// <summary>Alarme « équipement injoignable » après ce nombre d'échecs de lecture consécutifs, ou ce silence (minutes) pour les envois.</summary>
    public bool AlarmePerteConnexion { get; set; } = true;
    public int EchecsAvantAlarme { get; set; } = 3;
    public int? SilenceMinutes { get; set; }
    public NiveauAlarme NiveauPerteConnexion { get; set; } = NiveauAlarme.Panne;
    /// <summary>Une alarme envoyée avec son propre niveau (avertissement, panne) ouvre une demande même si aucune règle ne la prévoit.</summary>
    public bool DemandeSurAlarmeNonPrevue { get; set; } = true;
    // État
    public DateTime? DernierContact { get; set; }
    public DateTime? DerniereLecture { get; set; }
    public int EchecsConsecutifs { get; set; }
    public string? DerniereErreur { get; set; }
    /// <summary>Dernières valeurs lues ou reçues (JSON), pour l'affichage.</summary>
    public string? DernieresValeurs { get; set; }
    public List<RegleAlarme> Regles { get; set; } = new();
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
    public string? ModifiePar { get; set; }
}

/// <summary>Règle d'alarme : condition sur une variable reçue ou lue, gravité et demande d'intervention à ouvrir.</summary>
public class RegleAlarme : Entity
{
    public int ConnexionEquipementId { get; set; }
    public int Ordre { get; set; }
    public string Libelle { get; set; } = "";
    /// <summary>Variable testée : champ JSON (« temperature », « etat.defaut »), « code », « message », registre Modbus (« hr:100 »)…</summary>
    public string Variable { get; set; } = "";
    public OperateurRegle Operateur { get; set; }
    public string? Valeur { get; set; }
    public NiveauAlarme Niveau { get; set; } = NiveauAlarme.Panne;
    public PrioriteMaintenance Priorite { get; set; } = PrioriteMaintenance.Haute;
    /// <summary>L'alarme signifie que l'équipement est arrêté : il passe « en panne » et l'arrêt est chronométré.</summary>
    public bool EquipementArrete { get; set; }
    /// <summary>Mode de défaillance ISO 14224 proposé pour le diagnostic.</summary>
    public int? ModeDefaillanceId { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Journal des alarmes et événements reçus des équipements connectés.</summary>
public class EvenementEquipement : Entity
{
    public int EquipementId { get; set; }
    public int? ConnexionEquipementId { get; set; }
    public int? RegleAlarmeId { get; set; }
    /// <summary>Clé de l'alarme (règle, code envoyé par l'équipement ou perte de connexion) : une alarme active n'ouvre qu'une demande.</summary>
    public string Cle { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public NiveauAlarme Niveau { get; set; }
    public string? Code { get; set; }
    public string Message { get; set; } = "";
    public string? Valeur { get; set; }
    /// <summary>Répétitions de la même alarme tant qu'elle reste active.</summary>
    public int Occurrences { get; set; } = 1;
    public DateTime DerniereOccurrence { get; set; } = DateTime.UtcNow;
    /// <summary>Alarme active (la condition est toujours vraie ou n'a pas été levée).</summary>
    public bool Active { get; set; } = true;
    public DateTime? RetourNormalLe { get; set; }
    public int? DemandeInterventionId { get; set; }
    public DateTime? AcquitteLe { get; set; }
    public string? AcquittePar { get; set; }
}
