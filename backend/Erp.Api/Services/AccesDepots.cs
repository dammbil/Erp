using System.Security.Claims;
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>
/// Périmètre de l'utilisateur connecté : un administrateur ou un utilisateur « tous dépôts » voit tout ;
/// les autres ne voient que leurs dépôts affectés et les articles qui s'y trouvent.
/// </summary>
public class AccesDepots(ErpDbContext db, IHttpContextAccessor http)
{
    List<int>? _depots;
    List<int>? _virtuels;
    bool? _tous;

    ClaimsPrincipal? User => http.HttpContext?.User;
    public string? Login => User?.Identity?.Name;
    public bool EstAdmin => User?.IsInRole(nameof(RoleUtilisateur.Admin)) == true;

    async Task Charger()
    {
        if (_tous != null) return;
        var id = int.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var v) ? v : 0;
        var u = await db.Utilisateurs.AsNoTracking().Include(x => x.Depots).FirstOrDefaultAsync(x => x.Id == id);
        // Hors requête HTTP (tâche de fond : reprise, récurrences) : traitement système, tous dépôts
        _tous = http.HttpContext == null || (u != null && (u.Role == RoleUtilisateur.Admin || u.TousDepots));
        _depots = u?.Depots.Select(d => d.DepotId).ToList() ?? new();
        // Dépôts techniques (matériel loué chez les clients) : accessibles à tous pour les sorties / retours de location
        _virtuels = await db.Depots.AsNoTracking().Where(d => d.Virtuel).Select(d => d.Id).ToListAsync();
    }

    public async Task<bool> TousDepots() { await Charger(); return _tous!.Value; }

    /// <summary>Identifiants des dépôts autorisés (null = tous).</summary>
    public async Task<List<int>?> Depots() { await Charger(); return _tous!.Value ? null : _depots; }

    readonly HashSet<int> _temporaires = new();

    /// <summary>Accès ponctuel à un dépôt pour cette requête (destination d'un transfert accordé sur demande).</summary>
    public void AutoriserTemporairement(int depotId) => _temporaires.Add(depotId);

    public async Task<bool> Autorise(int depotId) { await Charger(); return _tous!.Value || _depots!.Contains(depotId) || _virtuels!.Contains(depotId) || _temporaires.Contains(depotId); }

    public async Task Verifier(int? depotId)
    {
        if (depotId == null) return;
        if (!await Autorise(depotId.Value)) throw new ErreurMetier("Vous n'avez pas accès à ce dépôt.");
    }

    public async Task<IQueryable<Depot>> FiltrerDepots(IQueryable<Depot> q)
    {
        var l = await Depots();
        return l == null ? q : q.Where(d => l.Contains(d.Id));
    }

    /// <summary>
    /// Articles visibles : tous pour un accès global ; sinon les articles présents (stock ou paramétrage)
    /// dans les dépôts affectés, plus les articles non stockés (prestations).
    /// </summary>
    public async Task<IQueryable<Article>> FiltrerArticles(IQueryable<Article> q)
    {
        var l = await Depots();
        if (l == null) return q;
        return q.Where(a => !a.GereStock || a.Type == TypeArticle.Prestation
            || db.Stocks.Any(s => s.ArticleId == a.Id && l.Contains(s.DepotId) && s.Quantite != 0)
            || db.ArticleDepots.Any(x => x.ArticleId == a.Id && l.Contains(x.DepotId))
            || (a.EstModele && db.Articles.Any(v => v.ModeleId == a.Id
                && (db.Stocks.Any(s => s.ArticleId == v.Id && l.Contains(s.DepotId) && s.Quantite != 0)
                    || db.ArticleDepots.Any(x => x.ArticleId == v.Id && l.Contains(x.DepotId))))));
    }
}
