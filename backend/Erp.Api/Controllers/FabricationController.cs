using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record PosteSaisie(string Code, string Libelle, decimal CoutHoraireMachine, decimal CoutHoraireMainOeuvre, decimal NbOperateurs,
    decimal CapaciteHeuresJour, bool Actif, string? Notes);
public record StatutOperationSaisie(StatutOperationOf Statut);

/// <summary>Fabrication : postes de travail, nomenclatures (BOM + gamme), ordres de fabrication, pointage des temps, coût de revient réel.</summary>
[ApiController]
[Route("api/fabrication")]
[Module(Modules.Fabrication)]
public class FabricationController(ErpDbContext db, FabricationService service) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    // ------------------------------------------------------------------ Postes de travail
    [HttpGet("postes")]
    public async Task<object> Postes() => await db.PostesTravail.AsNoTracking().OrderByDescending(p => p.Actif).ThenBy(p => p.Code).ToListAsync();

    [HttpPost("postes")]
    public async Task<PosteTravail> CreerPoste(PosteSaisie s) => await EnregistrerPoste(new PosteTravail(), s, true);

    [HttpPut("postes/{id:int}")]
    public async Task<PosteTravail> ModifierPoste(int id, PosteSaisie s) =>
        await EnregistrerPoste(await db.PostesTravail.FindAsync(id) ?? throw new ErreurMetier("Poste introuvable."), s, false);

    async Task<PosteTravail> EnregistrerPoste(PosteTravail p, PosteSaisie s, bool nouveau)
    {
        await service.VerifierActif();
        if (string.IsNullOrWhiteSpace(s.Code) || string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Code et libellé obligatoires.");
        if (s.CoutHoraireMachine < 0 || s.CoutHoraireMainOeuvre < 0 || s.NbOperateurs < 0 || s.CapaciteHeuresJour < 0) throw new ErreurMetier("Valeurs négatives interdites.");
        if (await db.PostesTravail.AnyAsync(x => x.Code == s.Code.Trim() && x.Id != p.Id)) throw new ErreurMetier($"Le code {s.Code} existe déjà.");
        p.Code = s.Code.Trim(); p.Libelle = s.Libelle.Trim(); p.CoutHoraireMachine = Montant.A3(s.CoutHoraireMachine); p.CoutHoraireMainOeuvre = Montant.A3(s.CoutHoraireMainOeuvre);
        p.NbOperateurs = s.NbOperateurs; p.CapaciteHeuresJour = s.CapaciteHeuresJour; p.Actif = s.Actif; p.Notes = s.Notes;
        if (nouveau) db.PostesTravail.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    [HttpDelete("postes/{id:int}")]
    public async Task<IActionResult> SupprimerPoste(int id)
    {
        if (await db.OperationsNomenclature.AnyAsync(o => o.PosteTravailId == id) || await db.OperationsOf.AnyAsync(o => o.PosteTravailId == id))
            throw new ErreurMetier("Poste utilisé par une nomenclature ou un ordre : désactivez-le plutôt.");
        db.PostesTravail.Remove(await db.PostesTravail.FindAsync(id) ?? throw new ErreurMetier("Poste introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Nomenclatures
    [HttpGet("nomenclatures")]
    public async Task<object> Nomenclatures(int? articleId, string? q, bool actives = false)
    {
        var r = db.Nomenclatures.AsNoTracking();
        if (articleId != null) r = r.Where(n => n.ArticleId == articleId);
        if (actives) r = r.Where(n => n.Actif);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(n => n.Code.ToLower().Contains(s) || n.Libelle.ToLower().Contains(s) || n.Article!.Code.ToLower().Contains(s) || n.Article.Designation.ToLower().Contains(s));
        }
        return await r.OrderBy(n => n.Article!.Code).ThenByDescending(n => n.ParDefaut).Select(n => new
        {
            n.Id, n.Code, n.Libelle, n.ArticleId, Article = n.Article!.Code + " — " + n.Article.Designation, n.Quantite, n.ParDefaut, n.Actif,
            Composants = n.Composants.Count, Operations = n.Operations.Count,
            Ordres = db.OrdresFabrication.Count(o => o.NomenclatureId == n.Id)
        }).ToListAsync();
    }

    [HttpGet("nomenclatures/{id:int}")]
    public async Task<object> Nomenclature(int id)
    {
        var n = await db.Nomenclatures.AsNoTracking().Include(x => x.Article)
            .Include(x => x.Composants.OrderBy(c => c.Ordre)).ThenInclude(c => c.Article).ThenInclude(a => a!.Unite)
            .Include(x => x.Operations.OrderBy(o => o.Ordre)).ThenInclude(o => o.PosteTravail)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Nomenclature introuvable.");
        return new
        {
            n.Id, n.Code, n.Libelle, n.ArticleId, Article = new { n.Article!.Id, n.Article.Code, n.Article.Designation }, n.Quantite, n.FraisFixes, n.FraisUnitaires,
            n.ParDefaut, n.Actif, n.Notes,
            Composants = n.Composants.Select(c => new { c.ArticleId, Code = c.Article!.Code, c.Article.Designation, Unite = c.Article.Unite?.Code, c.Quantite, c.PertePct, c.Notes,
                CoutUnitaire = c.Article.CoutMoyen > 0 ? c.Article.CoutMoyen : c.Article.DernierPrixAchat > 0 ? c.Article.DernierPrixAchat : c.Article.PrixAchatHt }),
            Operations = n.Operations.Select(o => new { o.Libelle, o.PosteTravailId, Poste = o.PosteTravail!.Libelle, o.TempsPreparationMin, o.TempsMin, o.Instructions }),
            Cout = await service.CoutNomenclature(id)
        };
    }

    [HttpPost("nomenclatures")]
    public async Task<object> CreerNomenclature(NomenclatureSaisie s) { var n = await service.EnregistrerNomenclature(null, s); return new { n.Id }; }

    [HttpPut("nomenclatures/{id:int}")]
    public async Task<object> ModifierNomenclature(int id, NomenclatureSaisie s) { var n = await service.EnregistrerNomenclature(id, s); return new { n.Id }; }

    [HttpDelete("nomenclatures/{id:int}")]
    public async Task<IActionResult> SupprimerNomenclature(int id)
    {
        var n = await db.Nomenclatures.FindAsync(id) ?? throw new ErreurMetier("Nomenclature introuvable.");
        db.Nomenclatures.Remove(n);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Ordres
    [HttpGet("ordres")]
    public async Task<object> Ordres(StatutOrdreFabrication? statut, string? q, int? articleId, DateOnly? du, DateOnly? au, int page = 1, int taille = 50)
    {
        var r = db.OrdresFabrication.AsNoTracking();
        if (statut != null) r = r.Where(o => o.Statut == statut);
        if (articleId != null) r = r.Where(o => o.ArticleId == articleId);
        if (du != null) r = r.Where(o => o.DatePrevue >= du);
        if (au != null) r = r.Where(o => o.DatePrevue <= au);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.ToLower();
            r = r.Where(o => o.Numero.ToLower().Contains(s) || o.Article!.Code.ToLower().Contains(s) || o.Article.Designation.ToLower().Contains(s)
                             || (o.Origine ?? "").ToLower().Contains(s) || (o.NumeroLot ?? "").ToLower().Contains(s));
        }
        var total = await r.CountAsync();
        var items = await r.OrderBy(o => o.Statut == StatutOrdreFabrication.Termine || o.Statut == StatutOrdreFabrication.Annule).ThenBy(o => o.DatePrevue)
            .ThenByDescending(o => o.Priorite).ThenByDescending(o => o.Id).Skip((Math.Max(1, page) - 1) * Math.Clamp(taille, 1, 2000)).Take(Math.Clamp(taille, 1, 2000))
            .Select(o => new
            {
                o.Id, o.Numero, o.Statut, o.DatePrevue, o.Priorite, o.ArticleId, Article = o.Article!.Code + " — " + o.Article.Designation, o.Quantite, o.QuantiteProduite,
                o.QuantiteRebut, Depot = db.Depots.Where(d => d.Id == o.DepotProduitId).Select(d => d.Libelle).FirstOrDefault(), o.Responsable, o.Origine,
                o.CoutPrevu, o.CoutTotal, o.CoutUnitaire, o.DateDebut, o.DateFin, o.NumeroLot,
                Operations = o.Operations.Count, OperationsFaites = o.Operations.Count(x => x.Statut == StatutOperationOf.Terminee),
                Chrono = o.Temps.Any(t => t.Fin == null)
            }).ToListAsync();
        var kpi = await db.OrdresFabrication.AsNoTracking().GroupBy(o => o.Statut).Select(g => new { Statut = g.Key, Nombre = g.Count() }).ToListAsync();
        return new { total, items, kpi };
    }

    [HttpGet("ordres/{id:int}")]
    public async Task<object> Ordre(int id)
    {
        var of = await db.OrdresFabrication.AsNoTracking().Include(o => o.Article).ThenInclude(a => a!.Unite).Include(o => o.Nomenclature)
            .Include(o => o.Composants.OrderBy(c => c.Ordre)).ThenInclude(c => c.Article).ThenInclude(a => a!.Unite)
            .Include(o => o.Operations.OrderBy(x => x.Ordre)).ThenInclude(x => x.PosteTravail)
            .Include(o => o.Temps).Include(o => o.Frais).FirstOrDefaultAsync(o => o.Id == id) ?? throw new ErreurMetier("Ordre introuvable.");
        var dispo = await service.Disponibles(of.DepotComposantsId, of.Composants.Select(c => c.ArticleId));
        var depots = await db.Depots.AsNoTracking().Where(d => d.Id == of.DepotComposantsId || d.Id == of.DepotProduitId).ToDictionaryAsync(d => d.Id, d => d.Libelle);
        var lots = await db.Lots.AsNoTracking().Where(l => of.Composants.Select(c => c.LotId).Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Numero);
        var termine = of.Statut == StatutOrdreFabrication.Termine;
        // Coût réel en cours (avant clôture : composants au coût moyen pour la quantité prévue, temps pointés, frais saisis)
        var ops = of.Operations.Select(o =>
        {
            var reel = termine ? o.TempsReelMin : FabricationService.TempsReel(of, o);
            return new
            {
                o.Id, o.Ordre, o.Libelle, o.PosteTravailId, Poste = o.PosteTravail!.Libelle, o.TempsPrevuMin, TempsReelMin = reel, o.TempsReelSaisiMin, o.Statut,
                o.CoutHoraireMachine, o.CoutHoraireMainOeuvre, o.NbOperateurs, o.Instructions,
                CoutPrevu = Montant.A3(o.TempsPrevuMin / 60 * (o.CoutHoraireMachine + o.CoutHoraireMainOeuvre * o.NbOperateurs)),
                CoutReel = termine ? o.CoutMachine + o.CoutMainOeuvre : Montant.A3(reel / 60 * (o.CoutHoraireMachine + o.CoutHoraireMainOeuvre * o.NbOperateurs)),
                Pointages = of.Temps.Where(t => t.OperationOfId == o.Id).OrderBy(t => t.Debut).Select(t => new { t.Id, t.Operateur, t.Debut, t.Fin, t.Minutes, t.Notes }),
                MonChrono = of.Temps.Where(t => t.OperationOfId == o.Id && t.Fin == null && t.Operateur == Login).Select(t => (int?)t.Id).FirstOrDefault()
            };
        }).ToList();
        var comps = of.Composants.Select(c =>
        {
            var cu = termine ? c.CoutUnitaire : (c.Article!.CoutMoyen > 0 ? c.Article.CoutMoyen : c.Article.DernierPrixAchat > 0 ? c.Article.DernierPrixAchat : c.Article.PrixAchatHt);
            var d = dispo.GetValueOrDefault(c.ArticleId);
            return new
            {
                c.Id, c.ArticleId, c.Article!.Code, c.Article.Designation, Unite = c.Article.Unite?.Code, Suivi = c.Article.Suivi, Stockable = c.Article.Stockable,
                c.QuantitePrevue, c.QuantiteConsommee, c.LotId, Lot = c.LotId == null ? null : lots.GetValueOrDefault(c.LotId.Value), c.NumerosSerie,
                Disponible = d, Manque = c.Article.Stockable && !termine && d < c.QuantitePrevue, CoutUnitaire = Montant.A3(cu),
                CoutTotal = termine ? c.CoutTotal : Montant.A3(cu * c.QuantitePrevue)
            };
        }).ToList();
        var coutComp = termine ? of.CoutComposants : comps.Sum(c => c.CoutTotal);
        var coutTemps = ops.Sum(o => o.CoutReel);
        var frais = of.Frais.Sum(f => f.Montant);
        return new
        {
            of.Id, of.Numero, of.Statut, of.ArticleId, Article = new { of.Article!.Id, of.Article.Code, of.Article.Designation, Unite = of.Article.Unite?.Code, of.Article.Suivi },
            of.NomenclatureId, Nomenclature = of.Nomenclature == null ? null : of.Nomenclature.Code + " — " + of.Nomenclature.Libelle,
            of.Quantite, of.QuantiteProduite, of.QuantiteRebut, of.DepotComposantsId, of.DepotProduitId, of.ZoneProduitId,
            DepotComposants = depots.GetValueOrDefault(of.DepotComposantsId), DepotProduit = depots.GetValueOrDefault(of.DepotProduitId),
            of.DatePrevue, of.DateDebut, of.DateFin, of.Priorite, of.Responsable, of.Origine, of.NumeroLot, of.DateExpiration, of.NumerosSerie, of.Notes, of.Utilisateur, of.CreeLe,
            Composants = comps, Operations = ops,
            Frais = of.Frais.OrderBy(f => f.Date).Select(f => new { f.Id, f.Date, f.Libelle, f.Montant, f.Reference }),
            Couts = new
            {
                Prevu = of.CoutPrevu, PrevuUnitaire = of.Quantite > 0 ? Montant.A3(of.CoutPrevu / of.Quantite) : 0,
                Composants = coutComp, Machine = termine ? of.CoutMachine : Montant.A3(ops.Sum(o => o.TempsReelMin / 60 * o.CoutHoraireMachine)),
                MainOeuvre = termine ? of.CoutMainOeuvre : Montant.A3(ops.Sum(o => o.TempsReelMin / 60 * o.CoutHoraireMainOeuvre * o.NbOperateurs)),
                Frais = frais, Total = termine ? of.CoutTotal : Montant.A3(coutComp + coutTemps + frais),
                Unitaire = termine ? of.CoutUnitaire : (of.Quantite > 0 ? Montant.A3((coutComp + coutTemps + frais) / of.Quantite) : 0),
                TempsPrevuMin = ops.Sum(o => o.TempsPrevuMin), TempsReelMin = ops.Sum(o => o.TempsReelMin), Definitif = termine
            },
            Mouvements = await db.Mouvements.AsNoTracking().Where(m => m.OrdreFabricationId == id).OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.Date, m.Type, Article = m.Article!.Code, m.Quantite, m.CoutUnitaire, Lot = m.Lot!.Numero, Serie = m.NumeroSerie!.Numero }).ToListAsync()
        };
    }

    [HttpPost("ordres")]
    public async Task<object> Creer(OrdreSaisie s) { var o = await service.Creer(s, Login); return new { o.Id, o.Numero }; }

    [HttpPut("ordres/{id:int}")]
    public async Task<object> Modifier(int id, OrdreSaisie s) { var o = await service.Modifier(id, s); return new { o.Id, o.Numero }; }

    [HttpDelete("ordres/{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/confirmer")]
    public async Task<IActionResult> Confirmer(int id) { await service.Confirmer(id); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/demarrer")]
    public async Task<IActionResult> Demarrer(int id) { await service.Demarrer(id); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/annuler")]
    public async Task<IActionResult> Annuler(int id) { await service.Annuler(id); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/terminer")]
    public async Task<object> Terminer(int id, TerminaisonOf s) { var o = await service.Terminer(id, s); return new { o.Id, o.CoutTotal, o.CoutUnitaire }; }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/operations/{opId:int}/demarrer")]
    public async Task<object> DemarrerOperation(int id, int opId) { var t = await service.DemarrerOperation(id, opId, Login); return new { t.Id }; }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/operations/{opId:int}/statut")]
    public async Task<IActionResult> StatutOperation(int id, int opId, StatutOperationSaisie s) { await service.MarquerOperation(id, opId, s.Statut); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/temps/{tempsId:int}/arreter")]
    public async Task<IActionResult> ArreterOperation(int id, int tempsId, bool terminer = false) { await service.ArreterOperation(id, tempsId, terminer); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/temps")]
    public async Task<IActionResult> AjouterTemps(int id, TempsSaisie s) { await service.AjouterTemps(id, s, Login); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpDelete("ordres/{id:int}/temps/{tempsId:int}")]
    public async Task<IActionResult> SupprimerTemps(int id, int tempsId) { await service.SupprimerTemps(id, tempsId); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpPost("ordres/{id:int}/frais")]
    public async Task<IActionResult> AjouterFrais(int id, FraisSaisie s) { await service.AjouterFrais(id, s); return NoContent(); }

    [Droit(ActionDroit.Modifier), HttpDelete("ordres/{id:int}/frais/{fraisId:int}")]
    public async Task<IActionResult> SupprimerFrais(int id, int fraisId) { await service.SupprimerFrais(id, fraisId); return NoContent(); }

    /// <summary>Charge des postes : temps restant prévu des ordres non terminés comparé à la capacité journalière.</summary>
    [HttpGet("charge")]
    public async Task<object> Charge()
    {
        var ops = await db.OperationsOf.AsNoTracking()
            .Where(o => o.Statut != StatutOperationOf.Terminee && db.OrdresFabrication.Any(f => f.Id == o.OrdreFabricationId
                && (f.Statut == StatutOrdreFabrication.Confirme || f.Statut == StatutOrdreFabrication.EnCours || f.Statut == StatutOrdreFabrication.Brouillon)))
            .GroupBy(o => o.PosteTravailId).Select(g => new { PosteId = g.Key, Minutes = g.Sum(x => x.TempsPrevuMin), Operations = g.Count() }).ToListAsync();
        var postes = await db.PostesTravail.AsNoTracking().Where(p => p.Actif).OrderBy(p => p.Code).ToListAsync();
        return postes.Select(p =>
        {
            var c = ops.FirstOrDefault(x => x.PosteId == p.Id);
            var h = (c?.Minutes ?? 0) / 60;
            return new { p.Id, p.Code, p.Libelle, Heures = Math.Round(h, 1), Operations = c?.Operations ?? 0, p.CapaciteHeuresJour,
                Jours = p.CapaciteHeuresJour > 0 ? Math.Round(h / p.CapaciteHeuresJour, 1) : 0 };
        });
    }
}
