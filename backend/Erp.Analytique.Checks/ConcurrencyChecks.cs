using System.Net;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Analytique.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class ConcurrencyChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("concurrent imports reserve exactly one source per analytical axis", async () =>
        {
            var native = await f.AdditionalSale();
            var results = await ConcurrentBlocked(api, "PeriodesAnalytiques", f.Period,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", native.Id)));
            Equal(1, results.Count(x => x.Ok)); Equal(1, results.Count(x => x.Status == HttpStatusCode.Conflict));
            await using var db = api.Db();
            Equal(1, await db.Set<PieceAnalytique>().CountAsync(x => x.TypeSource == TypeSourceAnalytique.FactureVente && x.SourceId == native.Id && x.AxeId == f.Axe));
        });

        await Check("validation and period closure serialize under the same PostgreSQL lock", async () =>
        {
            var start = Fixtures.MonthStart.AddMonths(-4);
            var period = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-CONCURRENT-CLOSE", start, start.AddMonths(1).AddDays(-1)));
            var draft = await f.NewPiece(f.PiecePayload(period: Id(period), date: start));
            var results = await ConcurrentBlocked(api, "PeriodesAnalytiques", Id(period),
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(draft)}/valider", new { version = Version(draft) }),
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/periodes/{Id(period)}/cloturer", new { version = Version(period) }));
            True(results[0].Ok, "Validation should succeed: " + results[0].Raw);
            True(results[1].Ok || results[1].Status == HttpStatusCode.BadRequest, "Closure returned an unexpected result: " + results[1].Raw);
            await using var db = api.Db();
            var periodRow = await db.Set<PeriodeAnalytique>().SingleAsync(x => x.Id == Id(period));
            Equal(StatutPieceAnalytique.Validee, (await db.Set<PieceAnalytique>().SingleAsync(x => x.Id == Id(draft))).Statut);
            if (periodRow.Statut == StatutPeriodeAnalytique.Cloturee)
                Equal(0, await db.Set<PieceAnalytique>().CountAsync(x => x.PeriodeId == periodRow.Id && x.Statut == StatutPieceAnalytique.Brouillon));
        });

        await Check("concurrent reversals produce one correction and preserve exact ledger totals", async () =>
        {
            var piece = await f.Validate(await f.NewPiece(f.PiecePayload(amount: -77.777m)));
            var body = new { version = Version(piece), periodeId = f.Period, date = Fixtures.Date(Fixtures.Today), motif = "Concurrent correction QA" };
            var responses = await ConcurrentBlocked(api, "PeriodesAnalytiques", f.Period,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(piece)}/extourner", body));
            Equal(1, responses.Count(x => x.Ok));
            True(responses.Single(x => !x.Ok).Status is HttpStatusCode.Conflict or HttpStatusCode.BadRequest, "Unexpected reversal conflict response.");
            await using var db = api.Db(); var id = Id(piece);
            Equal(1, await db.Set<PieceAnalytique>().CountAsync(x => x.ExtourneDeId == id));
            Equal(0m, await db.Set<PieceAnalytique>().Where(x => x.Id == id || x.ExtourneDeId == id).SumAsync(x => x.Montant));
        });

        await Check("supplier cancellation racing analytical validation cannot leave an active invalid source", async () =>
        {
            var purchase = await f.AdditionalPurchase();
            var imported = await f.Import("FactureAchat", purchase.Id);
            var responses = await ConcurrentBlocked(api, "FacturesAchat", purchase.Id,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(imported)}/valider", new { version = Version(imported) }),
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{purchase.Id}/annuler"));
            Equal(1, responses.Count(x => x.Ok));
            True(responses.Single(x => !x.Ok).Status is HttpStatusCode.BadRequest or HttpStatusCode.Conflict, "Unexpected source race response.");
            await using var db = api.Db();
            var source = await db.FacturesAchat.SingleAsync(x => x.Id == purchase.Id);
            var analytical = await db.Set<PieceAnalytique>().SingleAsync(x => x.Id == Id(imported));
            True(!(source.Statut == StatutFactureAchat.Annulee && analytical.Statut == StatutPieceAnalytique.Validee), "Cancelled invoice was simultaneously validated analytically.");
        });

        await Check("BTP stock cancellation racing analytical validation shares the chantier lock", async () =>
        {
            var (project, consumption) = await f.NewConsumption();
            var imported = await f.Import("ConsommationBtp", Id(consumption));
            var responses = await ConcurrentBlocked(api, "Chantiers", project,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(imported)}/valider", new { version = Version(imported) }),
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/btp/chantiers/{project}/consommations/{Id(consumption)}/annuler", new { version = Version(consumption), motif = "Concurrent return QA" }));
            Equal(1, responses.Count(x => x.Ok));
            True(responses.Single(x => !x.Ok).Status is HttpStatusCode.BadRequest or HttpStatusCode.Conflict, "Unexpected BTP race response.");
            await using var db = api.Db();
            var source = await db.Set<ConsommationChantier>().SingleAsync(x => x.Id == Id(consumption));
            var analytical = await db.Set<PieceAnalytique>().SingleAsync(x => x.Id == Id(imported));
            True(!(source.Statut == StatutCoutChantier.Annulee && analytical.Statut == StatutPieceAnalytique.Validee), "Returned stock was simultaneously recognized as active analytical consumption.");
        });
    }
}
