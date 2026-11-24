using System.Globalization;
using System.Xml.Linq;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>
/// Fichier XML de dépôt des certificats de retenue à la source sur la plateforme TEJ (cahier des charges CCT-RS).
/// Montants en millimes (entiers), net servi = TTC − retenue, référence de certificat unique par dépôt.
/// IMPORTANT : la structure suit les éléments publiés du cahier des charges (DeclarationsRS, Declarant,
/// ReferenceDeclaration, AjouterCertificats, Certificat, Operation, MontantHT, MontantTTC, MontantRS, MontantNetServi…).
/// Validez systématiquement le fichier avec le XSD officiel (jibaya.tn) déposé dans le dossier teif/ avant le dépôt.
/// </summary>
public static class TejBuilder
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Montant en millimes, sans séparateur décimal (1 234,500 DT → 1234500).</summary>
    public static string Millimes(decimal v) => ((long)Math.Round(v * 1000, MidpointRounding.AwayFromZero)).ToString(Inv);
    static string Taux(decimal t) => t.ToString("0.##", Inv);

    /// <summary>Identifiant fiscal TEJ : 7 chiffres + lettre clé (forme compacte du matricule).</summary>
    public static string IdentifiantTej(string? mf)
    {
        var c = Validateurs.MatriculeCompact(mf);
        return c.Length >= 8 ? c[..8] : c;
    }

    static XElement Identifiant(string? identifiant, TypeIdentifiant type, string categorie) => type switch
    {
        TypeIdentifiant.MatriculeFiscal => new XElement("MatriculeFiscal",
            new XElement("TypeIdentifiant", "1"), new XElement("Identifiant", IdentifiantTej(identifiant)),
            new XElement("CategorieContribuable", categorie)),
        TypeIdentifiant.Cin => new XElement("CIN", new XElement("TypeIdentifiant", "2"), new XElement("Identifiant", identifiant)),
        TypeIdentifiant.CarteSejour => new XElement("CarteSejour", new XElement("TypeIdentifiant", "3"), new XElement("Identifiant", identifiant)),
        _ => new XElement("Passeport", new XElement("TypeIdentifiant", "4"), new XElement("Identifiant", identifiant))
    };

    public record CertificatTej(CertificatRetenue Certificat, TypeIdentifiant TypeIdentifiant, bool PersonneMorale, DateOnly DatePaiement);

    public static XDocument Generer(Societe soc, Parametres p, int annee, int mois, int acteDepot, IEnumerable<CertificatTej> certificats)
    {
        var liste = certificats.ToList();
        var refs = new HashSet<string>();
        var ajout = new XElement("AjouterCertificats");
        foreach (var (c, typeId, morale, datePaiement) in liste)
        {
            if (!refs.Add(c.Numero)) throw new InvalidOperationException($"Référence de certificat en double : {c.Numero}.");
            var ops = new XElement("ListeOperations");
            foreach (var l in c.Lignes)
            {
                if (string.IsNullOrWhiteSpace(l.CodeTej))
                    throw new InvalidOperationException($"Certificat {c.Numero} : code d'opération TEJ manquant pour « {l.Nature} » (Paramétrage › Retenues).");
                var net = l.MontantTtc - l.MontantRetenue;
                ops.Add(new XElement("Operation", new XAttribute("IdTypeOperation", l.CodeTej),
                    new XElement("AnneeFacturation", l.AnneeFacturation ?? annee),
                    new XElement("CNPC", "0"),
                    new XElement("P_Charge", "0"),
                    new XElement("MontantHT", Millimes(l.MontantHt)),
                    new XElement("TauxRS", Taux(l.Taux)),
                    new XElement("TauxTVA", Taux(l.TauxTva)),
                    new XElement("MontantTVA", Millimes(l.MontantTva)),
                    new XElement("MontantTTC", Millimes(l.MontantTtc)),
                    new XElement("MontantRS", Millimes(l.MontantRetenue)),
                    new XElement("MontantNetServi", Millimes(net))));
            }
            ajout.Add(new XElement("Certificat",
                new XElement("Beneficiaire",
                    new XElement("IdTaxpayer", Identifiant(c.BeneficiaireIdentifiant, typeId, morale ? "PM" : "PP")),
                    new XElement("Resident", "1"),
                    new XElement("NometprenonOuRaisonsociale", c.BeneficiaireNom),
                    new XElement("Adresse", c.BeneficiaireAdresse ?? ""),
                    new XElement("Activite", ""),
                    new XElement("InfosContact", new XElement("AdresseMail", ""), new XElement("NumTel", ""))),
                new XElement("DatePayement", datePaiement.ToString("dd/MM/yyyy", Inv)),
                new XElement("Ref_certif_chez_declarant", c.Numero),
                ops,
                new XElement("TotalPayement",
                    new XElement("TotalMontantHT", Millimes(c.Lignes.Sum(x => x.MontantHt))),
                    new XElement("TotalMontantTVA", Millimes(c.Lignes.Sum(x => x.MontantTva))),
                    new XElement("TotalMontantTTC", Millimes(c.Lignes.Sum(x => x.MontantTtc))),
                    new XElement("TotalMontantRS", Millimes(c.Lignes.Sum(x => x.MontantRetenue))),
                    new XElement("TotalMontantNetServi", Millimes(c.Lignes.Sum(x => x.MontantTtc - x.MontantRetenue))))));
        }

        var root = new XElement("DeclarationsRS", new XAttribute("VersionSchema", p.TejVersionSchema),
            new XElement("Declarant",
                new XElement("TypeIdentifiant", "1"),
                new XElement("Identifiant", IdentifiantTej(soc.MatriculeFiscal)),
                new XElement("CategorieContribuable", p.TejCategorieContribuable)),
            new XElement("ReferenceDeclaration",
                new XElement("ActeDepot", acteDepot),
                new XElement("AnneeDepot", annee),
                new XElement("MoisDepot", mois.ToString("00", Inv))),
            ajout);
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    /// <summary>Contrôles bloquants avant dépôt (en plus du XSD).</summary>
    public static List<string> Controler(Societe soc, IEnumerable<CertificatTej> certificats)
    {
        var err = new List<string>();
        if (!Validateurs.MatriculeFiscalValide(soc.MatriculeFiscal)) err.Add("Matricule fiscal de la société invalide.");
        foreach (var (c, typeId, _, _) in certificats)
        {
            if (string.IsNullOrWhiteSpace(c.BeneficiaireIdentifiant)) err.Add($"{c.Numero} : identifiant du bénéficiaire manquant.");
            else if (typeId == TypeIdentifiant.MatriculeFiscal && !Validateurs.MatriculeFiscalValide(c.BeneficiaireIdentifiant))
                err.Add($"{c.Numero} : matricule fiscal du bénéficiaire invalide ({c.BeneficiaireIdentifiant}).");
            foreach (var l in c.Lignes.Where(l => string.IsNullOrWhiteSpace(l.CodeTej)))
                err.Add($"{c.Numero} : code TEJ manquant pour « {l.Nature} ».");
            if (c.Lignes.Sum(l => l.MontantRetenue) != c.MontantRetenue) err.Add($"{c.Numero} : total des retenues incohérent.");
        }
        return err;
    }
}
