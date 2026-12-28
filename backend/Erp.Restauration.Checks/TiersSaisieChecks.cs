using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Fiche tiers : type de personne, adresse (référentiel), formats (téléphone, e-mail, code postal, CIN), contacts, statut bloqué.</summary>
public static class TiersSaisieChecks
{
    static int n;
    static object Tiers(Action<Dictionary<string, object?>>? maj = null)
    {
        var t = new Dictionary<string, object?>
        {
            ["code"] = $"SAISIE-{++n:000}", ["raisonSociale"] = $"Saisie {n}", ["estClient"] = true, ["estFournisseur"] = true, ["typePersonne"] = "Morale",
            ["typeIdentifiant"] = "Autre", ["pays"] = "TN", ["actif"] = true, ["bloque"] = false, ["soumisTimbre"] = true, ["timbreAchat"] = true,
            ["contacts"] = Array.Empty<object>(), ["comptes"] = Array.Empty<object>(),
        };
        maj?.Invoke(t);
        return t;
    }
    static string Message(ApiResponse r) => r.Body.ValueKind == JsonValueKind.Object && r.Body.TryGetProperty("message", out var m) ? m.GetString() ?? "" : r.Raw;
    static async Task Refuse(LocalApi api, object tiers, string attendu)
    {
        var r = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", tiers);
        CheckSuite.Equal(HttpStatusCode.BadRequest, r.Status, r.Raw);
        CheckSuite.True(Message(r).Contains(attendu), $"Message attendu « {attendu} » : {Message(r)}");
    }

    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await suite.Check("Tiers / une société n'a pas de prénom ni de CIN", async () =>
        {
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => t["prenom"] = "Ali"))).RequireSuccess();
            await using var db = api.Db();
            var t = await db.Tiers.AsNoTracking().FirstAsync(x => x.Id == r.GetProperty("id").GetInt32());
            CheckSuite.True(t.Prenom == null && t.TypePersonne == TypePersonne.Morale, $"prénom {t.Prenom}, type {t.TypePersonne}");
            await Refuse(api, Tiers(t => { t["typeIdentifiant"] = "Cin"; t["identifiant"] = "09876543"; }), "personne physique");
        });

        await suite.Check("Tiers / formats contrôlés : téléphone, e-mail, code postal, CIN", async () =>
        {
            await Refuse(api, Tiers(t => t["telephone"] = "71 23"), "8 chiffres");
            await Refuse(api, Tiers(t => t["email"] = "contact@alpha"), "nom@domaine");
            await Refuse(api, Tiers(t => t["codePostal"] = "20700"), "4 chiffres");
            await Refuse(api, Tiers(t => { t["typePersonne"] = "Physique"; t["typeIdentifiant"] = "Cin"; t["identifiant"] = "123"; }), "8 chiffres");
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t =>
            {
                t["telephone"] = "71 234 567"; t["mobile"] = "+33 6 12 34 56 78"; t["email"] = "Contact@Alpha.tn"; t["codePostal"] = "2070";
                t["typePersonne"] = "Physique"; t["prenom"] = "Sami"; t["typeIdentifiant"] = "Cin"; t["identifiant"] = "09876543";
            }))).RequireSuccess();
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => { t["pays"] = "FR"; t["codePostal"] = "75008"; t["telephone"] = "0123456789"; }))).RequireSuccess();
        });

        await suite.Check("Tiers / ville et gouvernorat du référentiel, orthographe normalisée", async () =>
        {
            await Refuse(api, Tiers(t => { t["gouvernorat"] = "Sfax"; t["ville"] = "La Marsa"; }), "n'appartient pas");
            await Refuse(api, Tiers(t => t["gouvernorat"] = "Tunis-Ville"), "inconnu");
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => t["ville"] = "la marsa"))).RequireSuccess();
            await using var db = api.Db();
            var t = await db.Tiers.AsNoTracking().FirstAsync(x => x.Id == r.GetProperty("id").GetInt32());
            CheckSuite.True(t.Ville == "La Marsa" && t.Gouvernorat == "Tunis", $"{t.Ville} / {t.Gouvernorat}");
            var geo = (await ApiResponse.Send(api.Admin, HttpMethod.Get, "/tiers/referentiel")).RequireSuccess();
            CheckSuite.True(geo.GetProperty("geographie").GetProperty("TN").GetArrayLength() == 24, "24 gouvernorats tunisiens attendus");
            CheckSuite.True(geo.GetProperty("geographie").GetProperty("JO").GetArrayLength() == 12, "12 gouvernorats jordaniens attendus");
        });

        await suite.Check("Tiers / une fiche ancienne mal renseignée reste modifiable", async () =>
        {
            int id;
            await using (var db = api.Db())
            {
                var t = new Tier { Code = "SAISIE-ANCIEN", RaisonSociale = "Ancienne fiche", EstClient = true, Telephone = "123", Ville = "Tunis ville", Email = "x@y" };
                db.Tiers.Add(t); await db.SaveChangesAsync(); id = t.Id;
            }
            var fiche = (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/tiers/{id}")).RequireSuccess().GetProperty("tier");
            var maj = JsonSerializer.Deserialize<Dictionary<string, object?>>(fiche.GetRawText())!;
            maj["notes"] = "Modifiée";
            var r = await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/tiers/{id}", maj);
            CheckSuite.True(r.Ok, r.Raw);
            maj["telephone"] = "1234";
            CheckSuite.Equal(HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/tiers/{id}", maj)).Status, "téléphone modifié non contrôlé");
        });

        await suite.Check("Tiers / contacts : nom obligatoire, un seul principal", async () =>
        {
            await Refuse(api, Tiers(t => t["contacts"] = new object[] { new { nom = "", telephone = "71 234 567" } }), "nom est obligatoire");
            await Refuse(api, Tiers(t => t["contacts"] = new object[] { new { nom = "Sami", email = "sami@" } }), "e-mail");
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => t["contacts"] = new object[]
            {
                new { civilite = "M.", nom = "Sami", fonction = "Gérant", principal = true },
                new { civilite = "Mme", nom = "Leila", fonction = "Comptable", principal = true },
                new { nom = "" },
            }))).RequireSuccess();
            await using var db = api.Db();
            var contacts = await db.Contacts.AsNoTracking().Where(c => c.TierId == r.GetProperty("id").GetInt32()).OrderBy(c => c.Id).ToListAsync();
            CheckSuite.True(contacts.Count == 2, $"{contacts.Count} contacts (ligne vide attendue ignorée)");
            CheckSuite.True(contacts.Count(c => c.Principal) == 1 && contacts[0].Principal, "un seul contact principal attendu");
        });

        await suite.Check("Tiers / bloqué : aucune nouvelle pièce, historique et statut exclusif", async () =>
        {
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => { t["bloque"] = true; }))).RequireSuccess();
            var id = r.GetProperty("id").GetInt32();
            int depot;
            await using (var db = api.Db()) depot = await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => d.Id).FirstAsync();
            var devis = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/documents", new
            {
                type = "Devis", tierId = id, date = DateOnly.FromDateTime(DateTime.Today), remiseGlobalePct = 0m, appliquerTimbre = false,
                lignes = Array.Empty<object>(),
            });
            CheckSuite.Equal(HttpStatusCode.BadRequest, devis.Status, devis.Raw);
            CheckSuite.True(Message(devis).Contains("bloqué"), Message(devis));
            var bc = await ApiResponse.Send(api.Admin, HttpMethod.Post, "/achats/commandes", new
            {
                fournisseurId = id, depotId = depot, date = DateOnly.FromDateTime(DateTime.Today), lignes = Array.Empty<object>(),
            });
            CheckSuite.True(Message(bc).Contains("bloqué"), $"Bon de commande : {bc.Raw}");
            CheckSuite.True((await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/tiers/{id}/releve")).Ok, "Relevé du tiers bloqué inaccessible");

            var inactif = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/tiers", Tiers(t => { t["actif"] = false; t["bloque"] = true; }))).RequireSuccess();
            await using var db2 = api.Db();
            CheckSuite.True(!(await db2.Tiers.AsNoTracking().FirstAsync(x => x.Id == inactif.GetProperty("id").GetInt32())).Bloque, "Inactif et bloqué à la fois");
        });
    }
}
