using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Erp.Core.Domain;

namespace Erp.Core.Services;

public record IdentifiantTeif(string Type, string Valeur);

/// <summary>Résultat de la génération : XML (null si erreurs bloquantes), erreurs, avertissements, résumé des montants.</summary>
public record ResultatTeif(string? Xml, List<string> Erreurs, List<string> Avertissements, decimal Ht, decimal Tva, decimal Timbre, decimal Ttc,
    IdentifiantTeif? Client, string Matricule);

/// <summary>Options de génération (paramétrage).</summary>
public record OptionsTeif(bool TransmettreNotes = true, string Version = "1.8.8");

/// <summary>
/// Génération du XML TEIF 1.8.8 (El Fatoora / TTN) d'une facture ou d'un avoir validé.
/// Structure, codes et contrôles alignés sur le module Dolibarr « Facture électronique » v1.0.1 (OxyPro), dont le XML est validé
/// contre le schéma TTN 1.8.8 fourni dans Teif/xsd ; chaque XML produit est contrôlé contre ce schéma avant d'être retourné.
/// </summary>
public static partial class TeifBuilder
{
    public const string Version = "1.8.8";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------------------------------------------------------- formats
    public static string Mt(decimal m) => Montant.A3(m).ToString("0.000", Inv);
    public static string Taux(decimal t)
    {
        var s = Math.Round(t, 3).ToString("0.###", Inv);
        return s.Length > 5 ? s[..5] : s;
    }
    static string Qte(decimal q) { var s = Math.Round(Math.Abs(q), 3).ToString("0.###", Inv); return s == "" ? "0" : s; }
    public static string Date(DateOnly d) => d.ToString("ddMMyy", Inv);
    static string Texte(string? s, int n)
    {
        var t = Regex.Replace((s ?? "").Trim(), @"\s+", " ");
        return t.Length > n ? t[..n] : t;
    }

    [GeneratedRegex(@"^([0-9]{1,7})([A-Z])([A-Z])([A-Z])([0-9]{3})$")] private static partial Regex MfParties();
    [GeneratedRegex(@"^[0-9]{7}[ABCDEFGHJKLMNPQRSTVWXYZ][ABDNP][CMNPE][0-9]{3}$")] private static partial Regex MfTeifRegex();
    [GeneratedRegex(@"^[0-9]{7}[ABCDEFGHJKLMNPQRSTVWXYZ][ABDNP][CMNP]000$")] private static partial Regex MfEmetteurRegex();

    /// <summary>
    /// Matricule fiscal au format TEIF (13 caractères, ex. 0817570VAM000) : accepte 817570/V/A/M/000, tirets, espaces,
    /// identifiant à 6 chiffres (complété d'un zéro) et établissement absent (000). Vide si la saisie n'en est pas un.
    /// </summary>
    public static string MatriculeTeif(string? s)
    {
        if (Validateurs.MatriculeFiscalValide(s)) s = Validateurs.NormaliserMatriculeFiscal(s); // ordre TVA / catégorie rétabli
        var c = Regex.Replace((s ?? "").ToUpperInvariant(), @"[\s/\-\.]", "");
        if (Regex.IsMatch(c, @"^[0-9]{1,7}[A-Z]{3}$")) c += "000";
        var m = MfParties().Match(c);
        if (m.Success) c = m.Groups[1].Value.PadLeft(7, '0') + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value + m.Groups[5].Value;
        return MfTeifRegex().IsMatch(c) ? c : "";
    }

    /// <summary>Contrôle strict du schéma TTN 1.8.8 pour l'émetteur : catégorie C, M, N ou P et établissement 000.</summary>
    public static bool MatriculeEmetteurConforme(string mf) => MfEmetteurRegex().IsMatch(mf);

    /// <summary>Identifiant TEIF du client : I-01 matricule fiscal, I-02 CIN (8 chiffres), I-03 carte de séjour (9 chiffres), I-04 autre.</summary>
    public static IdentifiantTeif? IdentifiantClient(Tier t)
    {
        var saisi = (t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal ? t.MatriculeFiscal : t.Identifiant)?.Trim();
        if (string.IsNullOrWhiteSpace(saisi)) return null;
        var expl = Regex.Match(saisi, @"^(I-0[1-4])\s*[:=]\s*(.+)$", RegexOptions.IgnoreCase);
        if (expl.Success) return new(expl.Groups[1].Value.ToUpperInvariant(), expl.Groups[2].Value.Trim());
        var d = Regex.Replace(saisi, @"\s", "");
        switch (t.TypeIdentifiant)
        {
            case TypeIdentifiant.MatriculeFiscal:
                var mf = MatriculeTeif(saisi);
                return mf != "" ? new("I-01", mf) : null;
            case TypeIdentifiant.Cin:
                return Regex.IsMatch(d, "^[0-9]{8}$") ? new("I-02", d) : null;
            case TypeIdentifiant.CarteSejour:
                return Regex.IsMatch(d, "^[0-9]{9}$") ? new("I-03", d) : null;
            default:
                return new("I-04", Texte(saisi, 35));
        }
    }

    /// <summary>Moyen de paiement TEIF (référentiel I-13) : code TEIF du mode s'il est renseigné, sinon déduit du code.</summary>
    public static string MoyenPaiement(ModePaiement? m)
    {
        if (!string.IsNullOrWhiteSpace(m?.CodeTeif)) return m!.CodeTeif!;
        return (m?.Code ?? "").ToUpperInvariant() switch
        {
            "ESP" or "LIQ" => "I-131", "CHQ" => "I-132", "PRE" or "TIP" => "I-134", "VIR" => "I-135", _ => "I-137"
        };
    }

    /// <summary>Montant en lettres au format TEIF : « MILLE DEUX CENTS DINARS ET CINQ CENTS MILLIMES ».</summary>
    public static string MontantLettresTeif(decimal m)
    {
        m = Montant.A3(Math.Abs(m));
        var dt = (long)Math.Floor(m);
        var mil = (int)Math.Round((m - dt) * 1000);
        if (mil == 1000) { dt++; mil = 0; }
        var t = $"{MontantEnLettres.Nombre(dt)} dinar{(dt > 1 ? "s" : "")} et {MontantEnLettres.Nombre(mil)} millime{(mil > 1 ? "s" : "")}";
        return t.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
    }

    // ---------------------------------------------------------------- éléments
    static XElement Moa(string conteneur, string code, decimal montant, string? lettres = null)
    {
        var moa = new XElement("Moa", new XAttribute("amountTypeCode", code), new XAttribute("currencyCodeList", "ISO_4217"),
            new XElement("Amount", new XAttribute("currencyIdentifier", "TND"), Mt(montant)));
        if (lettres != null) moa.Add(new XElement("AmountDescription", new XAttribute("lang", "fr"), lettres));
        return new XElement(conteneur, moa);
    }

    static XElement Taxe(string nom, string code, string libelle, decimal taux) =>
        new(nom, new XElement("TaxTypeName", new XAttribute("code", code), libelle), new XElement("TaxDetails", new XElement("TaxRate", Taux(taux))));

    static XElement Adresse(string? adresse, string? ville, string? cp, string? pays)
    {
        var a = new XElement("PartnerAdresses", new XAttribute("lang", "fr"), new XElement("AdressDescription", Texte((adresse ?? "").Replace("\n", ", "), 500)));
        if (!string.IsNullOrWhiteSpace(ville)) a.Add(new XElement("CityName", Texte(ville, 35)));
        if (!string.IsNullOrWhiteSpace(cp)) a.Add(new XElement("PostalCode", Texte(cp, 17)));
        a.Add(new XElement("Country", new XAttribute("codeList", "ISO_3166-1"), string.IsNullOrWhiteSpace(pays) ? "TN" : pays));
        return a;
    }

    static XElement? Contact(string code, string nom, string moyen, string? valeur) =>
        string.IsNullOrWhiteSpace(valeur) ? null :
        new XElement("CtaSection",
            new XElement("Contact", new XAttribute("functionCode", "I-94"), new XElement("ContactIdentifier", code), new XElement("ContactName", Texte(nom, 200))),
            new XElement("Communication", new XElement("ComMeansType", moyen), new XElement("ComAdress", Texte(valeur, 500))));

    static XElement Rff(string refId, string valeur) => new("RffSection", new XElement("Reference", new XAttribute("refID", refId), Texte(valeur, 200)));

    // ---------------------------------------------------------------- génération
    /// <summary>
    /// Génère et contrôle le TEIF. Le document, son tiers, ses lignes, son mode et sa condition de paiement et, pour un avoir,
    /// sa facture d'origine doivent être chargés.
    /// </summary>
    public static ResultatTeif Generer(Document doc, Societe soc, OptionsTeif? options = null)
    {
        options ??= new OptionsTeif();
        var err = new List<string>();
        var avert = new List<string>();
        var t = doc.Tier ?? throw new InvalidOperationException("Le tiers du document doit être chargé.");

        if (!doc.EstComptable) err.Add("La facture doit être validée.");
        if (doc.Type is TypeDocument.Devis or TypeDocument.Commande) err.Add("Un devis ou une commande ne peut pas être une facture électronique.");
        var mf = MatriculeTeif(soc.MatriculeFiscal);
        if (mf == "") err.Add("Matricule fiscal de la société absent ou invalide (Paramétrage › Société, format 1234567/X/A/M/000).");
        else if (!MatriculeEmetteurConforme(mf))
            avert.Add($"Le matricule fiscal de la société ({mf}) ne respecte pas le contrôle strict du schéma TTN (catégorie C, M, N ou P et établissement 000) : TTN risque de le refuser.");
        var idClient = IdentifiantClient(t);
        if (idClient == null)
            err.Add("Identifiant du client manquant ou invalide : matricule fiscal pour une entreprise, CIN (8 chiffres) ou carte de séjour (9 chiffres) pour une personne physique, « I-04:identifiant » pour un client étranger.");
        if ((doc.Numero ?? "").Length > 70) err.Add("Numéro de facture trop long (70 caractères au plus).");
        if (soc.Pays != "TN") avert.Add("Le pays de la société n'est pas la Tunisie.");
        var avoir = doc.Type == TypeDocument.Avoir;

        // Lignes : la remise globale est répartie sur les lignes (remise cumulée), de sorte que Σ HT lignes = base taxable
        var lignes = doc.Lignes.OrderBy(l => l.Ordre).ToList();
        if (lignes.Count == 0) err.Add("La facture n'a aucune ligne.");
        var rg = doc.RemiseGlobalePct;
        var nets = lignes.Select(l => Montant.A3(Math.Abs(l.MontantHt) * (1 - rg / 100))).ToList();
        var recap = CalculDocument.RecapTva(doc);
        foreach (var r in recap)
        {
            var idx = lignes.Select((l, i) => (l, i)).Where(x => x.l.TauxTvaValeur == r.Taux).Select(x => x.i).ToList();
            var ecart = Math.Abs(r.Base) - idx.Sum(i => nets[i]);
            if (ecart != 0 && idx.Count > 0) { var max = idx.OrderByDescending(i => nets[i]).First(); nets[max] += ecart; }
        }

        var bgm = new XElement("Bgm", new XElement("DocumentIdentifier", doc.Numero ?? doc.Reference),
            new XElement("DocumentType", new XAttribute("code", avoir ? "I-12" : "I-11"), avoir ? "Facture d'avoir" : "Facture"));
        if (avoir && doc.DocumentOrigine?.Numero != null)
            bgm.Add(new XElement("DocumentReferences", new XElement("DocumentReference",
                new XElement("Reference", new XAttribute("refID", "I-89"), doc.DocumentOrigine.Numero),
                new XElement("ReferenceDate", new XElement("DateText", new XAttribute("functionCode", "I-31"), new XAttribute("format", "ddMMyy"), Date(doc.DocumentOrigine.Date))))));

        var dtm = new XElement("Dtm", new XElement("DateText", new XAttribute("functionCode", "I-31"), new XAttribute("format", "ddMMyy"), Date(doc.Date)));
        if (!avoir && doc.DateEcheance > doc.Date)
            dtm.Add(new XElement("DateText", new XAttribute("functionCode", "I-32"), new XAttribute("format", "ddMMyy"), Date(doc.DateEcheance.Value)));

        var physique = idClient?.Type is "I-02" or "I-03";
        var fournisseur = new XElement("PartnerDetails", new XAttribute("functionCode", "I-62"),
            new XElement("Nad", new XElement("PartnerIdentifier", new XAttribute("type", "I-01"), mf),
                new XElement("PartnerName", new XAttribute("nameType", "Qualification"), Texte(soc.RaisonSociale, 200)),
                Adresse(soc.Adresse, soc.Ville, soc.CodePostal, soc.Pays)),
            string.IsNullOrWhiteSpace(soc.RegistreCommerce) ? null : Rff("I-815", soc.RegistreCommerce!),
            Contact("TEL", soc.RaisonSociale, "I-101", soc.Telephone),
            Contact("MAIL", soc.RaisonSociale, "I-103", soc.Email));
        var client = new XElement("PartnerDetails", new XAttribute("functionCode", "I-64"),
            new XElement("Nad", new XElement("PartnerIdentifier", new XAttribute("type", idClient?.Type ?? "I-01"), idClient?.Valeur ?? ""),
                new XElement("PartnerName", new XAttribute("nameType", physique ? "Physical" : "Qualification"), Texte(doc.ClientNom ?? t.NomComplet, 200)),
                Adresse(t.Adresse, t.Ville, t.CodePostal, t.Pays)),
            string.IsNullOrWhiteSpace(t.Code) ? null : Rff("I-814", t.Code),
            !physique && !string.IsNullOrWhiteSpace(t.RegistreCommerce) ? Rff("I-815", t.RegistreCommerce!) : null);

        // Paiement : conditions, moyen, compte bancaire de la société
        var virement = (doc.ModePaiement?.Code ?? "").ToUpperInvariant() == "VIR";
        var pyt = new XElement("Pyt", new XElement("PaymentTearmsTypeCode", virement ? "I-114" : "I-116"));
        if (doc.ConditionPaiement != null) pyt.Add(new XElement("PaymentTearmsDescription", Texte(doc.ConditionPaiement.Libelle, 500)));
        var psd = new XElement("PytSectionDetails", pyt,
            new XElement("PytPai", new XElement("PaiConditionCode", "I-121"), new XElement("PaiMeansCode", MoyenPaiement(doc.ModePaiement))));
        var rib = Regex.Replace(soc.Rib ?? "", @"\D", "");
        if (rib.Length != 20 && !string.IsNullOrWhiteSpace(soc.Iban)) { var ib = Regex.Replace(soc.Iban, @"\D", ""); rib = ib.Length >= 20 ? ib[^20..] : ib; }
        if (rib.Length == 20)
            psd.Add(new XElement("PytFii", new XAttribute("functionCode", "I-142"),
                new XElement("AccountHolder", new XElement("AccountNumber", rib), new XElement("OwnerIdentifier", Texte(soc.RaisonSociale, 70))),
                new XElement("InstitutionIdentification", new XAttribute("nameCode", rib[..2]), new XElement("BranchIdentifier", rib[2..5]),
                    new XElement("InstitutionName", Texte(string.IsNullOrWhiteSpace(soc.Banque) ? soc.RaisonSociale : soc.Banque, 70)))));
        else if (!string.IsNullOrWhiteSpace(soc.Rib)) avert.Add("Le RIB de la société ne compte pas 20 chiffres : il n'est pas transmis.");

        var body = new XElement("InvoiceBody", bgm, dtm, new XElement("PartnerSection", fournisseur, client), new XElement("PytSection", psd));
        var observation = string.Join(" — ", new[] { doc.Objet, doc.Notes, doc.MentionFiscale }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (options.TransmettreNotes && observation != "")
            body.Add(new XElement("Ftx", new XElement("FreeTextDetail", new XAttribute("subjectCode", "I-48"), new XElement("FreeTexts", Texte(observation, 500)))));

        var lin = new XElement("LinSection");
        decimal totalHt = 0;
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            var n = i + 1;
            var remise = rg > 0 ? Math.Round(100 - (100 - l.RemisePct) * (100 - rg) / 100, 3) : l.RemisePct;
            var code = !string.IsNullOrWhiteSpace(l.CodeArticle) ? l.CodeArticle! : "L" + n;
            var e = new XElement("Lin", new XElement("ItemIdentifier", n),
                new XElement("LinImd", new XAttribute("lang", "fr"), new XElement("ItemCode", Texte(code, 35)),
                    new XElement("ItemDescription", string.IsNullOrWhiteSpace(l.Designation) ? "Ligne " + n : Texte(l.Designation, 500))),
                new XElement("LinQty", new XElement("Quantity", new XAttribute("measurementUnit", string.IsNullOrWhiteSpace(l.Unite) ? "UNIT" : Texte(l.Unite, 8)), Qte(l.Quantite))),
                Taxe("LinTax", "I-1602", "TVA", l.TauxTvaValeur));
            if (remise > 0)
                e.Add(new XElement("LinAlc",
                    new XElement("Alc", new XAttribute("allowanceCode", "I-151"), new XElement("AllowanceIdentifier", "REM" + Taux(remise)),
                        new XElement("SpecialServices", new XAttribute("lang", "fr"), "Remise")),
                    new XElement("Pcd", new XElement("Percentage", Taux(remise)), new XElement("PercentageBasis", "100"))));
            e.Add(new XElement("LinMoa", Moa("MoaDetails", "I-183", Math.Abs(l.PrixUnitaireHt)), Moa("MoaDetails", "I-171", nets[i])));
            lin.Add(e);
            totalHt += nets[i];
        }
        body.Add(lin);

        var totBase = recap.Sum(r => Math.Abs(r.Base));
        var totTva = recap.Sum(r => Math.Abs(r.Montant));
        var timbre = Math.Abs(doc.MontantTimbre);
        var ttc = Math.Abs(doc.TotalTtc);
        if (Math.Abs(totalHt + totTva + timbre - ttc) > 0.0015m)
            avert.Add($"Écart de {totalHt + totTva + timbre - ttc:0.000} entre le TTC et HT + taxes + timbre.");
        body.Add(new XElement("InvoiceMoa",
            Moa("AmountDetails", "I-176", totalHt), Moa("AmountDetails", "I-182", totBase),
            Moa("AmountDetails", "I-181", totTva), Moa("AmountDetails", "I-180", ttc, MontantLettresTeif(ttc))));

        var taxes = new XElement("InvoiceTax");
        if (timbre > 0)
            taxes.Add(new XElement("InvoiceTaxDetails", Taxe("Tax", "I-1601", "Droit de timbre", 0), Moa("AmountDetails", "I-178", timbre)));
        foreach (var r in recap)
            taxes.Add(new XElement("InvoiceTaxDetails", Taxe("Tax", "I-1602", "TVA", r.Taux),
                Moa("AmountDetails", "I-177", Math.Abs(r.Base)), Moa("AmountDetails", "I-178", Math.Abs(r.Montant))));
        body.Add(taxes);

        if (err.Count > 0) return new ResultatTeif(null, err, avert, totalHt, totTva, timbre, ttc, idClient, mf);

        var teif = new XElement("TEIF", new XAttribute("version", options.Version), new XAttribute("controlingAgency", "TTN"),
            new XElement("InvoiceHeader",
                new XElement("MessageSenderIdentifier", new XAttribute("type", "I-01"), mf),
                new XElement("MessageRecieverIdentifier", new XAttribute("type", idClient!.Type), idClient.Valeur)),
            body);
        var xml = VersTexte(new XDocument(new XDeclaration("1.0", "UTF-8", null), teif));
        err.AddRange(ValiderSchema(xml, signe: false).Select(e => "Schéma TEIF : " + e));
        return new ResultatTeif(err.Count > 0 ? null : xml, err, avert, totalHt, totTva, timbre, ttc, idClient, mf);
    }

    public static string VersTexte(XDocument x)
    {
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(new Utf8StringWriter(sb), new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            x.Save(w);
        return sb.ToString();
    }

    public static string Empreinte(string xml) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));

    /// <summary>Dossier des schémas embarqués (Teif/xsd, copié à côté des binaires).</summary>
    public static string DossierXsd => Path.Combine(AppContext.BaseDirectory, "teif-xsd");

    static readonly Dictionary<bool, XmlSchemaSet> Schemas = new();

    /// <summary>Validation contre le schéma TEIF 1.8.8 embarqué (avec ou sans signature). Vide = conforme.</summary>
    public static List<string> ValiderSchema(string xml, bool signe)
    {
        XmlSchemaSet set;
        lock (Schemas)
        {
            if (!Schemas.TryGetValue(signe, out set!))
            {
                set = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
                var chemin = Path.Combine(DossierXsd, $"teif-1.8.8-{(signe ? "withSig" : "withoutSig")}.xsd");
                using (var r = XmlReader.Create(chemin, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = new XmlUrlResolver() }))
                    set.Add(null, r);
                set.Compile();
                Schemas[signe] = set;
            }
        }
        return ValiderAvec(xml, set);
    }

    /// <summary>Validation contre un XSD fourni (ex. TEJ).</summary>
    public static List<string> Valider(string xml, string cheminXsd)
    {
        var set = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
        set.Add(null, cheminXsd);
        return ValiderAvec(xml, set);
    }

    static List<string> ValiderAvec(string xml, XmlSchemaSet set)
    {
        var erreurs = new List<string>();
        try
        {
            var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = set };
            settings.ValidationEventHandler += (_, e) => erreurs.Add($"{e.Message} (ligne {e.Exception?.LineNumber})");
            using var r = XmlReader.Create(new StringReader(xml), settings);
            while (r.Read()) { }
        }
        catch (XmlException e) { erreurs.Add("XML mal formé : " + e.Message); }
        return erreurs.Distinct().Take(20).ToList();
    }

    sealed class Utf8StringWriter(StringBuilder sb) : StringWriter(sb)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
