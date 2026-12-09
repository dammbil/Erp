using Erp.Api.Services;
using System.Security.Claims;
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record Connexion(string Login, string MotDePasse);
public record ChangementMotDePasse(string Actuel, string Nouveau);

[ApiController]
[Route("api/auth")]
public class AuthController(ErpDbContext db) : ControllerBase
{
    static readonly PasswordHasher<Utilisateur> Hasher = new();

    /// <summary>
    /// Apparence publique (avant connexion) : nom et icône de l'application, page de connexion et coordonnées de la société
    /// choisies pour y figurer (les autres ne sont pas transmises).
    /// </summary>
    [AllowAnonymous, HttpGet("apparence")]
    public async Task<object> Apparence()
    {
        var a = await db.Apparences.AsNoTracking().FirstOrDefaultAsync() ?? new Apparence();
        var s = await db.Societes.AsNoTracking().FirstOrDefaultAsync() ?? new Societe();
        string? Si(bool montrer, string? v) => montrer && !string.IsNullOrWhiteSpace(v) ? v : null;
        var adresse = string.Join(" ", new[] { s.Adresse, s.CodePostal, s.Ville }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return new
        {
            a.NomApplication, a.Theme, a.SousTitre, a.TitreOnglet, a.IconeBase64, a.IconeDansMenu, a.CouleurMenu,
            a.ConnexionTitre, a.ConnexionMessage, a.ConnexionCouleur1, a.ConnexionCouleur2, a.ConnexionImageBase64, a.ConnexionPosition,
            Societe = new
            {
                Logo = Si(a.ConnexionLogo, s.LogoBase64), RaisonSociale = Si(a.ConnexionRaisonSociale, s.RaisonSociale),
                Adresse = Si(a.ConnexionAdresse, adresse), Telephone = Si(a.ConnexionTelephone, s.Telephone), Email = Si(a.ConnexionEmail, s.Email),
                SiteWeb = Si(a.ConnexionSiteWeb, s.SiteWeb), MatriculeFiscal = Si(a.ConnexionMatriculeFiscal, s.MatriculeFiscal),
                RegistreCommerce = Si(a.ConnexionRegistreCommerce, s.RegistreCommerce),
            }
        };
    }

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(Connexion c)
    {
        var u = await db.Utilisateurs.Include(x => x.Profil).ThenInclude(p => p!.Droits)
            .Include(x => x.ProfilsSupplementaires).ThenInclude(x => x.Profil).ThenInclude(p => p!.Droits)
            .FirstOrDefaultAsync(x => x.Login == c.Login && x.Actif);
        if (u == null || Hasher.VerifyHashedPassword(u, u.PasswordHash, c.MotDePasse) == PasswordVerificationResult.Failed)
            return Unauthorized(new { message = "Identifiant ou mot de passe incorrect." });
        var id = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new Claim(ClaimTypes.Name, u.Login),
            new Claim("nom", u.NomComplet),
            new Claim(ClaimTypes.Role, u.Role.ToString())
        }, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id),
            new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12) });
        return Ok(await Infos(u));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    async Task<object> Infos(Utilisateur u)
    {
        // Espace employé : fiche reliée au compte, si le module RH et l'espace sont actifs
        int? employeId = null;
        if (await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive)
            && (await db.ParametresRh.AsNoTracking().Select(p => (bool?)p.EspaceEmployeActif).FirstOrDefaultAsync() ?? true))
            employeId = await db.Employes.AsNoTracking().Where(e => e.UtilisateurId == u.Id && e.Statut != StatutEmploye.Sorti)
                .Select(e => (int?)e.Id).FirstOrDefaultAsync();
        return new
        {
            login = u.Login, nom = u.NomComplet, role = u.Role.ToString(), profil = string.Join(" + ", u.TousProfils().Select(p => p.Nom)),
            droits = Droits.Calculer(u.Role == RoleUtilisateur.Admin, ProfilDroit.Cumuler(u.TousProfils())),
            employeId,
        };
    }

    /// <summary>Utilisateur connecté, rôle et droits relus en base (un changement s'applique sans reconnexion).</summary>
    [HttpGet("moi")]
    public async Task<IActionResult> Moi()
    {
        var u = await db.Utilisateurs.AsNoTracking().Include(x => x.Profil).ThenInclude(p => p!.Droits)
            .Include(x => x.ProfilsSupplementaires).ThenInclude(x => x.Profil).ThenInclude(p => p!.Droits)
            .FirstOrDefaultAsync(x => x.Login == User.Identity!.Name && x.Actif);
        if (u == null) { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); return Unauthorized(); }
        return Ok(await Infos(u));
    }

    [HttpPost("mot-de-passe")]
    public async Task<IActionResult> ChangerMotDePasse(ChangementMotDePasse c)
    {
        var u = await db.Utilisateurs.FirstAsync(x => x.Login == User.Identity!.Name);
        if (Hasher.VerifyHashedPassword(u, u.PasswordHash, c.Actuel) == PasswordVerificationResult.Failed)
            return BadRequest(new { message = "Mot de passe actuel incorrect." });
        if (c.Nouveau.Length < 8) return BadRequest(new { message = "8 caractères minimum." });
        u.PasswordHash = Hasher.HashPassword(u, c.Nouveau);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
