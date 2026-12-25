namespace Erp.Core.Domain;

public enum ActionDroit { Lire, Creer, Modifier, Supprimer }

/// <summary>Profil de droits : ensemble de permissions par module, attribué aux utilisateurs.</summary>
public class Profil : Entity
{
    public string Nom { get; set; } = "";
    public string? Description { get; set; }
    public List<ProfilDroit> Droits { get; set; } = new();
}

/// <summary>Droits d'un profil sur un module : lecture, création, modification (dont validation / annulation), suppression.</summary>
public class ProfilDroit : Entity
{
    public int ProfilId { get; set; }
    public string Module { get; set; } = "";
    public bool Lire { get; set; }
    public bool Creer { get; set; }
    public bool Modifier { get; set; }
    public bool Supprimer { get; set; }

    /// <summary>Droits cumulés de plusieurs profils : une action est permise si l'un des profils l'accorde.</summary>
    public static Dictionary<string, ProfilDroit> Cumuler(IEnumerable<Profil> profils) =>
        profils.SelectMany(p => p.Droits).GroupBy(d => d.Module).ToDictionary(g => g.Key, g => new ProfilDroit
        {
            Module = g.Key, Lire = g.Any(d => d.Lire), Creer = g.Any(d => d.Creer), Modifier = g.Any(d => d.Modifier), Supprimer = g.Any(d => d.Supprimer),
        });

    public bool Autorise(ActionDroit a) => a switch
    {
        ActionDroit.Lire => Lire || Creer || Modifier || Supprimer,
        ActionDroit.Creer => Creer,
        ActionDroit.Modifier => Modifier,
        _ => Supprimer,
    };
}

/// <summary>
/// Module soumis à droits. <see cref="Actions"/> : actions qui ont un sens pour le module ;
/// <see cref="Activation"/> : propriété booléenne de <see cref="Parametres"/> qui active le module (null = toujours actif).
/// </summary>
public record ModuleErp(string Code, string Libelle, string Groupe, ActionDroit[] Actions, string? Activation = null);

public static class Modules
{
    static readonly ActionDroit[] Tout = [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier, ActionDroit.Supprimer];
    static readonly ActionDroit[] LectureSeule = [ActionDroit.Lire];

    public const string TableauDeBord = "tableau-de-bord", Tiers = "tiers", Articles = "articles", Depots = "depots", Stock = "stock",
        Inventaires = "inventaires", Devis = "devis", CommandesClients = "commandes-clients", Factures = "factures", Livraisons = "livraisons", Reglements = "reglements",
        Efacture = "efacture", Commandes = "commandes-fournisseurs", Receptions = "receptions", FacturesFournisseurs = "factures-fournisseurs",
        PaiementsFournisseurs = "paiements-fournisseurs", Tej = "tej", Location = "location", Contrats = "contrats", Communication = "communication", Marges = "marges",
        Parametrage = "parametrage", Utilisateurs = "utilisateurs", Reprise = "reprise", Caisse = "caisse", Pos = "pos",
        Etiquettes = "etiquettes", DemandesTransfert = "demandes-transfert", BordereauxCheques = "bordereaux-cheques", BordereauxTraites = "bordereaux-traites", Banque = "banque", Fabrication = "fabrication",
        Rh = "rh", RhPresence = "rh-presence", RhConges = "rh-conges", RhPaie = "rh-paie",
        Restauration = "restauration", Cuisine = "restauration-cuisine",
        Btp = "btp", BtpTerrain = "btp-terrain", Gmao = "gmao", GmaoDemandes = "gmao-demandes", GmaoCloture = "gmao-cloture", Immobilisations = "immobilisations", Parc = "parc", ParcReservations = "parc-reservations",
        Analytique = "analytique", AnalytiqueParametrage = "analytique-parametrage", Assistant = "assistant", JoFotara = "jofotara", Comptabilite = "comptabilite", OrdresPaiement = "ordres-paiement";

    /// <summary>Dans l'ordre et selon les groupes du menu principal.</summary>
    public static readonly ModuleErp[] Tous =
    [
        new(TableauDeBord, "Tableau de bord", "Général", LectureSeule),
        new(Tiers, "Tiers (clients, fournisseurs, prospects)", "Référentiel", Tout),
        new(Articles, "Articles, familles et variantes", "Articles & stock", Tout),
        new(Etiquettes, "Impression des étiquettes articles", "Articles & stock", [ActionDroit.Lire], nameof(Parametres.EtiquettesActive)),
        new(Stock, "Stock : état, mouvements, transferts, corrections", "Articles & stock", Tout),
        new(DemandesTransfert, "Demandes de transfert entre dépôts (modification = accepter / refuser)", "Articles & stock", Tout),
        new(Inventaires, "Inventaires", "Articles & stock", Tout),
        new(Depots, "Dépôts et zones", "Articles & stock", Tout),
        new(Fabrication, "Fabrication : ordres de fabrication (modification = démarrer, pointer, terminer), nomenclatures, postes de travail", "Production", Tout, nameof(Parametres.FabricationActive)),
        new(Rh, "RH : employés, contrats, services, fonctions, paramètres RH", "Ressources humaines", Tout, nameof(Parametres.RhActive)),
        new(RhPresence, "RH : plannings, pointeuses et pointages, présence (modification = corriger et valider la présence)", "Ressources humaines", Tout, nameof(Parametres.RhActive)),
        new(RhConges, "RH : congés et absences (modification = approuver / refuser)", "Ressources humaines", Tout, nameof(Parametres.RhActive)),
        new(RhPaie, "Paie : bulletins, rubriques, prêts, déclarations (modification = calculer, valider, payer, clôturer)", "Paie", Tout, nameof(Parametres.PaieActive)),
        new(Commandes, "Commandes fournisseurs et réapprovisionnement", "Achats", Tout),
        new(Receptions, "Réceptions fournisseurs", "Achats", Tout),
        new(FacturesFournisseurs, "Factures et avoirs fournisseurs, charges", "Achats", Tout),
        new(Devis, "Devis", "Ventes", Tout),
        new(CommandesClients, "Bons de commande clients (entre devis et livraison)", "Ventes", Tout),
        new(Factures, "Factures et avoirs", "Ventes", Tout),
        new(Livraisons, "Bons de livraison et retours clients", "Ventes", Tout),
        new(Pos, "Point de vente (POS) : vendre (création), modifier un ticket (modification), annuler un ticket (suppression)", "Ventes", Tout, nameof(Parametres.PosActive)),
        new(Restauration, "Restauration, café et traiteur : salle, carte, commandes et événements", "Restauration", Tout, nameof(Parametres.RestaurationActive)),
        new(Cuisine, "Cuisine : bons de préparation et avancement des commandes", "Restauration", [ActionDroit.Lire, ActionDroit.Modifier], nameof(Parametres.RestaurationActive)),
        new(Btp, "BTP et gestion de chantiers : dossiers, budgets, coûts, matériaux et pièces", "BTP et chantiers", Tout, nameof(Parametres.BtpActive)),
        new(BtpTerrain, "Suivi de chantier : planning, avancement et journal de terrain", "BTP et chantiers", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier], nameof(Parametres.BtpActive)),
        new(Gmao, "GMAO : équipements, plans préventifs, ordres de travail (modification = planifier, réaliser, consommer les pièces, terminer ; suppression = annuler, réformer), indicateurs", "Maintenance (GMAO)", Tout, nameof(Parametres.GmaoActive)),
        new(GmaoDemandes, "GMAO : demandes d'intervention (création = signaler une panne ; modification = accepter ou rejeter)", "Maintenance (GMAO)", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier], nameof(Parametres.GmaoActive)),
        new(GmaoCloture, "GMAO : clôture des ordres de travail (responsable maintenance), après validation des travaux par le demandeur", "Maintenance (GMAO)", [ActionDroit.Lire, ActionDroit.Modifier], nameof(Parametres.GmaoActive)),
        new(Parc, "Parc automobile : véhicules, affectations, carburant, échéances, assurances, sinistres, dépenses, coûts (suppression = réformer un véhicule)", "Parc automobile", Tout, nameof(Parametres.ParcActive)),
        new(ParcReservations, "Parc automobile : réservations de véhicules (création = demander un véhicule ; modification = accepter, refuser, remettre les clés)", "Parc automobile", Tout, nameof(Parametres.ParcActive)),
        new(Immobilisations, "Immobilisations : registre, mise en service, affectation, amortissements, dépréciations, inventaire physique (suppression = sortie, annulation de dotations)", "Immobilisations", Tout, nameof(Parametres.ImmoActive)),
        new(Efacture, "Facture électronique (El Fatoora)", "Ventes", [ActionDroit.Lire, ActionDroit.Modifier], nameof(Parametres.EfactureActive)),
        new(JoFotara, "Facture électronique JoFotara (Jordanie)", "Ventes", [ActionDroit.Lire, ActionDroit.Modifier], nameof(Parametres.JoFotaraActive)),
        new(Location, "Location : contrats, bons, facturation", "Location", Tout, nameof(Parametres.LocationActive)),
        new(Contrats, "Contrats : rédaction, approbation (modification), signature, échéances, renouvellements, facturation", "Contrats", Tout, nameof(Parametres.ContratsActive)),
        new(Communication, "Communication : emails et SMS aux tiers (création = envoyer ; modification = modèles et relances groupées)", "Communication", Tout, nameof(Parametres.CommunicationActive)),
        new(Reglements, "Règlements, traites et retenues subies", "Encaissement & décaissement", Tout),
        new(BordereauxCheques, "Bordereaux de remise de chèques", "Encaissement & décaissement", Tout, nameof(Parametres.BordereauChequesActive)),
        new(BordereauxTraites, "Bordereaux de remise de traites", "Encaissement & décaissement", Tout, nameof(Parametres.BordereauTraitesActive)),
        new(Banque, "Comptes bancaires : soldes, relevé, écritures diverses (modification = pointage)", "Encaissement & décaissement", Tout),
        new(PaiementsFournisseurs, "Paiements fournisseurs, certificats de retenue, dettes", "Encaissement & décaissement", Tout),
        new(Caisse, "Caisse : mouvements, transferts caisse / banque, clôtures", "Encaissement & décaissement", Tout, nameof(Parametres.CaisseActive)),
        new(OrdresPaiement, "Ordres de paiement : demandes de règlement transmises aux caisses et aux banques (avances, salaires, remboursements) ; modification = payer ou rejeter", "Encaissement & décaissement", Tout),
        new(Tej, "Plateforme TEJ", "Encaissement & décaissement", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier], nameof(Parametres.TejActif)),
        new(Marges, "Analyse des marges", "Analyse", LectureSeule),
        new(Analytique, "Comptabilité analytique : journal, ventilations, budgets et rapports", "Analyse", Tout, nameof(Parametres.AnalytiqueActive)),
        new(AnalytiqueParametrage, "Analytique : axes, centres, comptes, clés et périodes", "Analyse", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier], nameof(Parametres.AnalytiqueActive)),
        new(Comptabilite, "Comptabilité générale : plan comptable, écritures, grand livre, balance, états financiers, taxe générale sur les ventes", "Comptabilité", Tout, nameof(Parametres.ComptabiliteActive)),
        new(Assistant, "Assistant IA : questions sur les données (limitées aux modules autorisés du profil)", "Analyse", LectureSeule, nameof(Parametres.AssistantActive)),
        new(Parametrage, "Paramétrage", "Administration", Tout),
        new(Utilisateurs, "Utilisateurs et profils de droits", "Administration", Tout),
        new(Reprise, "Reprise de données (Dolibarr, Sage, Odoo)", "Administration", [ActionDroit.Lire, ActionDroit.Creer]),
    ];

    public static bool Existe(string code) => Tous.Any(m => m.Code == code);

    /// <summary>Ce que chaque action permet concrètement, par module (aide de l'écran des profils). Ordre : lire, créer, modifier, supprimer.</summary>
    public static readonly Dictionary<string, string[]> Aide = new()
    {
        [Analytique] = ["Journal, sources autorisées, budgets et rapports des dépôts affectés", "Saisir ou importer une pièce, créer un budget", "Modifier les brouillons et budgets, valider les pièces", "Supprimer les brouillons et budgets, extourner les pièces validées"],
        [Comptabilite] = ["Plan comptable, journaux, écritures, grand livre, balance, bilan, état de résultat, taxe générale sur les ventes", "Saisir des écritures, comptabiliser les pièces de l'ERP, créer des comptes et exercices", "Modifier les brouillards, valider, lettrer, contre-passer, clôturer", "Supprimer des écritures en brouillard"],
        [Assistant] = ["Poser des questions sur les données des modules autorisés (lecture seule)", "", "", ""],
        [AnalytiqueParametrage] = ["Consulter axes, centres, comptes, clés et périodes", "Créer les référentiels et périodes (tous dépôts)", "Modifier ou désactiver les référentiels, clôturer les périodes (tous dépôts)", ""],
        [TableauDeBord] = ["Indicateurs et alertes du tableau de bord", "", "", ""],
        [Gmao] = ["Équipements, plans, ordres de travail, planning et indicateurs", "Créer équipements, plans et ordres de travail", "Planifier, réaliser, saisir temps et pièces, terminer et clôturer les ordres ; relever les compteurs", "Annuler un ordre, réformer un équipement, supprimer un plan"],
        [Immobilisations] = ["Registre, fiches, plans d'amortissement, tableau des immobilisations, inventaires", "Créer une immobilisation (depuis un achat ou un équipement), générer les dotations, ouvrir un inventaire",
            "Modifier, mettre en service, affecter, déprécier, réviser le plan, saisir l'inventaire", "Sortir (cession, mise au rebut), annuler des dotations ou une sortie non validée"],
        [Parc] = ["Véhicules, carnet de vie, carburant, échéances, sinistres, coûts et tableau de bord", "Créer véhicules, pleins, échéances, assurances, sinistres et dépenses",
            "Modifier, affecter, relever le kilométrage, suivre les sinistres, gérer permis et cartes carburant", "Réformer un véhicule, supprimer une saisie"],
        [ParcReservations] = ["Voir les réservations et la disponibilité des véhicules de pool", "Demander un véhicule", "Accepter ou refuser une demande, enregistrer la sortie et le retour", "Annuler une réservation acceptée"],
        [OrdresPaiement] = ["Ordres de paiement reçus et transmis, leur état", "Émettre un ordre de paiement divers (hors RH)", "Payer (espèces depuis une caisse accessible, virement ou chèque) ou rejeter un ordre", "Annuler un ordre ou le paiement d'un ordre"],
        [GmaoCloture] = ["Voir les ordres terminés en attente de clôture", "", "Clôturer un ordre de travail terminé et validé", ""],
        [GmaoDemandes] = ["Consulter les demandes d'intervention", "Signaler une panne ou une anomalie", "Accepter (création de l'ordre de travail) ou rejeter une demande", ""],
        [Tiers] = ["Fiches clients, fournisseurs, prospects, relevés", "Créer un tiers", "Modifier un tiers, plafond, conditions", "Supprimer un tiers sans pièce"],
        [Articles] = ["Articles, prix, familles, variantes", "Créer un article, une famille", "Modifier prix, tarifs, attributs", "Supprimer un article sans mouvement"],
        [Etiquettes] = ["Imprimer les étiquettes articles", "", "", ""],
        [Stock] = ["État du stock, mouvements, lots, expirations", "Bons de transfert et de correction", "Valider ou annuler un bon de stock", "Supprimer un bon en brouillon"],
        [DemandesTransfert] = ["Demandes entre dépôts", "Demander vers ses dépôts", "Accepter / refuser pour ses dépôts", "Supprimer une demande"],
        [Inventaires] = ["Inventaires", "Ouvrir un inventaire, compter", "Valider (ajuste le stock)", "Supprimer un inventaire non validé"],
        [Depots] = ["Dépôts et zones", "Créer un dépôt, une zone", "Modifier", "Supprimer un dépôt vide"],
        [Fabrication] = ["Ordres de fabrication, nomenclatures, postes, charge", "Créer OF, nomenclature, poste", "Confirmer, démarrer, pointer les temps, terminer (entrée en stock)", "Supprimer / annuler un OF non terminé"],
        [Rh] = ["Tableau de bord RH, fiches employés (salaire compris), contrats, alertes", "Créer employés, contrats, services, fonctions", "Modifier fiches, activer / renouveler / rompre un contrat, sortie, notifier ou annuler une sanction, paramètres RH", "Supprimer un employé sans historique, un contrat en brouillon"],
        [RhPresence] = ["Planning, pointages, présence journalière et mensuelle, pointeuses", "Pointage manuel, import de fichier, horaires, plannings, pointeuses", "Modifier le planning, corriger, recalculer, valider la journée, clôturer le mois, envoyer / collecter", "Supprimer un pointage manuel, un horaire, une pointeuse"],
        [RhPaie] = ["Bulletins, livre de paie, déclarations CNSS et retenues, virements", "Éléments variables, prêts et avances, cessions et saisies, rubriques", "Calculer, valider, payer, clôturer le mois, paramètres de paie", "Supprimer un bulletin en brouillon, un élément, un prêt sans retenue"],
        [RhConges] = ["Demandes de congé et d'absence, soldes, calendrier", "Saisir une demande, un ajustement de solde", "Approuver, refuser, annuler un congé", "Supprimer une demande non approuvée"],
        [Commandes] = ["Commandes fournisseurs, proposition de réapprovisionnement", "Créer une commande", "Valider, modifier, clôturer", "Supprimer / annuler une commande"],
        [Receptions] = ["Réceptions", "Réceptionner (entrée en stock)", "Modifier, valider", "Annuler une réception"],
        [FacturesFournisseurs] = ["Factures, avoirs fournisseurs, charges", "Saisir une facture, une charge", "Modifier, valider", "Supprimer / annuler"],
        [Devis] = ["Devis", "Créer un devis", "Modifier, envoyer, accepter, transformer", "Supprimer un devis"],
        [CommandesClients] = ["Bons de commande clients et avancement des livraisons", "Créer une commande (directement ou depuis un devis)",
            "Valider, livrer, facturer, rouvrir, annuler", "Supprimer une commande brouillon"],
        [Contrats] = ["Contrats, échéances, alertes, historique et impression", "Rédiger un contrat, un avenant, une échéance ; modèles et clauses",
            "Modifier un brouillon, soumettre, approuver, signer, renouveler, suspendre, résilier, facturer", "Supprimer un brouillon, une échéance, un modèle ou une clause"],
        [Communication] = ["Journal des messages, relances à faire", "Préparer et envoyer des emails et SMS (pièces, relances, assistant IA)",
            "Modèles de messages, relances groupées", "Supprimer des messages du journal"],
        [Factures] = ["Factures et avoirs clients", "Créer une facture, un avoir", "Modifier un brouillon, valider", "Annuler une facture"],
        [Livraisons] = ["Bons de livraison, retours clients", "Créer un bon", "Valider, modifier", "Annuler un bon"],
        [Pos] = ["Tickets, sessions, rapport du point de vente", "Vendre (ouvrir une session, encaisser)", "Modifier un ticket sans l'annuler (même session clôturée, différence rendue depuis une caisse ouverte)", "Annuler un ticket"],
        [Restauration] = ["Plan de salle, carte, commandes, événements traiteur et besoins en ingrédients", "Créer tables, carte, commandes et événements", "Modifier les brouillons, envoyer en cuisine, suivre le service et encaisser avec le droit POS : création", "Annuler une commande non encaissée, supprimer ou désactiver une table ou un article de la carte"],
        [Cuisine] = ["Bons à préparer dans les dépôts autorisés, sans prix ni paiements", "", "Démarrer la préparation et marquer une commande prête", ""],
        [Btp] = ["Chantiers, budgets, coûts validés, consommations et pièces autorisées", "Créer chantiers, lots, tâches, dépenses et consommations", "Modifier, valider les dépenses et consommations, suivre les états du chantier", "Annuler les pièces et supprimer les éléments sans historique"],
        [BtpTerrain] = ["Planning et journal des chantiers autorisés, sans données financières", "Rédiger le journal de chantier", "Mettre à jour l'avancement et le journal de terrain", ""],
        [Efacture] = ["Factures électroniques El Fatoora", "", "Générer, signer, déposer sur TTN", ""],
        [JoFotara] = ["Factures électroniques JoFotara, XML UBL et QR codes", "", "Générer le XML, envoyer à JoFotara, constater une acceptation", ""],
        [Location] = ["Contrats et bons de location", "Créer contrat / bon", "Modifier, facturer, restituer", "Annuler"],
        [Reglements] = ["Règlements, traites, retenues subies", "Encaisser (espèces, chèque, virement, traite et échéances)", "Modifier un règlement, une traite ; émettre, encaisser, rejeter", "Supprimer un règlement, une traite"],
        [BordereauxCheques] = ["Bordereaux de chèques", "Créer un bordereau", "Remettre en banque, créditer", "Supprimer un bordereau"],
        [BordereauxTraites] = ["Bordereaux de traites", "Créer un bordereau", "Remettre à l'encaissement / à l'escompte", "Supprimer un bordereau"],
        [Banque] = ["Comptes bancaires, soldes, relevé", "Écritures diverses, virements entre comptes", "Pointer le relevé, modifier une écriture", "Supprimer une écriture diverse"],
        [PaiementsFournisseurs] = ["Paiements, échéancier, dettes, certificats de retenue", "Payer un fournisseur", "Modifier un paiement", "Supprimer un paiement"],
        [Caisse] = ["Journal de caisse, sessions POS", "Mouvements, alimentation, transferts caisse / banque", "Clôturer une caisse", "Supprimer un mouvement"],
        [Tej] = ["Plateforme TEJ", "Préparer les déclarations", "Déposer", ""],
        [Marges] = ["Analyse des marges", "", "", ""],
        [Parametrage] = ["Paramétrage", "Ajouter dans les tables (modes de paiement, banques, taxes…)", "Société, apparence, page de connexion, modèles, modules, numérotation", "Supprimer dans les tables"],
        [Utilisateurs] = ["Liste des utilisateurs", "Créer un utilisateur", "Modifier, désactiver, réinitialiser le mot de passe", "Supprimer un utilisateur"],
        [Reprise] = ["Reprise de données (Dolibarr, Sage, Odoo)", "Lancer une reprise", "", ""],
    };
}
