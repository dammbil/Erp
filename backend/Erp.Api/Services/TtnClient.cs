using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Erp.Core.Domain;
using Erp.Core.Services;

namespace Erp.Api.Services;

public record AcquittementTtn(string Code, string Message);
public record DepotConsulte(string Id, string Numero, string Reference, string Date, string Montant, string Xml, List<AcquittementTtn> Acquittements);
public record RefTtn(string Reference, string Cev, string Date);
public record ConfigTtn(string Url, string Login, string MotDePasse, string Matricule);

/// <summary>
/// Client du web service SOAP El Fatoora (TTN), service EfactService, espace de noms http://services.elfatoura.tradenet.com.tn/ :
/// saveEfact(login, password, matricule, documentEfact) pour le dépôt d'un TEIF signé (base64) ;
/// consultEfact(login, password, matricule, efactCriteria/documentNumber) pour la consultation (idSaveEfact, generatedRef,
/// xmlContent = XML signé par TTN avec RefTtnVal, listAcknowlegments = erreurs). Même protocole que le module Dolibarr OxyPro.
/// </summary>
public class TtnClient(HttpClient http)
{
    public const string Ns = "http://services.elfatoura.tradenet.com.tn/";
    public string Brut { get; private set; } = "";

    static string Echap(string s) => System.Security.SecurityElement.Escape(s) ?? "";

    static string Enveloppe(ConfigTtn c, string operation, string corps) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + $"<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:ser=\"{Ns}\">"
        + $"<soapenv:Header/><soapenv:Body><ser:{operation}>"
        + $"<login>{Echap(c.Login)}</login><password>{Echap(c.MotDePasse)}</password><matricule>{Echap(c.Matricule)}</matricule>"
        + corps + $"</ser:{operation}></soapenv:Body></soapenv:Envelope>";

    async Task<XDocument> Appeler(ConfigTtn c, string xml)
    {
        Brut = "";
        HttpResponseMessage res;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, c.Url) { Content = new StringContent(xml, Encoding.UTF8, "text/xml") };
            req.Headers.Add("SOAPAction", "\"\"");
            res = await http.SendAsync(req);
        }
        catch (Exception e) { throw new ErreurMetier("TTN injoignable : " + e.Message); }
        Brut = await res.Content.ReadAsStringAsync();
        XDocument doc;
        try { doc = XDocument.Parse(Brut); }
        catch { throw new ErreurMetier($"Réponse TTN illisible (HTTP {(int)res.StatusCode}) : {Regex.Replace(Brut, "<[^>]+>", " ")[..Math.Min(200, Brut.Length)]}"); }
        var fault = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Fault");
        if (fault != null)
        {
            var msg = fault.Descendants().FirstOrDefault(e => e.Name.LocalName is "faultstring" or "Text")?.Value.Trim();
            throw new ErreurMetier("TTN a refusé la demande : " + (string.IsNullOrEmpty(msg) ? "erreur SOAP" : msg));
        }
        if ((int)res.StatusCode >= 400) throw new ErreurMetier($"Erreur HTTP {(int)res.StatusCode}");
        return doc;
    }

    /// <summary>Dépôt d'une facture signée ; renvoie le message de retour de TTN.</summary>
    public async Task<string> Deposer(ConfigTtn c, string xmlSigne)
    {
        var doc = await Appeler(c, Enveloppe(c, "saveEfact", $"<documentEfact>{Convert.ToBase64String(Encoding.UTF8.GetBytes(xmlSigne))}</documentEfact>"));
        var ret = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "saveEfactResponse")
            ?.Elements().FirstOrDefault(e => e.Name.LocalName == "return");
        return ret?.Value.Trim() ?? "";
    }

    /// <summary>Consultation des dépôts d'une facture par son numéro (le plus récent en premier).</summary>
    public async Task<List<DepotConsulte>> Consulter(ConfigTtn c, string numero)
    {
        var doc = await Appeler(c, Enveloppe(c, "consultEfact", $"<efactCriteria><documentNumber>{Echap(numero)}</documentNumber></efactCriteria>"));
        var reponse = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "consultEfactResponse");
        if (reponse == null) return new();
        string V(XElement n, string nom) => n.Elements().FirstOrDefault(e => e.Name.LocalName == nom)?.Value.Trim() ?? "";
        var items = reponse.Descendants()
            .Where(n => n.Name.LocalName is "item" or "efactCriteria" or "return" && n.Elements().Any(e => e.Name.LocalName is "documentNumber" or "idSaveEfact"))
            .Select(n =>
            {
                var acq = n.Elements().Where(e => e.Name.LocalName == "listAcknowlegments")
                    .SelectMany(l => l.Elements().Any(e => e.Name.LocalName == "message") ? new[] { l } : l.Descendants().Where(d => d.Elements().Any(e => e.Name.LocalName == "message")).ToArray())
                    .Select(a => new AcquittementTtn(V(a, "code"), V(a, "message"))).ToList();
                var x = V(n, "xmlContent");
                string xmlTtn = "";
                if (x != "") try { xmlTtn = Encoding.UTF8.GetString(Convert.FromBase64String(x)); } catch { xmlTtn = ""; }
                return new DepotConsulte(V(n, "idSaveEfact"), V(n, "documentNumber"), V(n, "generatedRef"), V(n, "dateProcess"), V(n, "amount"), xmlTtn, acq);
            }).ToList();
        return items.OrderByDescending(i => long.TryParse(i.Id, out var v) ? v : 0).ToList();
    }

    /// <summary>Référence TTN contenue dans le XML renvoyé par TTN (bloc RefTtnVal : ReferenceTTN, ReferenceCEV, ReferenceDate).</summary>
    public static RefTtn? LireRefTtn(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try
        {
            var d = XDocument.Parse(xml);
            var r = d.Descendants().FirstOrDefault(e => e.Name.LocalName == "RefTtnVal");
            if (r == null) return null;
            string V(string nom) => r.Elements().FirstOrDefault(e => e.Name.LocalName == nom)?.Value.Trim() ?? "";
            var date = r.Elements().FirstOrDefault(e => e.Name.LocalName == "ReferenceDate")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "DateText")?.Value.Trim() ?? "";
            return new RefTtn(V("ReferenceTTN"), V("ReferenceCEV"), date);
        }
        catch { return null; }
    }
}
