using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace Erp.Signature;

public record PolitiqueSignature(string Identifiant, string? Empreinte, string AlgoEmpreinte);

/// <summary>
/// Signature XAdES-BES enveloppée (RSA-SHA256, C14N exclusive) d'un document TEIF, avec la politique de signature TTN.
/// Structure : ds:Signature › SignedInfo (référence au document + référence aux SignedProperties) › KeyInfo (X509)
/// › Object › xades:QualifyingProperties (SigningTime, SigningCertificateV2, SignaturePolicyIdentifier).
/// </summary>
public static class XadesSigner
{
    public const string NsDs = "http://www.w3.org/2000/09/xmldsig#";
    public const string NsXades = "http://uri.etsi.org/01903/v1.3.2#";
    const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
    const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";
    const string TypeSignedProps = "http://uri.etsi.org/01903#SignedProperties";

    /// <summary>SignedXml capable de résoudre l'Id des SignedProperties situées dans un ds:Object.</summary>
    sealed class SignedXmlXades(XmlDocument doc) : SignedXml(doc)
    {
        public XmlElement? Proprietes { get; set; }
        public override XmlElement? GetIdElement(XmlDocument? document, string idValue)
        {
            var e = base.GetIdElement(document, idValue);
            if (e != null) return e;
            if (Proprietes?.GetAttribute("Id") == idValue) return Proprietes;
            return document?.SelectSingleNode($"//*[@Id='{idValue}']") as XmlElement;
        }
    }

    public static X509Certificate2 ChargerP12(string chemin, string? motDePasse) =>
        X509CertificateLoader.LoadPkcs12FromFile(chemin, motDePasse, X509KeyStorageFlags.EphemeralKeySet);

    public static string Signer(string xml, X509Certificate2 cert, PolitiqueSignature politique, DateTime? horodatage = null)
    {
        var rsa = cert.GetRSAPrivateKey() ?? throw new InvalidOperationException("Le certificat ne contient pas de clé privée RSA.");
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(xml);
        var idSig = "SigFrs";
        var idProps = "xades-" + idSig;

        // --- QualifyingProperties
        var qp = doc.CreateElement("xades", "QualifyingProperties", NsXades);
        qp.SetAttribute("Target", "#" + idSig);
        var sp = Ajout(doc, qp, "SignedProperties", NsXades);
        sp.SetAttribute("Id", idProps);
        var ssp = Ajout(doc, sp, "SignedSignatureProperties", NsXades);
        Ajout(doc, ssp, "SigningTime", NsXades).InnerText = (horodatage ?? DateTime.UtcNow).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var sc = Ajout(doc, Ajout(doc, ssp, "SigningCertificateV2", NsXades), "Cert", NsXades);
        var cd = Ajout(doc, sc, "CertDigest", NsXades);
        AjoutDs(doc, cd, "DigestMethod").SetAttribute("Algorithm", Sha256);
        AjoutDs(doc, cd, "DigestValue").InnerText = Convert.ToBase64String(SHA256.HashData(cert.RawData));
        var spi = Ajout(doc, ssp, "SignaturePolicyIdentifier", NsXades);
        var spid = Ajout(doc, spi, "SignaturePolicyId", NsXades);
        var sigPolId = Ajout(doc, spid, "SigPolicyId", NsXades);
        Ajout(doc, sigPolId, "Identifier", NsXades).InnerText = politique.Identifiant;
        if (!string.IsNullOrWhiteSpace(politique.Empreinte))
        {
            var ph = Ajout(doc, spid, "SigPolicyHash", NsXades);
            AjoutDs(doc, ph, "DigestMethod").SetAttribute("Algorithm", politique.AlgoEmpreinte);
            AjoutDs(doc, ph, "DigestValue").InnerText = politique.Empreinte;
        }
        var sdop = Ajout(doc, sp, "SignedDataObjectProperties", NsXades);
        var dof = Ajout(doc, sdop, "DataObjectFormat", NsXades);
        dof.SetAttribute("ObjectReference", "#r-id-frs");
        Ajout(doc, dof, "MimeType", NsXades).InnerText = "application/octet-stream";

        // --- Signature
        var signed = new SignedXmlXades(doc) { SigningKey = rsa, Proprietes = sp };
        signed.Signature.Id = idSig;
        signed.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signed.SignedInfo.SignatureMethod = RsaSha256;

        var refDoc = new Reference("") { Id = "r-id-frs", DigestMethod = Sha256 };
        refDoc.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        refDoc.AddTransform(new XmlDsigExcC14NTransform());
        signed.AddReference(refDoc);

        var refProps = new Reference("#" + idProps) { Type = TypeSignedProps, DigestMethod = Sha256 };
        refProps.AddTransform(new XmlDsigExcC14NTransform());
        signed.AddReference(refProps);

        var ki = new KeyInfo();
        ki.AddClause(new KeyInfoX509Data(cert));
        signed.KeyInfo = ki;

        var obj = new DataObject { Data = new XmlNodeList_(qp) };
        signed.AddObject(obj);

        signed.ComputeSignature();
        var sig = signed.GetXml();
        doc.DocumentElement!.AppendChild(doc.ImportNode(sig, true));
        return doc.OuterXml;
    }

    /// <summary>Vérifie la signature (intégrité du document et des propriétés signées).</summary>
    public static bool Verifier(string xmlSigne, out string? sujet)
    {
        sujet = null;
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(xmlSigne);
        var nodes = doc.GetElementsByTagName("Signature", NsDs);
        if (nodes.Count == 0) return false;
        var signed = new SignedXmlXades(doc);
        signed.LoadXml((XmlElement)nodes[nodes.Count - 1]!);
        var cert = signed.KeyInfo.OfType<KeyInfoX509Data>().SelectMany(k => k.Certificates.Cast<X509Certificate2>()).FirstOrDefault();
        sujet = cert?.Subject;
        return cert != null ? signed.CheckSignature(cert, true) : signed.CheckSignature();
    }

    static XmlElement Ajout(XmlDocument d, XmlElement parent, string nom, string ns)
    {
        var e = d.CreateElement(ns == NsXades ? "xades" : "ds", nom, ns);
        parent.AppendChild(e);
        return e;
    }
    static XmlElement AjoutDs(XmlDocument d, XmlElement parent, string nom) => Ajout(d, parent, nom, NsDs);

    /// <summary>Liste de nœuds à un élément (DataObject.Data attend une XmlNodeList).</summary>
    sealed class XmlNodeList_(XmlNode n) : XmlNodeList
    {
        public override int Count => 1;
        public override XmlNode? Item(int index) => index == 0 ? n : null;
        public override System.Collections.IEnumerator GetEnumerator() { yield return n; }
    }
}
