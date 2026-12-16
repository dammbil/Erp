using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Erp.Api.Services;

/// <summary>
/// Session de connexion (cookie) :
/// <list type="bullet">
/// <item>empreinte du mot de passe dans le cookie : un changement de mot de passe (par l'utilisateur, un administrateur ou le service RH)
/// ou la désactivation du compte ferme toutes les sessions ouvertes, à la requête suivante ;</item>
/// <item>mot de passe à changer (mot de passe initial connu, mot de passe temporaire) : l'API est fermée, sauf le changement du mot de passe.</item>
/// </list>
/// </summary>
public static class SessionConnexion
{
    public const string ClaimEmpreinte = "erp.mdp";
    public const string ClaimAChanger = "erp.mdp_a_changer";
    /// <summary>Mot de passe administrateur publié dans la documentation (docker-compose, .env.example) : toujours à changer.</summary>
    public const string MotDePasseParDefaut = "ChangeMe!2026";

    /// <summary>Empreinte courte du hachage : change dès que le mot de passe change, sans exposer le hachage dans le cookie.</summary>
    public static string Empreinte(string passwordHash) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)), 0, 12);

    public static bool AChanger(Utilisateur u, string motDePasseSaisi) => u.MotDePasseAChanger || motDePasseSaisi == MotDePasseParDefaut;

    public static async Task Ouvrir(HttpContext http, Utilisateur u, bool aChanger)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.Login),
            new("nom", u.NomComplet),
            new(ClaimTypes.Role, u.Role.ToString()),
            new(ClaimEmpreinte, Empreinte(u.PasswordHash)),
        };
        if (aChanger) claims.Add(new Claim(ClaimAChanger, "1"));
        var id = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id),
            new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12) });
    }

    /// <summary>Contrôle du cookie à chaque requête : compte actif et mot de passe inchangé depuis la connexion.</summary>
    public static async Task Valider(CookieValidatePrincipalContext ctx)
    {
        var login = ctx.Principal?.Identity?.Name;
        var empreinte = ctx.Principal?.FindFirst(ClaimEmpreinte)?.Value;
        var valide = false;
        if (login != null && empreinte != null)
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<ErpDbContext>();
            var hash = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == login && u.Actif).Select(u => u.PasswordHash).FirstOrDefaultAsync();
            valide = hash != null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Empreinte(hash)), Encoding.ASCII.GetBytes(empreinte));
        }
        if (!valide)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    static readonly string[] OuvertsSiAChanger = ["/api/auth/", "/api/sante"];

    /// <summary>Mot de passe à changer : toute l'API est refusée (403) sauf /api/auth (moi, mot-de-passe, logout).</summary>
    public static async Task BloquerSiAChanger(HttpContext http, RequestDelegate next)
    {
        if (http.User.HasClaim(ClaimAChanger, "1") && http.Request.Path.StartsWithSegments("/api")
            && !OuvertsSiAChanger.Any(p => http.Request.Path.Value!.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            http.Response.StatusCode = 403;
            await http.Response.WriteAsJsonAsync(new { message = "Changez votre mot de passe avant de continuer.", code = "MotDePasseAChanger" });
            return;
        }
        await next(http);
    }
}

/// <summary>
/// Protection contre les essais de mots de passe : après 5 échecs sur un identifiant, ou 50 échecs depuis une même adresse IP,
/// les connexions sont refusées (HTTP 429) pendant 15 minutes, même avec le bon mot de passe. Une connexion réussie remet à zéro
/// le compteur de l'identifiant. Compteurs en mémoire (remis à zéro au redémarrage).
/// </summary>
public class LimiteConnexions(IMemoryCache cache)
{
    public const int MaxParLogin = 5;
    public const int MaxParIp = 50;
    public static readonly TimeSpan Fenetre = TimeSpan.FromMinutes(15);

    sealed class Compteur { public int N; public DateTime Fin; }

    static string CleLogin(string login) => "connexion:login:" + login.Trim().ToLowerInvariant();
    static string CleIp(string? ip) => "connexion:ip:" + (ip ?? "?");

    /// <summary>Temps d'attente restant si l'identifiant ou l'adresse est bloqué, sinon null.</summary>
    public TimeSpan? Attente(string login, string? ip)
    {
        TimeSpan? Reste(string cle, int max) =>
            cache.TryGetValue(cle, out Compteur? c) && c != null && c.N >= max && c.Fin > DateTime.UtcNow ? c.Fin - DateTime.UtcNow : null;
        return Reste(CleLogin(login), MaxParLogin) ?? Reste(CleIp(ip), MaxParIp);
    }

    public void Echec(string login, string? ip)
    {
        Incrementer(CleLogin(login));
        Incrementer(CleIp(ip));
    }

    public void Reussite(string login) => cache.Remove(CleLogin(login));

    void Incrementer(string cle)
    {
        lock (this)
        {
            if (!cache.TryGetValue(cle, out Compteur? c) || c == null || c.Fin <= DateTime.UtcNow)
            {
                c = new Compteur { Fin = DateTime.UtcNow + Fenetre };
                cache.Set(cle, c, c.Fin);
            }
            c.N++;
        }
    }
}
