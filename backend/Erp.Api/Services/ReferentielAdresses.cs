using Erp.Api.Data;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Référentiel des adresses tenu dans Paramétrage : pays, gouvernorats et villes actifs.</summary>
public static class ReferentielAdresses
{
    /// <summary>Gouvernorats actifs du pays et leurs villes actives (null : pays sans gouvernorat, adresse en saisie libre).</summary>
    public static async Task<Coordonnees.Gouvernorat[]?> Gouvernorats(ErpDbContext db, string? pays)
    {
        var code = (pays ?? "").Trim().ToUpperInvariant();
        var g = await db.GouvernoratsReference.AsNoTracking()
            .Where(x => x.Actif && db.PaysReferences.Any(p => p.Id == x.PaysId && p.Code == code))
            .OrderBy(x => x.Nom)
            .Select(x => new { x.Nom, Villes = db.VillesReference.Where(v => v.GouvernoratId == x.Id && v.Actif).OrderBy(v => v.Nom).Select(v => v.Nom).ToList() })
            .ToListAsync();
        return g.Count == 0 ? null : g.Select(x => new Coordonnees.Gouvernorat(x.Nom, x.Villes.ToArray())).ToArray();
    }

    public static Task<bool> PaysConnu(ErpDbContext db, string code) => db.PaysReferences.AnyAsync(p => p.Code == code && p.Actif);

    /// <summary>Listes de la saisie : pays actifs, gouvernorats et villes (avec code postal), civilités, fonctions.</summary>
    public static async Task<object> Saisie(ErpDbContext db)
    {
        var pays = await db.PaysReferences.AsNoTracking().Where(p => p.Actif).OrderBy(p => p.Nom).Select(p => new { p.Id, p.Code, p.Nom }).ToListAsync();
        var gouv = await db.GouvernoratsReference.AsNoTracking().Where(g => g.Actif).OrderBy(g => g.Nom).Select(g => new { g.Id, g.PaysId, g.Nom }).ToListAsync();
        var villes = await db.VillesReference.AsNoTracking().Where(v => v.Actif).OrderBy(v => v.Nom).Select(v => new { v.GouvernoratId, v.Nom, v.CodePostal }).ToListAsync();
        var parGouv = villes.ToLookup(v => v.GouvernoratId);
        return new
        {
            Pays = pays.Select(p => new { p.Code, p.Nom }),
            Geographie = pays.Where(p => gouv.Any(g => g.PaysId == p.Id)).ToDictionary(p => p.Code, p => gouv.Where(g => g.PaysId == p.Id).Select(g => new
            {
                g.Nom,
                Villes = parGouv[g.Id].Select(v => v.Nom),
                CodesPostaux = parGouv[g.Id].Where(v => !string.IsNullOrWhiteSpace(v.CodePostal)).GroupBy(v => v.Nom).ToDictionary(x => x.Key, x => x.First().CodePostal),
            })),
            Coordonnees.Civilites,
            Coordonnees.Fonctions,
        };
    }
}
