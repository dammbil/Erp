using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Erp.Core.Domain;
using Erp.Core.Services;

namespace Erp.Api.Services;

/// <summary>Résultat d'un envoi : identifiant rendu par le serveur ou la passerelle.</summary>
public record ResultatEnvoi(string? IdExterne, string? Detail = null);

/// <summary>
/// Client SMTP minimal (sans dépendance) : TLS implicite (465), STARTTLS (587) ou en clair (25, réseau interne),
/// authentification PLAIN puis LOGIN, plusieurs destinataires (à, copie, copie cachée).
/// </summary>
public class ClientSmtp
{
    public required string Hote { get; init; }
    public int Port { get; init; } = 587;
    public string Securite { get; init; } = "StartTls";
    public string? Utilisateur { get; init; }
    public string? MotDePasse { get; init; }
    public TimeSpan Delai { get; init; } = TimeSpan.FromSeconds(30);

    Stream flux = null!;
    StreamReader lecteur = null!;

    async Task<(int Code, string Texte)> Lire(CancellationToken ct)
    {
        var sb = new StringBuilder();
        while (true)
        {
            var ligne = await lecteur.ReadLineAsync(ct) ?? throw new ErreurMetier("SMTP : connexion fermée par le serveur.");
            sb.AppendLine(ligne);
            if (ligne.Length < 4 || ligne[3] != '-')
                return (int.TryParse(ligne.AsSpan(0, Math.Min(3, ligne.Length)), out var c) ? c : 0, sb.ToString().Trim());
        }
    }

    async Task<(int Code, string Texte)> Commande(string cmd, CancellationToken ct, params int[] attendus)
    {
        var b = Encoding.UTF8.GetBytes(cmd + "\r\n");
        await flux.WriteAsync(b, ct);
        await flux.FlushAsync(ct);
        var r = await Lire(ct);
        if (attendus.Length > 0 && !attendus.Contains(r.Code))
        {
            var visible = cmd.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase) ? "AUTH" : cmd.Length > 60 ? cmd[..60] : cmd;
            throw new ErreurMetier($"SMTP : le serveur a refusé « {visible} » : {r.Texte}");
        }
        return r;
    }

    async Task Tls(CancellationToken ct)
    {
        var ssl = new SslStream(flux, false);
        await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = Hote }, ct);
        flux = ssl;
        lecteur = new StreamReader(flux, Encoding.UTF8);
    }

    public async Task<ResultatEnvoi> Envoyer(string de, IReadOnlyList<string> destinataires, string mime, string messageId, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Delai);
        var t = cts.Token;
        using var tcp = new TcpClient();
        try { await tcp.ConnectAsync(Hote, Port, t); }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        { throw new ErreurMetier($"SMTP : serveur {Hote}:{Port} injoignable ({e.Message})."); }
        flux = tcp.GetStream();
        lecteur = new StreamReader(flux, Encoding.UTF8);
        try
        {
            if (Securite == "Ssl") await Tls(t);
            var accueil = await Lire(t);
            if (accueil.Code != 220) throw new ErreurMetier($"SMTP : accueil inattendu : {accueil.Texte}");
            var nomLocal = "erp.local";
            var ehlo = await Commande($"EHLO {nomLocal}", t, 250);
            if (Securite == "StartTls")
            {
                if (!ehlo.Texte.Contains("STARTTLS", StringComparison.OrdinalIgnoreCase))
                    throw new ErreurMetier("SMTP : le serveur ne propose pas STARTTLS ; choisissez SSL (port 465) ou « aucune » sur un réseau interne.");
                await Commande("STARTTLS", t, 220);
                await Tls(t);
                ehlo = await Commande($"EHLO {nomLocal}", t, 250);
            }
            if (!string.IsNullOrEmpty(Utilisateur))
            {
                var plain = Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{Utilisateur}\0{MotDePasse}"));
                var r = await Commande($"AUTH PLAIN {plain}", t);
                if (r.Code != 235)
                {
                    var l = await Commande("AUTH LOGIN", t);
                    if (l.Code != 334) throw new ErreurMetier($"SMTP : authentification refusée : {r.Texte}");
                    await Commande(Convert.ToBase64String(Encoding.UTF8.GetBytes(Utilisateur)), t, 334);
                    var fin = await Commande(Convert.ToBase64String(Encoding.UTF8.GetBytes(MotDePasse ?? "")), t);
                    if (fin.Code != 235) throw new ErreurMetier($"SMTP : identifiant ou mot de passe refusé : {fin.Texte}");
                }
            }
            await Commande($"MAIL FROM:<{de}>", t, 250);
            foreach (var d in destinataires) await Commande($"RCPT TO:<{d}>", t, 250, 251);
            await Commande("DATA", t, 354);
            var corps = Encoding.UTF8.GetBytes(Messagerie.PointsSmtp(mime) + "\r\n.\r\n");
            await flux.WriteAsync(corps, t);
            await flux.FlushAsync(t);
            var ok = await Lire(t);
            if (ok.Code != 250) throw new ErreurMetier($"SMTP : message refusé : {ok.Texte}");
            try { await Commande("QUIT", t); } catch { /* sans importance */ }
            return new(messageId, ok.Texte);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new ErreurMetier($"SMTP : délai dépassé avec {Hote}:{Port}."); }
        catch (System.Security.Authentication.AuthenticationException e)
        { throw new ErreurMetier($"SMTP : échec de la négociation TLS ({e.Message})."); }
        catch (IOException e)
        { throw new ErreurMetier($"SMTP : connexion interrompue ({e.Message}). Vérifiez le port et la sécurité (465 = SSL, 587 = STARTTLS)."); }
    }
}

/// <summary>Envoi des SMS : SMS Gate (application Android, cloud ou réseau local) ou API HTTP d'un opérateur.</summary>
public class PasserelleSms(HttpClient http)
{
    /// <summary>SMS Gate : POST {url}/messages, authentification Basic, un seul appel pour tous les numéros.</summary>
    public async Task<ResultatEnvoi> SmsGate(Parametres p, string motDePasse, IReadOnlyList<string> numeros, string texte, CancellationToken ct)
    {
        var url = (p.SmsGateUrl ?? "").Trim().TrimEnd('/');
        if (url.Length == 0) url = "https://api.sms-gate.app/3rdparty/v1";
        if (!url.EndsWith("/messages") && !url.EndsWith("/message")) url += "/messages";
        if (string.IsNullOrWhiteSpace(p.SmsGateUtilisateur)) throw new ErreurMetier("SMS Gate : identifiant manquant (Administration › Modules › Communication).");
        var corps = new JsonObject
        {
            ["textMessage"] = new JsonObject { ["text"] = texte },
            ["phoneNumbers"] = new JsonArray(numeros.Select(n => (JsonNode)n).ToArray()),
        };
        if (p.SmsGateSim > 0) corps["simNumber"] = p.SmsGateSim;
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json") };
        req.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{p.SmsGateUtilisateur}:{motDePasse}")));
        var (code, reponse) = await Appeler(req, ct);
        if (code is < 200 or >= 300) throw new ErreurMetier($"SMS Gate a répondu {code} : {Court(reponse)}");
        string? id = null, etat = null;
        try { var j = JsonNode.Parse(reponse); id = j?["id"]?.GetValue<string>(); etat = j?["state"]?.GetValue<string>(); } catch { }
        if (etat == "Failed") throw new ErreurMetier($"SMS Gate : échec de l'envoi ({Court(reponse)}).");
        return new(id, etat);
    }

    /// <summary>API HTTP générique : un appel par numéro, corps (ou adresse en GET) construit depuis le modèle paramétré.</summary>
    public async Task<ResultatEnvoi> PostApi(Parametres p, string? cle, IReadOnlyList<string> numeros, string texte, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(p.SmsApiUrl)) throw new ErreurMetier("API SMS : adresse manquante (Administration › Modules › Communication).");
        var ids = new List<string>();
        foreach (var n in numeros)
        {
            HttpRequestMessage req;
            if (p.SmsApiMethode == "GET")
            {
                var url = Messagerie.CorpsApi(p.SmsApiUrl, n, texte, p.SmsExpediteur, cle, "url");
                req = new HttpRequestMessage(HttpMethod.Get, url);
            }
            else
            {
                var url = Messagerie.CorpsApi(p.SmsApiUrl, n, texte, p.SmsExpediteur, cle, "url");
                var corps = Messagerie.CorpsApi(p.SmsApiCorps ?? "", n, texte, p.SmsExpediteur, cle, p.SmsApiFormat == "form" ? "form" : "json");
                req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(corps, Encoding.UTF8, p.SmsApiFormat == "form" ? "application/x-www-form-urlencoded" : "application/json"),
                };
            }
            foreach (var (nom, valeur) in Messagerie.Entetes(p.SmsApiEntetes, cle))
            {
                if (nom.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
                if (valeur.Length == 0 || valeur.EndsWith(' ')) continue;   // {{cle}} vide : en-tête inutile
                req.Headers.TryAddWithoutValidation(nom, valeur);
            }
            using (req)
            {
                var (code, reponse) = await Appeler(req, ct);
                if (code is < 200 or >= 300) throw new ErreurMetier($"API SMS ({n}) a répondu {code} : {Court(reponse)}");
                if (!string.IsNullOrWhiteSpace(p.SmsApiSucces) && !reponse.Contains(p.SmsApiSucces, StringComparison.OrdinalIgnoreCase))
                    throw new ErreurMetier($"API SMS ({n}) : réponse sans « {p.SmsApiSucces} » : {Court(reponse)}");
                ids.Add(Court(reponse, 60));
            }
        }
        return new(string.Join(" | ", ids));
    }

    async Task<(int, string)> Appeler(HttpRequestMessage req, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            using var res = await http.SendAsync(req, cts.Token);
            return ((int)res.StatusCode, await res.Content.ReadAsStringAsync(cts.Token));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new ErreurMetier($"Passerelle SMS injoignable ({req.RequestUri?.Host}) : {e.Message}"); }
    }

    static string Court(string s, int n = 200) => s.Length <= n ? s : s[..n] + "…";
}
