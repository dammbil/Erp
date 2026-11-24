using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace Erp.Signature;

/// <summary>Politique de signature TTN (identifiant, empreinte SHA-256 du document de politique, URI) et rôle du signataire.</summary>
public record PolitiqueSignature(
    string Identifiant = "urn:2.16.788.1.2.1",
    string? Empreinte = "3J1oMkha+OAlm9hBNCcAS+/nbKokG8Gf9N3XPipP7yg=",
    string AlgoEmpreinte = "http://www.w3.org/2001/04/xmlenc#sha256",
    string? Uri = "http://www.tradenet.com.tn/portal/telechargerTelechargement?lien=Politique_de_Signature_de_la_facture_electronique.pdf",
    string? Role = "Gérant");

public record VerificationSignature(bool Ok, List<string> Erreurs, string? Signataire, string? Date, DateTime? FinValidite);

/// <summary>
/// Signature XAdES-B du TEIF selon les « Spécifications techniques de la signature fournisseur » TTN, structure identique
/// au module Dolibarr « Facture électronique » v1.0.1 (OxyPro), lui-même calqué sur l'exemple signé publié par TTN :
/// ds:Signature Id="SigFrs" en dernier enfant de TEIF ; C14N exclusive ; RSA-SHA256 ; référence r-id-frs sur tout le document
/// hors ds:Signature et RefTtnVal (deux transformations XPath + C14N exclusive) ; référence vers xades:SignedProperties
/// (Id="xades-SigFrs") ; SigningTime, SigningCertificateV2 (empreinte SHA-1 + IssuerSerialV2), politique TTN, rôle, format d'objet.
/// </summary>
public static class XadesSigner
{
    public const string Ds = "http://www.w3.org/2000/09/xmldsig#";
    public const string Xades = "http://uri.etsi.org/01903/v1.3.2#";
    const string C14nExc = "http://www.w3.org/2001/10/xml-exc-c14n#";
    const string RsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256";
    const string Sha256 = "http://www.w3.org/2001/04/xmlenc#sha256";
    const string Sha1 = "http://www.w3.org/2000/09/xmldsig#sha1";
    const string XPath = "http://www.w3.org/TR/1999/REC-xpath-19991116";

    public static X509Certificate2 ChargerP12(string chemin, string? motDePasse) =>
        X509CertificateLoader.LoadPkcs12FromFile(chemin, motDePasse, X509KeyStorageFlags.EphemeralKeySet);

    public static X509Certificate2Collection ChargerChaine(string chemin, string? motDePasse) =>
        X509CertificateLoader.LoadPkcs12CollectionFromFile(chemin, motDePasse, X509KeyStorageFlags.EphemeralKeySet);

    // ------------------------------------------------------------------ C14N
    static byte[] C14n(XmlDocument doc)
    {
        var t = new XmlDsigExcC14NTransform(false);
        t.LoadInput(doc);
        using var s = (Stream)t.GetOutput(typeof(Stream));
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>C14N exclusive d'un sous-arbre (élément pris comme apex).</summary>
    static byte[] C14n(XmlElement e)
    {
        var d = new XmlDocument { PreserveWhitespace = true };
        d.AppendChild(d.ImportNode(e, true));
        return C14n(d);
    }

    /// <summary>Empreinte r-id-frs : document hors ds:Signature et RefTtnVal, C14N exclusive, SHA-256.</summary>
    public static string EmpreinteDocument(XmlDocument doc)
    {
        var copie = (XmlDocument)doc.CloneNode(true);
        copie.PreserveWhitespace = true;
        var ns = new XmlNamespaceManager(copie.NameTable);
        ns.AddNamespace("ds", Ds);
        foreach (var n in copie.SelectNodes("//ds:Signature | //*[local-name()='RefTtnVal']", ns)!.Cast<XmlNode>().ToList())
            n.ParentNode?.RemoveChild(n);
        return Convert.ToBase64String(SHA256.HashData(C14n(copie)));
    }

    // ------------------------------------------------------------------ IssuerSerialV2
    /// <summary>IssuerSerial ::= SEQUENCE { issuer GeneralNames (directoryName [4]), serialNumber INTEGER }, en base64 (DER).</summary>
    public static string IssuerSerialV2(X509Certificate2 cert)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        {
            using (w.PushSequence())
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 4, true)))
                w.WriteEncodedValue(cert.IssuerName.RawData);
            w.WriteInteger(cert.SerialNumberBytes.Span);
        }
        return Convert.ToBase64String(w.Encode());
    }

    // ------------------------------------------------------------------ Signature
    public static string Signer(string xml, X509Certificate2 cert, PolitiqueSignature politique, X509Certificate2Collection? chaine = null, DateTime? horodatage = null)
    {
        var rsa = cert.GetRSAPrivateKey() ?? throw new InvalidOperationException("Le certificat ne contient pas de clé privée RSA.");
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(xml);
        var teif = doc.DocumentElement ?? throw new InvalidOperationException("XML TEIF vide.");
        if (teif.LocalName != "TEIF") throw new InvalidOperationException("Ce n'est pas un document TEIF.");
        var nsm = new XmlNamespaceManager(doc.NameTable);
        nsm.AddNamespace("ds", Ds);
        foreach (var s in teif.SelectNodes("ds:Signature", nsm)!.Cast<XmlNode>().ToList()) teif.RemoveChild(s);

        XmlElement D(XmlNode parent, string nom, string? texte = null, params (string, string)[] attrs) => El(doc, parent, "ds", Ds, nom, texte, attrs);
        XmlElement X(XmlNode parent, string nom, string? texte = null, params (string, string)[] attrs) => El(doc, parent, "xades", Xades, nom, texte, attrs);

        var sig = D(teif, "Signature", null, ("Id", "SigFrs"));
        var si = D(sig, "SignedInfo");
        D(si, "CanonicalizationMethod", null, ("Algorithm", C14nExc));
        D(si, "SignatureMethod", null, ("Algorithm", RsaSha256));
        var r1 = D(si, "Reference", null, ("Id", "r-id-frs"), ("Type", ""), ("URI", ""));
        var tr = D(r1, "Transforms");
        D(D(tr, "Transform", null, ("Algorithm", XPath)), "XPath", "not(ancestor-or-self::ds:Signature)");
        D(D(tr, "Transform", null, ("Algorithm", XPath)), "XPath", "not(ancestor-or-self::RefTtnVal)");
        D(tr, "Transform", null, ("Algorithm", C14nExc));
        D(r1, "DigestMethod", null, ("Algorithm", Sha256));
        var dv1 = D(r1, "DigestValue", "");
        var r2 = D(si, "Reference", null, ("Type", "http://uri.etsi.org/01903#SignedProperties"), ("URI", "#xades-SigFrs"));
        D(D(r2, "Transforms"), "Transform", null, ("Algorithm", C14nExc));
        D(r2, "DigestMethod", null, ("Algorithm", Sha256));
        var dv2 = D(r2, "DigestValue", "");
        var sv = D(sig, "SignatureValue", "", ("Id", "value-SigFrs"));
        var x5 = D(D(sig, "KeyInfo"), "X509Data");
        D(x5, "X509Certificate", Convert.ToBase64String(cert.RawData));
        foreach (var c in chaine?.Cast<X509Certificate2>().Where(c => c.Thumbprint != cert.Thumbprint) ?? Enumerable.Empty<X509Certificate2>())
            D(x5, "X509Certificate", Convert.ToBase64String(c.RawData));

        var qp = X(D(sig, "Object"), "QualifyingProperties", null, ("Target", "#SigFrs"));
        var sp = X(qp, "SignedProperties", null, ("Id", "xades-SigFrs"));
        var ssp = X(sp, "SignedSignatureProperties");
        X(ssp, "SigningTime", (horodatage ?? DateTime.UtcNow).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"));
        var certEl = X(X(ssp, "SigningCertificateV2"), "Cert");
        var cd = X(certEl, "CertDigest");
        D(cd, "DigestMethod", null, ("Algorithm", Sha1));
        D(cd, "DigestValue", Convert.ToBase64String(SHA1.HashData(cert.RawData)));
        X(certEl, "IssuerSerialV2", IssuerSerialV2(cert));
        var spid = X(X(ssp, "SignaturePolicyIdentifier"), "SignaturePolicyId");
        var pid = X(spid, "SigPolicyId");
        X(pid, "Identifier", politique.Identifiant, ("Qualifier", "OIDasURN"));
        X(pid, "Description", "Politique de signature de la facture electronique");
        var ph = X(spid, "SigPolicyHash");
        D(ph, "DigestMethod", null, ("Algorithm", politique.AlgoEmpreinte));
        D(ph, "DigestValue", politique.Empreinte ?? "");
        if (!string.IsNullOrWhiteSpace(politique.Uri)) X(X(X(spid, "SigPolicyQualifiers"), "SigPolicyQualifier"), "SPURI", politique.Uri);
        if (!string.IsNullOrWhiteSpace(politique.Role)) X(X(X(ssp, "SignerRoleV2"), "ClaimedRoles"), "ClaimedRole", politique.Role!.Trim());
        var dof = X(X(sp, "SignedDataObjectProperties"), "DataObjectFormat", null, ("ObjectReference", "#r-id-frs"));
        X(dof, "MimeType", "application/octet-stream");

        // Empreintes puis valeur de signature, calculées sur le document final
        dv1.InnerText = EmpreinteDocument(doc);
        dv2.InnerText = Convert.ToBase64String(SHA256.HashData(C14n(sp)));
        sv.InnerText = Convert.ToBase64String(rsa.SignData(C14n(si), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        return doc.OuterXml;
    }

    static XmlElement El(XmlDocument doc, XmlNode parent, string prefixe, string ns, string nom, string? texte, (string, string)[] attrs)
    {
        var e = doc.CreateElement(prefixe, nom, ns);
        if (texte != null) e.AppendChild(doc.CreateTextNode(texte));
        foreach (var (k, v) in attrs) e.SetAttribute(k, v);
        parent.AppendChild(e);
        return e;
    }

    // ------------------------------------------------------------------ Vérification
    /// <summary>Vérifie une signature fournisseur (produite ici ou ailleurs : DigiGo, clé USB…).</summary>
    public static VerificationSignature Verifier(string xml)
    {
        var err = new List<string>();
        var doc = new XmlDocument { PreserveWhitespace = true };
        try { doc.LoadXml(xml.TrimStart('﻿')); }
        catch { return new(false, new() { "XML mal formé." }, null, null, null); }
        if (doc.DocumentElement?.LocalName != "TEIF") return new(false, new() { "Ce n'est pas un document TEIF." }, null, null, null);
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("ds", Ds);
        ns.AddNamespace("xades", Xades);
        var sigs = doc.SelectNodes("/TEIF/ds:Signature", ns)!;
        if (sigs.Count != 1)
            return new(false, new() { sigs.Count == 0 ? "Aucune signature dans le document." : "Plusieurs signatures dans le document." }, null, null, null);
        var sig = (XmlElement)sigs[0]!;
        if (sig.GetAttribute("Id") != "SigFrs") err.Add($"Identifiant de signature « {sig.GetAttribute("Id")} » au lieu de « SigFrs ».");
        var si = sig.SelectSingleNode("ds:SignedInfo", ns) as XmlElement;
        if (si == null || (si.SelectSingleNode("ds:CanonicalizationMethod/@Algorithm", ns)?.Value) != C14nExc
            || (si.SelectSingleNode("ds:SignatureMethod/@Algorithm", ns)?.Value) != RsaSha256)
            return new(false, new() { "Algorithmes de signature non conformes (C14N exclusive et RSA-SHA256 attendus)." }, null, null, null);
        var r1 = si.SelectSingleNode("ds:Reference[@Id='r-id-frs']", ns);
        if (r1 == null) err.Add("Référence « r-id-frs » absente.");
        else if (r1.SelectSingleNode("ds:DigestValue", ns)?.InnerText.Trim() != EmpreinteDocument(doc))
            err.Add("L'empreinte du document ne correspond pas : la facture a été modifiée après signature.");
        var sp = sig.SelectSingleNode("ds:Object/xades:QualifyingProperties/xades:SignedProperties[@Id='xades-SigFrs']", ns) as XmlElement;
        var r2 = si.SelectSingleNode("ds:Reference[@URI='#xades-SigFrs']", ns);
        if (sp == null || r2 == null) err.Add("Propriétés signées XAdES absentes.");
        else if (r2.SelectSingleNode("ds:DigestValue", ns)?.InnerText.Trim() != Convert.ToBase64String(SHA256.HashData(C14n(sp))))
            err.Add("L'empreinte des propriétés XAdES ne correspond pas.");
        var b64 = sig.SelectSingleNode("ds:KeyInfo/ds:X509Data/ds:X509Certificate", ns)?.InnerText;
        if (string.IsNullOrWhiteSpace(b64)) { err.Add("Certificat du signataire absent."); return new(false, err, null, null, null); }
        X509Certificate2 cert;
        try { cert = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(string.Concat(b64.Where(c => !char.IsWhiteSpace(c))))); }
        catch { err.Add("Certificat du signataire illisible."); return new(false, err, null, null, null); }
        using (cert)
        {
            var valeur = Convert.FromBase64String(string.Concat((sig.SelectSingleNode("ds:SignatureValue", ns)?.InnerText ?? "").Where(c => !char.IsWhiteSpace(c))));
            using var pub = cert.GetRSAPublicKey();
            if (pub == null || !pub.VerifyData(C14n(si), valeur, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                err.Add("La valeur de signature est invalide.");
            var date = sig.SelectSingleNode(".//xades:SigningTime", ns)?.InnerText;
            return new(err.Count == 0, err, cert.GetNameInfo(X509NameType.SimpleName, false), date, cert.NotAfter);
        }
    }
}
