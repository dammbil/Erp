using System.Text;
using System.Xml.Linq;
using Erp.Core.Domain;
using Erp.Core.Services;

namespace Erp.Api.Services;

public record ReponseTtn(bool Succes, string? IdDepot, string? Reference, StatutEfacture? Statut, string? XmlRetour, string? Qr,
    string? Message, string Brute);

/// <summary>
/// Client du web service SOAP El Fatoora (TTN) : dépôt (saveEfact) et consultation (consultEfact).
/// URL, espace de noms et noms d'opérations sont paramétrables (Paramétrage › Facture électronique) :
/// renseignez-les d'après le WSDL et le guide d'intégration remis par TTN à l'adhésion (mode EDI).
/// La réponse brute est conservée pour contrôle.
/// </summary>
public class TtnClient(HttpClient http, ILogger<TtnClient> log)
{
    static XNamespace Soap => "http://schemas.xmlsoap.org/soap/envelope/";

    static string Url(Parametres p) =>
        (p.EfactureProduction ? p.EfactureUrlProduction : p.EfactureUrlTest)
        ?? throw new ErreurMetier($"URL du service TTN ({(p.EfactureProduction ? "production" : "test")}) non renseignée dans le paramétrage.");

    static string Matricule(Parametres p, Societe s) =>
        !string.IsNullOrWhiteSpace(p.EfactureIdentifiantTtn) ? p.EfactureIdentifiantTtn! : Validateurs.MatriculeCompact(s.MatriculeFiscal);

    XElement Corps(Parametres p, Societe s, string operation, params object[] contenu)
    {
        if (string.IsNullOrWhiteSpace(p.EfactureLogin) || string.IsNullOrWhiteSpace(p.EfactureMotDePasse))
            throw new ErreurMetier("Identifiants TTN (login / mot de passe) non renseignés dans le paramétrage.");
        XNamespace ns = p.EfactureSoapNamespace ?? "";
        return new XElement(ns + operation,
            new XElement("login", p.EfactureLogin), new XElement("password", p.EfactureMotDePasse),
            new XElement("matricule", Matricule(p, s)), contenu);
    }

    async Task<XDocument> Appeler(Parametres p, XElement corps)
    {
        var env = new XDocument(new XElement(Soap + "Envelope", new XAttribute(XNamespace.Xmlns + "soapenv", Soap.NamespaceName),
            new XElement(Soap + "Header"), new XElement(Soap + "Body", corps)));
        using var req = new HttpRequestMessage(HttpMethod.Post, Url(p)) { Content = new StringContent(env.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml") };
        req.Headers.Add("SOAPAction", "\"\"");
        using var res = await http.SendAsync(req);
        var texte = await res.Content.ReadAsStringAsync();
        XDocument doc;
        try { doc = XDocument.Parse(texte); }
        catch { throw new ErreurMetier($"Réponse TTN illisible (HTTP {(int)res.StatusCode}) : {texte[..Math.Min(400, texte.Length)]}"); }
        var fault = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Fault");
        if (fault != null)
        {
            var msg = fault.Descendants().FirstOrDefault(e => e.Name.LocalName is "faultstring" or "Text")?.Value ?? fault.Value;
            throw new ErreurMetier("TTN a refusé la demande : " + msg);
        }
        if (!res.IsSuccessStatusCode) throw new ErreurMetier($"Service TTN indisponible (HTTP {(int)res.StatusCode}).");
        return doc;
    }

    static string? Valeur(XDocument d, params string[] noms) =>
        d.Descendants().FirstOrDefault(e => noms.Contains(e.Name.LocalName, StringComparer.OrdinalIgnoreCase) && !e.HasElements)?.Value?.Trim();

    public async Task<ReponseTtn> Deposer(Parametres p, Societe s, string xmlSigne)
    {
        var corps = Corps(p, s, p.EfactureOperationEnvoi, new XElement("documentEfact", Convert.ToBase64String(Encoding.UTF8.GetBytes(xmlSigne))));
        var rep = await Appeler(p, corps);
        var id = Valeur(rep, "idSaveEfact", "return", "idDepot", "id");
        log.LogInformation("Dépôt TTN : {Id}", id);
        return new ReponseTtn(!string.IsNullOrWhiteSpace(id), id, null, StatutEfacture.Envoye, null, null,
            string.IsNullOrWhiteSpace(id) ? "Aucun identifiant de dépôt dans la réponse TTN." : null, rep.ToString());
    }

    public async Task<ReponseTtn> Consulter(Parametres p, Societe s, string idDepot)
    {
        var corps = Corps(p, s, p.EfactureOperationConsultation, new XElement("efactCriteria", new XElement("idSaveEfact", idDepot)));
        var rep = await Appeler(p, corps);
        var reference = Valeur(rep, "generatedRef", "referenceTTN", "refTTN", "reference");
        var statut = Valeur(rep, "status", "statut", "etat", "acknowledgmentStatus");
        var erreurs = string.Join(" ; ", rep.Descendants().Where(e => e.Name.LocalName is "errorMessage" or "message" or "error" && !e.HasElements).Select(e => e.Value.Trim()).Where(v => v != ""));
        string? xmlRetour = null;
        var contenu = Valeur(rep, "xmlContent", "documentEfact", "efact");
        if (!string.IsNullOrWhiteSpace(contenu))
            try { xmlRetour = Encoding.UTF8.GetString(Convert.FromBase64String(contenu)); } catch { xmlRetour = contenu; }
        var qr = Valeur(rep, "qrCode", "qr", "qrcode");
        StatutEfacture? st = null;
        var s2 = (statut ?? "").ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(reference) || s2.Contains("valid") || s2.Contains("accept") || s2 == "ok") st = StatutEfacture.Accepte;
        else if (s2.Contains("rej") || s2.Contains("refus") || s2.Contains("err") || erreurs.Length > 0) st = StatutEfacture.Rejete;
        return new ReponseTtn(true, idDepot, reference, st, xmlRetour, qr ?? reference, erreurs.Length > 0 ? erreurs : statut, rep.ToString());
    }
}
