namespace Erp.Core.Domain;

public enum StatutFactureAchat { Brouillon, Validee, PayeePartiel, Payee, Annulee }

/// <summary>Facture (ou avoir) reçue d'un fournisseur.</summary>
public class FactureAchat : Entity
{
    public bool EstAvoir { get; set; }
    /// <summary>Numéro interne d'enregistrement (attribué à la validation).</summary>
    public string? Numero { get; set; }
    /// <summary>Numéro porté par la facture du fournisseur.</summary>
    public string NumeroFournisseur { get; set; } = "";
    public StatutFactureAchat Statut { get; set; } = StatutFactureAchat.Brouillon;
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly DateReception { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateEcheance { get; set; }
    public int? ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    public int? FactureOrigineId { get; set; }
    public FactureAchat? FactureOrigine { get; set; }
    public decimal RemiseGlobalePct { get; set; }
    public decimal MontantTimbre { get; set; }
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalTtc { get; set; }
    /// <summary>Montant brut (TTC) déjà soldé : paiements nets + retenues + avoirs imputés.</summary>
    public decimal MontantRegle { get; set; }
    /// <summary>Retenues à la source déjà opérées sur cette facture.</summary>
    public decimal MontantRetenu { get; set; }
    /// <summary>Si vrai, l'écart entre prix facturé et coût de réception corrige le coût moyen du stock.</summary>
    public bool AjusterCouts { get; set; } = true;
    public string? Notes { get; set; }
    public string? CreePar { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public List<LigneFactureAchat> Lignes { get; set; } = new();
    public List<EcheanceAchat> Echeances { get; set; } = new();
    /// <summary>Générée par une charge récurrente.</summary>
    public int? ModeleChargeId { get; set; }

    public decimal ResteAPayer => TotalTtc - MontantRegle;
    public bool EstComptable => Statut is StatutFactureAchat.Validee or StatutFactureAchat.PayeePartiel or StatutFactureAchat.Payee;
}

public class LigneFactureAchat : Entity
{
    public int FactureAchatId { get; set; }
    public int Ordre { get; set; }
    public int? ArticleId { get; set; }
    public Article? Article { get; set; }
    public int? LigneReceptionId { get; set; }
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; } = 1;
    public decimal PrixUnitaireHt { get; set; }
    public decimal RemisePct { get; set; }
    public decimal TauxTvaValeur { get; set; }
    /// <summary>Coût unitaire retenu à la réception (pour l'écart de prix).</summary>
    public decimal CoutReception { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    /// <summary>Catégorie de charge (frais généraux) : loyer, électricité, télécom…</summary>
    public int? CategorieChargeId { get; set; }
    public CategorieCharge? CategorieCharge { get; set; }
}

/// <summary>Catégorie de charges / frais généraux (factures fournisseurs sans stock).</summary>
public class CategorieCharge : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public int? TauxTvaId { get; set; }
    /// <summary>Compte comptable (classe 6) pour un export ultérieur.</summary>
    public string? CompteComptable { get; set; }
    public bool Actif { get; set; } = true;
}

/// <summary>Échéance de paiement d'une facture fournisseur (une facture peut se payer en plusieurs fois).</summary>
public class EcheanceAchat : Entity
{
    public int FactureAchatId { get; set; }
    public int Ordre { get; set; }
    public DateOnly Date { get; set; }
    public decimal Montant { get; set; }
}

public enum PeriodiciteCharge { Mensuelle, Bimestrielle, Trimestrielle, Semestrielle, Annuelle }

/// <summary>Charge récurrente : modèle qui génère chaque période un brouillon de facture fournisseur (loyer, abonnement, électricité…).</summary>
public class ModeleCharge : Entity
{
    public string Libelle { get; set; } = "";
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public PeriodiciteCharge Periodicite { get; set; } = PeriodiciteCharge.Mensuelle;
    /// <summary>Date de la prochaine facture à générer.</summary>
    public DateOnly ProchaineDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? DateFin { get; set; }
    /// <summary>Jours entre la date de facture et l'échéance (vide = condition de paiement du fournisseur).</summary>
    public int? DelaiPaiementJours { get; set; }
    public int? ModePaiementId { get; set; }
    public bool AppliquerTimbre { get; set; } = true;
    /// <summary>Montant variable (électricité, eau) : le brouillon est à compléter ; sinon il reprend les montants du modèle.</summary>
    public bool MontantVariable { get; set; }
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
    public DateTime? DerniereGeneration { get; set; }
    public List<LigneModeleCharge> Lignes { get; set; } = new();

    public DateOnly Suivante(DateOnly d) => Periodicite switch
    {
        PeriodiciteCharge.Bimestrielle => d.AddMonths(2),
        PeriodiciteCharge.Trimestrielle => d.AddMonths(3),
        PeriodiciteCharge.Semestrielle => d.AddMonths(6),
        PeriodiciteCharge.Annuelle => d.AddYears(1),
        _ => d.AddMonths(1),
    };
}

public class LigneModeleCharge : Entity
{
    public int ModeleChargeId { get; set; }
    public int Ordre { get; set; }
    public string Designation { get; set; } = "";
    public decimal Quantite { get; set; } = 1;
    public decimal PrixUnitaireHt { get; set; }
    public int? TauxTvaId { get; set; }
    public int? CategorieChargeId { get; set; }
}

/// <summary>Pièce jointe (scan de facture, contrat…) rattachée à un document de l'ERP.</summary>
public class PieceJointe : Entity
{
    /// <summary>Type de document : FactureAchat, Document, Tier…</summary>
    public string Entite { get; set; } = "";
    public int EntiteId { get; set; }
    public string NomFichier { get; set; } = "";
    public string TypeMime { get; set; } = "application/octet-stream";
    public long Taille { get; set; }
    public byte[] Contenu { get; set; } = [];
    public DateTime AjouteLe { get; set; } = DateTime.UtcNow;
    public string? AjoutePar { get; set; }
}

/// <summary>Paiement d'un fournisseur ; la retenue à la source opérée donne lieu à un certificat.</summary>
public class PaiementFournisseur : Entity
{
    public string Numero { get; set; } = "";
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    /// <summary>Montant brut soldé (TTC des factures réglées).</summary>
    public decimal MontantBrut { get; set; }
    public decimal MontantRetenue { get; set; }
    /// <summary>Montant effectivement versé = brut − retenue.</summary>
    public decimal MontantNet { get; set; }
    public string? Reference { get; set; }
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    /// <summary>Compte bancaire de la société débité (chèque, virement, traite).</summary>
    public int? CompteBanqueId { get; set; }
    public CompteBanque? CompteBanque { get; set; }
    public DateOnly? DateEcheance { get; set; }
    public string? Notes { get; set; }
    public string? CreePar { get; set; }
    public int? CertificatId { get; set; }
    public List<ImputationAchat> Imputations { get; set; } = new();
}

public class ImputationAchat : Entity
{
    public int? PaiementId { get; set; }
    /// <summary>Avoir fournisseur compensé sur la facture.</summary>
    public int? AvoirId { get; set; }
    public FactureAchat? Avoir { get; set; }
    public int FactureId { get; set; }
    public FactureAchat? Facture { get; set; }
    public decimal MontantBrut { get; set; }
    public decimal MontantRetenue { get; set; }
    public int? TauxRetenueId { get; set; }
    public decimal TauxRetenueValeur { get; set; }
    public decimal BaseRetenue { get; set; }
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
}

/// <summary>Certificat de retenue d'impôt à la source délivré au fournisseur.</summary>
public class CertificatRetenue : Entity
{
    public string Numero { get; set; } = "";
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public int FournisseurId { get; set; }
    public Tier? Fournisseur { get; set; }
    public int PaiementId { get; set; }
    // Instantané du bénéficiaire (valeur légale)
    public string BeneficiaireNom { get; set; } = "";
    public string? BeneficiaireIdentifiant { get; set; }
    public string? BeneficiaireAdresse { get; set; }
    public decimal MontantBrut { get; set; }
    public decimal MontantRetenue { get; set; }
    public decimal MontantNet { get; set; }
    public bool Annule { get; set; }
    // Plateforme TEJ
    public StatutTej TejStatut { get; set; } = StatutTej.NonDeclare;
    public int? TejDepotId { get; set; }
    public string? TejReference { get; set; }
    public string? TejMessage { get; set; }
    public List<LigneCertificat> Lignes { get; set; } = new();
}

public enum StatutTej { NonDeclare, Exporte, Accepte, Rejete }
public enum StatutDepotTej { Genere, Depose, Accepte, Rejete }

/// <summary>Fichier XML déposé sur TEJ (un par mois, ou dépôt rectificatif).</summary>
public class DepotTej : Entity
{
    public int Annee { get; set; }
    public int Mois { get; set; }
    /// <summary>0 = dépôt initial, autre = rectificatif (selon le cahier des charges).</summary>
    public int ActeDepot { get; set; }
    public StatutDepotTej Statut { get; set; } = StatutDepotTej.Genere;
    public string Xml { get; set; } = "";
    public int NbCertificats { get; set; }
    public decimal TotalRetenue { get; set; }
    public string? Message { get; set; }
    public string? CreePar { get; set; }
    public DateTime GenereLe { get; set; } = DateTime.UtcNow;
}

public class LigneCertificat : Entity
{
    public int CertificatRetenueId { get; set; }
    public string Nature { get; set; } = "";
    public string? CodeTej { get; set; }
    public int? AnneeFacturation { get; set; }
    public decimal TauxTva { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    /// <summary>TTC de l'opération (= montant brut payé).</summary>
    public decimal MontantTtc { get; set; }
    public string? Factures { get; set; }
    public decimal Taux { get; set; }
    public decimal Base { get; set; }
    public decimal MontantBrut { get; set; }
    public decimal MontantRetenue { get; set; }
}
