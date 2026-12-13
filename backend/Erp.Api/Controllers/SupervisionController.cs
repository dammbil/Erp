using System.Text;
using Erp.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>
/// Réception des alarmes envoyées par les équipements connectés (automate, SCADA, passerelle IoT, Node-RED, logiciel constructeur,
/// relais IP, caméra…). L'équipement est reconnu par le jeton de sa connexion « Envoi HTTP » : en-tête « X-Equipement-Jeton »,
/// « Authorization: Bearer … » ou paramètre « jeton » de l'adresse.
/// <para>POST /api/supervision/alarmes : { "code": "E104", "niveau": "panne", "message": "Surchauffe moteur", "temperature": 92 }
/// (ou un tableau, ou { "evenements": [ … ] }) ; niveau « ok » / « normal » pour signaler le retour à la normale.</para>
/// <para>GET /api/supervision/alarmes?jeton=…&amp;code=…&amp;niveau=…&amp;message=… pour les appareils qui n'appellent qu'une adresse.</para>
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/supervision")]
public class SupervisionController(SupervisionService service) : ControllerBase
{
    const int TailleMax = 512 * 1024;

    string? Jeton()
    {
        var j = Request.Headers["X-Equipement-Jeton"].FirstOrDefault();
        var auth = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrEmpty(j) && auth?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true) j = auth[7..].Trim();
        return string.IsNullOrEmpty(j) ? Request.Query["jeton"].FirstOrDefault() : j;
    }

    static object Reponse(ResultatSupervision r) => new { ok = true, alarmes = r.Declenchees, retours = r.Levees, demandes = r.Demandes };

    [HttpPost("alarmes")]
    public async Task<IActionResult> Envoyer()
    {
        var c = await service.ParJeton(Jeton());
        if (c == null) return Unauthorized(new { erreur = "Jeton d'équipement manquant, invalide ou connexion inactive." });
        if (Request.ContentLength > TailleMax) return StatusCode(413, new { erreur = "Message trop long (512 Ko au plus)." });
        using var lecteur = new StreamReader(Request.Body, Encoding.UTF8);
        var tampon = new char[TailleMax + 1];
        var n = await lecteur.ReadBlockAsync(tampon, 0, tampon.Length);
        if (n > TailleMax) return StatusCode(413, new { erreur = "Message trop long (512 Ko au plus)." });
        var corps = new string(tampon, 0, n);
        if (string.IsNullOrWhiteSpace(corps)) return BadRequest(new { erreur = "Message vide." });
        return Ok(Reponse(await service.RecevoirWebhook(c.Id, corps)));
    }

    [HttpGet("alarmes")]
    public async Task<IActionResult> EnvoyerParAdresse()
    {
        var c = await service.ParJeton(Jeton());
        if (c == null) return Unauthorized(new { erreur = "Jeton d'équipement manquant, invalide ou connexion inactive." });
        var valeurs = Request.Query.Where(q => q.Key != "jeton").Take(100)
            .ToDictionary(q => q.Key, q => (System.Text.Json.Nodes.JsonNode?)q.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        if (valeurs.Count == 0) return Ok(new { ok = true, alarmes = 0, retours = 0, demandes = Array.Empty<string>() });
        var json = new System.Text.Json.Nodes.JsonObject(valeurs!).ToJsonString();
        return Ok(Reponse(await service.RecevoirWebhook(c.Id, json)));
    }
}
