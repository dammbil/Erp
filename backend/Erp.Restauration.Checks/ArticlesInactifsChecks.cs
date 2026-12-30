using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

/// <summary>Articles inactifs : désactivation, onglet Inactifs avec compteurs, réactivation (variantes des modèles comprises).</summary>
public static class ArticlesInactifsChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        int simple, modele, variante;
        await using (var db = api.Db())
        {
            var tva = await db.TauxTva.Select(t => t.Id).FirstAsync();
            var a = new Article { Code = "QA-INACTIF-1", Designation = "Article à désactiver", TauxTvaId = tva, Type = TypeArticle.Prestation, GereStock = false };
            var m = new Article { Code = "QA-INACTIF-M", Designation = "Modèle à désactiver", TauxTvaId = tva, EstModele = true, Type = TypeArticle.Prestation, GereStock = false };
            db.Articles.AddRange(a, m);
            await db.SaveChangesAsync();
            var v = new Article { Code = "QA-INACTIF-M-1", Designation = "Variante", TauxTvaId = tva, ModeleId = m.Id, Type = TypeArticle.Prestation, GereStock = false };
            db.Articles.Add(v);
            await db.SaveChangesAsync();
            (simple, modele, variante) = (a.Id, m.Id, v.Id);
        }
        async Task<JsonElement> Liste(string actif) =>
            (await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles?q=QA-INACTIF&actif={actif}&taille=50")).RequireSuccess();
        static bool Contient(JsonElement l, int id) => l.GetProperty("items").EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == id);

        await suite.Check("Articles / un article désactivé apparaît dans l'onglet Inactifs avec son compteur", async () =>
        {
            var r = (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/articles/statut", new { ids = new[] { simple, modele }, actif = false })).RequireSuccess();
            CheckSuite.True(r.GetProperty("modifies").GetInt32() == 3, $"modèle + variante + article attendus : {r}");
            var inactifs = await Liste("false");
            CheckSuite.True(Contient(inactifs, simple) && Contient(inactifs, modele), "articles inactifs absents de l'onglet");
            CheckSuite.True(!Contient(await Liste("true"), simple), "article inactif encore dans les actifs");
            CheckSuite.True(inactifs.GetProperty("compteurs").GetProperty("inactifs").GetInt32() >= 2, inactifs.GetProperty("compteurs").ToString());
            CheckSuite.True((await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/articles/{simple}")).Ok, "fiche d'un article inactif inaccessible");
        });

        await suite.Check("Articles / réactivation depuis la liste, variantes comprises", async () =>
        {
            (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/articles/statut", new { ids = new[] { simple, modele }, actif = true })).RequireSuccess();
            await using var db = api.Db();
            var actifs = await db.Articles.AsNoTracking().Where(a => a.Id == simple || a.Id == modele || a.Id == variante).Select(a => a.Actif).ToListAsync();
            CheckSuite.True(actifs.Count == 3 && actifs.All(x => x), "réactivation incomplète");
            CheckSuite.Equal(System.Net.HttpStatusCode.BadRequest, (await ApiResponse.Send(api.Admin, HttpMethod.Post, "/articles/statut", new { ids = Array.Empty<int>(), actif = true })).Status, "liste vide acceptée");
        });
    }
}
