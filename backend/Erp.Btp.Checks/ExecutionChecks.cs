using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

/// <summary>Exécution du marché : ordres de service, délais et pénalités, révision des prix appliquée aux situations et à la facture.</summary>
internal static class ExecutionChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        var today = Fixtures.Today;
        static string D(DateOnly d) => Fixtures.Date(d);

        async Task<(int Id, string Route)> Projet(string nom, DateOnly debut)
        {
            var p = await f.Post("/btp/chantiers", f.ProjectPayload(nom, start: debut, end: today.AddDays(30)));
            var id = Id(p); var route = $"/btp/chantiers/{id}";
            await f.Post(route + "/etat", new { version = Version(p), statut = "Planifie" });
            await f.Post(route + "/postes", new { numero = "1.1", designation = "Béton QA", unite = "m3", quantiteMarche = 100, prixUnitaireHt = 10 });
            return (id, route);
        }
        async Task<JsonElement> Execution(string route) => await f.Get(route + "/execution");
        async Task<int> VersionChantier(int id) => Version(await f.Detail(id));

        await Check("service orders drive project state, contractual end, delay and penalties", async () =>
        {
            var (id, route) = await Projet("Délais QA", today.AddDays(-60));
            var m = await f.Get(route + "/marche");
            await f.Put(route + "/conditions", new { version = Version(m), tauxTvaId = (int?)null, retenueGarantiePct = 0, avancePct = 0, penaliteJourHt = 10, penalitePlafondPct = 50 });
            await f.Put(route + "/delai", new { version = await VersionChantier(id), delaiContractuelJours = 30 });
            await f.Post(route + "/ordres-service", new { type = "Demarrage", date = D(today.AddDays(-60)) });
            Equal("EnCours", (await f.Detail(id)).GetProperty("statut").GetString());
            var e = await Execution(route);
            Equal(D(today.AddDays(-30)), e.GetProperty("delais").GetProperty("finContractuelle").GetString());
            Equal(30, e.GetProperty("delais").GetProperty("joursRetard").GetInt32());
            Equal(300m, e.GetProperty("penalitesEncouruesHt").GetDecimal());

            // Reprise sans arrêt refusée ; arrêt puis reprise : 10 jours ajoutés ; le chantier est suspendu puis relancé
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/ordres-service", new { type = "Reprise", date = D(today.AddDays(-55)) }));
            await f.Post(route + "/ordres-service", new { type = "Arret", date = D(today.AddDays(-50)), objet = "Intempéries QA" });
            Equal("Suspendu", (await f.Detail(id)).GetProperty("statut").GetString());
            await f.Post(route + "/ordres-service", new { type = "Reprise", date = D(today.AddDays(-40)) });
            Equal("EnCours", (await f.Detail(id)).GetProperty("statut").GetString());
            var prolong = await f.Post(route + "/ordres-service", new { type = "Prolongation", date = D(today.AddDays(-35)), joursProlongation = 5 });
            e = await Execution(route);
            Equal(10, e.GetProperty("delais").GetProperty("joursArret").GetInt32());
            Equal(15, e.GetProperty("delais").GetProperty("joursRetard").GetInt32());
            Equal(150m, e.GetProperty("penalitesEncouruesHt").GetDecimal());
            Equal(150m, (await f.Get(route + "/marche")).GetProperty("cumuls").GetProperty("penalitesProposeesHt").GetDecimal());
            Equal(4, e.GetProperty("ordres").GetArrayLength());

            // Seul le dernier ordre se supprime
            var premier = Id(e.GetProperty("ordres")[0]);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/ordres-service/{premier}"));
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/ordres-service/{Id(prolong)}")).RequireSuccess();
            Equal(20, (await Execution(route)).GetProperty("delais").GetProperty("joursRetard").GetInt32());
        });

        await Check("price revision formula applies K to the month's work, provisional when the index is not published", async () =>
        {
            var code = "BTQA" + Random.Shared.Next(1000, 9999);
            var index = await f.Post("/btp/index", new { code, libelle = "Index bâtiment QA", actif = true });
            var idx = Id(index);
            var mBase = new DateOnly(today.Year, today.Month, 1).AddMonths(-2);
            await f.Post($"/btp/index/{idx}/valeurs", new { mois = D(mBase), valeur = 100 });
            await f.Post($"/btp/index/{idx}/valeurs", new { mois = D(mBase.AddMonths(1)), valeur = 110 });
            var (id, route) = await Projet("Révision QA", today.AddDays(-20));
            await f.Post(route + "/ordres-service", new { type = "Demarrage", date = D(today.AddDays(-20)) });
            // Somme ≠ 1 refusée
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + "/revision",
                new { version = await VersionChantier(id), active = true, partFixe = 0.15, moisBase = D(mBase), termes = new[] { new { indexPrixId = idx, coefficient = 0.5 } } }));
            await f.Put(route + "/revision", new { version = await VersionChantier(id), active = true, partFixe = 0.15, moisBase = D(mBase), termes = new[] { new { indexPrixId = idx, coefficient = 0.85 } } });
            var e = await Execution(route);
            Equal(1.085m, e.GetProperty("revision").GetProperty("coefficientCourant").GetDecimal());
            True(e.GetProperty("revision").GetProperty("provisoire").GetBoolean(), "index du mois non publié : révision provisoire attendue");

            var m = await f.Get(route + "/marche");
            var poste = Id(m.GetProperty("postes")[0]);
            var sit = await f.Post(route + "/situations", new { date = D(today), au = D(today), penalitesHt = 0, lignes = new[] { new { posteId = poste, quantiteCumulee = 50 } } });
            var s = (await f.Get(route + "/marche")).GetProperty("situations").EnumerateArray().Single(x => Id(x) == Id(sit));
            Equal(500m, s.GetProperty("travauxHt").GetDecimal());
            Equal(42.5m, s.GetProperty("revisionHt").GetDecimal());
            Equal(542.5m, s.GetProperty("netHt").GetDecimal());
            True(s.GetProperty("revisionProvisoire").GetBoolean(), "situation provisoire attendue");
            await f.Post(route + $"/situations/{Id(sit)}/valider", new { version = Version(s) });
            var fac = await f.Post(route + $"/situations/{Id(sit)}/facturer", new { });
            await using var db = api.Db();
            var doc = fac.GetProperty("documentId").GetInt32();
            True(await db.LignesDocument.AnyAsync(l => l.DocumentId == doc && l.Designation.StartsWith("Révision des prix") && l.PrixUnitaireHt == 42.5m), "ligne de révision absente de la facture");
            // Formule figée après une situation révisée validée
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + "/revision",
                new { version = await VersionChantier(id), active = false, partFixe = 0.15, moisBase = D(mBase), termes = Array.Empty<object>() }));
        });
    }
}
