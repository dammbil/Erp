namespace Erp.Core.Domain;

public abstract class Entity
{
    public int Id { get; set; }
}

public enum TypePersonne { Physique, Morale }
/// <summary>Certificat logiciel sur le serveur, ou signature hors ERP (clé USB DigiGO / TunTrust, mobile) puis import du XML signé.</summary>
public enum ModeSignatureEfacture { CachetP12, Externe }
public enum AbonnementEfacture { Aucun, Test, Production }
/// <summary>Factures concernées : toutes, seulement les entreprises (client I-01), ou à la demande.</summary>
public enum PerimetreEfacture { Tous, Entreprises, Manuel }
public enum BaseRetenue { TTC, HT, TVA }
public enum CibleRemise { Tous, Tier, Famille, Article }

/// <summary>Société émettrice (ligne unique Id = 1).</summary>
public class Societe : Entity
{
    public string RaisonSociale { get; set; } = "Ma Société";
    public string? FormeJuridique { get; set; }
    /// <summary>Jordanie : numéro fiscal (TIN, رقم ضريبي) de l'ISTD. Tunisie : matricule fiscal.</summary>
    public string? MatriculeFiscal { get; set; }
    /// <summary>Numéro d'enregistrement au registre du commerce (ministère de l'Industrie, du Commerce et de l'Approvisionnement).</summary>
    public string? RegistreCommerce { get; set; }
    /// <summary>Jordanie : numéro national de l'établissement (الرقم الوطني للمنشأة, CCD).</summary>
    public string? NumeroEtablissementNational { get; set; }
    /// <summary>Jordanie : numéro d'enregistrement à la taxe générale sur les ventes (GST) ; vide = non enregistré.</summary>
    public string? NumeroTaxeVentes { get; set; }
    /// <summary>Jordanie : numéro de la licence professionnelle (رخصة المهن) délivrée par la municipalité.</summary>
    public string? LicenceProfessionnelle { get; set; }
    /// <summary>Jordanie : n° d'adhésion à la chambre de commerce ou d'industrie.</summary>
    public string? ChambreCommerce { get; set; }
    public string? Gouvernorat { get; set; }
    public string? Capital { get; set; }
    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? CodePostal { get; set; }
    public string Pays { get; set; } = "JO";
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public string? SiteWeb { get; set; }
    public string? Banque { get; set; }
    public string? Rib { get; set; }
    public string? Iban { get; set; }
    public string? LogoBase64 { get; set; }
    public string? PiedDePage { get; set; }
    public string Devise { get; set; } = "JOD";
}

/// <summary>Nom de l'application, icône, menu et page de connexion (ligne unique Id = 1).</summary>
public class Apparence : Entity
{
    /// <summary>Nom affiché en haut du menu (et dans l'onglet du navigateur).</summary>
    public string NomApplication { get; set; } = "ERP";
    /// <summary>Thème de l'interface : classique (vert), premium (clair ardoise), minuit (sombre).</summary>
    public string Theme { get; set; } = "classique";
    /// <summary>Sous-titre du menu et de la page de connexion.</summary>
    public string? SousTitre { get; set; } = "Facturation";
    /// <summary>Titre de l'onglet du navigateur (vide = nom — sous-titre).</summary>
    public string? TitreOnglet { get; set; }
    /// <summary>Icône de l'onglet (favicon) et du menu, en data URL.</summary>
    public string? IconeBase64 { get; set; }
    /// <summary>Afficher l'icône à la place du nom en haut du menu.</summary>
    public bool IconeDansMenu { get; set; }
    public string CouleurMenu { get; set; } = "#082420";

    // Page de connexion
    public string? ConnexionTitre { get; set; }
    public string? ConnexionMessage { get; set; }
    public bool ConnexionLogo { get; set; } = true;
    public bool ConnexionRaisonSociale { get; set; } = true;
    public bool ConnexionAdresse { get; set; } = true;
    public bool ConnexionTelephone { get; set; } = true;
    public bool ConnexionEmail { get; set; } = true;
    public bool ConnexionSiteWeb { get; set; } = true;
    public bool ConnexionMatriculeFiscal { get; set; }
    public bool ConnexionRegistreCommerce { get; set; }
    /// <summary>Fond : dégradé entre deux couleurs, ou image (data URL) qui le remplace.</summary>
    public string ConnexionCouleur1 { get; set; } = "#0b2e28";
    public string ConnexionCouleur2 { get; set; } = "#1a5a4d";
    public string? ConnexionImageBase64 { get; set; }
    /// <summary>Position de la carte de connexion : Centre, Gauche, Droite.</summary>
    public string ConnexionPosition { get; set; } = "Centre";
}

/// <summary>
/// Modèle d'impression des lettres de change (ligne unique Id = 1). « Lcn » : valeurs placées au millimètre sur la formule
/// bancaire pré-imprimée (gabarit réglable) ; « Libre » : traite complète avec son cadre, sur papier blanc.
/// </summary>
public class ModeleTraite : Entity
{
    public string Modele { get; set; } = "Lcn";
    public decimal LargeurMm { get; set; } = 175;
    public decimal HauteurMm { get; set; } = 117;
    /// <summary>« Formule » : page au format de la traite ; « A4 » : traite en haut d'une feuille A4.</summary>
    public string Page { get; set; } = "Formule";
    /// <summary>Positions des champs (JSON, en mm) ; vide = gabarit standard de la LCN tunisienne.</summary>
    public string? Gabarit { get; set; }
    /// <summary>Scan de la formule vierge : fond de calage à l'écran (imprimé seulement pour un essai sur papier blanc).</summary>
    public string? FondBase64 { get; set; }
    public bool ImprimerFond { get; set; }
    /// <summary>Croix dans la case « Oui » (protestable) ou « Non ».</summary>
    public bool Protestable { get; set; }
    public string? ValeurEn { get; set; } = "marchandises";
    /// <summary>Montant encadré d'astérisques (***1 250,000***) contre les surcharges.</summary>
    public bool MontantEtoiles { get; set; } = true;
}

/// <summary>Paramètres généraux (ligne unique Id = 1).</summary>
public class Parametres : Entity
{
    // Timbre fiscal
    /// <summary>Timbre fiscal tunisien : sans objet en Jordanie (désactivé par défaut).</summary>
    public bool TimbreActif { get; set; }
    public decimal TimbreMontant { get; set; } = 1.000m;
    public bool TimbreSurAvoir { get; set; }
    // Remises
    public decimal RemiseMaxLigne { get; set; } = 100;
    public decimal RemiseMaxGlobale { get; set; } = 100;
    public bool AppliquerReglesRemise { get; set; } = true;
    // Tiers
    /// <summary>Clé du RIB tunisien à 20 chiffres : sans objet en Jordanie (IBAN JO, 30 caractères).</summary>
    public bool VerifierCleRib { get; set; }
    public bool BloquerDepassementEncours { get; set; }
    // Factures
    public int EcheanceDefautJours { get; set; } = 30;
    public string? MentionsFacture { get; set; }
    // Traites
    public string TraiteLieuCreation { get; set; } = "Amman";
    public bool TraiteImprimerCadre { get; set; } = true;
    public decimal TraiteDecalageXmm { get; set; }
    public decimal TraiteDecalageYmm { get; set; }
    // Facture électronique (TEIF / El Fatoora - TTN) — logique du module Dolibarr « Facture électronique » (OxyPro)
    public bool EfactureActive { get; set; }
    public string EfactureVersionTeif { get; set; } = "1.8.8";
    /// <summary>1 = XML TEIF seulement, 2 = XML TEIF signé, 3 = signé et envoyé à TTN.</summary>
    public int EfactureNiveau { get; set; } = 1;
    public ModeSignatureEfacture EfactureSignature { get; set; } = ModeSignatureEfacture.Externe;
    public AbonnementEfacture EfactureAbonnement { get; set; } = AbonnementEfacture.Aucun;
    public PerimetreEfacture EfacturePerimetre { get; set; } = PerimetreEfacture.Tous;
    /// <summary>À la validation d'une facture concernée, lancer le traitement du niveau réglé.</summary>
    public bool EfactureAutomatique { get; set; }
    public string EfactureRole { get; set; } = "Gérant";
    /// <summary>Transmettre l'objet / les notes de la facture (observation I-48).</summary>
    public bool EfactureNotePublique { get; set; } = true;
    // Web service El Fatoora
    public string? EfactureUrlTest { get; set; }
    public string? EfactureUrlProduction { get; set; } = "http://elfatoura.tradenet.com.tn/ElfatouraServices/EfactService";
    public string? EfactureLogin { get; set; }
    /// <summary>Mot de passe TTN, chiffré (Data Protection).</summary>
    public string? EfactureMotDePasse { get; set; }
    /// <summary>Matricule fiscal du compte EDI (vide = matricule de la société).</summary>
    public string? EfactureIdentifiantTtn { get; set; }
    public int EfactureIntervalleConsultationMin { get; set; } = 15;
    // Certificat logiciel (.p12 / .pfx), chiffré
    public string? EfactureP12 { get; set; }
    public string? EfactureP12MotDePasse { get; set; }
    public string? EfactureCertSujet { get; set; }
    public string? EfactureCertEmetteur { get; set; }
    public DateTime? EfactureCertFin { get; set; }
    // Politique de signature TTN
    public string EfacturePolitiqueId { get; set; } = "urn:2.16.788.1.2.1";
    public string? EfacturePolitiqueHash { get; set; } = "3J1oMkha+OAlm9hBNCcAS+/nbKokG8Gf9N3XPipP7yg=";
    public string? EfacturePolitiqueUri { get; set; } = "http://www.tradenet.com.tn/portal/telechargerTelechargement?lien=Politique_de_Signature_de_la_facture_electronique.pdf";
    // Impression
    public bool EfactureQrImpression { get; set; } = true;
    public int EfactureQrTailleMm { get; set; } = 25;
    // Facture électronique jordanienne JoFotara (نظام الفوترة الوطني الأردني, ISTD) — guide technique API v1.4
    public bool JoFotaraActive { get; set; }
    /// <summary>Adresse du service de dépôt (POST, corps {"invoice": base64}).</summary>
    public string JoFotaraUrl { get; set; } = "https://backend.jofotara.gov.jo/core/invoices/";
    /// <summary>Client-Id de l'appareil lié dans le portail JoFotara.</summary>
    public string? JoFotaraClientId { get; set; }
    /// <summary>Secret-Key de l'appareil lié, chiffrée (Data Protection).</summary>
    public string? JoFotaraSecretKey { get; set; }
    /// <summary>Séquence de la source de revenu (تسلسل مصدر الدخل) choisie à la liaison de l'appareil.</summary>
    public string? JoFotaraSequenceRevenu { get; set; }
    /// <summary>Régime : « Ventes » (enregistré à la taxe générale sur les ventes, codes 012/022), « Revenu » (non enregistré, 011/021), « Special » (taxe spéciale, 013/023).</summary>
    public string JoFotaraRegime { get; set; } = "Ventes";
    /// <summary>Envoi automatique à la validation de la facture ou de l'avoir.</summary>
    public bool JoFotaraAutomatique { get; set; }
    /// <summary>Prochain compteur de facture (ICV), de 1 en 1.</summary>
    public int JoFotaraProchainIcv { get; set; } = 1;
    /// <summary>Seuil au-delà duquel le nom de l'acheteur est obligatoire sur une facture au comptant (JOD).</summary>
    public decimal JoFotaraSeuilAcheteurNomme { get; set; } = 10000m;
    // Location (matériel, équipements, véhicules…)
    public bool LocationActive { get; set; }
    /// <summary>Dépôt de location proposé par défaut (dépôts marqués « dépôt de location »).</summary>
    public int? LocationDepotId { get; set; }
    /// <summary>Dépôt virtuel « Matériel chez les clients » : le matériel loué y est transféré à la sortie et en revient au retour.</summary>
    public int? LocationDepotClientsId { get; set; }
    /// <summary>Le jour du retour est facturé (comptage inclusif début → fin).</summary>
    public bool LocationJourRetourFacture { get; set; } = true;
    /// <summary>Tarif mensuel sur une période partielle : 0 = au prorata du mois calendaire (un mois entier = 1), sinon jours / cette base (ex. 30).</summary>
    public int LocationJoursParMois { get; set; }
    /// <summary>Durée minimale facturée par ligne et par période, dans l'unité du tarif (0 = aucune).</summary>
    public decimal LocationMinimumFacture { get; set; }
    public string? LocationConditions { get; set; }
    // Caisse (espèces) : caisses, transferts caisse ↔ banque, clôtures
    public bool CaisseActive { get; set; }
    // Étiquettes articles
    public bool EtiquettesActive { get; set; }
    // Bordereaux de remise en banque
    public bool BordereauChequesActive { get; set; }
    public bool BordereauTraitesActive { get; set; }
    // Point de vente (POS) et reçu de caisse
    public bool PosActive { get; set; }
    /// <summary>Module Restauration, café et traiteur : salle, carte, commandes, cuisine et événements.</summary>
    public bool RestaurationActive { get; set; }
    /// <summary>Module BTP : chantiers, lots, budgets, planning, suivi terrain et consommations.</summary>
    public bool BtpActive { get; set; }
    /// <summary>GMAO : équipements, maintenance préventive et corrective, demandes d'intervention, ordres de travail, indicateurs.</summary>
    public bool GmaoActive { get; set; }
    /// <summary>Immobilisations : registre, amortissements (NCT 5 / IAS 16), dépréciations (IAS 36), sorties, inventaire physique.</summary>
    public bool ImmoActive { get; set; }
    /// <summary>Parc automobile : véhicules (équipements GMAO), affectations, carburant, échéances, assurances, sinistres, réservations.</summary>
    public bool ParcActive { get; set; }
    /// <summary>Nombre de jours avant l'échéance (assurance, vignette, visite technique, permis, fin de location) pour alerter.</summary>
    public int ParcAlerteJours { get; set; } = 30;
    /// <summary>Écart toléré (%) entre la consommation mesurée et la consommation de référence avant alerte.</summary>
    public decimal ParcEcartConsommation { get; set; } = 25;
    /// <summary>Seuil d'immobilisation (HT) en dessous duquel un bien durable peut être passé en charges : proposé, non bloquant.</summary>
    public decimal ImmoSeuil { get; set; } = 500;
    /// <summary>Créer l'équipement GMAO à la mise en service d'une immobilisation corporelle.</summary>
    public bool ImmoCreerEquipement { get; set; } = true;
    /// <summary>Heures d'exploitation par jour des équipements (temps requis du MTBF et de la disponibilité).</summary>
    public decimal GmaoHeuresParJour { get; set; } = 8;
    /// <summary>Taux horaire par défaut de la main d'œuvre de maintenance (si l'employé n'a pas de coût horaire).</summary>
    public decimal GmaoTauxHoraire { get; set; } = 15;
    /// <summary>Saisie obligatoire du mode et de la cause de défaillance pour clôturer un ordre correctif (ISO 14224).</summary>
    public bool GmaoCodesObligatoires { get; set; } = true;
    /// <summary>Validation tacite des travaux : jours après la fin de l'intervention sans réponse du demandeur (0 = jamais, sa validation est exigée).</summary>
    public int GmaoValidationTaciteJours { get; set; }
    /// <summary>Port UDP de réception syslog des équipements supervisés (0 = désactivé ; 5514 conseillé, 514 exige des droits élevés).</summary>
    public int GmaoSyslogPort { get; set; }
    /// <summary>Gestion analytique par axes, centres, périodes et budgets.</summary>
    public bool AnalytiqueActive { get; set; }
    /// <summary>Comptabilité générale : plan comptable, journaux, écritures, états financiers, déclaration de TVA.</summary>
    public bool ComptabiliteActive { get; set; }
    // Assistant IA : questions en langage naturel sur les données, routage local d'abord, LLM en dernier recours
    public bool AssistantActive { get; set; }
    /// <summary>Aucun (routage local seul, zéro jeton) | Anthropic | OpenAI (API compatible : OpenAI, Mistral, Groq, OpenRouter…) | Ollama (local).</summary>
    public string AssistantFournisseur { get; set; } = "Aucun";
    public string? AssistantModele { get; set; }
    /// <summary>Adresse de l'API (vide = adresse officielle du fournisseur ; Ollama : http://localhost:11434/v1).</summary>
    public string? AssistantUrl { get; set; }
    /// <summary>Clé d'API, chiffrée (Data Protection).</summary>
    public string? AssistantCle { get; set; }
    /// <summary>Plafond de jetons générés par appel (routage : quelques dizaines suffisent).</summary>
    public int AssistantMaxJetons { get; set; } = 300;
    /// <summary>Appels au LLM autorisés par utilisateur et par jour (0 = aucun appel).</summary>
    public int AssistantQuotaJour { get; set; } = 20;
    /// <summary>Budget mensuel de jetons pour toute la société (0 = sans limite).</summary>
    public int AssistantBudgetJetonsMois { get; set; } = 200000;
    /// <summary>Durée de réutilisation d'une même réponse (minutes, 0 = sans cache).</summary>
    public int AssistantCacheMinutes { get; set; } = 10;
    /// <summary>Faire rédiger la réponse par le LLM (deuxième appel) au lieu de la mise en forme locale.</summary>
    public bool AssistantSynthese { get; set; }
    /// <summary>Mémoriser les questions routées par le LLM pour les résoudre localement ensuite.</summary>
    public bool AssistantApprentissage { get; set; } = true;
    /// <summary>Module Fabrication : nomenclatures, postes de travail, ordres de fabrication.</summary>
    public bool FabricationActive { get; set; }
    /// <summary>Module Ressources humaines : employés, contrats, plannings, pointeuses, présence, congés.</summary>
    public bool RhActive { get; set; }
    /// <summary>Module Paie (paie tunisienne) : nécessite le module Ressources humaines (employés, contrats, présence).</summary>
    public bool PaieActive { get; set; }
    /// <summary>Module Contrats : rédaction (modèles, clauses), approbation, signature, échéances, renouvellements, facturation périodique.</summary>
    public bool ContratsActive { get; set; }
    /// <summary>Contrats : revue et approbation obligatoires avant signature.</summary>
    public bool ContratsApprobation { get; set; }
    /// <summary>Contrats : alerte avant la date limite de préavis (jours).</summary>
    public int ContratsAlerteJours { get; set; } = 30;
    /// <summary>Contrats : reconduction tacite appliquée automatiquement à l'échéance (sinon le contrat passe « à renouveler »).</summary>
    public bool ContratsReconductionAuto { get; set; } = true;
    /// <summary>Contrats : factures brouillon générées automatiquement à chaque échéance de facturation.</summary>
    public bool ContratsFacturationAuto { get; set; }
    /// <summary>Contrats : loi applicable (vide = selon le pays de la société).</summary>
    public string? ContratsLoi { get; set; }
    /// <summary>Contrats : juridiction compétente (vide = selon le pays de la société).</summary>
    public string? ContratsJuridiction { get; set; }
    /// <summary>Contrats : signataire et qualité par défaut pour la société, lieu de signature, nombre d'exemplaires.</summary>
    public string? ContratsSignataire { get; set; }
    public string? ContratsQualiteSignataire { get; set; }
    public string? ContratsLieuSignature { get; set; }
    public int ContratsExemplaires { get; set; } = 2;

    /// <summary>Module Communication : emails et SMS aux clients, fournisseurs et prospects (documents, relances, assistant IA).</summary>
    public bool CommunicationActive { get; set; }
    /// <summary>Langue par défaut des messages (fr, en, ar).</summary>
    public string CommunicationLangue { get; set; } = "fr";
    /// <summary>Communication : l'assistant peut faire rédiger le texte par l'IA (le contexte du message est alors envoyé au fournisseur d'IA).</summary>
    public bool CommunicationIaRedaction { get; set; }
    // Email (SMTP)
    public bool EmailActif { get; set; }
    public string? SmtpHote { get; set; }
    public int SmtpPort { get; set; } = 587;
    /// <summary>StartTls (587), Ssl (465, TLS implicite) ou Aucune (25, réseau interne).</summary>
    public string SmtpSecurite { get; set; } = "StartTls";
    public string? SmtpUtilisateur { get; set; }
    /// <summary>Mot de passe SMTP, chiffré (Data Protection).</summary>
    public string? SmtpMotDePasse { get; set; }
    public string? EmailExpediteur { get; set; }
    public string? EmailNomExpediteur { get; set; }
    public string? EmailRepondreA { get; set; }
    /// <summary>Copie cachée de chaque email (archivage).</summary>
    public string? EmailCopieCachee { get; set; }
    public string? EmailSignature { get; set; }
    // SMS : SMS Gate (application Android, mode cloud ou local) ou API HTTP POST d'un opérateur
    public bool SmsActif { get; set; }
    /// <summary>SmsGate ou PostApi.</summary>
    public string SmsFournisseur { get; set; } = "SmsGate";
    public string? SmsGateUrl { get; set; } = "https://api.sms-gate.app/3rdparty/v1";
    public string? SmsGateUtilisateur { get; set; }
    /// <summary>Mot de passe SMS Gate, chiffré.</summary>
    public string? SmsGateMotDePasse { get; set; }
    /// <summary>Carte SIM utilisée (1, 2…) ; 0 = celle du téléphone.</summary>
    public int SmsGateSim { get; set; }
    public string? SmsApiUrl { get; set; }
    /// <summary>POST ou GET.</summary>
    public string SmsApiMethode { get; set; } = "POST";
    /// <summary>json ou form (application/x-www-form-urlencoded).</summary>
    public string SmsApiFormat { get; set; } = "json";
    /// <summary>Corps de la requête avec {{telephone}}, {{message}}, {{expediteur}}, {{cle}}.</summary>
    public string? SmsApiCorps { get; set; } = "{\"to\": \"{{telephone}}\", \"message\": \"{{message}}\", \"sender\": \"{{expediteur}}\"}";
    /// <summary>En-têtes, un par ligne « Nom: valeur » ({{cle}} accepté).</summary>
    public string? SmsApiEntetes { get; set; } = "Authorization: Bearer {{cle}}";
    /// <summary>Clé ou jeton de l'API, chiffré.</summary>
    public string? SmsApiCle { get; set; }
    /// <summary>Texte attendu dans la réponse pour considérer l'envoi réussi (vide = code HTTP 2xx suffit).</summary>
    public string? SmsApiSucces { get; set; }
    public string? SmsExpediteur { get; set; }
    /// <summary>Indicatif ajouté aux numéros locaux (216 Tunisie, 962 Jordanie).</summary>
    public string SmsIndicatif { get; set; } = "962";
    /// <summary>Longueur maximale d'un SMS (caractères) avant refus.</summary>
    public int SmsLongueurMax { get; set; } = 480;
    // Relances de paiement automatiques
    public bool RelancesAuto { get; set; }
    /// <summary>Jours de retard déclenchant chaque relance, ex. « 3,15,30 ».</summary>
    public string RelancesEtapes { get; set; } = "3,15,30";
    /// <summary>Email, Sms ou Les2.</summary>
    public string RelancesCanal { get; set; } = "Email";
    /// <summary>Montant minimal restant dû pour relancer.</summary>
    public decimal RelancesMontantMin { get; set; }
    /// <summary>Modules déjà pris en compte dans les profils types (les nouveaux modules d'une mise à jour y sont ajoutés une seule fois).</summary>
    public string? ModulesProfilsConnus { get; set; }
    /// <summary>Dépôt dont sort le stock vendu au POS (vide = dépôt par défaut).</summary>
    public int? PosDepotId { get; set; }
    /// <summary>Client des ventes au comptoir (vide = « Client comptant » sans fiche).</summary>
    public int? PosClientId { get; set; }
    public bool PosModifierPrix { get; set; }
    public bool PosRemise { get; set; } = true;
    /// <summary>Vue par familles en tuiles (sinon liste).</summary>
    public bool PosTuiles { get; set; } = true;
    /// <summary>Pavé numérique tactile à l'écran du POS (quantités, prix, remises, paiements) ; le clavier du système ne s'ouvre plus.</summary>
    public bool PosPaveNumerique { get; set; } = true;
    /// <summary>Timbre ajouté à chaque ticket de caisse (clients exonérés de timbre exceptés), à partir d'un total de ticket.</summary>
    public bool PosTimbreActif { get; set; } = true;
    public decimal PosTimbreMontant { get; set; } = 0.100m;
    /// <summary>Total TTC du ticket (hors timbre) à partir duquel le timbre s'applique ; 0 = sur tous les tickets.</summary>
    public decimal PosTimbreSeuil { get; set; }
    public string PosTimbreLibelle { get; set; } = "Timbre fiscal";
    /// <summary>Largeur du papier du reçu (mm) : 58, 80 ou toute autre largeur de 40 à 120 mm.</summary>
    public int TicketLargeurMm { get; set; } = 80;
    /// <summary>Marge à gauche et à droite du reçu (mm) : zone non imprimable de l'imprimante.</summary>
    public int TicketMargeMm { get; set; } = 2;
    public bool TicketLogo { get; set; } = true;
    public string? TicketEntete { get; set; }
    public string? TicketPied { get; set; } = "Merci de votre visite !";
    public bool TicketDetailTva { get; set; } = true;
    public bool TicketCodeBarre { get; set; } = true;
    public bool TicketAfficherCaissier { get; set; } = true;
    public bool TicketImpressionAuto { get; set; } = true;
    public int TicketCopies { get; set; } = 1;
    public int TicketTaillePolice { get; set; } = 12;
    // Certificats de retenue à la source - plateforme TEJ
    public bool TejActif { get; set; }
    /// <summary>Catégorie du déclarant dans le fichier TEJ (PM personne morale, PP personne physique).</summary>
    public string TejCategorieContribuable { get; set; } = "PM";
    public string TejVersionSchema { get; set; } = "1.0";
    /// <summary>Un code unique pour tous les tiers (séquence TIE) ou un code selon le rôle principal (CLI / PRO / FRS).</summary>
    public CodificationTiers CodificationTiers { get; set; } = CodificationTiers.Unique;
    // Stock
    public bool StockAutoriserNegatif { get; set; }
    public int AlerteExpirationJours { get; set; } = 30;
    /// <summary>Propose le lot dont la date d'expiration est la plus proche (FEFO), sinon le plus ancien (FIFO).</summary>
    public bool SortieFefo { get; set; } = true;
}

/// <summary>Pièces (factures, bons…) : toujours numérotées automatiquement. Codes (articles, tiers, dépôts…) : selon le mode.</summary>
public enum CodificationTiers { Unique, ParRole }

public enum GroupeSequence { Piece, Code, Interne }
public enum ModeCodification { Automatique, AutomatiqueModifiable, Manuelle }

public class Sequence : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public GroupeSequence Groupe { get; set; } = GroupeSequence.Piece;
    public ModeCodification Mode { get; set; } = ModeCodification.Automatique;
    public string Prefixe { get; set; } = "";
    /// <summary>
    /// Jetons : {P} préfixe, {AAAA} année, {AA} année courte, {MM} mois, {N:5} numéro sur 5 chiffres,
    /// et selon l'objet : {FAM} code famille, {FAMR} code famille racine, {DEP} code dépôt.
    /// </summary>
    public string Format { get; set; } = "{P}{AAAA}-{N:5}";
    public int ProchainNumero { get; set; } = 1;
    public bool RazAnnuelle { get; set; } = true;
    public int AnneeCourante { get; set; }
    /// <summary>Compteur distinct par valeur du jeton de regroupement ({FAM} ou {DEP}) : FAM01-0001, FAM02-0001…</summary>
    public bool CompteurParGroupe { get; set; }
    /// <summary>Met le code en majuscules (saisie manuelle comprise).</summary>
    public bool Majuscules { get; set; } = true;

    public static readonly string[] JetonsContexte = { "FAMR", "FAM", "DEP" };

    public string Formater(int numero, DateOnly date, IReadOnlyDictionary<string, string>? jetons = null)
    {
        var s = Format;
        foreach (var j in JetonsContexte) s = s.Replace("{" + j + "}", jetons?.GetValueOrDefault(j) ?? "");
        s = s.Replace("{P}", Prefixe)
            .Replace("{AAAA}", date.Year.ToString("0000"))
            .Replace("{AA}", (date.Year % 100).ToString("00"))
            .Replace("{MM}", date.Month.ToString("00"));
        var m = System.Text.RegularExpressions.Regex.Match(s, @"\{N(?::(\d+))?\}");
        if (m.Success)
        {
            var w = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 1;
            s = s.Replace(m.Value, numero.ToString().PadLeft(w, '0'));
        }
        return s;
    }

    /// <summary>Réserve le prochain numéro (à appeler dans une transaction avec verrou).</summary>
    public int ReserverNumero(DateOnly date)
    {
        if (RazAnnuelle && AnneeCourante != date.Year)
        {
            AnneeCourante = date.Year;
            ProchainNumero = 1;
        }
        return ProchainNumero++;
    }

    /// <summary>
    /// Rend le dernier numéro réservé, s'il s'agit bien de <paramref name="numero"/> (pièce rouverte ou supprimée) :
    /// la numérotation reste continue. Faux si un numéro a été attribué depuis.
    /// </summary>
    public bool Liberer(string? numero, DateOnly date, IReadOnlyDictionary<string, string>? jetons = null)
    {
        if (string.IsNullOrEmpty(numero) || ProchainNumero <= 1 || (RazAnnuelle && AnneeCourante != date.Year)) return false;
        if (!string.Equals(Formater(ProchainNumero - 1, date, jetons), numero, StringComparison.Ordinal)) return false;
        ProchainNumero--;
        return true;
    }

    public string Reserver(DateOnly date, IReadOnlyDictionary<string, string>? jetons = null) => Formater(ReserverNumero(date), date, jetons);

    /// <summary>Numéro qui sera attribué au prochain appel, sans le réserver.</summary>
    public string Apercu(DateOnly date, IReadOnlyDictionary<string, string>? jetons = null) =>
        Formater(RazAnnuelle && AnneeCourante != date.Year ? 1 : ProchainNumero, date, jetons);

    /// <summary>Jeton qui partage le compteur quand <see cref="CompteurParGroupe"/> est actif.</summary>
    public string? JetonGroupe() => JetonsContexte.FirstOrDefault(j => Format.Contains("{" + j + "}"));
}

public class TauxTva : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal Taux { get; set; }
    public bool ParDefaut { get; set; }
    /// <summary>Catégorie de taxe (UN/ECE 5305) pour JoFotara : S taxable, Z exonéré, O taux zéro.</summary>
    public string CategorieTaxe { get; set; } = "S";
    /// <summary>Comptabilité : comptes de taxe sur les ventes propres au taux (ex. 2132 collectée 16 %) ; vides = comptes des paramètres comptables.</summary>
    public string? CompteCollectee { get; set; }
    public string? CompteDeductible { get; set; }
    public bool Actif { get; set; } = true;
}

public class ModePaiement : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool GenereTraite { get; set; }
    public int NbEcheances { get; set; } = 1;
    public int IntervalleJours { get; set; } = 30;
    public bool NecessiteReference { get; set; }
    /// <summary>Paiement en espèces : mouvemente une caisse quand le module Caisse est actif.</summary>
    public bool Especes { get; set; }
    /// <summary>Paiement par chèque : le règlement peut être remis en banque par bordereau.</summary>
    public bool Cheque { get; set; }
    /// <summary>Paiement par carte bancaire : n° d'autorisation demandé au point de vente.</summary>
    public bool Carte { get; set; }
    /// <summary>Code moyen de paiement TEIF (ex. I-114…), à vérifier dans le guide TTN.</summary>
    public string? CodeTeif { get; set; }
    /// <summary>Comptabilité : compte de trésorerie des encaissements et décaissements de ce mode (ex. 5311 chèques à encaisser, 5321 banque).</summary>
    public string? CompteComptable { get; set; }
    public bool Actif { get; set; } = true;
}

public class TauxRetenue : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal Taux { get; set; }
    /// <summary>Montant (sur la base TTC de la facture) à partir duquel la retenue s'applique. 0 = toujours.</summary>
    public decimal Seuil { get; set; }
    public BaseRetenue Base { get; set; } = BaseRetenue.TTC;
    /// <summary>Code de l'opération dans la nomenclature TEJ (ex. RS1_000001).</summary>
    public string? CodeTej { get; set; }
    /// <summary>Comptabilité : compte de la retenue subie (déduite par un client) et de la retenue opérée (sur un fournisseur).</summary>
    public string? CompteRetenueSubie { get; set; }
    public string? CompteRetenueOperee { get; set; }
    public bool Actif { get; set; } = true;
}

public class RegleRemise : Entity
{
    public string Libelle { get; set; } = "";
    public CibleRemise Cible { get; set; } = CibleRemise.Tous;
    public int? TierId { get; set; }
    public int? FamilleId { get; set; }
    public int? ArticleId { get; set; }
    public decimal QuantiteMin { get; set; }
    public decimal Taux { get; set; }
    public DateOnly? DateDebut { get; set; }
    public DateOnly? DateFin { get; set; }
    /// <summary>Si vrai, se cumule (en cascade) avec la remise client / prix spécifique.</summary>
    public bool Cumulable { get; set; }
    public int Priorite { get; set; }
    public bool Actif { get; set; } = true;
}

public class FormeJuridique : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public TypePersonne TypePersonne { get; set; } = TypePersonne.Morale;
    public bool Actif { get; set; } = true;
}

public class RegimeFiscal : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool ExonereTva { get; set; }
    public bool ExonereTimbre { get; set; }
    public string? MentionFacture { get; set; }
    public bool Actif { get; set; } = true;
}

public class Banque : Entity
{
    /// <summary>Code banque : Jordanie, 4 lettres de l'IBAN (ex. ARAB) ; Tunisie, 2 premiers chiffres du RIB.</summary>
    public string Code { get; set; } = "";
    public string Nom { get; set; } = "";
    public string? Sigle { get; set; }
    public string? Bic { get; set; }
    public bool Actif { get; set; } = true;
}

public class ConditionPaiement : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int Jours { get; set; }
    public bool FinDeMois { get; set; }
    public bool Actif { get; set; } = true;

    public DateOnly Echeance(DateOnly date)
    {
        var d = date.AddDays(Jours);
        return FinDeMois ? new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month)) : d;
    }
}

public class Unite : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string CodeTeif { get; set; } = "UNIT";
}

public class Famille : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    /// <summary>Famille parente (arborescence famille › sous-famille › …).</summary>
    public int? ParentId { get; set; }
    public int? TauxTvaId { get; set; }
    public TauxTva? TauxTva { get; set; }
    // Valeurs proposées par défaut aux articles créés dans la famille
    public TypeSuivi Suivi { get; set; } = TypeSuivi.Aucun;
    public bool GereExpiration { get; set; }
    public ModeValorisation Valorisation { get; set; } = ModeValorisation.Cmup;
    public ModePrixVente ModePrix { get; set; } = ModePrixVente.Fixe;
    public decimal TauxMarge { get; set; }
    /// <summary>Comptabilité : comptes de vente et d'achat des articles de la famille (hérités par les sous-familles).</summary>
    public string? CompteVente { get; set; }
    public string? CompteAchat { get; set; }
    public bool Actif { get; set; } = true;
}

public enum RoleUtilisateur { Admin, Utilisateur }

public class Utilisateur : Entity
{
    /// <summary>Accès à tous les dépôts (sinon uniquement les dépôts affectés).</summary>
    public bool TousDepots { get; set; }
    public List<UtilisateurDepot> Depots { get; set; } = new();
    public string Login { get; set; } = "";
    public string NomComplet { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public RoleUtilisateur Role { get; set; } = RoleUtilisateur.Utilisateur;
    /// <summary>Profil de droits (les administrateurs ont tous les droits).</summary>
    public int? ProfilId { get; set; }
    public Profil? Profil { get; set; }
    /// <summary>Profils supplémentaires : les droits s'additionnent à ceux du profil principal (ex. Vendeur + Caissier).</summary>
    public List<UtilisateurProfil> ProfilsSupplementaires { get; set; } = new();
    public bool Actif { get; set; } = true;
    /// <summary>Mot de passe temporaire (attribué par le service RH ou réinitialisé) : à changer à la prochaine connexion.</summary>
    public bool MotDePasseAChanger { get; set; }

    /// <summary>Tous les profils de l'utilisateur (principal puis supplémentaires), chargés.</summary>
    public IEnumerable<Profil> TousProfils() =>
        (Profil == null ? [] : new[] { Profil }).Concat(ProfilsSupplementaires.Where(x => x.Profil != null).Select(x => x.Profil!)).DistinctBy(p => p.Id);
}

public class UtilisateurProfil : Entity
{
    public int UtilisateurId { get; set; }
    public int ProfilId { get; set; }
    public Profil? Profil { get; set; }
}
