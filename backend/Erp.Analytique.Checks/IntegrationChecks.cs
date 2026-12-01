using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Erp.Analytique.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class IntegrationChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, bool upgraded)
    {
        var prefix = upgraded ? "Upgrade/API" : "Fresh/API";
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("schema defaults off, relational constraints and existing BTP data preserved", async () =>
        {
            await using var db = api.Db();
            Equal(false, (await db.Parametres.FirstAsync()).AnalytiqueActive);
            Equal(0, await db.Set<PieceAnalytique>().CountAsync());
            True(await db.Set<CompteAnalytique>().AnyAsync(x => x.Code.StartsWith("6") && x.Nature == NatureAnalytique.Charge), "Charge references missing.");
            True(await db.Set<CompteAnalytique>().AnyAsync(x => x.Code.StartsWith("7") && x.Nature == NatureAnalytique.Produit), "Product references missing.");
            Equal(1, await db.Sequences.CountAsync(x => x.Code == "ANA"));
            var manager = await db.Profils.Include(x => x.Droits).SingleAsync(x => x.Nom == "Responsable analytique");
            True(manager.Droits.Any(x => x.Module == "analytique" && x.Creer && x.Modifier && x.Supprimer), "Analytical manager profile incomplete.");
            True(manager.Droits.Any(x => x.Module == "analytique-parametrage" && x.Creer && x.Modifier), "Analytical configuration rights missing.");
            var accountant = await db.Profils.Include(x => x.Droits).SingleAsync(x => x.Nom == "Comptable analytique");
            True(accountant.Droits.Any(x => x.Module == "analytique" && x.Creer && x.Modifier && !x.Supprimer), "Analytical accountant can reverse or cannot validate.");
            var reader = await db.Profils.Include(x => x.Droits).SingleAsync(x => x.Nom == "Consultation analytique");
            True(reader.Droits.All(x => x.Lire && !x.Creer && !x.Modifier && !x.Supprimer), "Analytical reader has write rights.");
            await using var connection = new NpgsqlConnection(api.ConnectionString); await connection.OpenAsync();
            await using var query = new NpgsqlCommand("SELECT COUNT(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid WHERE c.contype = 'f' AND t.relname IN ('CentresAnalytiques','ClesAnalytiques','LignesClesAnalytiques','PiecesAnalytiques','LignesPiecesAnalytiques','BudgetsAnalytiques')", connection);
            True((long)(await query.ExecuteScalarAsync())! >= 10, "Analytical relational foreign keys missing.");
            if (upgraded)
            {
                True(await db.Tiers.AnyAsync(x => x.Code == "LEGACY_ANA_TEST" && x.RaisonSociale == "Legacy data preserved"), "Legacy client changed.");
                True(await db.TablesRestauration.AnyAsync(x => x.Code == "LEGACY_ANA_TABLE" && x.DepotId == 9000), "Legacy restaurant lost.");
                True(await db.Set<Chantier>().AnyAsync(x => x.Numero == "LEGACY-ANA-CH" && x.MontantMarcheHt == 12345.678m), "Legacy construction amount changed.");
                True(await db.Set<DepenseChantier>().AnyAsync(x => x.Id == 9000 && x.MontantHt == 456.789m && x.Statut == StatutCoutChantier.Validee), "Legacy validated cost changed.");
                True((await db.Parametres.FirstAsync()).BtpActive && (await db.Parametres.FirstAsync()).RestaurationActive, "Existing module settings changed.");
                var legacyRight = await db.ProfilDroits.SingleAsync(x => x.Id == 9000);
                True(legacyRight.Lire && !legacyRight.Creer && !legacyRight.Modifier && !legacyRight.Supprimer, "Upgrade overwrote customized existing supplier rights.");
            }
        });
        await Check("disabled module rejects reads and writes before creating any entries", async () =>
        {
            foreach (var path in new[] { "/analytique/contexte", "/analytique/pieces", "/analytique/sources?type=FactureVente&axeId=1" })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, path));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/axes", new { code = "DISABLED", libelle = "Must not exist", actif = true }));
            await using var db = api.Db(); Equal(0, await db.Set<PieceAnalytique>().CountAsync());
            True(!await db.Set<AxeAnalytique>().AnyAsync(x => x.Code == "DISABLED"), "Disabled module wrote configuration.");
        });
        var f = new Fixtures(api);
        await f.Create(); await f.Configure();

        await Check("authentication, read-only, configuration and reversal rights enforced", async () =>
        {
            using var anonymous = new HttpClient { BaseAddress = api.BaseAddress };
            Status(HttpStatusCode.Unauthorized, await ApiResponse.Send(anonymous, HttpMethod.Get, "/analytique/pieces"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutRights, HttpMethod.Get, "/analytique/contexte"));
            await f.Get("/analytique/pieces", f.Reader); await f.Get("/analytique/contexte", f.ConfigOnly);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.ConfigOnly, HttpMethod.Get, "/analytique/pieces"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, "/analytique/pieces", f.PiecePayload()));
            var draft = await f.NewPiece(); var route = $"/analytique/pieces/{Id(draft)}";
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Put, route, f.PiecePayload(version: Version(draft))));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, route + "/valider", new { version = Version(draft) }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Operator, HttpMethod.Delete, route + $"?version={Version(draft)}"));
            var validated = await f.Validate(draft, f.Operator);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Operator, HttpMethod.Post, route + "/extourner", new {
                version = Version(validated), periodeId = f.Period, date = Fixtures.Date(Fixtures.Today), motif = "Forbidden reversal" }));
        });

        await Check("global configuration is restricted to all-depot users and versioned", async () =>
        {
            var body = new { code = "QA-SEC", libelle = "Configuration QA", actif = true };
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/axes", body));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.ConfigScoped, HttpMethod.Post, "/analytique/axes", body));
            var axis = await f.Post("/analytique/axes", body, f.ConfigOnly);
            var saved = await f.Put($"/analytique/axes/{Id(axis)}", new { code = "QA-SEC", libelle = "Configuration révisée QA", actif = true, version = Version(axis) }, f.ConfigOnly);
            Equal(Version(axis) + 1, Version(saved));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(f.ConfigOnly, HttpMethod.Put, $"/analytique/axes/{Id(axis)}", new { code = "QA-SEC", libelle = "Lost update", actif = true, version = Version(axis) }));
            var context = await f.Get("/analytique/contexte", f.Restricted);
            Equal(false, context.GetProperty("gestionGlobale").GetBoolean());
            Equal(1, context.GetProperty("depots").GetArrayLength());
            True(context.GetProperty("centres").EnumerateArray().All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "Foreign centre leaked.");
            True(context.GetProperty("cles").EnumerateArray().All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "Foreign key leaked.");
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.ConfigScoped, HttpMethod.Post, $"/analytique/periodes/{f.Period}/cloturer", new { version = 1 }));
        });

        await Check("configuration rejects invalid accounts, foreign allocations and overlapping periods", async () =>
        {
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/comptes", new { code = "401", libelle = "Not analytical result account", nature = "Charge", actif = true }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/comptes", new { code = "70502", libelle = "Wrong nature", nature = "Charge", actif = true }));
            foreach (var allocation in new[] {
                new[] { new { centreId = f.Centre1, pourcentage = 99.999m } },
                new[] { new { centreId = f.Centre1, pourcentage = 50m }, new { centreId = f.Centre1, pourcentage = 50m } },
                new[] { new { centreId = f.ForeignCentre, pourcentage = 100m } },
                new[] { new { centreId = f.OtherCentre, pourcentage = 100m } } })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/cles", new {
                    code = "QA-BAD-KEY", libelle = "Invalid key QA", axeId = f.Axe, depotId = f.DepotA, actif = true, repartition = allocation }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/periodes", Fixtures.PeriodPayload("QA-OVERLAP", Fixtures.MonthStart.AddDays(-1), Fixtures.MonthStart)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/periodes", Fixtures.PeriodPayload("QA-INVERTED", Fixtures.MonthStart.AddYears(2), Fixtures.MonthStart.AddYears(1))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/periodes/{f.NextPeriod}/cloturer", new { version = 1 }));
        });

        await Check("draft validation preserves precision, required references and optimistic revisions", async () =>
        {
            foreach (var payload in new[] { f.PiecePayload(amount: 0), f.PiecePayload(amount: 1.0001m), f.PiecePayload(reference: null),
                f.PiecePayload(centre: f.ForeignCentre), f.PiecePayload(centre: f.OtherCentre), f.PiecePayload(date: Fixtures.MonthStart.AddDays(-1)), f.PiecePayload(name: " ") })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", payload));
            var draft = await f.NewPiece(f.PiecePayload(amount: -.001m)); var route = $"/analytique/pieces/{Id(draft)}";
            Equal(-.001m, Amount(draft)); Equal(-.001m, draft.GetProperty("repartition").EnumerateArray().Sum(x => Amount(x)));
            var update = await f.Put(route, f.PiecePayload(amount: -12.345m, version: Version(draft)));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.PiecePayload(version: Version(draft))));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/valider", new { version = Version(draft) }));
            var validated = await f.Validate(await f.Detail(Id(update)));
            Equal("Validee", validated.GetProperty("statut").GetString());
            True(!string.IsNullOrWhiteSpace(validated.GetProperty("numero").GetString()), "Validation did not assign a number.");
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.PiecePayload(version: Version(validated))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"?version={Version(validated)}"));
            var removable = await f.NewPiece();
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/analytique/pieces/{Id(removable)}?version=0"));
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/analytique/pieces/{Id(removable)}?version={Version(removable)}")).RequireSuccess();
            await using var db = api.Db(); True(!await db.Set<LignePieceAnalytique>().AnyAsync(x => x.PieceId == Id(removable)), "Draft deletion left orphan allocations.");
        });

        await Check("allocation keys are copied and do not rewrite existing draft or validated amounts", async () =>
        {
            var piece = await f.NewPiece(f.PiecePayload(amount: .001m, key: f.Key));
            Equal(3, piece.GetProperty("repartition").GetArrayLength());
            Equal(.001m, piece.GetProperty("repartition").EnumerateArray().Single(x => x.GetProperty("centreId").GetInt32() == f.Centre3).GetProperty("montant").GetDecimal());
            var key = (await f.Get("/analytique/contexte")).GetProperty("cles").EnumerateArray().Single(x => Id(x) == f.Key);
            await f.Put($"/analytique/cles/{f.Key}", new { axeId = f.Axe, depotId = f.DepotA, code = "QA-REPARTITION", libelle = "Clé révisée QA", actif = true,
                version = Version(key), repartition = new[] { new { centreId = f.Centre1, pourcentage = 100m } } });
            var validated = await f.Validate(piece);
            Equal(3, validated.GetProperty("repartition").GetArrayLength()); Equal(.001m, Amount(validated));
            Equal(.001m, validated.GetProperty("repartition").EnumerateArray().Sum(x => Amount(x)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", f.PiecePayload(key: f.Key, axe: f.OtherAxe, centre: f.OtherCentre)));
        });

        await Check("depot scope protects lists, details, reports, budgets and forged identifiers", async () =>
        {
            var foreign = await f.Validate(await f.NewPiece(f.PiecePayload(amount: 987654.321m, depot: f.DepotB, centre: f.ForeignCentre, reference: "SECRET-FOREIGN")));
            await f.Post("/analytique/budgets", f.BudgetPayload(amount: 876543.210m, centre: f.ForeignCentre));
            var report = await f.Report(client: f.Restricted);
            True(report.GetProperty("centres").EnumerateArray().All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "Foreign centre report leak.");
            True(Amount(report.GetProperty("synthese"), "charges") < 987654.321m, "Foreign charge leaked into aggregates.");
            True(Items(await f.Get("/analytique/pieces", f.Restricted)).All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "Foreign journal row leaked.");
            True((await f.Get($"/analytique/budgets?axeId={f.Axe}&periodeId={f.Period}", f.Restricted)).EnumerateArray().All(x => x.GetProperty("depotId").GetInt32() == f.DepotA), "Foreign budget leaked.");
            foreach (var path in new[] { $"/analytique/pieces/{Id(foreign)}", $"/analytique/pieces?depotId={f.DepotB}", $"/analytique/budgets?depotId={f.DepotB}",
                $"/analytique/rapport?axeId={f.Axe}&periodeId={f.Period}&depotId={f.DepotB}", $"/analytique/rapport.csv?axeId={f.Axe}&periodeId={f.Period}&depotId={f.DepotB}" })
                Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Get, path));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/pieces", f.PiecePayload(depot: f.DepotB, centre: f.ForeignCentre)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/budgets", f.BudgetPayload(centre: f.ForeignCentre)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, $"/analytique/pieces/{Id(foreign)}/extourner", new {
                version = Version(foreign), periodeId = f.Period, date = Fixtures.Date(Fixtures.Today), motif = "Forbidden" }));
        });

        await FinancialChecks.Run(suite, api, f, prefix);
        await SourceQueryChecks.Run(suite, api, f, prefix);
        await ConcurrencyChecks.Run(suite, api, f, prefix);

        await Check("deactivation revokes existing sessions while preserving validated financial history", async () =>
        {
            int entries; decimal amounts;
            await using (var db = api.Db())
            {
                entries = await db.Set<PieceAnalytique>().CountAsync(); amounts = await db.Set<PieceAnalytique>().SumAsync(x => x.Montant);
                (await db.Parametres.FirstAsync()).AnalytiqueActive = false; await db.SaveChangesAsync();
            }
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Restricted, HttpMethod.Get, "/analytique/pieces"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", f.PiecePayload()));
            await using var verify = api.Db(); Equal(entries, await verify.Set<PieceAnalytique>().CountAsync());
            Equal(amounts, await verify.Set<PieceAnalytique>().SumAsync(x => x.Montant));
        });
    }
}
