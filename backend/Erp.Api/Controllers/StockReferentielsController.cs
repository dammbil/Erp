using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

[ApiController]
[Route("api/depots")]
[Module(Modules.Depots)]
public class DepotsController(ErpDbContext db, AccesDepots acces, SequenceService sequences) : ControllerBase
{
    /// <summary>Dépôts accessibles à l'utilisateur connecté.</summary>
    [HttpGet]
    public async Task<List<Depot>> Liste(bool? actif) =>
        await (await acces.FiltrerDepots(db.Depots.AsNoTracking().Include(d => d.Zones.OrderBy(z => z.Code))))
            .Where(d => actif == null || d.Actif == actif).OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Code).ToListAsync();

    [HttpPost]
    public async Task<Depot> Creer(Depot d)
    {
        d.Id = 0;
        foreach (var z in d.Zones) z.Id = 0;
        await using var tx = await db.Database.BeginTransactionAsync();
        d.Code = await sequences.Code("DEP", d.Code, c => db.Depots.AnyAsync(x => x.Code == c));
        await CoderZones(d, d.Zones);
        if (d.ParDefaut) await db.Depots.ExecuteUpdateAsync(x => x.SetProperty(p => p.ParDefaut, false));
        db.Depots.Add(d);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return d;
    }

    /// <summary>Codes des zones nouvelles (séquence ZON, jeton {DEP}) ; unicité par dépôt.</summary>
    async Task CoderZones(Depot d, IEnumerable<Zone> zones)
    {
        var jetons = new Dictionary<string, string> { ["DEP"] = d.Code };
        var pris = d.Zones.Where(z => !string.IsNullOrWhiteSpace(z.Code)).Select(z => z.Code.Trim().ToUpperInvariant()).ToList();
        foreach (var z in zones.Where(z => z.Id == 0))
        {
            var saisi = z.Code;
            pris.Remove((saisi ?? "").Trim().ToUpperInvariant());
            z.Code = await sequences.Code("ZON", saisi, c => Task.FromResult(pris.Contains(c.ToUpperInvariant())), jetons);
            pris.Add(z.Code.ToUpperInvariant());
        }
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Depot>> Modifier(int id, Depot saisie)
    {
        var d = await db.Depots.Include(x => x.Zones).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (saisie.ParDefaut && !d.ParDefaut) await db.Depots.ExecuteUpdateAsync(x => x.SetProperty(p => p.ParDefaut, false));
        saisie.Id = id;
        if (string.IsNullOrWhiteSpace(saisie.Code) || await sequences.Mode("DEP") == ModeCodification.Automatique) saisie.Code = d.Code;
        else if (await db.Depots.AnyAsync(x => x.Code == saisie.Code && x.Id != id)) throw new ErreurMetier($"Le code {saisie.Code} existe déjà.");
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Entry(d).CurrentValues.SetValues(saisie);
        var nouvelles = saisie.Zones.Where(s => s.Id == 0 || d.Zones.All(z => z.Id != s.Id)).ToList();
        foreach (var s in nouvelles) s.Id = 0;
        await CoderZones(d, nouvelles);
        foreach (var z in d.Zones.Where(z => saisie.Zones.All(s => s.Id != z.Id)).ToList())
        {
            if (await db.Stocks.AnyAsync(s => s.ZoneId == z.Id && s.Quantite != 0))
                throw new ErreurMetier($"La zone {z.Code} contient du stock : désactivez-la plutôt.");
            db.Zones.Remove(z);
        }
        foreach (var s in saisie.Zones)
        {
            var z = d.Zones.FirstOrDefault(x => x.Id == s.Id && s.Id != 0);
            s.DepotId = id;
            if (z != null) { if (string.IsNullOrWhiteSpace(s.Code)) s.Code = z.Code; db.Entry(z).CurrentValues.SetValues(s); } else { s.Id = 0; d.Zones.Add(s); }
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return d;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var d = await db.Depots.Include(x => x.Zones).FirstOrDefaultAsync(x => x.Id == id);
        if (d == null) return NotFound();
        if (await db.Mouvements.AnyAsync(m => m.DepotId == id) || await db.Documents.AnyAsync(x => x.DepotId == id)
            || await db.Stocks.AnyAsync(x => x.DepotId == id && x.Quantite != 0) || await db.TicketsPos.AnyAsync(x => x.DepotId == id)
            || await db.OrdresFabrication.AnyAsync(o => o.DepotComposantsId == id || o.DepotProduitId == id)
            || await db.BonsCommande.AnyAsync(b => b.DepotId == id))
        {
            d.Actif = false;
            await db.SaveChangesAsync();
            return Ok(new { message = "Dépôt utilisé : il a été désactivé." });
        }
        db.Depots.Remove(d);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController]
[Route("api/attributs")]
[Module(Modules.Articles)]
public class AttributsController(ErpDbContext db, SequenceService sequences) : ControllerBase
{
    [HttpGet]
    public Task<List<Attribut>> Liste() =>
        db.Attributs.AsNoTracking().Include(a => a.Valeurs.OrderBy(v => v.Ordre)).OrderBy(a => a.Ordre).ToListAsync();

    [HttpPost]
    public async Task<Attribut> Creer(Attribut a)
    {
        a.Id = 0;
        foreach (var v in a.Valeurs) v.Id = 0;
        a.Code = await sequences.Code("ATT", a.Code, c => db.Attributs.AnyAsync(x => x.Code == c));
        db.Attributs.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<Attribut>> Modifier(int id, Attribut saisie)
    {
        var a = await db.Attributs.Include(x => x.Valeurs).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return NotFound();
        saisie.Id = id;
        if (string.IsNullOrWhiteSpace(saisie.Code) || await sequences.Mode("ATT") == ModeCodification.Automatique) saisie.Code = a.Code;
        db.Entry(a).CurrentValues.SetValues(saisie);
        foreach (var v in a.Valeurs.Where(v => saisie.Valeurs.All(s => s.Id != v.Id)).ToList())
        {
            if (await db.ArticleVarianteValeurs.AnyAsync(x => x.AttributValeurId == v.Id))
                throw new ErreurMetier($"La valeur « {v.Libelle} » est utilisée par des variantes.");
            db.AttributValeurs.Remove(v);
        }
        foreach (var s in saisie.Valeurs)
        {
            var v = a.Valeurs.FirstOrDefault(x => x.Id == s.Id && s.Id != 0);
            s.AttributId = id;
            if (v != null) db.Entry(v).CurrentValues.SetValues(s); else { s.Id = 0; a.Valeurs.Add(s); }
        }
        await db.SaveChangesAsync();
        return a;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        if (await db.ArticleAttributs.AnyAsync(x => x.AttributId == id)) throw new ErreurMetier("Attribut utilisé par des articles.");
        await db.Attributs.Where(x => x.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}

/// <param name="Titulaire">Vrai : l'utilisateur est le titulaire de la caisse (sa caisse par défaut) ; faux : caisse partagée avec lui.</param>
public record CaisseAffectee(int CaisseId, bool Titulaire);
public record UtilisateurSaisie(string Login, string NomComplet, RoleUtilisateur Role, bool Actif, bool TousDepots, List<int> DepotIds, string? MotDePasse,
    int? ProfilId = null, List<CaisseAffectee>? Caisses = null, List<int>? ProfilIds = null);

[ApiController]
[Route("api/utilisateurs")]
[Module(Modules.Utilisateurs)]
public class UtilisateursController(ErpDbContext db, Droits droits) : ControllerBase
{
    static readonly Microsoft.AspNetCore.Identity.PasswordHasher<Utilisateur> Hasher = new();

    [HttpGet]
    public async Task<object> Liste() => await db.Utilisateurs.AsNoTracking().OrderBy(u => u.Login).Select(u => new
    {
        u.Id, u.Login, u.NomComplet, u.Role, u.Actif, u.TousDepots, DepotIds = u.Depots.Select(d => d.DepotId).ToList(), u.ProfilId,
        ProfilIds = (u.ProfilId == null ? new List<int>() : new List<int> { u.ProfilId.Value }).Concat(u.ProfilsSupplementaires.Select(x => x.ProfilId)).ToList(),
        Profil = u.Profil != null ? u.Profil.Nom : null,
        Profils = (u.Profil == null ? new List<string>() : new List<string> { u.Profil.Nom }).Concat(u.ProfilsSupplementaires.Select(x => x.Profil!.Nom)).ToList(),
        Caisses = db.Caisses.Where(c => c.ResponsableId == u.Id || c.Utilisateurs.Any(x => x.UtilisateurId == u.Id))
            .Select(c => new { CaisseId = c.Id, Titulaire = c.ResponsableId == u.Id }).ToList()
    }).ToListAsync();

    /// <summary>Caisses proposées dans la fiche utilisateur (avec leur titulaire actuel).</summary>
    [HttpGet("caisses")]
    public async Task<object> Caisses() => await db.Caisses.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code)
        .Select(c => new { c.Id, c.Code, c.Libelle, c.ResponsableId, Responsable = c.Responsable == null ? null : c.Responsable.NomComplet }).ToListAsync();

    /// <summary>Titulaire / partage des caisses pour cet utilisateur (un titulaire par caisse : il remplace l'ancien).</summary>
    async Task AffecterCaisses(int userId, List<CaisseAffectee>? liste)
    {
        if (liste == null) return;
        var caisses = await db.Caisses.Include(c => c.Utilisateurs).ToListAsync();
        foreach (var c in caisses)
        {
            var a = liste.FirstOrDefault(x => x.CaisseId == c.Id);
            if (a?.Titulaire == true) c.ResponsableId = userId;
            else if (c.ResponsableId == userId) c.ResponsableId = null;
            var partage = a != null && !a.Titulaire;
            var ligne = c.Utilisateurs.FirstOrDefault(x => x.UtilisateurId == userId);
            if (partage && ligne == null) c.Utilisateurs.Add(new CaisseUtilisateur { UtilisateurId = userId });
            if (!partage && ligne != null) c.Utilisateurs.Remove(ligne);
        }
        await db.SaveChangesAsync();
    }

    async Task Appliquer(Utilisateur u, UtilisateurSaisie s)
    {
        if (string.IsNullOrWhiteSpace(s.Login)) throw new ErreurMetier("Identifiant obligatoire.");
        if (await db.Utilisateurs.AnyAsync(x => x.Login == s.Login && x.Id != u.Id)) throw new ErreurMetier("Cet identifiant existe déjà.");
        // Seul un administrateur peut créer ou modifier un administrateur ; personne ne change ses propres droits
        var admin = await droits.EstAdmin();
        if (!admin && (s.Role == RoleUtilisateur.Admin || u.Role == RoleUtilisateur.Admin))
            throw new ErreurDroit("Seul un administrateur peut gérer un compte administrateur.");
        // Profils : liste (le premier est le profil principal) ; ProfilId seul reste accepté (anciens clients)
        var ids = (s.ProfilIds is { Count: > 0 } ? s.ProfilIds : s.ProfilId is { } pid ? [pid] : []).Distinct().ToList();
        var actuels = (u.ProfilId == null ? new List<int>() : [u.ProfilId.Value]).Concat(u.ProfilsSupplementaires.Select(x => x.ProfilId)).ToHashSet();
        if (u.Login == User.Identity?.Name && !admin && (!actuels.SetEquals(ids) || s.Role != u.Role))
            throw new ErreurDroit("Vous ne pouvez pas modifier vos propres droits.");
        if (s.Role != RoleUtilisateur.Admin && ids.Count == 0)
            throw new ErreurMetier("Choisissez au moins un profil de droits pour l'utilisateur.");
        if (ids.Count > 0 && await db.Profils.CountAsync(p => ids.Contains(p.Id)) != ids.Count) throw new ErreurMetier("Profil introuvable.");
        u.Login = s.Login.Trim(); u.NomComplet = s.NomComplet; u.Role = s.Role; u.Actif = s.Actif;
        var admin2 = s.Role == RoleUtilisateur.Admin;
        u.ProfilId = admin2 ? null : ids[0];
        db.UtilisateurProfils.RemoveRange(u.ProfilsSupplementaires);
        u.ProfilsSupplementaires = admin2 ? new() : ids.Skip(1).Select(i => new UtilisateurProfil { ProfilId = i }).ToList();
        u.TousDepots = s.Role == RoleUtilisateur.Admin || s.TousDepots;
        if (!u.TousDepots && s.DepotIds.Count == 0) throw new ErreurMetier("Affectez au moins un dépôt (ou cochez « tous les dépôts »).");
        db.UtilisateurDepots.RemoveRange(u.Depots);
        u.Depots = u.TousDepots ? new() : s.DepotIds.Distinct().Select(d => new UtilisateurDepot { DepotId = d }).ToList();
        if (!string.IsNullOrEmpty(s.MotDePasse))
        {
            if (s.MotDePasse.Length < 8) throw new ErreurMetier("Mot de passe : 8 caractères minimum.");
            u.PasswordHash = Hasher.HashPassword(u, s.MotDePasse);
            // Mot de passe fixé par un autre (connu de lui) : l'utilisateur le change à sa prochaine connexion
            u.MotDePasseAChanger = u.Id.ToString() != User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        }
        else if (u.Id == 0) throw new ErreurMetier("Mot de passe obligatoire.");
    }

    [HttpPost]
    public async Task<object> Creer(UtilisateurSaisie s)
    {
        var u = new Utilisateur();
        await Appliquer(u, s);
        db.Utilisateurs.Add(u);
        await db.SaveChangesAsync();
        await AffecterCaisses(u.Id, s.Caisses);
        return new { u.Id };
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modifier(int id, UtilisateurSaisie s)
    {
        var u = await db.Utilisateurs.Include(x => x.Depots).Include(x => x.ProfilsSupplementaires).FirstOrDefaultAsync(x => x.Id == id);
        if (u == null) return NotFound();
        if (u.Login == User.Identity?.Name && u.Role == RoleUtilisateur.Admin && (s.Role != RoleUtilisateur.Admin || !s.Actif))
            throw new ErreurMetier("Vous ne pouvez pas retirer vos propres droits d'administrateur.");
        var moi = u.Login == User.Identity?.Name;
        await Appliquer(u, s);
        await db.SaveChangesAsync();
        await AffecterCaisses(u.Id, s.Caisses);
        // Son propre mot de passe changé ici : les autres sessions sont fermées, celle-ci est renouvelée
        if (moi && !string.IsNullOrEmpty(s.MotDePasse)) await SessionConnexion.Ouvrir(HttpContext, u, false);
        return NoContent();
    }
}

public record ProfilDroitSaisie(string Module, bool Lire, bool Creer, bool Modifier, bool Supprimer);
public record ProfilSaisie(string Nom, string? Description, List<ProfilDroitSaisie> Droits);

/// <summary>Profils de droits : réservés aux administrateurs (un profil ne peut pas s'accorder lui-même des droits).</summary>
[ApiController]
[Route("api/profils")]
[Module(Modules.Utilisateurs)]
public class ProfilsController(ErpDbContext db, Droits droits) : ControllerBase
{
    async Task Admin()
    {
        if (!await droits.EstAdmin()) throw new ErreurDroit("Seul un administrateur gère les profils de droits.");
    }

    [HttpGet]
    public async Task<object> Liste() => await db.Profils.AsNoTracking().OrderBy(p => p.Nom).Select(p => new
    {
        p.Id, p.Nom, p.Description,
        Droits = p.Droits.Select(d => new { d.Module, d.Lire, d.Creer, d.Modifier, d.Supprimer }).ToList(),
        NbUtilisateurs = db.Utilisateurs.Count(u => u.ProfilId == p.Id || u.ProfilsSupplementaires.Any(x => x.ProfilId == p.Id))
    }).ToListAsync();

    /// <summary>Modules soumis à droits et actions possibles.</summary>
    [HttpGet("modules")]
    public async Task<object> ListeModules()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        return Modules.Tous.Select(m => new
        {
            m.Code, m.Libelle, m.Groupe, Actions = m.Actions.Select(a => a.ToString()), Activable = m.Activation != null,
            Aide = Modules.Aide.GetValueOrDefault(m.Code),
            Actif = m.Activation == null || typeof(Parametres).GetProperty(m.Activation)?.GetValue(p) is true
        });
    }

    static void Appliquer(Profil p, ProfilSaisie s)
    {
        if (string.IsNullOrWhiteSpace(s.Nom)) throw new ErreurMetier("Le nom du profil est obligatoire.");
        p.Nom = s.Nom.Trim(); p.Description = s.Description;
        p.Droits.Clear();
        foreach (var d in s.Droits.Where(d => Modules.Existe(d.Module) && (d.Lire || d.Creer || d.Modifier || d.Supprimer)).GroupBy(d => d.Module))
        {
            var m = Modules.Tous.First(x => x.Code == d.Key);
            bool Ok(ActionDroit a, bool v) => v && m.Actions.Contains(a);
            p.Droits.Add(new ProfilDroit
            {
                Module = d.Key,
                Creer = d.Any(x => Ok(ActionDroit.Creer, x.Creer)), Modifier = d.Any(x => Ok(ActionDroit.Modifier, x.Modifier)),
                Supprimer = d.Any(x => Ok(ActionDroit.Supprimer, x.Supprimer)),
                Lire = true, // écrire suppose de pouvoir lire
            });
        }
    }

    [HttpPost]
    public async Task<object> Creer(ProfilSaisie s)
    {
        await Admin();
        if (await db.Profils.AnyAsync(p => p.Nom == s.Nom.Trim())) throw new ErreurMetier("Ce nom de profil existe déjà.");
        var p = new Profil();
        Appliquer(p, s);
        db.Profils.Add(p);
        await db.SaveChangesAsync();
        return new { p.Id };
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Modifier(int id, ProfilSaisie s)
    {
        await Admin();
        var p = await db.Profils.Include(x => x.Droits).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Profil introuvable.");
        if (await db.Profils.AnyAsync(x => x.Nom == s.Nom.Trim() && x.Id != id)) throw new ErreurMetier("Ce nom de profil existe déjà.");
        db.ProfilDroits.RemoveRange(p.Droits);
        Appliquer(p, s);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        await Admin();
        if (await db.Utilisateurs.AnyAsync(u => u.ProfilId == id || u.ProfilsSupplementaires.Any(x => x.ProfilId == id))) throw new ErreurMetier("Ce profil est attribué à des utilisateurs : changez d'abord leur profil.");
        var p = await db.Profils.FindAsync(id) ?? throw new ErreurMetier("Profil introuvable.");
        db.Profils.Remove(p);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
