using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/restauration")]
[Module(Modules.Restauration)]
public class RestaurationController(RestaurationService service) : ControllerBase
{
    // Le service fournit un contexte réduit pour les comptes disposant seulement du droit Cuisine.
    [ModuleDynamique, HttpGet("contexte")]
    public Task<object> Contexte() => service.Contexte();

    [HttpGet("tables")]
    public Task<object> Tables() => service.Tables();
    [HttpPost("tables")]
    public Task<object> CreerTable(TableRestaurationSaisie s) => service.EnregistrerTable(null, s);
    [HttpPut("tables/{id:int}")]
    public Task<object> ModifierTable(int id, TableRestaurationSaisie s) => service.EnregistrerTable(id, s);
    [HttpDelete("tables/{id:int}")]
    public Task<object> SupprimerTable(int id, [FromQuery] int version) => service.SupprimerTable(id, version);

    [HttpGet("carte")]
    public Task<object> Carte() => service.Carte();
    [HttpPost("carte")]
    public Task<object> CreerCarte(CarteRestaurationSaisie s) => service.EnregistrerCarte(null, s);
    [HttpPut("carte/{id:int}")]
    public Task<object> ModifierCarte(int id, CarteRestaurationSaisie s) => service.EnregistrerCarte(id, s);
    [HttpDelete("carte/{id:int}")]
    public Task<object> SupprimerCarte(int id, [FromQuery] int version) => service.SupprimerCarte(id, version);

    [HttpGet("commandes")]
    public Task<object> Commandes(int? depotId, ModeCommandeRestauration? mode, StatutCommandeRestauration? statut,
        string? q, bool archives = false, DateOnly? du = null, DateOnly? au = null) =>
        service.Commandes(depotId, mode, statut, q, archives, du, au);
    [HttpGet("commandes/{id:int}")]
    public Task<object> Commande(int id) => service.Commande(id);
    [HttpPost("commandes")]
    public Task<object> CreerCommande(CommandeRestaurationSaisie s) => service.EnregistrerCommande(null, s);
    [HttpPut("commandes/{id:int}")]
    public Task<object> ModifierCommande(int id, CommandeRestaurationSaisie s) => service.EnregistrerCommande(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("commandes/{id:int}/envoyer")]
    public Task<object> Envoyer(int id, VersionRestauration s) => service.ChangerEtat(id, new(s.Version, StatutCommandeRestauration.Envoyee));
    [Droit(ActionDroit.Modifier), HttpPost("commandes/{id:int}/etat")]
    public Task<object> Etat(int id, EtatRestauration s) => service.ChangerEtat(id, s);
    [Droit(ActionDroit.Supprimer), HttpPost("commandes/{id:int}/annuler")]
    public Task<object> Annuler(int id, AnnulationRestauration s) => service.Annuler(id, s);
    [Droit(ActionDroit.Modifier), HttpPost("commandes/{id:int}/encaisser")]
    public Task<object> Encaisser(int id, EncaissementRestauration s) => service.Encaisser(id, s);

    [Module(Modules.Cuisine), HttpGet("cuisine")]
    public Task<object> Cuisine(int? depotId, PosteRestauration? poste) => service.Cuisine(depotId, poste);
    [Module(Modules.Cuisine), Droit(ActionDroit.Modifier), HttpPost("cuisine/{id:int}/etat")]
    public Task<object> EtatCuisine(int id, EtatRestauration s) => service.ChangerEtat(id, s, true);

    [HttpGet("besoins")]
    public Task<object> Besoins(int? depotId, int? commandeId, DateOnly? du, DateOnly? au) => service.Besoins(depotId, commandeId, du, au);
}
