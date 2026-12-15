using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record MotifDto(string? Motif);

/// <summary>Ordres de paiement : demandes de règlement transmises aux caisses et aux comptes bancaires.</summary>
[ApiController]
[Route("api/tresorerie/ordres-paiement")]
[Module(Modules.OrdresPaiement)]
public class OrdresPaiementController(ErpDbContext db, OrdresPaiementService ordres, CaisseService caisses, Droits droits) : ControllerBase
{
    IQueryable<OrdrePaiement> Base() => db.OrdresPaiement.AsNoTracking();

    static object Ligne(OrdrePaiement o, HashSet<int>? caissesAccessibles) => new
    {
        o.Id, o.Numero, o.Date, o.DateSouhaitee, o.Origine, o.Statut, o.Beneficiaire, o.EmployeId, o.TierId, o.Rib, o.Montant, o.Mode,
        o.CaisseId, Caisse = o.Caisse?.Libelle, o.CompteBanqueId, CompteBanque = o.CompteBanque?.Libelle, o.Motif, o.CompteComptable,
        o.PretSalarieId, o.BulletinPaieId, o.DemandeEmployeId, o.Demandeur, o.CreeLe, o.PayeLe, o.Reference, o.PayePar, o.TraiteA, o.MotifRejet, o.TraitePar, o.Notes,
        // le caissier ne paie que depuis ses caisses ; les virements et chèques relèvent de la trésorerie
        Payable = o.Statut == StatutOrdrePaiement.APayer && (o.Mode != ModeOrdrePaiement.Especes || caissesAccessibles == null || (o.CaisseId != null && caissesAccessibles.Contains(o.CaisseId.Value))),
    };

    async Task<HashSet<int>?> Accessibles() => (await caisses.Autorisees())?.ToHashSet();

    [HttpGet]
    public async Task<object> Liste(StatutOrdrePaiement? statut, ModeOrdrePaiement? mode, OrigineOrdrePaiement? origine, int? caisseId, int? compteBanqueId,
        int? employeId, DateOnly? du, DateOnly? au, string? q, bool mesCaisses = false)
    {
        var acc = await Accessibles();
        var x = Base().Include(o => o.Caisse).Include(o => o.CompteBanque)
            .Where(o => (statut == null || o.Statut == statut) && (mode == null || o.Mode == mode) && (origine == null || o.Origine == origine)
                        && (caisseId == null || o.CaisseId == caisseId) && (compteBanqueId == null || o.CompteBanqueId == compteBanqueId)
                        && (employeId == null || o.EmployeId == employeId) && (du == null || o.Date >= du) && (au == null || o.Date <= au));
        if (mesCaisses && acc != null) x = x.Where(o => o.Mode == ModeOrdrePaiement.Especes && o.CaisseId != null && acc.Contains(o.CaisseId.Value));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower();
            x = x.Where(o => o.Numero.ToLower().Contains(t) || o.Beneficiaire.ToLower().Contains(t) || o.Motif.ToLower().Contains(t) || (o.Reference ?? "").ToLower().Contains(t));
        }
        var l = await x.OrderBy(o => o.Statut).ThenByDescending(o => o.Date).ThenByDescending(o => o.Id).Take(1000).ToListAsync();
        return l.Select(o => Ligne(o, acc));
    }

    /// <summary>Caisses et comptes proposés au service demandeur ; nombre d'ordres que l'utilisateur peut payer.</summary>
    [HttpGet("contexte"), LectureLibre]
    public async Task<object> Contexte()
    {
        var acc = await Accessibles();
        var peutPayer = await droits.Peut(Modules.OrdresPaiement, ActionDroit.Modifier);
        var aPayer = !peutPayer ? 0 : await Base().CountAsync(o => o.Statut == StatutOrdrePaiement.APayer
            && (o.Mode != ModeOrdrePaiement.Especes || acc == null || (o.CaisseId != null && acc.Contains(o.CaisseId.Value))));
        return new
        {
            CaisseActive = await caisses.Active(),
            Caisses = await db.Caisses.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Libelle, Accessible = acc == null || acc.Contains(c.Id) }).ToListAsync(),
            Comptes = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Libelle }).ToListAsync(),
            CaisseParDefaut = await caisses.ParDefaut(), PeutPayer = peutPayer, APayer = aPayer,
        };
    }

    /// <summary>Ordres d'une origine (avance, bulletins, demande) : suivi par le service demandeur.</summary>
    [HttpGet("origine"), ModuleDynamique]
    public async Task<object> ParOrigine(int? pretSalarieId, int? demandeEmployeId, [FromQuery] List<int>? bulletinIds, int? employeId)
    {
        if (!await droits.Peut(Modules.OrdresPaiement, ActionDroit.Lire))
            await droits.Exiger(demandeEmployeId != null ? Modules.Rh : Modules.RhPaie, ActionDroit.Lire);
        var ids = bulletinIds ?? [];
        var l = await Base().Include(o => o.Caisse).Include(o => o.CompteBanque)
            .Where(o => (pretSalarieId != null && o.PretSalarieId == pretSalarieId) || (demandeEmployeId != null && o.DemandeEmployeId == demandeEmployeId)
                        || (o.BulletinPaieId != null && ids.Contains(o.BulletinPaieId.Value))
                        || (employeId != null && o.EmployeId == employeId && (o.PretSalarieId != null || o.BulletinPaieId != null || o.DemandeEmployeId != null)))
            .OrderByDescending(o => o.Id).ToListAsync();
        var acc = await Accessibles();
        return l.Select(o => Ligne(o, acc));
    }

    /// <summary>Détail pour l'impression (bon de décaissement / ordre de virement).</summary>
    [HttpGet("{id:int}"), ModuleDynamique]
    public async Task<object> Detail(int id)
    {
        var o = await Base().Include(x => x.Caisse).Include(x => x.CompteBanque).ThenInclude(c => c!.Banque).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new ErreurMetier("Ordre de paiement introuvable.");
        if (!await droits.Peut(Modules.OrdresPaiement, ActionDroit.Lire))
            await droits.Exiger(o.Origine == OrigineOrdrePaiement.DemandeEmploye ? Modules.Rh : o.Origine == OrigineOrdrePaiement.Autre ? Modules.OrdresPaiement : Modules.RhPaie, ActionDroit.Lire);
        var e = o.EmployeId == null ? null : await db.Employes.AsNoTracking().Where(x => x.Id == o.EmployeId).Select(x => new { x.Matricule, x.Cin, x.Rib }).FirstOrDefaultAsync();
        return new
        {
            Ordre = Ligne(o, await Accessibles()), Banque = o.CompteBanque?.Banque?.Nom, RibSociete = o.CompteBanque?.Rib, Employe = e,
            MontantLettres = MontantEnLettres.Convertir(o.Montant), Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(),
        };
    }

    [HttpPost, Droit(ActionDroit.Creer)]
    public async Task<object> Creer(OrdreDiversSaisie s) => Ligne(await ordres.Divers(s), null);

    /// <summary>Ordre transmis par la paie ou les RH (avance, prêt, bulletins, demande) : droits de l'origine contrôlés par le service.</summary>
    [HttpPost("origine"), ModuleDynamique]
    public async Task<object> DepuisOrigine(OrdreDepuisOrigine s) => Ligne(await ordres.DepuisOrigine(s), null);

    /// <summary>Ordres pour plusieurs bulletins validés : mode de chaque salarié (espèces vers la caisse, virement et chèque vers le compte).</summary>
    [HttpPost("bulletins"), ModuleDynamique]
    public async Task<object> PourBulletins(OrdresBulletins s)
    {
        var bs = await db.BulletinsPaie.AsNoTracking().Where(b => s.Ids.Contains(b.Id)).Select(b => new { b.Id, b.Numero, b.ModePaiement }).ToListAsync();
        int n = 0; decimal total = 0; var erreurs = new List<string>();
        foreach (var b in bs)
        {
            var mode = OrdresPaiementService.ModeSalaire(b.ModePaiement);
            try
            {
                var o = await ordres.DepuisOrigine(new OrdreDepuisOrigine(null, b.Id, null, null,
                    new DestinationPaiement(mode, mode == ModeOrdrePaiement.Especes ? s.CaisseId : null, mode == ModeOrdrePaiement.Especes ? null : s.CompteBanqueId, s.DateSouhaitee, null)));
                n++; total += o.Montant;
            }
            catch (ErreurMetier ex) { erreurs.Add($"{b.Numero} : {ex.Message}"); db.ChangeTracker.Clear(); }
        }
        return new { Crees = n, Total = total, Erreurs = erreurs };
    }

    [HttpPost("{id:int}/payer"), Droit(ActionDroit.Modifier)]
    public async Task<object> Payer(int id, ExecutionOrdre s) => Ligne(await ordres.Payer(id, s), null);

    [HttpPost("payer-lot"), Droit(ActionDroit.Modifier)]
    public Task<object> PayerLot(ExecutionLot s) => ordres.PayerLot(s);

    [HttpPost("{id:int}/rejeter"), Droit(ActionDroit.Modifier)]
    public async Task<object> Rejeter(int id, MotifDto m) => Ligne(await ordres.Rejeter(id, m.Motif), null);

    [HttpPost("{id:int}/annuler"), ModuleDynamique]
    public async Task<object> Annuler(int id) => Ligne(await ordres.Annuler(id), null);

    [HttpPost("{id:int}/annuler-paiement"), Droit(ActionDroit.Supprimer)]
    public async Task<object> AnnulerPaiement(int id, MotifDto m) => Ligne(await ordres.AnnulerPaiement(id, m.Motif), null);
}

public record OrdresBulletins(List<int> Ids, int? CaisseId, int? CompteBanqueId, DateOnly? DateSouhaitee);
