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

/// <summary>Module soumis à droits. <see cref="Actions"/> : actions qui ont un sens pour le module.</summary>
public record ModuleErp(string Code, string Libelle, string Groupe, ActionDroit[] Actions);

public static class Modules
{
    static readonly ActionDroit[] Tout = [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier, ActionDroit.Supprimer];
    static readonly ActionDroit[] LectureSeule = [ActionDroit.Lire];

    public const string TableauDeBord = "tableau-de-bord", Tiers = "tiers", Articles = "articles", Depots = "depots", Stock = "stock",
        Inventaires = "inventaires", Devis = "devis", Factures = "factures", Livraisons = "livraisons", Reglements = "reglements",
        Efacture = "efacture", Commandes = "commandes-fournisseurs", Receptions = "receptions", FacturesFournisseurs = "factures-fournisseurs",
        PaiementsFournisseurs = "paiements-fournisseurs", Tej = "tej", Location = "location", Marges = "marges",
        Parametrage = "parametrage", Utilisateurs = "utilisateurs", Reprise = "reprise", Caisse = "caisse", Pos = "pos";

    public static readonly ModuleErp[] Tous =
    [
        new(TableauDeBord, "Tableau de bord", "Général", LectureSeule),
        new(Tiers, "Tiers (clients, fournisseurs, prospects)", "Référentiel", Tout),
        new(Articles, "Articles, familles et variantes", "Référentiel", Tout),
        new(Devis, "Devis", "Ventes", Tout),
        new(Factures, "Factures et avoirs", "Ventes", Tout),
        new(Livraisons, "Bons de livraison et retours clients", "Ventes", Tout),
        new(Reglements, "Règlements, traites et retenues subies", "Ventes", Tout),
        new(Pos, "Point de vente (POS) : tickets, annulations, rapport journalier", "Ventes", Tout),
        new(Efacture, "Facture électronique (El Fatoora)", "Ventes", [ActionDroit.Lire, ActionDroit.Modifier]),
        new(Stock, "Stock : état, mouvements, transferts, corrections", "Stock", Tout),
        new(Inventaires, "Inventaires", "Stock", Tout),
        new(Depots, "Dépôts et zones", "Stock", Tout),
        new(Commandes, "Commandes fournisseurs et réapprovisionnement", "Achats", Tout),
        new(Receptions, "Réceptions fournisseurs", "Achats", Tout),
        new(FacturesFournisseurs, "Factures et avoirs fournisseurs", "Achats", Tout),
        new(PaiementsFournisseurs, "Paiements fournisseurs, certificats de retenue, dettes", "Achats", Tout),
        new(Tej, "Plateforme TEJ", "Achats", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier]),
        new(Location, "Location : contrats, bons, facturation", "Location", Tout),
        new(Caisse, "Caisse : mouvements, transferts caisse / banque, clôtures", "Trésorerie", Tout),
        new(Marges, "Analyse des marges", "Analyse", LectureSeule),
        new(Parametrage, "Paramétrage", "Administration", [ActionDroit.Lire, ActionDroit.Creer, ActionDroit.Modifier, ActionDroit.Supprimer]),
        new(Utilisateurs, "Utilisateurs et profils de droits", "Administration", Tout),
        new(Reprise, "Reprise de données (Dolibarr)", "Administration", [ActionDroit.Lire, ActionDroit.Creer]),
    ];

    public static bool Existe(string code) => Tous.Any(m => m.Code == code);
}
