namespace Erp.Core.Domain;

public abstract class Entity
{
    public int Id { get; set; }
}

public enum TypePersonne { Physique, Morale }
public enum ModeEfacture { Manuel, Api }
public enum ModeSignatureEfacture { CachetP12, CommandeExterne, ImportManuel }
public enum BaseRetenue { TTC, HT, TVA }
public enum CibleRemise { Tous, Tier, Famille, Article }

/// <summary>Société émettrice (ligne unique Id = 1).</summary>
public class Societe : Entity
{
    public string RaisonSociale { get; set; } = "Ma Société";
    public string? FormeJuridique { get; set; }
    public string? MatriculeFiscal { get; set; }
    public string? RegistreCommerce { get; set; }
    public string? Capital { get; set; }
    public string? Adresse { get; set; }
    public string? Ville { get; set; }
    public string? CodePostal { get; set; }
    public string Pays { get; set; } = "TN";
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public string? SiteWeb { get; set; }
    public string? Banque { get; set; }
    public string? Rib { get; set; }
    public string? Iban { get; set; }
    public string? LogoBase64 { get; set; }
    public string? PiedDePage { get; set; }
    public string Devise { get; set; } = "TND";
}

/// <summary>Paramètres généraux (ligne unique Id = 1).</summary>
public class Parametres : Entity
{
    // Timbre fiscal
    public bool TimbreActif { get; set; } = true;
    public decimal TimbreMontant { get; set; } = 1.000m;
    public bool TimbreSurAvoir { get; set; }
    // Remises
    public decimal RemiseMaxLigne { get; set; } = 100;
    public decimal RemiseMaxGlobale { get; set; } = 100;
    public bool AppliquerReglesRemise { get; set; } = true;
    // Tiers
    public bool VerifierCleRib { get; set; } = true;
    public bool BloquerDepassementEncours { get; set; }
    // Factures
    public int EcheanceDefautJours { get; set; } = 30;
    public string? MentionsFacture { get; set; }
    // Traites
    public string TraiteLieuCreation { get; set; } = "Tunis";
    public bool TraiteImprimerCadre { get; set; } = true;
    public decimal TraiteDecalageXmm { get; set; }
    public decimal TraiteDecalageYmm { get; set; }
    // Facture électronique (TEIF / El Fatoora - TTN)
    public bool EfactureActive { get; set; }
    public string EfactureVersionTeif { get; set; } = "1.8.8";
    public string? EfactureIdentifiantTtn { get; set; }
    public ModeEfacture EfactureMode { get; set; } = ModeEfacture.Manuel;
    public bool EfactureProduction { get; set; }
    public string? EfactureUrlTest { get; set; }
    public string? EfactureUrlProduction { get; set; }
    public string? EfactureLogin { get; set; }
    public string? EfactureMotDePasse { get; set; }
    public string EfactureSoapNamespace { get; set; } = "";
    public string EfactureOperationEnvoi { get; set; } = "saveEfact";
    public string EfactureOperationConsultation { get; set; } = "consultEfact";
    public ModeSignatureEfacture EfactureSignature { get; set; } = ModeSignatureEfacture.CachetP12;
    /// <summary>Chemin du cachet PKCS#12 sur le serveur (ex. /app/teif/cachet.p12).</summary>
    public string? EfactureP12Chemin { get; set; }
    public string? EfactureP12MotDePasse { get; set; }
    public string EfacturePolitiqueId { get; set; } = "urn:2.16.788.1.2.1";
    public string? EfacturePolitiqueHash { get; set; }
    public string EfacturePolitiqueHashAlgo { get; set; } = "http://www.w3.org/2001/04/xmlenc#sha256";
    /// <summary>À la validation d'une facture : générer, signer et (mode API) envoyer automatiquement.</summary>
    public bool EfactureAutomatique { get; set; }
    public int EfactureIntervalleConsultationMin { get; set; } = 15;
    // Certificats de retenue à la source - plateforme TEJ
    public bool TejActif { get; set; }
    /// <summary>Catégorie du déclarant dans le fichier TEJ (PM personne morale, PP personne physique).</summary>
    public string TejCategorieContribuable { get; set; } = "PM";
    public string TejVersionSchema { get; set; } = "1.0";
    // Stock
    public bool StockAutoriserNegatif { get; set; }
    public bool FactureMouvementeStock { get; set; } = true;
    public bool AvoirReintegreStock { get; set; } = true;
    public int AlerteExpirationJours { get; set; } = 30;
    /// <summary>Propose le lot dont la date d'expiration est la plus proche (FEFO), sinon le plus ancien (FIFO).</summary>
    public bool SortieFefo { get; set; } = true;
}

public class Sequence : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string Prefixe { get; set; } = "";
    /// <summary>Jetons : {P} préfixe, {AAAA} année, {AA} année courte, {MM} mois, {N:5} numéro sur 5 chiffres.</summary>
    public string Format { get; set; } = "{P}{AAAA}-{N:5}";
    public int ProchainNumero { get; set; } = 1;
    public bool RazAnnuelle { get; set; } = true;
    public int AnneeCourante { get; set; }

    public string Formater(int numero, DateOnly date)
    {
        var s = Format.Replace("{P}", Prefixe)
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
    public string Reserver(DateOnly date)
    {
        if (RazAnnuelle && AnneeCourante != date.Year)
        {
            AnneeCourante = date.Year;
            ProchainNumero = 1;
        }
        var n = ProchainNumero++;
        return Formater(n, date);
    }
}

public class TauxTva : Entity
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal Taux { get; set; }
    public bool ParDefaut { get; set; }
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
    /// <summary>Code moyen de paiement TEIF (ex. I-114…), à vérifier dans le guide TTN.</summary>
    public string? CodeTeif { get; set; }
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
    /// <summary>Code banque = 2 premiers chiffres du RIB.</summary>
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
    public bool Actif { get; set; } = true;
}
