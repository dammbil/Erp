using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>
/// Contrôles de sécurité sur l'API réelle (PostgreSQL éphémère) : comptes protégés de l'espace employé, pièces jointes,
/// blocage après échecs de connexion, fermeture des sessions au changement de mot de passe, changement obligatoire.
/// </summary>
public static class SecuriteChecks
{
    internal const string MotDePasse = "Secu-Check-2026!";

    internal sealed record Session(HttpClient Client, HttpStatusCode Statut, JsonElement Corps);

    internal static async Task<Session> Connecter(LocalApi api, string login, string motDePasse)
    {
        var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false };
        var client = new HttpClient(handler) { BaseAddress = api.BaseAddress, Timeout = TimeSpan.FromSeconds(30) };
        using var r = await client.PostAsJsonAsync("/api/auth/login", new { login, motDePasse }, LocalApi.Json);
        var texte = await r.Content.ReadAsStringAsync();
        return new Session(client, r.StatusCode, string.IsNullOrWhiteSpace(texte) ? default : JsonSerializer.Deserialize<JsonElement>(texte));
    }

    internal static async Task<int> CreerUtilisateur(LocalApi api, string login, RoleUtilisateur role, bool aChanger = false, params ProfilDroit[] droits)
    {
        await using var db = api.Db();
        var u = new Utilisateur { Login = login, NomComplet = login, Role = role, Actif = true, TousDepots = true, MotDePasseAChanger = aChanger,
            Profil = role == RoleUtilisateur.Admin ? null : new Profil { Nom = login, Droits = droits.ToList() } };
        u.PasswordHash = new PasswordHasher<Utilisateur>().HashPassword(u, MotDePasse);
        db.Utilisateurs.Add(u);
        await db.SaveChangesAsync();
        return u.Id;
    }

    static async Task<int> CreerEmploye(LocalApi api, string matricule)
    {
        await using var db = api.Db();
        var e = new Employe { Matricule = matricule, Nom = "Contrôle", Prenom = matricule };
        db.Employes.Add(e);
        await db.SaveChangesAsync();
        return e.Id;
    }

    static async Task<string> Hash(LocalApi api, string login)
    {
        await using var db = api.Db();
        return await db.Utilisateurs.Where(u => u.Login == login).Select(u => u.PasswordHash).SingleAsync();
    }

    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await CreerUtilisateur(api, "secu-rh", RoleUtilisateur.Utilisateur, false,
            new ProfilDroit { Module = Modules.Rh, Lire = true, Creer = true, Modifier = true });
        await CreerUtilisateur(api, "secu-gestion", RoleUtilisateur.Utilisateur, false,
            new ProfilDroit { Module = Modules.Utilisateurs, Lire = true, Creer = true, Modifier = true });
        var rh = await Connecter(api, "secu-rh", MotDePasse);
        CheckSuite.Equal(HttpStatusCode.OK, rh.Statut, "Connexion du compte RH de contrôle");

        await suite.Check("Sécurité / le service RH ne peut pas relier ni changer le mot de passe du compte administrateur", async () =>
        {
            var avant = await Hash(api, LocalApi.AdminLogin);
            var employe = await CreerEmploye(api, "SECU-001");
            var r = await ApiResponse.Send(rh.Client, HttpMethod.Post, $"/rh/employes/{employe}/acces-espace",
                new { login = LocalApi.AdminLogin.ToUpperInvariant(), motDePasse = "Pirate-2026!" });
            CheckSuite.True(!r.Ok, $"Liaison du compte administrateur acceptée : {r.Raw}");
            CheckSuite.Equal(avant, await Hash(api, LocalApi.AdminLogin), "Mot de passe administrateur");
            await using var db = api.Db();
            CheckSuite.Equal<int?>(null, await db.Employes.Where(e => e.Id == employe).Select(e => e.UtilisateurId).SingleAsync(), "Employé relié");
        });

        await suite.Check("Sécurité / le service RH ne peut pas s'approprier un compte existant doté de droits", async () =>
        {
            var avant = await Hash(api, "secu-gestion");
            var employe = await CreerEmploye(api, "SECU-002");
            var r = await ApiResponse.Send(rh.Client, HttpMethod.Post, $"/rh/employes/{employe}/acces-espace",
                new { login = "secu-gestion", motDePasse = "Pirate-2026!" });
            CheckSuite.True(!r.Ok, $"Liaison d'un compte existant acceptée : {r.Raw}");
            CheckSuite.Equal(avant, await Hash(api, "secu-gestion"), "Mot de passe du compte existant");
        });

        await suite.Check("Sécurité / la fiche employé ne relie pas de compte (UtilisateurId ignoré)", async () =>
        {
            await using var db = api.Db();
            var adminId = await db.Utilisateurs.Where(u => u.Login == LocalApi.AdminLogin).Select(u => u.Id).SingleAsync();
            var employe = await CreerEmploye(api, "SECU-003");
            var fiche = await db.Employes.AsNoTracking().SingleAsync(x => x.Id == employe);
            fiche.UtilisateurId = adminId;
            (await ApiResponse.Send(rh.Client, HttpMethod.Put, $"/rh/employes/{employe}", fiche)).RequireSuccess();
            await using var db2 = api.Db();
            CheckSuite.Equal<int?>(null, await db2.Employes.Where(x => x.Id == employe).Select(x => x.UtilisateurId).SingleAsync(), "Employé relié par la fiche");
        });

        await suite.Check("Sécurité / une pièce jointe XML n'est jamais affichée dans le navigateur", async () =>
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent("Tier"), "entite");
            form.Add(new StringContent("1"), "id");
            var xml = new ByteArrayContent("<html xmlns=\"http://www.w3.org/1999/xhtml\"><script>alert(1)</script></html>"u8.ToArray());
            xml.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/xml");
            form.Add(xml, "fichier", "piege.xml");
            using var envoi = await api.Admin.PostAsync("/api/pieces-jointes", form);
            var corps = await envoi.Content.ReadAsStringAsync();
            CheckSuite.True(envoi.IsSuccessStatusCode, $"Dépôt du fichier XML : {(int)envoi.StatusCode} {corps}");
            var id = JsonSerializer.Deserialize<JsonElement>(corps).GetProperty("id").GetInt32();
            using var r = await api.Admin.GetAsync($"/api/pieces-jointes/{id}?apercu=true");
            CheckSuite.Equal(HttpStatusCode.OK, r.StatusCode, "Lecture de la pièce jointe");
            CheckSuite.Equal("attachment", r.Content.Headers.ContentDisposition?.DispositionType, "Content-Disposition");
            CheckSuite.True(r.Headers.TryGetValues("Content-Security-Policy", out var csp) && csp.Any(v => v.Contains("sandbox")), "CSP sandbox absente");
            CheckSuite.True(r.Headers.TryGetValues("X-Content-Type-Options", out var ns) && ns.Contains("nosniff"), "nosniff absent");
        });

        await suite.Check("Sécurité / connexion bloquée après 5 mots de passe erronés, même avec le bon", async () =>
        {
            await CreerUtilisateur(api, "secu-blocage", RoleUtilisateur.Admin);
            for (var i = 0; i < 5; i++)
                CheckSuite.Equal(HttpStatusCode.Unauthorized, (await Connecter(api, "secu-blocage", "mauvais-" + i)).Statut, $"Échec n° {i + 1}");
            CheckSuite.Equal((HttpStatusCode)429, (await Connecter(api, "secu-blocage", MotDePasse)).Statut, "Bon mot de passe pendant le blocage");
            CheckSuite.Equal(HttpStatusCode.OK, (await Connecter(api, "secu-rh", MotDePasse)).Statut, "Un autre compte reste accessible");
        });

        await suite.Check("Sécurité / un changement de mot de passe ferme les sessions ouvertes", async () =>
        {
            await CreerUtilisateur(api, "secu-session", RoleUtilisateur.Admin);
            var autre = await Connecter(api, "secu-session", MotDePasse);
            var courante = await Connecter(api, "secu-session", MotDePasse);
            CheckSuite.True((await ApiResponse.Send(autre.Client, HttpMethod.Get, "/auth/moi")).Ok, "Session ouverte avant le changement");
            (await ApiResponse.Send(courante.Client, HttpMethod.Post, "/auth/mot-de-passe", new { actuel = MotDePasse, nouveau = "Nouveau-Secu-2026!" })).RequireSuccess();
            CheckSuite.Equal(HttpStatusCode.Unauthorized, (await ApiResponse.Send(autre.Client, HttpMethod.Get, "/auth/moi")).Status, "Autre session après le changement");
            CheckSuite.True((await ApiResponse.Send(courante.Client, HttpMethod.Get, "/auth/moi")).Ok, "La session qui a changé le mot de passe reste ouverte");
            await using var db = api.Db();
            await db.Utilisateurs.Where(u => u.Login == "secu-session").ExecuteUpdateAsync(x => x.SetProperty(u => u.Actif, false));
            CheckSuite.Equal(HttpStatusCode.Unauthorized, (await ApiResponse.Send(courante.Client, HttpMethod.Get, "/auth/moi")).Status, "Session d'un compte désactivé");
        });

        await suite.Check("Sécurité / mot de passe temporaire : l'API est fermée jusqu'au changement", async () =>
        {
            await CreerUtilisateur(api, "secu-temporaire", RoleUtilisateur.Admin, aChanger: true);
            var s = await Connecter(api, "secu-temporaire", MotDePasse);
            CheckSuite.Equal(HttpStatusCode.OK, s.Statut, "Connexion avec le mot de passe temporaire");
            CheckSuite.True(s.Corps.GetProperty("motDePasseAChanger").GetBoolean(), "Changement obligatoire non signalé");
            CheckSuite.Equal(HttpStatusCode.Forbidden, (await ApiResponse.Send(s.Client, HttpMethod.Get, "/tiers")).Status, "API avant le changement");
            CheckSuite.True(!(await ApiResponse.Send(s.Client, HttpMethod.Post, "/auth/mot-de-passe", new { actuel = MotDePasse, nouveau = MotDePasse })).Ok,
                "Le même mot de passe est refusé");
            (await ApiResponse.Send(s.Client, HttpMethod.Post, "/auth/mot-de-passe", new { actuel = MotDePasse, nouveau = "Personnel-2026!" })).RequireSuccess();
            CheckSuite.True((await ApiResponse.Send(s.Client, HttpMethod.Get, "/tiers")).Ok, "API après le changement");
            CheckSuite.True(!(await ApiResponse.Send(s.Client, HttpMethod.Get, "/auth/moi")).RequireSuccess().GetProperty("motDePasseAChanger").GetBoolean(),
                "Changement obligatoire levé");
        });
    }
}
