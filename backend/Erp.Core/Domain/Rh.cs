namespace Erp.Core.Domain;

// ====================================================================== Paramètres RH (fiche employeur)

/// <summary>
/// Fiche employeur (ligne unique Id = 1) : identité sociale (CNSS, convention collective…) et règles de temps de travail
/// appliquées au calcul de la présence. Les coordonnées générales restent celles de la fiche Société.
/// </summary>
public class ParametresRh : Entity
{
    public string? NumeroCnssEmployeur { get; set; }
    public string? CodeBureauCnss { get; set; }
    public string? RegimeCnss { get; set; } = "Sécurité sociale (SSC) — loi n° 1 de 2014";
    public decimal TauxAccidentTravail { get; set; }
    public string? ConventionCollective { get; set; }
    public string? SecteurActivite { get; set; }
    public string? Activite { get; set; }
    public string? ResponsableRh { get; set; }
    public string? EmailRh { get; set; }
    public string? InspectionTravail { get; set; }
    public string? MedecineTravail { get; set; }
    public string? CaisseRetraiteComplementaire { get; set; }
    public string? AssuranceGroupe { get; set; }
    /// <summary>Régime horaire légal ou conventionnel (heures par semaine) : 48 au plus en Jordanie (Code du travail, art. 56).</summary>
    public decimal HeuresHebdomadaires { get; set; } = 48;
    public decimal HeuresJour { get; set; } = 8;
    /// <summary>Jours de repos hebdomadaire par défaut (0 = dimanche … 6 = samedi), séparés par des virgules.</summary>
    public string JoursRepos { get; set; } = "5,6";
    /// <summary>Tolérances avant de compter un retard / un départ anticipé (minutes).</summary>
    public int ToleranceRetardMin { get; set; } = 10;
    public int ToleranceDepartMin { get; set; } = 10;
    /// <summary>Heures supplémentaires comptées au-delà de ce dépassement quotidien (minutes).</summary>
    public int SeuilHeuresSupMin { get; set; } = 15;
    /// <summary>Deux pointages du même badge à moins de N minutes = doublon ignoré.</summary>
    public int AntiDoublonMin { get; set; } = 2;
    /// <summary>Acquisition de congés payés par mois de travail effectif (jours).</summary>
    /// <summary>Jordanie : 14 jours ouvrables par an (21 après 5 ans de service), soit 14/12 par mois.</summary>
    public decimal CongesParMois { get; set; } = 1.167m;
    public decimal CongesMaxReport { get; set; } = 0;
    public bool CompterSamediConge { get; set; }
    /// <summary>Jours avant échéance d'un contrat ou d'une période d'essai pour alerter.</summary>
    public int AlerteContratJours { get; set; } = 30;
    public string PrefixeMatricule { get; set; } = "E";

    // ------------------------------------------------------------------ Espace employé
    /// <summary>Les employés reliés à un compte utilisateur accèdent à « Mon espace » (profil, congés, demandes, bulletins).</summary>
    public bool EspaceEmployeActif { get; set; } = true;
    public bool EspaceBulletins { get; set; } = true;
    public bool EspaceDemandesAbsence { get; set; } = true;
    /// <summary>Message affiché en tête de l'espace employé (consignes, contact RH).</summary>
    public string? EspaceMessage { get; set; }

    // ------------------------------------------------------------------ Modèle de badge
    /// <summary>Format CR80 (85,6 × 54 mm) : « Portrait » ou « Paysage ».</summary>
    public string BadgeOrientation { get; set; } = "Portrait";
    public string BadgeCouleur { get; set; } = "#0f766e";
    public string BadgeCouleurTexte { get; set; } = "#ffffff";
    /// <summary>Titre du bandeau (vide : raison sociale de la société).</summary>
    public string? BadgeTitre { get; set; }
    public string? BadgeSousTitre { get; set; }
    public bool BadgeLogo { get; set; } = true;
    public bool BadgePhoto { get; set; } = true;
    public bool BadgeMatricule { get; set; } = true;
    public bool BadgeFonction { get; set; } = true;
    public bool BadgeService { get; set; } = true;
    public bool BadgeNomArabe { get; set; }
    public bool BadgeGroupeSanguin { get; set; }
    public bool BadgeDateEmbauche { get; set; }
    /// <summary>Code imprimé : « QR », « CodeBarres » ou « Aucun ».</summary>
    public string BadgeCode { get; set; } = "QR";
    /// <summary>Contenu du code : « Matricule », « CodePointeuse » ou « CarteRfid ».</summary>
    public string BadgeContenuCode { get; set; } = "Matricule";
    /// <summary>Validité en mois depuis l'impression (0 = pas de date de validité).</summary>
    public int BadgeValiditeMois { get; set; }
    public bool BadgeVerso { get; set; } = true;
    public string? BadgeTexteVerso { get; set; } = "Ce badge est personnel et doit être porté de façon visible. En cas de perte, prévenez immédiatement le service RH. Si vous le trouvez, merci de le retourner à l'adresse ci-dessous.";
    public bool BadgeUrgence { get; set; }
}

/// <summary>Service, département ou site (arborescence) : unité de gestion de la présence et des plannings.</summary>
public class ServiceRh : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int? ParentId { get; set; }
    public int? ResponsableId { get; set; }
    public int? DepotId { get; set; }
    public string? Lieu { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Fonction (poste) avec sa catégorie professionnelle.</summary>
public class FonctionRh : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string? Categorie { get; set; }
    public string? Description { get; set; }
    public bool Actif { get; set; } = true;
}

// ====================================================================== Employés
public enum StatutEmploye { Actif, Suspendu, Sorti }
public enum Sexe { Homme, Femme }
public enum SituationFamiliale { Celibataire, Marie, Divorce, Veuf }

/// <summary>Fiche employé : état civil, coordonnées, données sociales et bancaires, affectation, planning, badge de pointeuse.</summary>
public class Employe : Entity
{
    public string Matricule { get; set; } = "";
    public string? Civilite { get; set; }
    public string Nom { get; set; } = "";
    public string Prenom { get; set; } = "";
    public string? NomArabe { get; set; }
    public Sexe Sexe { get; set; }
    public DateOnly? DateNaissance { get; set; }
    public string? LieuNaissance { get; set; }
    public string Nationalite { get; set; } = "Jordanienne";
    public string? Cin { get; set; }
    public DateOnly? CinDelivreLe { get; set; }
    public string? CinDelivreA { get; set; }
    public string? Passeport { get; set; }
    public string? CarteSejour { get; set; }
    public DateOnly? CarteSejourFin { get; set; }
    public SituationFamiliale SituationFamiliale { get; set; }
    public int EnfantsACharge { get; set; }
    public bool ChefDeFamille { get; set; }
    public string? NomConjoint { get; set; }
    public bool ConjointSalarie { get; set; }
    /// <summary>Jordanie : exonérations supplémentaires annuelles déclarées (santé, études, loyer, intérêts du logement), plafonnées.</summary>
    public decimal ExonerationsSupplementaires { get; set; }
    // Coordonnées
    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? CodePostal { get; set; }
    public string? Gouvernorat { get; set; }
    public string? Telephone { get; set; }
    public string? TelephonePro { get; set; }
    public string? Email { get; set; }
    public string? EmailPro { get; set; }
    public string? UrgenceNom { get; set; }
    public string? UrgenceLien { get; set; }
    public string? UrgenceTelephone { get; set; }
    // Social et paie
    public string? NumeroCnss { get; set; }
    public DateOnly? DateAffiliationCnss { get; set; }
    public string? ModePaiementSalaire { get; set; } = "Virement";
    public int? BanqueId { get; set; }
    public string? Rib { get; set; }
    public decimal SalaireBase { get; set; }
    public string? TypeSalaire { get; set; } = "Mensuel";
    public decimal TauxHoraire { get; set; }
    // Profil
    public string? NiveauEtude { get; set; }
    public string? Diplome { get; set; }
    public string? Specialite { get; set; }
    public string? Langues { get; set; }
    public string? PermisConduire { get; set; }
    public string? GroupeSanguin { get; set; }
    public bool Handicap { get; set; }
    public DateOnly? VisiteMedicaleLe { get; set; }
    public DateOnly? VisiteMedicaleProchaine { get; set; }
    public string? Taille { get; set; }
    // Emploi
    public DateOnly DateEmbauche { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateAnciennete { get; set; }
    public DateOnly? DateSortie { get; set; }
    public string? MotifSortie { get; set; }
    public StatutEmploye Statut { get; set; } = StatutEmploye.Actif;
    public int? ServiceId { get; set; }
    public ServiceRh? Service { get; set; }
    public int? FonctionId { get; set; }
    public FonctionRh? Fonction { get; set; }
    public string? Categorie { get; set; }
    public string? Echelon { get; set; }
    public string? Qualification { get; set; }
    public int? ResponsableId { get; set; }
    public string? LieuTravail { get; set; }
    /// <summary>Planning type (fixe) par défaut ; les affectations datées le remplacent jour par jour.</summary>
    public int? PlanningTypeId { get; set; }
    /// <summary>Identifiant sur les pointeuses (PIN / n° d'utilisateur) et carte RFID.</summary>
    public string? CodePointeuse { get; set; }
    public string? CarteRfid { get; set; }
    /// <summary>Pointage non exigé (cadres, commerciaux itinérants) : présence supposée selon le planning.</summary>
    public bool DispenseePointage { get; set; }
    public decimal SoldeCongesInitial { get; set; }
    public DateOnly? SoldeCongesAu { get; set; }
    public int? UtilisateurId { get; set; }
    public string? PhotoBase64 { get; set; }
    public string? Notes { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    public string NomComplet => $"{Prenom} {Nom}".Trim();
}

/// <summary>Personne à charge (conjoint, enfant) : déductions, mutuelle.</summary>
public class AyantDroit : Entity
{
    public int EmployeId { get; set; }
    public string Lien { get; set; } = "Enfant";
    public string Nom { get; set; } = "";
    public DateOnly? DateNaissance { get; set; }
    public bool Scolarise { get; set; }
    public bool Handicape { get; set; }
    public bool ACharge { get; set; } = true;
}

// ====================================================================== Contrats
public enum TypeContrat { Cdi, Cdd, Sivp, Karama, Stage, Apprentissage, Saisonnier, Interim, Chantier, TempsPartiel, Consultant }
public enum StatutContrat { Brouillon, Actif, Termine, Resilie }

public class ContratTravail : Entity
{
    public string Numero { get; set; } = "";
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public TypeContrat Type { get; set; } = TypeContrat.Cdi;
    public StatutContrat Statut { get; set; } = StatutContrat.Brouillon;
    /// <summary>Contrat renouvelé ou modifié par avenant.</summary>
    public int? ContratPrecedentId { get; set; }
    public bool Avenant { get; set; }
    public DateOnly DateDebut { get; set; }
    public DateOnly? DateFin { get; set; }
    public DateOnly? FinPeriodeEssai { get; set; }
    public int? ServiceId { get; set; }
    public int? FonctionId { get; set; }
    public string? Categorie { get; set; }
    public string? Echelon { get; set; }
    public decimal SalaireBase { get; set; }
    public decimal HeuresHebdomadaires { get; set; } = 48;
    public string? LieuTravail { get; set; }
    public string? Avantages { get; set; }
    public string? Clauses { get; set; }
    public DateOnly? SigneLe { get; set; }
    public DateOnly? DateRupture { get; set; }
    public string? MotifRupture { get; set; }
    public int PreavisJours { get; set; }
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

// ====================================================================== Horaires et plannings

/// <summary>Horaire (poste de travail dans la journée) : matin, soir, nuit, journée continue, coupure…</summary>
public class HoraireTravail : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public TimeOnly Debut { get; set; } = new(8, 0);
    public TimeOnly Fin { get; set; } = new(17, 0);
    /// <summary>Coupure (pause non payée) en minutes, ou deuxième plage (horaire en deux parties).</summary>
    public int PauseMin { get; set; } = 60;
    public TimeOnly? Debut2 { get; set; }
    public TimeOnly? Fin2 { get; set; }
    public int? ToleranceRetardMin { get; set; }
    public int? ToleranceDepartMin { get; set; }
    /// <summary>Plage de pointage acceptée autour de l'horaire (minutes avant le début / après la fin).</summary>
    public int AvantDebutMin { get; set; } = 120;
    public int ApresFinMin { get; set; } = 240;
    public string Couleur { get; set; } = "#2f6f9f";
    public bool Actif { get; set; } = true;

    public bool Nuit => Fin <= Debut;
    static int Ecart(TimeOnly a, TimeOnly b) => (int)((b <= a ? b.ToTimeSpan() + TimeSpan.FromDays(1) : b.ToTimeSpan()) - a.ToTimeSpan()).TotalMinutes;
    /// <summary>Durée de travail prévue (minutes) : plage moins la pause, ou somme des deux plages d'un horaire en coupure.</summary>
    public int DureeMin => Debut2 != null && Fin2 != null ? Ecart(Debut, Fin) + Ecart(Debut2.Value, Fin2.Value) : Math.Max(0, Ecart(Debut, Fin) - PauseMin);
    /// <summary>Fin réelle de la journée (deuxième plage comprise).</summary>
    public TimeOnly FinJournee => Debut2 != null && Fin2 != null ? Fin2.Value : Fin;
}

/// <summary>
/// Planning type (fixe) sur un cycle de N jours : semaine standard (7 jours, lundi = jour 1) ou rotation (ex. 2 matins, 2 soirs, 2 repos).
/// </summary>
public class PlanningType : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    /// <summary>Hebdomadaire : jour 1 = lundi. Rotation : jour 1 = la date de référence.</summary>
    public bool Rotation { get; set; }
    public int DureeCycle { get; set; } = 7;
    public DateOnly? DateReference { get; set; }
    public bool Actif { get; set; } = true;
    public List<JourPlanningType> Jours { get; set; } = new();
}

public class JourPlanningType : Entity
{
    public int PlanningTypeId { get; set; }
    public int Jour { get; set; }
    /// <summary>Horaire du jour ; null = repos.</summary>
    public int? HoraireId { get; set; }
}

/// <summary>Planning dynamique : affectation datée d'un employé (remplace le planning type ce jour-là).</summary>
public class AffectationPlanning : Entity
{
    public int EmployeId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>Horaire du jour ; null = repos.</summary>
    public int? HoraireId { get; set; }
    public string? Note { get; set; }
    public string? Utilisateur { get; set; }
}

public class JourFerie : Entity
{
    public DateOnly Date { get; set; }
    public string Libelle { get; set; } = "";
    /// <summary>Férié chômé payé (sinon jour travaillé majoré).</summary>
    public bool Chome { get; set; } = true;
}

// ====================================================================== Pointeuses et pointages
public enum TypePointeuse { ZktecoAdms, Hikvision, ApiGenerique, Fichier }

/// <summary>
/// Terminal de pointage. ZKTeco (et compatibles) en mode ADMS / push : la pointeuse appelle l'ERP (aucun port à ouvrir chez le client) ;
/// Hikvision : l'ERP interroge l'API ISAPI ; API générique : tout logiciel ou passerelle dépose les pointages et lit les employés
/// avec le jeton ; Fichier : import des journaux exportés (USB, logiciel du constructeur).
/// </summary>
public class Pointeuse : Entity
{
    public string Libelle { get; set; } = "";
    public TypePointeuse Type { get; set; }
    public string? Marque { get; set; }
    public string? Modele { get; set; }
    public string? NumeroSerie { get; set; }
    public string? AdresseIp { get; set; }
    public int Port { get; set; } = 80;
    public string? Utilisateur { get; set; }
    public string? MotDePasse { get; set; }
    public string? Jeton { get; set; }
    public int? ServiceId { get; set; }
    /// <summary>Sens fixe des pointages de ce terminal (entrée, sortie), sinon selon l'état envoyé ou l'ordre des pointages.</summary>
    public string? SensFixe { get; set; }
    public int DecalageHoraireMin { get; set; }
    public bool Actif { get; set; } = true;
    public DateTime? DernierContact { get; set; }
    public DateTime? DerniereCollecte { get; set; }
    public DateTime? DernierPointageRecu { get; set; }
    public string? DernierMessage { get; set; }
    public string? Firmware { get; set; }
    public int NbUtilisateurs { get; set; }
    public int NbPointages { get; set; }
}

/// <summary>Commande en attente pour une pointeuse en mode push (ADMS) : envoi / suppression d'un employé, purge…</summary>
public class CommandePointeuse : Entity
{
    public int PointeuseId { get; set; }
    public string Commande { get; set; } = "";
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? EnvoyeeLe { get; set; }
    public DateTime? AcquitteeLe { get; set; }
    public string? Retour { get; set; }
}

public enum SensPointage { Auto, Entree, Sortie, DebutPause, FinPause }
public enum SourcePointage { Pointeuse, Import, Manuel, Api, Mobile }

public class Pointage : Entity
{
    public int? EmployeId { get; set; }
    /// <summary>Identifiant reçu de la pointeuse (PIN) : rattaché à l'employé par son code pointeuse.</summary>
    public string Code { get; set; } = "";
    public DateTime DateHeure { get; set; }
    public SensPointage Sens { get; set; }
    public SourcePointage Source { get; set; }
    public int? PointeuseId { get; set; }
    /// <summary>Mode de vérification (empreinte, carte, visage, code…).</summary>
    public string? Verification { get; set; }
    public bool Ignore { get; set; }
    public string? Motif { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime RecuLe { get; set; } = DateTime.UtcNow;
}

// ====================================================================== Absences et congés
/// <summary>Type d'absence : congé payé (décompté du solde), maladie, maternité, sans solde, mission, formation, autorisation…</summary>
public class TypeAbsence : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool DecompteConges { get; set; }
    public bool Paye { get; set; } = true;
    /// <summary>Compte comme présence (mission, formation, télétravail).</summary>
    public bool CommePresence { get; set; }
    public bool JustificatifRequis { get; set; }
    public string Couleur { get; set; } = "#7c3aed";
    public bool Actif { get; set; } = true;
}

public enum StatutDemandeAbsence { Demandee, Approuvee, Refusee, Annulee }

public class DemandeAbsence : Entity
{
    public string Numero { get; set; } = "";
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public int TypeAbsenceId { get; set; }
    public TypeAbsence? TypeAbsence { get; set; }
    public DateOnly Du { get; set; }
    public DateOnly Au { get; set; }
    /// <summary>Demi-journées : début l'après-midi / fin le matin.</summary>
    public bool DebutApresMidi { get; set; }
    public bool FinMatin { get; set; }
    /// <summary>Autorisation d'absence de quelques heures (au lieu de jours).</summary>
    public decimal? Heures { get; set; }
    public decimal NbJours { get; set; }
    public StatutDemandeAbsence Statut { get; set; } = StatutDemandeAbsence.Demandee;
    public string? Motif { get; set; }
    public string? Reponse { get; set; }
    public string? DemandePar { get; set; }
    public string? TraitePar { get; set; }
    public DateTime? TraiteLe { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Ajustement manuel du solde de congés (report, régularisation, congé exceptionnel accordé).</summary>
public class AjustementConges : Entity
{
    public int EmployeId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Jours { get; set; }
    public string Motif { get; set; } = "";
    public string? Utilisateur { get; set; }
}

// ====================================================================== Présence
public enum StatutPresence { Present, Retard, Absent, Incomplet, Repos, Ferie, Conge, Absence, NonPlanifie }

/// <summary>Présence calculée d'un employé pour un jour (planning + pointages + absences), corrigeable puis validée.</summary>
public class PresenceJour : Entity
{
    public int EmployeId { get; set; }
    public DateOnly Date { get; set; }
    public int? ServiceId { get; set; }
    public int? HoraireId { get; set; }
    public DateTime? DebutPrevu { get; set; }
    public DateTime? FinPrevue { get; set; }
    public int MinutesPrevues { get; set; }
    public DateTime? Entree { get; set; }
    public DateTime? Sortie { get; set; }
    public int NbPointages { get; set; }
    public int MinutesTravaillees { get; set; }
    public int RetardMin { get; set; }
    public int DepartAnticipeMin { get; set; }
    public int HeuresSupMin { get; set; }
    public int MinutesNuit { get; set; }
    public StatutPresence Statut { get; set; }
    public int? TypeAbsenceId { get; set; }
    /// <summary>Saisie manuelle : le recalcul ne l'écrase pas.</summary>
    public bool Corrige { get; set; }
    public string? Commentaire { get; set; }
    public bool Valide { get; set; }
    public string? ValidePar { get; set; }
    public DateTime? ValideLe { get; set; }
    public DateTime CalculeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Clôture mensuelle de la présence d'un service (null = toute l'entreprise) : les jours du mois sont figés.</summary>
public class ClotureMoisPresence : Entity
{
    public int Annee { get; set; }
    public int Mois { get; set; }
    public int? ServiceId { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string? Commentaire { get; set; }
}

// ====================================================================== Espace employé : demandes
public enum TypeDemandeEmploye { AttestationTravail, AttestationSalaire, CopieBulletin, Avance, Pret, ModificationDonnees, Document, Formation, Materiel, Autre }
public enum StatutDemandeEmploye { Envoyee, EnCours, Traitee, Refusee, Annulee }

/// <summary>Demande faite par l'employé depuis son espace (attestation, avance, modification de ses données…), traitée par les RH.</summary>
public class DemandeEmploye : Entity
{
    public string Numero { get; set; } = "";
    public int EmployeId { get; set; }
    public Employe? Employe { get; set; }
    public TypeDemandeEmploye Type { get; set; }
    public string Objet { get; set; } = "";
    public string? Details { get; set; }
    public decimal? Montant { get; set; }
    /// <summary>Nombre de mensualités souhaité (avance, prêt).</summary>
    public int? Mensualites { get; set; }
    public StatutDemandeEmploye Statut { get; set; }
    public string? Reponse { get; set; }
    public string? TraitePar { get; set; }
    public DateTime? TraiteLe { get; set; }
    /// <summary>Prêt ou avance créé à partir de la demande.</summary>
    public int? PretSalarieId { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
}

/// <summary>Nature d'un modèle de document RH : décide des données disponibles (employé, contrat, bulletin, sanction, année).</summary>
public enum TypeDocumentRh { Attestation, Certificat, FicheIndividuelle, Contrat, Bulletin, Sanction, CertificatRetenue, Autre, AttestationSalaire }

/// <summary>Modèle Word (.docx) importé dans les paramètres RH, rempli avec les données de l'employé à l'édition.</summary>
public class ModeleDocumentRh : Entity
{
    public TypeDocumentRh Type { get; set; }
    public string Libelle { get; set; } = "";
    public string NomFichier { get; set; } = "";
    public byte[] Contenu { get; set; } = [];
    public int Taille { get; set; }
    /// <summary>Modèle proposé en premier pour son type.</summary>
    public bool ParDefaut { get; set; }
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
    public string? Utilisateur { get; set; }
    public DateTime ModifieLe { get; set; } = DateTime.UtcNow;
}
