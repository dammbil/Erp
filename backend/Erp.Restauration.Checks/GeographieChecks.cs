using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Paramétrage › Pays, gouvernorats et villes : ajout, renommage reporté sur les fiches, suppression protégée, effet sur la saisie.</summary>
public static class GeographieChecks
{
    static object Tiers(string code, string pays, string? gouvernorat, string? ville) => new
    {
        code, raisonSociale = code, estClient = true, typePersonne = "Morale", typeIdentifiant = "Autre", pays, gouvernorat, ville,
        actif = true, bloque = false, contacts = Array.Empty<object>(), comptes = Array.Empty<object>(),
    };

    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await suite.Check("Géographie / référentiel initial en base (Tunisie, Jordanie)", async () =>
        {
            await using var db = api.Db();
            var tn = await db.PaysReferences.AsNoTracking().FirstAsync(p => p.Code == "TN");
            CheckSuite.True(await db.GouvernoratsReference.CountAsync(g => g.PaysId == tn.Id) == 24, "24 gouvernorats tunisiens attendus");
            CheckSuite.True(await db.VillesReference.AnyAsync(v => v.Nom == "Sfax" && v.CodePostal == "3000"), "Code postal de Sfax absent");
        });

        await suite.Check("Géographie / un pays, un gouvernorat et une ville ajoutés sont proposés et contrôlés", async () =>
        {
            var pays = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/param/geographie/pays", new { code = "lu", nom = "Luxembourg", actif = true })).RequireSuccess().GetProperty("id").GetInt32();
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/param/geographie/pays", new { code = "LU", nom = "Doublon" })).Status, "pays en double");
            var g = (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/param/geographie/pays/{pays}/gouvernorats", new { nom = "Canton de Luxembourg", actif = true })).RequireSuccess().GetProperty("id").GetInt32();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/param/geographie/gouvernorats/{g}/villes", new { nom = "Strassen", codePostal = "8001", actif = true })).RequireSuccess();
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/param/geographie/gouvernorats/{g}/villes", new { nom = "strassen" })).Status, "ville en double");

            var refs = (await ApiResponse.Send(api.Admin, HttpMethod.Get, "/tiers/referentiel")).RequireSuccess();
            CheckSuite.True(refs.GetProperty("geographie").TryGetProperty("LU", out var lu) && lu[0].GetProperty("villes")[0].GetString() == "Strassen", refs.GetRawText()[..200]);
            CheckSuite.True(lu[0].GetProperty("codesPostaux").GetProperty("Strassen").GetString() == "8001", "code postal absent du référentiel");

            (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers("GEO-LU-1", "LU", null, "Strassen"))).RequireSuccess();
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers("GEO-LU-2", "LU", null, "Esch"))).Status, "ville hors liste acceptée");
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers("GEO-XK", "XK", null, null))).Status, "pays hors liste accepté");
        });

        await suite.Check("Géographie / un renommage est reporté sur les fiches, une suppression est protégée", async () =>
        {
            int villeId, paysId;
            await using (var db = api.Db())
            {
                villeId = await db.VillesReference.Where(v => v.Nom == "Strassen").Select(v => v.Id).FirstAsync();
                paysId = await db.PaysReferences.Where(p => p.Code == "LU").Select(p => p.Id).FirstAsync();
            }
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/param/geographie/villes/{villeId}", new { nom = "Strassen-Centre", codePostal = "8001", actif = true })).RequireSuccess();
            CheckSuite.True(r.GetProperty("fichesMisesAJour").GetInt32() == 1, r.GetRawText());
            await using (var db = api.Db())
                CheckSuite.True(await db.Tiers.AnyAsync(t => t.Code == "GEO-LU-1" && t.Ville == "Strassen-Centre"), "fiche non mise à jour");
            var del = await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/param/geographie/pays/{paysId}");
            CheckSuite.Equal(HttpStatusCode.BadRequest, del.Status, $"pays utilisé supprimé : {del.Raw}");
            (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/param/geographie/pays/{paysId}", new { code = "LU", nom = "Luxembourg", actif = false })).RequireSuccess();
            var refs = (await ApiResponse.Send(api.Admin, HttpMethod.Get, "/tiers/referentiel")).RequireSuccess();
            CheckSuite.True(!refs.GetProperty("pays").EnumerateArray().Any(p => p.GetProperty("code").GetString() == "LU"), "pays inactif encore proposé");
        });
    }
}
