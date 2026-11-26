using System.Net;
using System.Text.Json;
using Erp.Core.Services;

namespace Erp.Api.Services;

/// <summary>
/// Client en lecture seule de l'API REST Dolibarr (module « API REST » activé, clé d'un utilisateur).
/// Aucune écriture côté Dolibarr, aucune modification de schéma ni d'un côté ni de l'autre.
/// </summary>
public class DolibarrClient(HttpClient http)
{
    string _base = "";
    public void Configurer(string url, string cle)
    {
        url = url.Trim().TrimEnd('/');
        if (!url.Contains("/api/index.php")) url += "/api/index.php";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
            throw new ErreurMetier("Adresse Dolibarr invalide (ex. https://erp.client.tn ou https://erp.client.tn/api/index.php).");
        _base = url;
        http.DefaultRequestHeaders.Remove("DOLAPIKEY");
        http.DefaultRequestHeaders.Add("DOLAPIKEY", cle.Trim());
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        http.Timeout = TimeSpan.FromMinutes(2);
    }

    /// <summary>GET d'un objet ou d'une liste ; null si Dolibarr répond 404 (liste vide ou objet absent).</summary>
    public async Task<JsonElement?> Get(string chemin)
    {
        HttpResponseMessage r;
        try { r = await http.GetAsync($"{_base}/{chemin.TrimStart('/')}"); }
        catch (Exception ex) { throw new ErreurMetier($"Dolibarr injoignable : {ex.Message}"); }
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        var txt = await r.Content.ReadAsStringAsync();
        if (r.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new ErreurMetier("Dolibarr refuse l'accès : vérifiez la clé API et les droits de lecture de l'utilisateur (tiers, produits, factures, paiements).");
        if (!r.IsSuccessStatusCode) throw new ErreurMetier($"Dolibarr a répondu HTTP {(int)r.StatusCode} sur {chemin}.");
        try { return JsonDocument.Parse(txt).RootElement.Clone(); }
        catch { throw new ErreurMetier("Réponse Dolibarr illisible : l'adresse pointe-t-elle bien vers l'API (…/api/index.php) ?"); }
    }

    /// <summary>Parcourt une liste paginée (page 0, 1, 2… jusqu'à une page incomplète ou un 404).</summary>
    public async IAsyncEnumerable<JsonElement> Liste(string chemin, int limite = 200)
    {
        var sep = chemin.Contains('?') ? "&" : "?";
        for (var page = 0; page < 100000; page++)
        {
            var r = await Get($"{chemin}{sep}sortfield=t.rowid&sortorder=ASC&limit={limite}&page={page}");
            if (r is not { ValueKind: JsonValueKind.Array } tab) yield break;
            var n = 0;
            foreach (var e in tab.EnumerateArray()) { n++; yield return e; }
            if (n < limite) yield break;
        }
    }
}
