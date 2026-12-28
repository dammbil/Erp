namespace Erp.Core.Domain;

public enum TypeIdentifiant { MatriculeFiscal, Cin, Passeport, CarteSejour, Autre }

public class Tier : Entity
{
    public string Code { get; set; } = "";
    public bool EstClient { get; set; } = true;
    public bool EstFournisseur { get; set; }
    public bool EstProspect { get; set; }
    /// <summary>
    /// Comptabilité : compte collectif propre au tiers (ex. 4111 clients étrangers, 4011 fournisseurs d'immobilisations, ou un compte
    /// individuel 4110012) ; à défaut, le compte Clients / Fournisseurs des paramètres. Le compte auxiliaire identifie le tiers dans
    /// le grand livre et la balance auxiliaires (par défaut : son code).
    /// </summary>
    public string? CompteClient { get; set; }
    public string? CompteFournisseur { get; set; }
    public string? CompteAuxiliaire { get; set; }

    public int? FormeJuridiqueId { get; set; }
    public FormeJuridique? FormeJuridique { get; set; }
    /// <summary>Personne physique ou société (personne morale) ; vide pour les fiches antérieures (déduit à l'affichage).</summary>
    public TypePersonne? TypePersonne { get; set; }
    public string RaisonSociale { get; set; } = "";
    public string? Prenom { get; set; }
    public string? NomCommercial { get; set; }

    public TypeIdentifiant TypeIdentifiant { get; set; } = TypeIdentifiant.MatriculeFiscal;
    public string? MatriculeFiscal { get; set; }
    public string? Identifiant { get; set; }
    public string? RegistreCommerce { get; set; }

    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? CodePostal { get; set; }
    public string? Gouvernorat { get; set; }
    public string Pays { get; set; } = "JO";
    public string? Telephone { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }

    public int? RegimeFiscalId { get; set; }
    public RegimeFiscal? RegimeFiscal { get; set; }
    public bool SoumisTimbre { get; set; } = true;
    /// <summary>Fournisseur : ses factures comportent le timbre fiscal (valeur par défaut des factures fournisseurs).</summary>
    public bool TimbreAchat { get; set; } = true;
    /// <summary>Client destinataire de factures électroniques El Fatoora.</summary>
    public bool FactureElectronique { get; set; } = true;
    /// <summary>Le client pratique une retenue à la source sur nos factures.</summary>
    public bool SoumisRetenue { get; set; }
    public int? TauxRetenueId { get; set; }
    public TauxRetenue? TauxRetenue { get; set; }
    /// <summary>Fournisseur : retenue à la source que NOUS opérons lors de ses paiements (null = aucune).</summary>
    public int? TauxRetenueAchatId { get; set; }
    public TauxRetenue? TauxRetenueAchat { get; set; }
    public decimal RemisePct { get; set; }
    public int? ModePaiementId { get; set; }
    public ModePaiement? ModePaiement { get; set; }
    public int? ConditionPaiementId { get; set; }
    public ConditionPaiement? ConditionPaiement { get; set; }
    /// <summary>0 = pas de plafond.</summary>
    public decimal PlafondEncours { get; set; }
    public bool Bloque { get; set; }
    public bool Actif { get; set; } = true;
    public string? Notes { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;

    public List<Contact> Contacts { get; set; } = new();
    public List<CompteBancaire> Comptes { get; set; } = new();

    public string NomComplet => $"{RaisonSociale} {Prenom}".Trim();
    public string? IdentifiantFiscal => TypeIdentifiant == TypeIdentifiant.MatriculeFiscal ? MatriculeFiscal : Identifiant;
    public bool ExonereTva => RegimeFiscal?.ExonereTva == true;
    public bool AppliqueTimbre => SoumisTimbre && RegimeFiscal?.ExonereTimbre != true;
    public string AdresseComplete => string.Join(", ", new[] { Adresse, $"{CodePostal} {Ville}".Trim(), Gouvernorat }
        .Where(s => !string.IsNullOrWhiteSpace(s)));
}

public class Contact : Entity
{
    public int TierId { get; set; }
    public string? Civilite { get; set; }
    public string Nom { get; set; } = "";
    public string? Fonction { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public bool Principal { get; set; }
}

public class CompteBancaire : Entity
{
    public int TierId { get; set; }
    public int? BanqueId { get; set; }
    public Banque? Banque { get; set; }
    public string? Agence { get; set; }
    public string Rib { get; set; } = "";
    public string? Iban { get; set; }
    public string? Titulaire { get; set; }
    public bool Principal { get; set; } = true;
}

public enum TypeArticle { Article, Prestation }

/// <summary>Circuits où l'article peut être utilisé.</summary>
public enum UsageArticle { AchatVente, Vente, Achat }

public class Article : Entity
{
    public string Code { get; set; } = "";
    public string Designation { get; set; } = "";
    public TypeArticle Type { get; set; } = TypeArticle.Article;
    public string? CodeBarre { get; set; }
    public string? ReferenceFournisseur { get; set; }
    public string? Marque { get; set; }
    public int? FamilleId { get; set; }
    public Famille? Famille { get; set; }
    /// <summary>Comptabilité : compte de produit (ventes) et de charge (achats) propres à l'article ; à défaut, ceux de la famille.</summary>
    public string? CompteVente { get; set; }
    public string? CompteAchat { get; set; }
    public int? UniteId { get; set; }
    public Unite? Unite { get; set; }
    public int TauxTvaId { get; set; }
    public TauxTva? TauxTva { get; set; }
    public string? Description { get; set; }
    public bool Actif { get; set; } = true;

    // --- Variantes : un article « modèle » porte les attributs, chaque variante est un article à part entière.
    public bool EstModele { get; set; }
    public int? ModeleId { get; set; }
    public Article? Modele { get; set; }
    public List<ArticleAttribut> Attributs { get; set; } = new();
    public List<ArticleVarianteValeur> ValeursVariante { get; set; } = new();

    // --- Stock et traçabilité
    public bool GereStock { get; set; } = true;
    public TypeSuivi Suivi { get; set; } = TypeSuivi.Aucun;
    public bool GereExpiration { get; set; }
    public int DelaiAlerteExpirationJours { get; set; } = 30;
    public decimal StockMin { get; set; }
    public decimal StockMax { get; set; }

    // --- Coûts et prix
    public ModeValorisation Valorisation { get; set; } = ModeValorisation.Cmup;
    public ModePrixVente ModePrix { get; set; } = ModePrixVente.Fixe;
    public decimal PrixVenteHt { get; set; }
    /// <summary>Usage : acheté et vendu (défaut), vendu seulement (pas dans les achats) ou acheté seulement (pas dans les ventes, le POS ni la restauration).</summary>
    public UsageArticle Usage { get; set; } = UsageArticle.AchatVente;
    public bool Vendable => Usage != UsageArticle.Achat;
    public bool Achetable => Usage != UsageArticle.Vente;
    /// <summary>Image de l'article (data URL PNG, JPEG ou WebP, réduite à l'envoi) ; une variante sans image affiche celle de son modèle.</summary>
    public string? Image { get; set; }
    // Location
    public bool Louable { get; set; }
    public UniteLocation UniteLocation { get; set; } = UniteLocation.Jour;
    public decimal PrixLocationJour { get; set; }
    public decimal PrixLocationSemaine { get; set; }
    public decimal PrixLocationMois { get; set; }
    /// <summary>Caution (dépôt de garantie) par unité louée.</summary>
    public decimal CautionLocation { get; set; }
    /// <summary>Prix d'achat standard (référence / mode « Standard »).</summary>
    public decimal PrixAchatHt { get; set; }
    /// <summary>Coût moyen unitaire pondéré, recalculé à chaque entrée.</summary>
    public decimal CoutMoyen { get; set; }
    public decimal DernierPrixAchat { get; set; }
    /// <summary>Taux de marge sur coût (%), utilisé par les modes « marge » et « par lot ».</summary>
    public decimal TauxMarge { get; set; }
    public decimal PrixVenteMinHt { get; set; }

    // --- Approvisionnement
    public int? FournisseurPrincipalId { get; set; }
    public Tier? FournisseurPrincipal { get; set; }
    public int DelaiApproJours { get; set; }
    public decimal QuantiteMinCommande { get; set; }
    public decimal MultipleCommande { get; set; }

    public bool Stockable => GereStock && Type == TypeArticle.Article && !EstModele;
}

/// <summary>Prix / remise spécifique d'un article ou d'une prestation pour un tiers.</summary>
public class PrixTier : Entity
{
    public int TierId { get; set; }
    public Tier? Tier { get; set; }
    public int ArticleId { get; set; }
    public Article? Article { get; set; }
    /// <summary>Null = prix catalogue.</summary>
    public decimal? PrixHt { get; set; }
    public decimal RemisePct { get; set; }
    public DateOnly? DateDebut { get; set; }
    public DateOnly? DateFin { get; set; }

    public bool EstActif(DateOnly d) => (DateDebut == null || DateDebut <= d) && (DateFin == null || DateFin >= d);
}
