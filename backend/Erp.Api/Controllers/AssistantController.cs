using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>
/// Assistant IA : questions sur les données (lecture seule, droits du profil) et conversation conservée par utilisateur.
/// Les POST et DELETE ne touchent que la conversation de l'utilisateur : droit de lecture.
/// </summary>
[ApiController]
[Route("api/assistant")]
[Module(Modules.Assistant)]
public class AssistantController(AssistantService service) : ControllerBase
{
    [HttpGet("capacites")]
    public Task<object> Capacites(string? langue) => service.Capacites(langue);

    [Droit(ActionDroit.Lire), HttpPost("question")]
    public Task<object> Question(QuestionAssistant q, CancellationToken ct) => service.Converser(q.Question, q.Langue, ct);

    [HttpGet("historique")]
    public Task<object> Historique() => service.Historique();

    [Droit(ActionDroit.Lire), HttpDelete("historique")]
    public Task<object> Effacer() => service.Effacer();

    [ModuleDynamique, HttpGet("statistiques")]
    public Task<object> Statistiques() => service.Statistiques();
}
