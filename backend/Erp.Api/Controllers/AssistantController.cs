using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

/// <summary>Assistant IA : questions sur les données (lecture seule, droits du profil). Les POST ne modifient rien : droit de lecture.</summary>
[ApiController]
[Route("api/assistant")]
[Module(Modules.Assistant)]
public class AssistantController(AssistantService service) : ControllerBase
{
    [HttpGet("capacites")]
    public Task<object> Capacites() => service.Capacites();

    [Droit(ActionDroit.Lire), HttpPost("question")]
    public Task<ReponseAssistant> Question(QuestionAssistant q, CancellationToken ct) => service.Demander(q.Question, q.Historique, ct);

    [ModuleDynamique, HttpGet("statistiques")]
    public Task<object> Statistiques() => service.Statistiques();
}
