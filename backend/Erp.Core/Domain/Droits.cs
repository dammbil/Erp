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
        Inventaires = "inventaires", Devis = "devis", Factures = "factures", Livraisons = "livraisons", Reglements = "reglements",
        Efacture = "efacture", Commandes = "commandes-fournisseurs", Receptions = "receptions", FacturesFournisseurs = "factures-fournisseurs",
        PaiementsFournisseurs = "paiements-fournisseurs", Tej = "tej", Location = "location", Marges = "marges",
        Parametrage = "parametrage", Utilisateurs = "utilisateurs", Reprise = "reprise", Caisse = "caisse", Pos = "pos",
        Etiquettes = "etiquettes", DemandesTransfert = "demandes-transfert", BordereauxCheques = "bordereaux-cheques", BordereauxTraites = "bordereaux-traites", Banque = "banque", Fabrication = "fabrication",
        Rh = "rh", RhPresence = "rh-presence", RhConges = "rh-conges";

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
        new(Commandes, "Commandes fournisseurs et réapprovisionnement", "Achats", Tout),
        new(Receptions, "Réceptions fournisseurs", "Achats", Tout),
        new(FacturesFournisseurs, "Factures et avoirs fournisseurs, charges", "Achats", Tout),
        new(Devis, "Devis", "Ventes", Tout),
        new(Factures, "Factures et avoirs", "Ventes", Tout),
        new(Livraisons, "Bons de livraison et retours clients", "Ventes", Tout),
        new(Pos, "Point de vente (POS) : vendre (création), modifier un ticket (modification), annuler un ticket (suppression)", "Ventes", Tout, nameof(Parametres.PosActive)),
        new(Efacture, "Facture électronique (El Fatoora)", "Ventes", [ActionDroit.Lire, ActionDroit.Modifier], nameof(Parametres.EfactureActive)),
        new(Location, "Location : contrats, bons, facturation", "Location", Tout, nameof(Parametres.LocationActive)),
        new(Reglements, "Règlements, traites et retenues subies", "Encaissement & décaissement", Tout),
        new(BordereauxCheques, "Bordereaux de remise de chèques", "Encaissement & décaissement", Tout, nameof(Parametres.BordereauChequesActive)),
        new(BordereauxTraites, "Bordereaux de remise de traites", "Encaissement & décaissement", Tout, nameof(Parametres.BordereauTraitesActive)),
        new(Banque, "Comptes bancaires : soldes, relevé, écritures diverses (modification = pointage)", "Encaissement & décaissement", Tout),
        new(PaiementsFournisseurs, "Paiements fournisseurs, certificats de retenue, dettes", "Encaissement & décaissement", Tout),
        new(Caisse, "Caisse : mouvements, transferts caisse / banque, clôtures", "Encaissement & décaissement", Tout, nameof(Parametres.CaisseActive)),
        new(Tej, "Plateforme TEJ", "Encaissement & décaissement", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier], nameof(Parametres.TejActif)),
        new(Marges, "Analyse des marges", "Analyse", LectureSeule),
        new(Parametrage, "Paramétrage", "Administration", Tout),
        new(Utilisateurs, "Utilisateurs et profils de droits", "Administration", Tout),
        new(Reprise, "Reprise de données (Dolibarr)", "Administration", [ActionDroit.Lire, ActionDroit.Creer]),
    ];

    public static bool Existe(string code) => Tous.Any(m => m.Code == code);
}
