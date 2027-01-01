namespace Erp.Core.Domain;

/// <summary>Commande : bon de commande client, entre le devis (facultatif) et la livraison.</summary>
public enum TypeDocument { Devis, Facture, Avoir, Commande }
/// <summary>PartiellementLivre / Livre : avancement des livraisons d'une commande client (Transforme : facturée).</summary>
public enum StatutDocument { Brouillon, Valide, PayePartiel, Paye, Annule, Transforme, PartiellementLivre, Livre }

public class Document : Entity
{
    public TypeDocument Type { get; set; } = TypeDocument.Facture;
    public string? Numero { get; set; }
    public StatutDocument Statut { get; set; } = StatutDocument.Brouillon;
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateEcheance { get; set; }
    public int? ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    public int? ConditionPaiementId { get; set; }
    public ConditionPaiement? ConditionPaiement { get; set; }
    /// <summary>Dépôt de sortie (factures) ou de retour (avoirs).</summary>
    public int? DepotId { get; set; }
    public Depot? Depot { get; set; }
    public bool StockMouvemente { get; set; }
    public string? ReferenceClient { get; set; }
    public string? Objet { get; set; }
    /// <summary>Facture d'origine d'un avoir, ou devis d'origine d'une facture.</summary>
    public int? DocumentOrigineId { get; set; }
    public Document? DocumentOrigine { get; set; }
    /// <summary>
    /// Facture établie à la demande du client pour un ticket de caisse déjà encaissé : réglée d'office, sans mouvement de stock,
    /// hors chiffre d'affaires et hors comptabilisation (la vente est déjà comptée et comptabilisée par le point de vente).
    /// </summary>
    public int? TicketPosId { get; set; }
    /// <summary>Facture issue de la facturation périodique d'un contrat (module Contrats).</summary>
    public int? ContratCommercialId { get; set; }

    public decimal RemiseGlobalePct { get; set; }
    public bool AppliquerTimbre { get; set; } = true;
    public decimal MontantTimbre { get; set; }
    public bool ExonereTva { get; set; }
    public string? MentionFiscale { get; set; }
    public int? TauxRetenueId { get; set; }
    public TauxRetenue? TauxRetenue { get; set; }

    public decimal TotalBrutHt { get; set; }
    public decimal TotalRemiseLignes { get; set; }
    public decimal TotalRemiseGlobale { get; set; }
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalTtc { get; set; }
    public decimal RetenuePrevue { get; set; }
    public decimal MontantRegle { get; set; }

    // Instantané du client au moment de la validation (valeur légale)
    public string? ClientNom { get; set; }
    public string? ClientIdentifiant { get; set; }
    public string? ClientAdresse { get; set; }

    public string? Notes { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? ValideLe { get; set; }
    public string? CreePar { get; set; }

    public List<LigneDocument> Lignes { get; set; } = new();

    public decimal NetAPayer => TotalTtc - RetenuePrevue;
    public decimal ResteAPayer => TotalTtc - MontantRegle;
    public bool EstComptable => (Type == TypeDocument.Facture || Type == TypeDocument.Avoir) &&
        Statut is StatutDocument.Valide or StatutDocument.PayePartiel or StatutDocument.Paye;
    public string Reference => Numero ?? $"BROUILLON-{Id}";
}

public class LigneDocument : Entity
{
    public int DocumentId { get; set; }
    public int Ordre { get; set; }
    public int? ArticleId { get; set; }
    public Article? Article { get; set; }
    public string? CodeArticle { get; set; }
    public string Designation { get; set; } = "";
    public string? Unite { get; set; }
    public decimal Quantite { get; set; } = 1;
    public decimal PrixUnitaireHt { get; set; }
    public decimal RemisePct { get; set; }
    public int? TauxTvaId { get; set; }
    public decimal TauxTvaValeur { get; set; }

    public decimal MontantBrut { get; set; }
    public decimal MontantRemise { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    public decimal MontantTtc { get; set; }

    // Stock / traçabilité
    public int? LotId { get; set; }
    public Lot? Lot { get; set; }
    /// <summary>Numéros de série vendus, séparés par des virgules.</summary>
    public string? NumerosSerie { get; set; }
    /// <summary>Coût unitaire de revient au moment de la vente (calcul de la marge).</summary>
    public decimal CoutUnitaire { get; set; }
    /// <summary>Ligne de bon de livraison facturée (le stock a été sorti par le bon).</summary>
    public int? LigneBonStockId { get; set; }
    /// <summary>Commande client : quantité déjà livrée (bons de livraison validés).</summary>
    public decimal QuantiteLivree { get; set; }
    /// <summary>Ligne de location (prestation de mise à disposition) : sans coût de revient ni prix plancher.</summary>
    public bool Location { get; set; }
    public decimal MargeHt => MontantHt - Quantite * CoutUnitaire;
}

public class Reglement : Entity
{
    public string Numero { get; set; } = "";
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    /// <summary>Montant effectivement encaissé.</summary>
    public decimal Montant { get; set; }
    /// <summary>Montant retenu à la source par le client (certificat).</summary>
    public decimal MontantRetenue { get; set; }
    public int? TauxRetenueId { get; set; }
    public TauxRetenue? TauxRetenue { get; set; }
    public string? NumeroCertificat { get; set; }
    public string? Reference { get; set; }
    /// <summary>Banque du client (émettrice du virement, tirée du chèque…).</summary>
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    /// <summary>Compte bancaire de la société crédité par le virement (écriture bancaire automatique).</summary>
    public int? CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public DateOnly? DateEcheance { get; set; }
    public string? Notes { get; set; }
    /// <summary>Chèque revenu impayé : ses imputations sont retirées (les factures redeviennent dues) jusqu'à sa représentation.</summary>
    public bool Impaye { get; set; }
    public DateOnly? DateImpaye { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public List<Imputation> Imputations { get; set; } = new();
}

/// <summary>Affectation d'un règlement (ou d'un avoir) à une facture.</summary>
public class Imputation : Entity
{
    public int? ReglementId { get; set; }
    public int? AvoirId { get; set; }
    public Document? Avoir { get; set; }
    public int FactureId { get; set; }
    public Document? Facture { get; set; }
    public decimal Montant { get; set; }
    public decimal MontantRetenue { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
}

public enum StatutTraite { Emise, Acceptee, RemiseEncaissement, Payee, Impayee, Annulee }

public class Traite : Entity
{
    public string Numero { get; set; } = "";
    public int? DocumentId { get; set; }
    public Document? Document { get; set; }
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public decimal Montant { get; set; }
    public DateOnly DateCreation { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly DateEcheance { get; set; }
    public string LieuCreation { get; set; } = "";
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    public string? Agence { get; set; }
    public string? RibTire { get; set; }
    public string NomTire { get; set; } = "";
    public string? AdresseTire { get; set; }
    public StatutTraite Statut { get; set; } = StatutTraite.Emise;
    public int? ReglementId { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Non générée → XML généré → Signée → Envoyée à TTN → Validée TTN (référence + CEV) / Rejetée / Erreur d'envoi.</summary>
public enum StatutEfacture { Genere, Valide, Signe, Envoye, Accepte, Rejete, Erreur }

public class JournalEfacture : Entity
{
    public int DocumentId { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string? Utilisateur { get; set; }
    public string Operation { get; set; } = "";
    public StatutEfacture? Statut { get; set; }
    public string? Message { get; set; }
}

public class FactureElectronique : Entity
{
    public int DocumentId { get; set; }
    public Document? Document { get; set; }
    public StatutEfacture Statut { get; set; } = StatutEfacture.Genere;
    public string Xml { get; set; } = "";
    public string? XmlSigne { get; set; }
    public string? Empreinte { get; set; }
    public string? ReferenceTtn { get; set; }
    /// <summary>Identifiant de dépôt renvoyé par TTN à l'envoi (sert à la consultation).</summary>
    public string? NumeroDepot { get; set; }
    /// <summary>XML retourné par TTN (signé TTN, avec référence).</summary>
    public string? XmlTtn { get; set; }
    /// <summary>Cachet électronique visible (QR code) renvoyé par TTN : texte ou image base64.</summary>
    public string? QrContenu { get; set; }
    public string? Signataire { get; set; }
    /// <summary>Message de retour du dépôt saveEfact.</summary>
    public string? TtnRetour { get; set; }
    /// <summary>Date de la référence TTN (ddMMyyHHmm).</summary>
    public string? TtnDate { get; set; }
    public DateTime? ValideLe { get; set; }
    public string? DerniereReponse { get; set; }
    public int NbConsultations { get; set; }
    public DateTime? DerniereConsultation { get; set; }
    public string? Message { get; set; }
    public DateTime GenereLe { get; set; } = DateTime.UtcNow;
    public DateTime? EnvoyeLe { get; set; }
    public DateTime? SigneLe { get; set; }
    /// <summary>Plateforme : « TTN » (El Fatoora, Tunisie) ou « JoFotara » (Jordanie).</summary>
    public string Plateforme { get; set; } = "TTN";
    /// <summary>JoFotara : UUID du document (clé avec le numéro), conservé pour tout renvoi.</summary>
    public string? Uuid { get; set; }
    /// <summary>JoFotara : compteur de facture (ICV).</summary>
    public int? Icv { get; set; }
}
