using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>
/// Génération du XML TEIF (Tunisian Electronic Invoice Format) pour la plateforme El Fatoora (TTN).
/// IMPORTANT : les codes ci-dessous suivent la structure publiée par TTN ; ils doivent être vérifiés
/// avec le guide technique et le XSD officiels de la version utilisée avant la mise en production
/// (déposer le XSD et utiliser <see cref="Valider"/>).
/// </summary>
public static class TeifBuilder
{
    public static class Codes
    {
        public const string IdentifiantMf = "I-01";
        public const string IdentifiantCin = "I-02";
        public const string IdentifiantSejour = "I-03";
        public const string IdentifiantAutre = "I-04";
        public const string TypeFacture = "I-11";
        public const string TypeAvoir = "I-12";
        public const string DateFacture = "I-31";
        public const string DateEcheance = "I-32";
        public const string PartenaireVendeur = "I-62";
        public const string PartenaireAcheteur = "I-64";
        public const string ReferenceRegistreCommerce = "I-815";
        public const string ReferenceFactureOrigine = "I-88";
        public const string TaxeTimbre = "I-1601";
        public const string TaxeTva = "I-1602";
        public const string MoaPrixUnitaire = "I-183";
        public const string MoaTotalHtLigne = "I-171";
        public const string MoaTotalHt = "I-176";
        public const string MoaBaseTaxe = "I-177";
        public const string MoaMontantTaxe = "I-178";
        public const string MoaTotalTaxes = "I-181";
        public const string MoaTotalTtc = "I-180";
        public const string MoaRemise = "I-173";
        public const string PaiementFii = "I-141";
    }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string M(decimal v) => Montant.A3(v).ToString("0.000", Inv);
    static string Q(decimal v) => v.ToString("0.###", Inv);
    static string Dt(DateOnly d) => d.ToString("ddMMyy", Inv);

    static string TypeId(Tier t) => t.TypeIdentifiant switch
    {
        TypeIdentifiant.MatriculeFiscal => Codes.IdentifiantMf,
        TypeIdentifiant.Cin => Codes.IdentifiantCin,
        TypeIdentifiant.CarteSejour => Codes.IdentifiantSejour,
        _ => Codes.IdentifiantAutre
    };

    static XElement Moa(string code, decimal montant, string devise, string? description = null)
    {
        var moa = new XElement("Moa", new XAttribute("amountTypeCode", code), new XAttribute("currencyCodeList", "ISO_4217"),
            new XElement("Amount", new XAttribute("currencyIdentifier", devise), M(montant)));
        if (description != null) moa.Add(new XElement("AmountDescription", new XAttribute("lang", "fr"), description));
        return moa;
    }

    static XElement Partenaire(string fonction, string idType, string id, string nom, string? adresse, string? ville,
        string? cp, string pays, string? rc)
    {
        var nad = new XElement("Nad",
            new XElement("PartnerIdentifier", new XAttribute("type", idType), id),
            new XElement("PartnerName", new XAttribute("nameType", "Qualification"), nom),
            new XElement("PartnerAdresses", new XAttribute("lang", "fr"),
                new XElement("AdressDescription", adresse ?? ""),
                new XElement("Street", adresse ?? ""),
                new XElement("CityName", ville ?? ""),
                new XElement("PostalCode", cp ?? ""),
                new XElement("Country", new XAttribute("codeList", "ISO_3166-1"), pays)));
        var pd = new XElement("PartnerDetails", new XAttribute("functionCode", fonction), nad);
        if (!string.IsNullOrWhiteSpace(rc))
            pd.Add(new XElement("RffSection", new XElement("Reference", new XAttribute("refID", Codes.ReferenceRegistreCommerce), rc)));
        return pd;
    }

    public static XDocument Generer(Document doc, Societe soc, Parametres p)
    {
        if (doc.Tier == null) throw new InvalidOperationException("Le tiers du document doit être chargé.");
        if (doc.Type == TypeDocument.Devis) throw new InvalidOperationException("Un devis ne peut pas être une facture électronique.");
        var t = doc.Tier;
        var devise = soc.Devise;
        var mfSoc = Validateurs.MatriculeCompact(soc.MatriculeFiscal);
        var idClient = t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal
            ? Validateurs.MatriculeCompact(t.MatriculeFiscal) : (t.Identifiant ?? "");

        var dtm = new XElement("Dtm", new XElement("DateText", new XAttribute("format", "ddMMyy"),
            new XAttribute("functionCode", Codes.DateFacture), Dt(doc.Date)));
        if (doc.DateEcheance.HasValue)
            dtm.Add(new XElement("DateText", new XAttribute("format", "ddMMyy"),
                new XAttribute("functionCode", Codes.DateEcheance), Dt(doc.DateEcheance.Value)));

        var body = new XElement("InvoiceBody",
            new XElement("Bgm",
                new XElement("DocumentIdentifier", doc.Numero ?? doc.Reference),
                new XElement("DocumentType", new XAttribute("code", doc.Type == TypeDocument.Avoir ? Codes.TypeAvoir : Codes.TypeFacture),
                    doc.Type == TypeDocument.Avoir ? "Facture d'avoir" : "Facture")),
            dtm,
            new XElement("PartnerSection",
                Partenaire(Codes.PartenaireVendeur, Codes.IdentifiantMf, mfSoc, soc.RaisonSociale, soc.Adresse, soc.Ville,
                    soc.CodePostal, soc.Pays, soc.RegistreCommerce),
                Partenaire(Codes.PartenaireAcheteur, TypeId(t), idClient, doc.ClientNom ?? t.NomComplet, t.Adresse, t.Ville,
                    t.CodePostal, t.Pays, t.RegistreCommerce)));

        if (doc.Type == TypeDocument.Avoir && doc.DocumentOrigine?.Numero != null)
            body.Add(new XElement("RffSection", new XElement("Reference",
                new XAttribute("refID", Codes.ReferenceFactureOrigine), doc.DocumentOrigine.Numero)));

        if (!string.IsNullOrWhiteSpace(soc.Rib))
            body.Add(new XElement("PytSection", new XElement("PytSectionDetails",
                new XElement("PytFii", new XAttribute("functionCode", Codes.PaiementFii),
                    new XElement("AccountHolder", new XElement("AccountNumber", soc.Rib), new XElement("OwnerIdentifier", soc.RaisonSociale)),
                    new XElement("InstitutionIdentification", new XAttribute("nameCode", soc.Rib.Length >= 2 ? soc.Rib[..2] : ""),
                        new XElement("BranchIdentifier", soc.Rib.Length >= 5 ? soc.Rib[2..5] : ""),
                        new XElement("InstitutionName", soc.Banque ?? ""))))));

        var lin = new XElement("LinSection");
        foreach (var l in doc.Lignes.OrderBy(x => x.Ordre))
        {
            var moa = new XElement("LinMoa",
                new XElement("MoaDetails", Moa(Codes.MoaPrixUnitaire, l.PrixUnitaireHt, devise)),
                new XElement("MoaDetails", Moa(Codes.MoaTotalHtLigne, l.MontantHt, devise)));
            var e = new XElement("Lin",
                new XElement("ItemIdentifier", l.Ordre),
                new XElement("LinImd", new XAttribute("lang", "fr"),
                    new XElement("ItemCode", l.CodeArticle ?? l.Ordre.ToString()),
                    new XElement("ItemDescription", l.Designation)),
                new XElement("LinQty", new XElement("Quantity", new XAttribute("measurementUnit", l.Unite ?? "UNIT"), Q(l.Quantite))),
                new XElement("LinTax",
                    new XElement("TaxTypeName", new XAttribute("code", Codes.TaxeTva), "TVA"),
                    new XElement("TaxDetails", new XElement("TaxRate", Q(l.TauxTvaValeur)))));
            if (l.MontantRemise > 0)
                e.Add(new XElement("LinAllowance", new XElement("Alc", new XElement("AllowanceIdentifier", "Remise"),
                    new XElement("SpecialServices", Q(l.RemisePct))), Moa(Codes.MoaRemise, l.MontantRemise, devise)));
            e.Add(moa);
            lin.Add(e);
        }
        body.Add(lin);

        body.Add(new XElement("InvoiceMoa",
            new XElement("AmountDetails", Moa(Codes.MoaTotalHt, doc.TotalHt, devise)),
            new XElement("AmountDetails", Moa(Codes.MoaTotalTaxes, doc.TotalTva + doc.MontantTimbre, devise)),
            new XElement("AmountDetails", Moa(Codes.MoaTotalTtc, doc.TotalTtc, devise, MontantEnLettres.Convertir(doc.TotalTtc))),
            doc.TotalRemiseGlobale > 0 ? new XElement("AmountDetails", Moa(Codes.MoaRemise, doc.TotalRemiseGlobale, devise)) : null));

        var taxes = new XElement("InvoiceTax");
        if (doc.MontantTimbre > 0)
            taxes.Add(new XElement("InvoiceTaxDetails",
                new XElement("Tax", new XElement("TaxTypeName", new XAttribute("code", Codes.TaxeTimbre), "droit de timbre"),
                    new XElement("TaxDetails", new XElement("TaxRate", "0"))),
                new XElement("AmountDetails", Moa(Codes.MoaMontantTaxe, doc.MontantTimbre, devise))));
        foreach (var r in CalculDocument.RecapTva(doc))
            taxes.Add(new XElement("InvoiceTaxDetails",
                new XElement("Tax", new XElement("TaxTypeName", new XAttribute("code", Codes.TaxeTva), "TVA"),
                    new XElement("TaxDetails", new XElement("TaxRate", Q(r.Taux)))),
                new XElement("AmountDetails", Moa(Codes.MoaBaseTaxe, r.Base, devise)),
                new XElement("AmountDetails", Moa(Codes.MoaMontantTaxe, r.Montant, devise))));
        body.Add(taxes);

        var root = new XElement("TEIF",
            new XAttribute("controlingAgency", "TTN"),
            new XAttribute("version", p.EfactureVersionTeif),
            new XElement("InvoiceHeader",
                new XElement("MessageSenderIdentifier", new XAttribute("type", Codes.IdentifiantMf), mfSoc),
                new XElement("MessageRecieverIdentifier", new XAttribute("type", TypeId(t)), idClient)),
            body);
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    public static string VersTexte(XDocument x)
    {
        var sb = new StringBuilder();
        using var w = XmlWriter.Create(new Utf8StringWriter(sb), new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 });
        x.Save(w);
        w.Flush();
        return sb.ToString();
    }

    public static string Empreinte(string xml) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));

    /// <summary>Valide le XML contre le XSD officiel. Retourne la liste des erreurs (vide = valide).</summary>
    public static List<string> Valider(string xml, string cheminXsd)
    {
        var erreurs = new List<string>();
        var schemas = new XmlSchemaSet();
        schemas.Add(null, cheminXsd);
        var doc = XDocument.Parse(xml);
        doc.Validate(schemas, (_, e) => erreurs.Add($"{e.Severity}: {e.Message}"));
        return erreurs;
    }

    sealed class Utf8StringWriter(StringBuilder sb) : StringWriter(sb)
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
