using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record LigneDemandeSaisie(int ArticleId, decimal Quantite, string? Commentaire);
public record DemandeSaisie(int DepotDemandeurId, int DepotSourceId, DateOnly Date, DateOnly? DateSouhaitee, string? Notes, List<LigneDemandeSaisie> Lignes);
public record LigneAccordee(int LigneId, decimal Quantite);
public record DecisionSaisie(List<LigneAccordee> Lignes, bool ValiderTransfert);
public record RefusSaisie(string? Motif);

/// <summary>
/// Demandes de transfert : le dépôt demandeur (affecté à l'utilisateur) sollicite un autre dépôt ;
/// un utilisateur du dépôt source (droit « modification ») accepte — quantités accordées, bon de transfert créé et
/// validé si possible — ou refuse avec un motif.
/// </summary>
[ApiController]
[Route("api/demandes-transfert")]
[Module(Modules.DemandesTransfert)]
public class DemandesTransfertController(ErpDbContext db, AccesDepots acces, SequenceService sequences, BonStockService bons) : ControllerBase
{
    /// <summary>Tous les dépôts actifs (le dépôt sollicité n'est pas forcément affecté à l'utilisateur).</summary>
    [HttpGet("depots")]
    public async Task<object> Depots() => await db.Depots.AsNoTracking().Where(d => d.Actif && !d.Virtuel).OrderBy(d => d.Code)
        .Select(d => new { d.Id, d.Code, d.Libelle }).ToListAsync();

    /// <summary><paramref name="vue"/> : « mes » (demandes de mes dépôts), « a-traiter » (demandes adressées à mes dépôts), « toutes ».</summary>
    [HttpGet]
    public async Task<object> Liste(string vue = "mes", StatutDemandeTransfert? statut = null)
    {
        var mes = await acces.Depots();
        var q = db.DemandesTransfert.AsNoTracking().AsQueryable();
        q = vue switch
        {
            "a-traiter" => q.Where(d => d.Statut != StatutDemandeTransfert.Brouillon && (mes == null || mes.Contains(d.DepotSourceId))),
            "toutes" => q.Where(d => mes == null || mes.Contains(d.DepotSourceId) || mes.Contains(d.DepotDemandeurId)),
            _ => q.Where(d => mes == null || mes.Contains(d.DepotDemandeurId)),
        };
        if (statut != null) q = q.Where(d => d.Statut == statut);
        return await q.OrderByDescending(d => d.Id).Take(500).Select(d => new
        {
            d.Id, d.Numero, d.Date, d.DateSouhaitee, d.Statut, d.Demandeur, d.Valideur, d.DecideeLe, d.MotifRefus, d.BonStockId,
            Demandeur_ = d.DepotDemandeur!.Libelle, Source = d.DepotSource!.Libelle, NbLignes = d.Lignes.Count,
            Bon = db.BonsStock.Where(b => b.Id == d.BonStockId).Select(b => new { b.Numero, b.Statut }).FirstOrDefault()
        }).ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var d = await db.DemandesTransfert.AsNoTracking().Include(x => x.DepotDemandeur).Include(x => x.DepotSource)
            .Include(x => x.Lignes).ThenInclude(l => l.Article).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        var mes = await acces.Depots();
        if (mes != null && !mes.Contains(d.DepotDemandeurId) && !mes.Contains(d.DepotSourceId)) throw new ErreurDroit("Cette demande ne concerne pas vos dépôts.");
        var ids = d.Lignes.Select(l => l.ArticleId).ToList();
        // Disponible au dépôt sollicité et au dépôt demandeur, pour décider des quantités
        var stocks = await db.Stocks.AsNoTracking().Where(s => ids.Contains(s.ArticleId) && (s.DepotId == d.DepotSourceId || s.DepotId == d.DepotDemandeurId))
            .GroupBy(s => new { s.ArticleId, s.DepotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, Q = g.Sum(s => s.Quantite) }).ToListAsync();
        return new
        {
            d.Id, d.Numero, d.Date, d.DateSouhaitee, d.Statut, d.Demandeur, d.EnvoyeeLe, d.Valideur, d.DecideeLe, d.MotifRefus, d.Notes, d.BonStockId,
            d.DepotDemandeurId, DepotDemandeur = d.DepotDemandeur!.Libelle, d.DepotSourceId, DepotSource = d.DepotSource!.Libelle,
            PeutDemander = mes == null || mes.Contains(d.DepotDemandeurId),
            PeutDecider = (mes == null || mes.Contains(d.DepotSourceId)) && await PeutValider(),
            Bon = await db.BonsStock.Where(b => b.Id == d.BonStockId).Select(b => new { b.Id, b.Numero, b.Statut }).FirstOrDefaultAsync(),
            Lignes = d.Lignes.OrderBy(l => l.Ordre).Select(l => new
            {
                l.Id, l.ArticleId, l.Article!.Code, l.Article.Designation, l.Article.Suivi, l.QuantiteDemandee, l.QuantiteAccordee, l.Commentaire,
                StockSource = stocks.Where(s => s.ArticleId == l.ArticleId && s.DepotId == d.DepotSourceId).Sum(s => s.Q),
                StockDemandeur = stocks.Where(s => s.ArticleId == l.ArticleId && s.DepotId == d.DepotDemandeurId).Sum(s => s.Q),
            })
        };
    }

    Task<bool> PeutValider() => HttpContext.RequestServices.GetRequiredService<Droits>().Peut(Modules.DemandesTransfert, ActionDroit.Modifier);

    async Task Appliquer(DemandeTransfert d, DemandeSaisie s)
    {
        await acces.Verifier(s.DepotDemandeurId);
        if (s.DepotSourceId == s.DepotDemandeurId) throw new ErreurMetier("Le dépôt sollicité doit être différent du vôtre.");
        if (!await db.Depots.AnyAsync(x => x.Id == s.DepotSourceId && x.Actif && !x.Virtuel)) throw new ErreurMetier("Dépôt sollicité introuvable.");
        var lignes = s.Lignes.Where(l => l.Quantite > 0).ToList();
        if (lignes.Count == 0) throw new ErreurMetier("Ajoutez au moins un article.");
        var ids = lignes.Select(l => l.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        if (arts.Values.Any(a => !a.Stockable || a.EstModele)) throw new ErreurMetier("Seuls les articles gérés en stock se transfèrent.");
        d.DepotDemandeurId = s.DepotDemandeurId; d.DepotSourceId = s.DepotSourceId; d.Date = s.Date; d.DateSouhaitee = s.DateSouhaitee; d.Notes = s.Notes;
        db.LignesDemandeTransfert.RemoveRange(d.Lignes);
        d.Lignes = lignes.Select((l, i) => new LigneDemandeTransfert { Ordre = i + 1, ArticleId = l.ArticleId, QuantiteDemandee = l.Quantite, Commentaire = l.Commentaire }).ToList();
    }

    [HttpPost]
    public async Task<object> Creer(DemandeSaisie s)
    {
        var d = new DemandeTransfert { Demandeur = acces.Login };
        await Appliquer(d, s);
        d.Numero = await sequences.Suivant("DTR", s.Date);
        db.DemandesTransfert.Add(d);
        await db.SaveChangesAsync();
        return new { d.Id, d.Numero };
    }

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, DemandeSaisie s)
    {
        var d = await db.DemandesTransfert.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut != StatutDemandeTransfert.Brouillon) throw new ErreurMetier("Seule une demande en brouillon se modifie.");
        await Appliquer(d, s);
        await db.SaveChangesAsync();
        return new { d.Id, d.Numero };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var d = await db.DemandesTransfert.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await acces.Verifier(d.DepotDemandeurId);
        if (d.Statut != StatutDemandeTransfert.Brouillon) throw new ErreurMetier("Seule une demande en brouillon se supprime ; sinon annulez-la.");
        db.DemandesTransfert.Remove(d);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [Droit(ActionDroit.Creer), HttpPost("{id:int}/envoyer")]
    public async Task<object> Envoyer(int id)
    {
        var d = await db.DemandesTransfert.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await acces.Verifier(d.DepotDemandeurId);
        if (d.Statut != StatutDemandeTransfert.Brouillon) throw new ErreurMetier("Demande déjà envoyée.");
        if (d.Lignes.Count == 0) throw new ErreurMetier("La demande est vide.");
        d.Statut = StatutDemandeTransfert.Envoyee;
        d.EnvoyeeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new { d.Id, d.Statut };
    }

    /// <summary>Le demandeur annule une demande pas encore acceptée.</summary>
    [Droit(ActionDroit.Creer), HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id)
    {
        var d = await db.DemandesTransfert.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await acces.Verifier(d.DepotDemandeurId);
        if (d.Statut is not (StatutDemandeTransfert.Brouillon or StatutDemandeTransfert.Envoyee)) throw new ErreurMetier("Demande déjà traitée.");
        d.Statut = StatutDemandeTransfert.Annulee;
        await db.SaveChangesAsync();
        return new { d.Id, d.Statut };
    }

    /// <summary>Acceptation par le dépôt sollicité : quantités accordées, bon de transfert créé (et validé si demandé et possible).</summary>
    [Droit(ActionDroit.Modifier), HttpPost("{id:int}/accepter")]
    public async Task<object> Accepter(int id, DecisionSaisie s)
    {
        var d = await db.DemandesTransfert.Include(x => x.Lignes).ThenInclude(l => l.Article).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await acces.Verifier(d.DepotSourceId);
        if (d.Statut != StatutDemandeTransfert.Envoyee) throw new ErreurMetier("Seule une demande envoyée s'accepte.");
        foreach (var l in d.Lignes)
        {
            var q = s.Lignes.FirstOrDefault(x => x.LigneId == l.Id)?.Quantite ?? l.QuantiteDemandee;
            if (q < 0) throw new ErreurMetier("Quantité accordée négative.");
            l.QuantiteAccordee = q;
        }
        if (d.Lignes.All(l => l.QuantiteAccordee == 0)) throw new ErreurMetier("Aucune quantité accordée : refusez plutôt la demande.");
        var tx = await db.Database.BeginTransactionAsync();
        d.Statut = StatutDemandeTransfert.Acceptee;
        d.Valideur = acces.Login;
        d.DecideeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var bon = await bons.Creer(new BonStockSaisie(TypeBonStock.Transfert, DateOnly.FromDateTime(DateTime.Today), d.DepotSourceId, null, d.DepotDemandeurId, null,
            null, null, $"Demande {d.Numero}", false, d.Numero, d.Notes,
            d.Lignes.Where(l => l.QuantiteAccordee > 0).Select(l => new LigneBonSaisie(l.ArticleId, null, l.Article!.Designation, null, l.QuantiteAccordee!.Value, 1,
                null, null, null, null, null, null, 0, 0, null, null)).ToList(), DemandeTransfertId: d.Id));
        d.BonStockId = bon.Id;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await tx.DisposeAsync();
        string? message = null;
        if (s.ValiderTransfert)
        {
            try { await bons.Valider(bon.Id); }
            catch (ErreurMetier ex) { message = $"Bon de transfert {bon.Numero} créé en brouillon : {ex.Message} Complétez-le (lots / n° de série) puis validez-le."; }
        }
        var statut = (await db.DemandesTransfert.AsNoTracking().FirstAsync(x => x.Id == id)).Statut;
        return new { d.Id, Statut = statut, BonId = bon.Id, Bon = bon.Numero, Message = message };
    }

    [Droit(ActionDroit.Modifier), HttpPost("{id:int}/refuser")]
    public async Task<object> Refuser(int id, RefusSaisie s)
    {
        var d = await db.DemandesTransfert.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        await acces.Verifier(d.DepotSourceId);
        if (d.Statut != StatutDemandeTransfert.Envoyee) throw new ErreurMetier("Seule une demande envoyée se refuse.");
        if (string.IsNullOrWhiteSpace(s.Motif)) throw new ErreurMetier("Indiquez le motif du refus.");
        d.Statut = StatutDemandeTransfert.Refusee;
        d.Valideur = acces.Login;
        d.DecideeLe = DateTime.UtcNow;
        d.MotifRefus = s.Motif.Trim();
        await db.SaveChangesAsync();
        return new { d.Id, d.Statut };
    }
}
