namespace Erp.Core.Domain;

/// <summary>Position de la société dans le contrat : client (elle vend ou preste), fournisseur (elle achète), partenariat, autre.</summary>
public enum NatureContrat { Client, Fournisseur, Partenaire, Autre }

/// <summary>
/// Cycle de vie : rédaction (brouillon), revue (si l'approbation est exigée), approuvé, en vigueur (signé), suspendu,
/// résilié, expiré (échu sans reconduction), annulé (abandonné avant signature).
/// </summary>
public enum StatutContratCommercial { Brouillon, EnRevue, Approuve, EnVigueur, Suspendu, Resilie, Expire, Annule }

public enum PeriodiciteContrat { Aucune, Unique, Mensuelle, Trimestrielle, Semestrielle, Annuelle }

public enum TypeEcheanceContrat { Obligation, Livraison, Paiement, Revision, Rappel }

/// <summary>Catégorie de contrat (prestation, maintenance, fourniture, confidentialité…) et ses valeurs par défaut.</summary>
public class CategorieContrat : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public NatureContrat Nature { get; set; }
    public int? ModeleId { get; set; }
    public int DureeMois { get; set; } = 12;
    public int PreavisJours { get; set; } = 30;
    public bool ReconductionTacite { get; set; } = true;
    public PeriodiciteContrat Periodicite { get; set; } = PeriodiciteContrat.Aucune;
    public bool Actif { get; set; } = true;
}

/// <summary>
/// Clause type de la bibliothèque : texte avec variables {{…}} (parties, montants, dates, juridiction), réutilisée par les modèles
/// et insérable dans tout contrat en rédaction.
/// </summary>
public class ClauseContrat : Entity
{
    public string Code { get; set; } = "";
    public string Titre { get; set; } = "";
    public string Texte { get; set; } = "";
    /// <summary>Thème : objet, durée, prix, paiement, confidentialité, résiliation, litiges…</summary>
    public string? Theme { get; set; }
    public string Langue { get; set; } = "fr";
    /// <summary>Clause à conserver : son retrait d'un contrat est signalé.</summary>
    public bool Obligatoire { get; set; }
    public int Ordre { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Modèle de contrat : titre, préambule (comparution des parties) et suite ordonnée des clauses de la bibliothèque.</summary>
public class ModeleContrat : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    /// <summary>Titre imprimé (ex. « CONTRAT DE PRESTATION DE SERVICES »).</summary>
    public string Titre { get; set; } = "";
    public string Langue { get; set; } = "fr";
    public string Preambule { get; set; } = "";
    /// <summary>Désignation de la partie qui fournit (« le Prestataire », « le Fournisseur », « le Bailleur »…).</summary>
    public string RoleFournisseur { get; set; } = "le Prestataire";
    /// <summary>Désignation de la partie qui reçoit et paie (« le Client », « le Preneur »…).</summary>
    public string RoleClient { get; set; } = "le Client";
    /// <summary>Codes des clauses, dans l'ordre des articles, séparés par des virgules.</summary>
    public string Clauses { get; set; } = "";
    public bool Actif { get; set; } = true;
}

/// <summary>Contrat (client, fournisseur, partenaire) : rédaction, approbation, signature, exécution, renouvellement et résiliation.</summary>
public class ContratCommercial : Entity
{
    public string? Numero { get; set; }
    public string Objet { get; set; } = "";
    public string Titre { get; set; } = "";
    public int? CategorieId { get; set; }
    public CategorieContrat? Categorie { get; set; }
    public NatureContrat Nature { get; set; }
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public int? ModeleId { get; set; }
    public string Langue { get; set; } = "fr";
    public string? Reference { get; set; }
    /// <summary>Désignation de la société et du cocontractant dans le texte (« le Prestataire », « le Client »…).</summary>
    public string RoleSociete { get; set; } = "le Prestataire";
    public string RoleTiers { get; set; } = "le Client";

    // Rédaction : préambule et articles avec variables {{…}}, fusionnés à l'aperçu et figés à la signature
    public string Preambule { get; set; } = "";
    public List<ArticleContrat> Articles { get; set; } = [];
    /// <summary>Texte définitif, fusionné et figé à la signature (celui qui s'imprime ensuite).</summary>
    public string? TexteSigne { get; set; }

    // Durée et renouvellement
    public DateOnly DateDebut { get; set; }
    public DateOnly? DateFin { get; set; }
    public int? DureeMois { get; set; }
    public bool ReconductionTacite { get; set; }
    /// <summary>Durée de chaque reconduction (vide : durée initiale).</summary>
    public int? DureeReconductionMois { get; set; }
    public int PreavisJours { get; set; } = 30;
    public int NbReconductions { get; set; }

    // Conditions financières
    /// <summary>Montant HT facturé à chaque période (ou montant total pour une facturation unique).</summary>
    public decimal MontantHt { get; set; }
    public int? TauxTvaId { get; set; }
    /// <summary>Article ou prestation repris sur les factures du contrat (vide : ligne libre).</summary>
    public int? ArticleId { get; set; }
    public PeriodiciteContrat Periodicite { get; set; }
    public DateOnly? ProchaineFacturation { get; set; }
    public int DelaiPaiementJours { get; set; } = 30;

    // Signature
    public string? SignataireSociete { get; set; }
    public string? QualiteSignataireSociete { get; set; }
    public string? SignataireTiers { get; set; }
    public string? QualiteSignataireTiers { get; set; }
    public string? LieuSignature { get; set; }
    public DateOnly? DateSignature { get; set; }
    public int Exemplaires { get; set; } = 2;

    // Cycle de vie
    public StatutContratCommercial Statut { get; set; } = StatutContratCommercial.Brouillon;
    public int Version { get; set; } = 1;
    /// <summary>Avenant : contrat modifié.</summary>
    public int? ContratParentId { get; set; }
    public int NumeroAvenant { get; set; }
    public string? CommentaireRevue { get; set; }
    public string? ApprouvePar { get; set; }
    public DateTime? ApprouveLe { get; set; }
    public DateOnly? DateResiliation { get; set; }
    public string? MotifResiliation { get; set; }
    public string? Responsable { get; set; }
    public string? Notes { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? ModifieLe { get; set; }

    public bool EstAvenant => ContratParentId != null;
}

/// <summary>Article du contrat (clause reprise de la bibliothèque ou rédigée librement).</summary>
public class ArticleContrat : Entity
{
    public int ContratId { get; set; }
    public int Ordre { get; set; }
    public string Titre { get; set; } = "";
    public string Texte { get; set; } = "";
    public string? ClauseCode { get; set; }
}

/// <summary>Historique : texte complet à chaque signature, avenant, reconduction ou résiliation.</summary>
public class VersionContrat : Entity
{
    public int ContratId { get; set; }
    public int Version { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string? Utilisateur { get; set; }
    public string Motif { get; set; } = "";
    public string Contenu { get; set; } = "";
}

/// <summary>Échéance ou obligation à suivre (livraison, paiement, révision de prix, rappel…).</summary>
public class EcheanceContrat : Entity
{
    public int ContratId { get; set; }
    public string Libelle { get; set; } = "";
    public DateOnly Date { get; set; }
    public TypeEcheanceContrat Type { get; set; }
    public string? Responsable { get; set; }
    public decimal? Montant { get; set; }
    public bool Fait { get; set; }
    public DateTime? FaitLe { get; set; }
    public string? Notes { get; set; }
}
