using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>
/// Bulles du menu : nombre d'actions en attente d'exécution par l'utilisateur connecté, par page du menu
/// (demandes des employés, congés, ordres de paiement, sessions POS à réceptionner, demandes de transfert,
/// demandes d'intervention, réservations de véhicules…). Seulement ce que l'utilisateur a le droit de traiter
/// (droit de modification), limité à ses caisses et ses dépôts.
/// </summary>
[ApiController]
[Route("api/compteurs")]
public class CompteursController(ErpDbContext db, Droits droits, AccesDepots acces, CaisseService caisses) : ControllerBase
{
    [HttpGet]
    public async Task<Dictionary<string, int>> Get()
    {
        var r = new Dictionary<string, int>();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        async Task Si(bool actif, string module, string page, Func<Task<int>> calcul)
        {
            if (!actif || !await droits.Peut(module, ActionDroit.Modifier)) return;
            var n = await calcul();
            if (n > 0) r[page] = n;
        }
        var login = User.Identity?.Name ?? "";
        var depots = await acces.Depots();

        // Ressources humaines
        await Si(p.RhActive, Modules.Rh, "/rh/demandes", () =>
            db.DemandesEmploye.CountAsync(d => d.Statut == StatutDemandeEmploye.Envoyee || d.Statut == StatutDemandeEmploye.EnCours));
        await Si(p.RhActive, Modules.RhConges, "/rh/conges", () => db.DemandesAbsence.CountAsync(d => d.Statut == StatutDemandeAbsence.Demandee));

        // Trésorerie : ordres de paiement (espèces : seulement les caisses de l'utilisateur), sessions POS remises à ses caisses
        var mesCaisses = await caisses.Autorisees();
        await Si(true, Modules.OrdresPaiement, "/tresorerie/ordres-paiement", () =>
            db.OrdresPaiement.CountAsync(o => o.Statut == StatutOrdrePaiement.APayer
                && (o.Mode != ModeOrdrePaiement.Especes || mesCaisses == null || (o.CaisseId != null && mesCaisses.Contains(o.CaisseId.Value)))));
        await Si(p.CaisseActive, Modules.Caisse, "/caisse/sessions-pos", () =>
            db.SessionsPos.CountAsync(s => s.Statut == StatutSessionPos.EnTransfert && (mesCaisses == null || mesCaisses.Contains(s.CaisseDestinationId ?? 0))));
        await Si(true, Modules.BordereauxCheques, "/bordereaux/cheques/impayes", () => db.LignesBordereau.CountAsync(x => x.Etat == EtatRemise.Impaye));

        // Stock : demandes de transfert adressées à mes dépôts
        await Si(true, Modules.DemandesTransfert, "/stock/demandes", () =>
            db.DemandesTransfert.CountAsync(d => d.Statut == StatutDemandeTransfert.Envoyee && (depots == null || depots.Contains(d.DepotSourceId))));

        // Maintenance : demandes à accepter, ordres de travail validés à clôturer (équipements de mes dépôts)
        var eqs = db.Equipements.Where(e => depots == null || depots.Contains(e.DepotId)).Select(e => e.Id);
        await Si(p.GmaoActive, Modules.GmaoDemandes, "/gmao/demandes", () =>
            db.DemandesIntervention.CountAsync(d => d.Statut == StatutDemandeIntervention.Nouvelle && eqs.Contains(d.EquipementId)));
        await Si(p.GmaoActive, Modules.GmaoCloture, "/gmao/ordres", () =>
            db.OrdresTravail.CountAsync(o => o.Statut == StatutOrdreTravail.Termine && eqs.Contains(o.EquipementId)
                && (o.ValideLe != null || o.DemandeId == null || db.DemandesIntervention.Any(d => d.Id == o.DemandeId && (d.Automatique || d.Demandeur == null)))));

        // Demandeur : travaux terminés sur ses propres demandes, à valider (réception des travaux)
        if (p.GmaoActive && await droits.Peut(Modules.GmaoDemandes, ActionDroit.Lire))
        {
            var n = await db.DemandesIntervention.CountAsync(d => !d.Automatique && d.Demandeur == login
                && db.OrdresTravail.Any(o => o.Id == d.OrdreTravailId && o.Statut == StatutOrdreTravail.Termine && o.ValideLe == null));
            if (n > 0) r["/gmao/demandes"] = r.GetValueOrDefault("/gmao/demandes") + n;
        }

        // Parc : demandes de véhicules
        await Si(p.ParcActive, Modules.ParcReservations, "/parc/reservations", () =>
            db.ReservationsVehicule.CountAsync(x => x.Statut == StatutReservationVehicule.Demandee));
        return r;
    }
}
