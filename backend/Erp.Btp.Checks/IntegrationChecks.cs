using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

internal static class IntegrationChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, bool upgraded)
    {
        var prefix = upgraded ? "Upgrade/API" : "Fresh/API";
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("schema defaults off, foreign keys and existing Restauration data preserved", async () =>
        {
            await using var db = api.Db();
            Equal(false, (await db.Parametres.FirstAsync()).BtpActive);
            Equal(0, await db.Set<Chantier>().CountAsync());
            Equal(1, await db.Sequences.CountAsync(x => x.Code == "CHN"));
            Equal(1, await db.Sequences.CountAsync(x => x.Code == "CSC"));
            await using var connection = new NpgsqlConnection(api.ConnectionString); await connection.OpenAsync();
            await using var query = new NpgsqlCommand("SELECT COUNT(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid WHERE c.contype = 'f' AND t.relname IN ('Chantiers','LotsChantier','TachesChantier','JournalChantier','DepensesChantier','ConsommationsChantier','LignesConsommationChantier','PiecesChantier')", connection);
            True((long)(await query.ExecuteScalarAsync())! >= 20, "BTP relational foreign keys missing");
            if (upgraded)
            {
                True(await db.Tiers.AnyAsync(x => x.Code == "LEGACY_BTP_TEST" && x.RaisonSociale == "Legacy data preserved"), "legacy client changed");
                True(await db.Depots.AnyAsync(x => x.Code == "LEGACY_BTP_DEPOT"), "legacy depot lost");
                True(await db.TablesRestauration.AnyAsync(x => x.Code == "LEGACY_BTP_TABLE" && x.Libelle == "Legacy restaurant preserved" && x.DepotId == 9000), "legacy restaurant table changed");
                True((await db.Parametres.FirstAsync()).RestaurationActive, "upgrade deactivated existing restaurant module");
            }
        });
        await Check("disabled module rejects management and terrain without writes", async () =>
        {
            foreach (var path in new[] { "/btp/contexte", "/btp/chantiers", "/btp/terrain/chantiers" })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, path));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/btp/chantiers", new {
                clientId = 1, depotId = 1, libelle = "Disabled QA", dateDebut = "2026-12-01", dateFinPrevue = "2026-12-02", montantMarcheHt = 10
            }));
            await using var db = api.Db(); Equal(0, await db.Set<Chantier>().CountAsync());
        });
        var f = new Fixtures(api);
        await f.Create();

        await Check("authentication, read-only and terrain rights enforced server-side", async () =>
        {
            using var anonymous = new HttpClient { BaseAddress = api.BaseAddress };
            Status(HttpStatusCode.Unauthorized, await ApiResponse.Send(anonymous, HttpMethod.Get, "/btp/chantiers"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutRights, HttpMethod.Get, "/btp/contexte"));
            await f.Get("/btp/chantiers", f.Reader);
            await f.Get("/btp/terrain/chantiers", f.Terrain);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, "/btp/chantiers", f.ProjectPayload()));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Get, "/btp/chantiers"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Get, "/btp/tableau-de-bord"));
            var project = await f.NewProject("Permissions QA"); var route = $"/btp/chantiers/{Id(project)}";
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Put, route, f.ProjectPayload(version: Version(project))));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, route + "/etat", new { version = Version(project), statut = "Planifie" }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Post, route + "/depenses", f.ExpensePayload()));
        });

        await Check("depot scope filters all read models and rejects foreign IDs", async () =>
        {
            var local = await f.NewProject("Visible QA"); var foreign = await f.RunningProject("Hidden QA", f.DepotB);
            var foreignId = Id(foreign); var route = $"/btp/chantiers/{foreignId}";
            await f.Post(route + "/taches", Fixtures.TaskPayload());
            var context = await f.Get("/btp/contexte", f.Restricted);
            Equal(1, context.GetProperty("depots").GetArrayLength()); Equal(f.DepotA, context.GetProperty("depots")[0].GetProperty("id").GetInt32());
            foreach (var path in new[] { "/btp/chantiers", "/btp/terrain/chantiers", "/btp/planning", "/btp/terrain/planning" })
                True((await f.Get(path, f.Restricted)).EnumerateArray().All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "foreign depot leaked in " + path);
            var count = (await f.Get("/btp/chantiers", f.Restricted)).GetArrayLength();
            Equal(count, (await f.Get("/btp/tableau-de-bord", f.Restricted)).GetProperty("chantiersTotal").GetInt32());
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Get, route));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Get, $"/btp/terrain/chantiers/{foreignId}"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Get, $"/btp/chantiers?depotId={f.DepotB}"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/btp/chantiers", f.ProjectPayload(depot: f.DepotB)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Put, route, f.ProjectPayload(depot: f.DepotB, version: Version(foreign))));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, route + "/lots", Fixtures.LotPayload()));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Post, $"/btp/terrain/chantiers/{foreignId}/journal", Fixtures.JournalPayload()));
        });

        await Check("project dates, client identity, precision and stale revisions validated", async () =>
        {
            foreach (var body in new[] {
                f.ProjectPayload(start: Fixtures.Today.AddDays(2), end: Fixtures.Today),
                f.ProjectPayload(client: f.Supplier), f.ProjectPayload(contract: -1), f.ProjectPayload(contract: 1.0001m), f.ProjectPayload(name: " ") })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/btp/chantiers", body));
            var project = await f.NewProject("Original QA"); var route = $"/btp/chantiers/{Id(project)}";
            var saved = await f.Put(route, f.ProjectPayload("Updated QA", version: Version(project), contract: 1000.001m));
            Equal(Version(project) + 1, Version(saved));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.ProjectPayload("Lost update", version: Version(project))));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/etat", new { version = Version(project), statut = "Planifie" }));
            var detail = await f.Detail(Id(project)); Equal("Updated QA", detail.GetProperty("libelle").GetString()); Equal(1000.001m, detail.GetProperty("montantMarcheHt").GetDecimal());
        });

        await Check("lots enforce budgets, progress, uniqueness and aggregate ownership", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/lots";
            var lot = await f.Post(route, Fixtures.LotPayload());
            foreach (var body in new[] { Fixtures.LotPayload("NEG", -1), Fixtures.LotPayload("PREC", 1.0001m), Fixtures.LotPayload("OVER", 1, 100.001m), Fixtures.LotPayload("go") })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, body));
            var saved = await f.Put(route + $"/{Id(lot)}", Fixtures.LotPayload(budget: 150.125m, version: Version(lot)));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + $"/{Id(lot)}", Fixtures.LotPayload(version: Version(lot))));
            var other = await f.RunningProject();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/btp/chantiers/{Id(other)}/taches", Fixtures.TaskPayload(Id(lot))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/btp/chantiers/{Id(other)}/lots/{Id(lot)}", Fixtures.LotPayload(version: Version(saved))));
            await f.Post($"/btp/chantiers/{id}/taches", Fixtures.TaskPayload(Id(lot)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/{Id(lot)}?version={Version(saved)}"));
        });

        await Check("tasks stay within project dates and stale field progress cannot overwrite", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/taches";
            foreach (var body in new[] { Fixtures.TaskPayload(start: Fixtures.Today.AddDays(-8)), Fixtures.TaskPayload(end: Fixtures.Today.AddDays(31)),
                Fixtures.TaskPayload(start: Fixtures.Today.AddDays(4), end: Fixtures.Today.AddDays(2)), Fixtures.TaskPayload(status: "Terminee", progress: 50) })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, body));
            var task = await f.Post(route, Fixtures.TaskPayload());
            var terrainRoute = $"/btp/terrain/chantiers/{id}/taches/{Id(task)}/avancement";
            var updated = await f.Post(terrainRoute, new { version = Version(task), statut = "EnCours", avancementPct = 25.125m }, f.Terrain);
            NoFinancialFields(updated);
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(f.Terrain, HttpMethod.Post, terrainRoute, new { version = Version(task), statut = "Terminee", avancementPct = 100 }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, terrainRoute, new { version = Version(updated), statut = "Terminee", avancementPct = 100 }));
            var detail = await f.Detail(id); Equal(25.125m, detail.GetProperty("taches")[0].GetProperty("avancementPct").GetDecimal());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/btp/chantiers/{id}", f.ProjectPayload(version: Version(detail), end: Fixtures.Today.AddDays(1))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/{Id(task)}?version={Version(updated)}"));
            var planning = await f.Get($"/btp/terrain/planning?du={Fixtures.Date(Fixtures.Today)}&au={Fixtures.Date(Fixtures.Today.AddDays(1))}", f.Terrain);
            True(planning.EnumerateArray().Any(x => Id(x) == Id(task)), "overlapping task missing from planning"); NoFinancialFields(planning);
        });

        await Check("journal validates dates and person-hours and uses optimistic versions", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/terrain/chantiers/{id}/journal";
            foreach (var body in new[] { Fixtures.JournalPayload(date: Fixtures.Today.AddDays(1)), Fixtures.JournalPayload(date: Fixtures.Today.AddDays(-8)), Fixtures.JournalPayload(hours: 49), Fixtures.JournalPayload(hours: -.001m) })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Terrain, HttpMethod.Post, route, body));
            var journal = await f.Post(route, Fixtures.JournalPayload(), f.Terrain);
            var updated = await f.Put(route + $"/{Id(journal)}", Fixtures.JournalPayload(version: Version(journal), hours: 12), f.Terrain);
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(f.Terrain, HttpMethod.Put, route + $"/{Id(journal)}", Fixtures.JournalPayload(version: Version(journal), hours: 48)));
            NoFinancialFields(updated);
            var detail = await f.Detail(id); Equal(12m, detail.GetProperty("journal")[0].GetProperty("heures").GetDecimal());
            await f.Post($"/btp/chantiers/{id}/etat", new { version = Version(detail), statut = "Suspendu" });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Terrain, HttpMethod.Post, route, Fixtures.JournalPayload()));
        });

        // Financial, stock and document scenarios are kept in a separate file for reviewability.
        await FinancialChecks.Run(suite, api, f, prefix);
        await ExecutionChecks.Run(suite, api, f, prefix);
        await EtudeChecks.Run(suite, api, f, prefix);
        await SousTraitanceChecks.Run(suite, api, f, prefix);

        await Check("disabling BTP revokes existing sessions without changing saved work", async () =>
        {
            int projects; int movements;
            await using (var db = api.Db())
            {
                projects = await db.Set<Chantier>().CountAsync(); movements = await db.Mouvements.CountAsync();
                (await db.Parametres.FirstAsync()).BtpActive = false; await db.SaveChangesAsync();
            }
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Restricted, HttpMethod.Get, "/btp/chantiers"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Terrain, HttpMethod.Get, "/btp/terrain/chantiers"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/btp/chantiers", f.ProjectPayload()));
            await using var verify = api.Db(); Equal(projects, await verify.Set<Chantier>().CountAsync()); Equal(movements, await verify.Mouvements.CountAsync());
        });
    }
}
