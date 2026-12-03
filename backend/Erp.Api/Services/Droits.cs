using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Refus d'accès (HTTP 403) avec un message lisible.</summary>
public class ErreurDroit(string message) : Exception(message);

/// <summary>Module soumis à droits pour un contrôleur ou une action.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ModuleAttribute(string code) : Attribute { public string Code { get; } = code; }

/// <summary>Action exigée, quand la déduction par le verbe HTTP ne convient pas.</summary>
[AttributeUsage(AttributeTargets.Method)]
public class DroitAttribute(ActionDroit action) : Attribute { public ActionDroit Action { get; } = action; }

/// <summary>Lecture ouverte à tout utilisateur connecté (listes de choix utilisées par plusieurs modules : tiers, articles, paramètres…).</summary>
[AttributeUsage(AttributeTargets.Method)]
public class LectureLibreAttribute : Attribute;

/// <summary>Le module dépend des données (type de document, de bon) : le contrôleur vérifie lui-même avec <see cref="Droits.Exiger"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ModuleDynamiqueAttribute : Attribute;

/// <summary>Droits de l'utilisateur courant, relus en base à chaque requête (un changement de profil s'applique immédiatement).</summary>
public class Droits(ErpDbContext db, IHttpContextAccessor http)
{
    bool _charge;
    bool _admin;
    Dictionary<string, ProfilDroit> _droits = new();

    public async Task Charger()
    {
        if (_charge) return;
        _charge = true;
        var login = http.HttpContext?.User.Identity?.Name;
        var u = login == null ? null : await db.Utilisateurs.AsNoTracking().Include(x => x.Profil).ThenInclude(p => p!.Droits)
            .Include(x => x.ProfilsSupplementaires).ThenInclude(x => x.Profil).ThenInclude(p => p!.Droits)
            .FirstOrDefaultAsync(x => x.Login == login);
        if (u == null || !u.Actif) throw new ErreurDroit("Compte désactivé ou inconnu : reconnectez-vous.");
        _admin = u.Role == RoleUtilisateur.Admin;
        _droits = ProfilDroit.Cumuler(u.TousProfils());
    }

    public async Task<bool> EstAdmin() { await Charger(); return _admin; }

    public async Task<bool> Peut(string module, ActionDroit action)
    {
        await Charger();
        return _admin || (_droits.TryGetValue(module, out var d) && d.Autorise(action));
    }

    public async Task Exiger(string module, ActionDroit action)
    {
        if (await Peut(module, action)) return;
        var m = Modules.Tous.FirstOrDefault(x => x.Code == module)?.Libelle ?? module;
        var a = action switch { ActionDroit.Lire => "consulter", ActionDroit.Creer => "créer dans", ActionDroit.Modifier => "modifier dans", _ => "supprimer dans" };
        throw new ErreurDroit($"Vous n'avez pas le droit de {a} « {m} ».");
    }

    /// <summary>Droits effectifs (écran et menu).</summary>
    public async Task<Dictionary<string, object>> Effectifs() { await Charger(); return Calculer(_admin, _droits); }

    public static Dictionary<string, object> Calculer(bool admin, IReadOnlyDictionary<string, ProfilDroit> droits) =>
        Modules.Tous.ToDictionary(m => m.Code, m =>
        {
            droits.TryGetValue(m.Code, out var d);
            return (object)new
            {
                lire = admin || d?.Autorise(ActionDroit.Lire) == true,
                creer = admin || d?.Creer == true,
                modifier = admin || d?.Modifier == true,
                supprimer = admin || d?.Supprimer == true,
            };
        });

    /// <summary>Action déduite du verbe HTTP : GET lire, DELETE supprimer, PUT / PATCH modifier, POST créer (ou modifier sur une ressource existante : …/{id}/valider).</summary>
    public static ActionDroit Deduire(string methode, string? gabarit) => methode.ToUpperInvariant() switch
    {
        "GET" or "HEAD" => ActionDroit.Lire,
        "DELETE" => ActionDroit.Supprimer,
        "PUT" or "PATCH" => ActionDroit.Modifier,
        _ => gabarit != null && gabarit.Contains('{') ? ActionDroit.Modifier : ActionDroit.Creer,
    };
}

/// <summary>Contrôle global des droits par module sur chaque action d'API.</summary>
public class DroitsFilter(Droits droits) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
    {
        if (ctx.ActionDescriptor is ControllerActionDescriptor ad && ctx.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var meta = ctx.ActionDescriptor.EndpointMetadata;
            ModuleAttribute? Attr(System.Reflection.MemberInfo m) => m.GetCustomAttributes(typeof(ModuleAttribute), true).Cast<ModuleAttribute>().FirstOrDefault();
            bool Dyn(System.Reflection.MemberInfo m) => m.IsDefined(typeof(ModuleDynamiqueAttribute), true);
            // l'attribut de l'action prime sur celui du contrôleur ; « dynamique » : le contrôleur vérifie lui-même
            var module = Dyn(ad.MethodInfo) ? null : Attr(ad.MethodInfo) ?? (Dyn(ad.ControllerTypeInfo) ? null : Attr(ad.ControllerTypeInfo));
            if (module != null)
            {
                var methode = ctx.HttpContext.Request.Method;
                var action = meta.OfType<DroitAttribute>().LastOrDefault()?.Action
                             ?? Droits.Deduire(methode, ad.AttributeRouteInfo?.Template);
                var libre = action == ActionDroit.Lire && meta.OfType<LectureLibreAttribute>().Any();
                if (!libre) await droits.Exiger(module.Code, action);
                else await droits.Charger();
            }
        }
        await next();
    }
}
