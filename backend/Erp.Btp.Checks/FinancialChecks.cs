using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

internal static class FinancialChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        static JsonElement Child(JsonElement dossier, string collection, int id) => dossier.GetProperty(collection).EnumerateArray().Single(x => Id(x) == id);
        static decimal Amount(JsonElement dossier, string field) => dossier.GetProperty("synthese").GetProperty(field).GetDecimal();

        await Check("weighted progress and margins use only validated three-decimal expenses", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            await f.Post(route + "/lots", Fixtures.LotPayload("A", 100, 10));
            await f.Post(route + "/lots", Fixtures.LotPayload("B", 300, 90));
            var expense = await f.Post(route + "/depenses", f.ExpensePayload(33.333m));
            await f.Post(route + "/depenses", f.ExpensePayload(999));
            var cancelled = await f.Post(route + "/depenses", f.ExpensePayload(888));
            await f.Post(route + $"/depenses/{Id(cancelled)}/annuler", new { version = Version(cancelled), motif = "Dépense sans effet QA" });
            var draft = await f.Detail(id); Equal(0m, Amount(draft, "coutReelHt")); Equal(70m, Amount(draft, "avancementPct"));
            await f.Post(route + $"/depenses/{Id(expense)}/valider", new { version = Version(expense) });
            var detail = await f.Detail(id); Equal(400m, Amount(detail, "budgetHt")); Equal(33.333m, Amount(detail, "coutDepensesHt"));
            Equal(33.333m, Amount(detail, "coutReelHt")); Equal(366.667m, Amount(detail, "resteBudgetHt"));
            Equal(600m, Amount(detail, "margePrevisionnelleHt")); Equal(966.667m, Amount(detail, "margeCouranteHt"));
        });

        await Check("expenses require coherent amounts, dates, revisions and action rights", async () =>
        {
            var project = await f.NewProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/depenses";
            foreach (var body in new[] { f.ExpensePayload(0), f.ExpensePayload(-1), f.ExpensePayload(1.0001m), f.ExpensePayload(date: Fixtures.Today.AddDays(-8)) })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, body));
            var expense = await f.Post(route, f.ExpensePayload());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(expense)}/valider", new { version = Version(expense) }));
            project = await f.Detail(id);
            project = await f.Post($"/btp/chantiers/{id}/etat", new { version = Version(project), statut = "Planifie" });
            await f.Post($"/btp/chantiers/{id}/etat", new { version = Version(project), statut = "EnCours" });
            var revised = await f.Put(route + $"/{Id(expense)}", f.ExpensePayload(44.444m, version: Version(expense)));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(expense)}/valider", new { version = Version(expense) }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, route + $"/{Id(expense)}/valider", new { version = Version(revised) }));
            var valid = await f.Post(route + $"/{Id(expense)}/valider", new { version = Version(revised) });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + $"/{Id(expense)}", f.ExpensePayload(100, version: Version(valid))));
            var future = await f.Post(route, f.ExpensePayload(date: Fixtures.Today.AddDays(1)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(future)}/valider", new { version = Version(future) }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(expense)}/annuler", new { version = Version(valid), motif = " " }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, route + $"/{Id(expense)}/annuler", new { version = Version(valid), motif = "Refus QA" }));
            var cancelled = await f.Post(route + $"/{Id(expense)}/annuler", new { version = Version(valid), motif = "Correction analytique QA" });
            var replay = await f.Post(route + $"/{Id(expense)}/annuler", new { version = Version(valid), motif = "Correction analytique QA" });
            Equal(Version(cancelled), Version(replay)); Equal(0m, Amount(await f.Detail(id), "coutReelHt"));
        });

        await Check("terrain JSON omits all financial properties, costs, pieces and private notes", async () =>
        {
            var project = await f.RunningProject("Confidential QA"); var id = Id(project); var route = $"/btp/chantiers/{id}";
            await f.Post(route + "/lots", Fixtures.LotPayload());
            await f.Post(route + "/taches", Fixtures.TaskPayload());
            await f.Post(route + "/depenses", f.ExpensePayload());
            await f.Post(route + "/consommations", f.ConsumptionPayload());
            var link = await f.Post(route + "/pieces", new { type = "FactureClient", pieceId = f.Invoice });
            foreach (var path in new[] { "/btp/contexte", "/btp/terrain/chantiers", $"/btp/terrain/chantiers/{id}", "/btp/terrain/planning" })
            {
                var data = await f.Get(path, f.Terrain); NoFinancialFields(data);
                True(!data.GetRawText().Contains("privée QA", StringComparison.Ordinal), "private management notes leaked");
            }
            var detail = await f.Get($"/btp/terrain/chantiers/{id}", f.Terrain);
            foreach (var key in new[] { "notes", "depenses", "consommations", "pieces" }) True(!detail.TryGetProperty(key, out _), "terrain includes " + key);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Get, route));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Post, route + "/consommations", f.ConsumptionPayload()));
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/pieces/{Id(link)}?version={Version(link)}")).RequireSuccess();
        });

        await Check("consumption drafts never move stock and reject invalid stock payloads", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var before = await f.Ledger();
            foreach (var quantity in new[] { 0m, -.001m, 1.0001m })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, f.ConsumptionPayload(quantity)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, new { date = Fixtures.Date(Fixtures.Today), lignes = Array.Empty<object>() }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] { new { articleId = f.ServiceArticle, quantite = 1 } } }));
            Equal(before, await f.Ledger(), "invalid draft must not increment sequence or change stock");
            var consumption = await f.Post(route, f.ConsumptionPayload());
            var revised = await f.Put(route + $"/{Id(consumption)}", f.ConsumptionPayload(3, Version(consumption)));
            var after = await f.Ledger(); Equal(before.Stock, after.Stock); Equal(before.Movements, after.Movements); Equal(before.NextConsumptionNumber + 1, after.NextConsumptionNumber);
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + $"/{Id(consumption)}", f.ConsumptionPayload(999, Version(consumption))));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(consumption)}/valider", new { version = Version(consumption) }));
            await f.Post(route + $"/{Id(consumption)}/annuler", new { version = Version(revised), motif = "Brouillon abandonné QA" });
            Equal(after, await f.Ledger()); Equal(0m, Amount(await f.Detail(id), "coutReelHt"));
        });

        await Check("shortage on second line rolls back first stock movement, costs and versions", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var consumption = await f.Post(route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] {
                new { articleId = f.Material, quantite = 2m }, new { articleId = f.RareMaterial, quantite = 1m } } });
            var before = await f.Ledger(); var header = await f.Detail(id);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(consumption)}/valider", new { version = Version(consumption) }));
            Equal(before, await f.Ledger()); var detail = await f.Detail(id); Equal(Version(header), Version(detail));
            var saved = Child(detail, "consommations", Id(consumption)); Equal(Version(consumption), Version(saved)); Equal("Brouillon", saved.GetProperty("statut").GetString());
            Equal(0m, saved.GetProperty("coutTotalHt").GetDecimal()); Equal(0m, Amount(detail, "coutReelHt"));
        });

        await Check("simultaneous validation and replay issue stock once with frozen real cost", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var consumption = await f.Post(route, f.ConsumptionPayload(3)); var before = await f.Ledger();
            var responses = await ConcurrentBlocked(api, "Chantiers", id,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(consumption)}/valider", new { version = Version(consumption) }));
            foreach (var response in responses) response.RequireSuccess();
            Equal(Id(responses[0].Body), Id(responses[1].Body)); Equal(Version(responses[0].Body), Version(responses[1].Body));
            var after = await f.Ledger(); Equal(before.Stock - 3, after.Stock); Equal(before.Movements + 1, after.Movements); Equal(before.NextConsumptionNumber, after.NextConsumptionNumber);
            var detail = await f.Detail(id); var saved = Child(detail, "consommations", Id(consumption));
            Equal(7.035m, saved.GetProperty("coutTotalHt").GetDecimal()); Equal(7.035m, Amount(detail, "coutMateriauxHt"));
            var stockPath = $"/stock/mouvements?type=ConsommationChantier&articleId={f.Material}";
            static JsonElement Movement(JsonElement response, int consumptionId) => response.GetProperty("items").EnumerateArray()
                .Single(x => x.GetProperty("consommationChantierId").GetInt32() == consumptionId);
            Equal(id, Movement(await f.Get(stockPath, f.Restricted), Id(consumption)).GetProperty("chantierId").GetInt32());
            Equal(JsonValueKind.Null, Movement(await f.Get(stockPath, f.StockOnly), Id(consumption)).GetProperty("chantierId").ValueKind);
            await using (var db = api.Db()) { (await db.Parametres.FirstAsync()).BtpActive = false; await db.SaveChangesAsync(); }
            try { Equal(JsonValueKind.Null, Movement(await f.Get(stockPath, f.Restricted), Id(consumption)).GetProperty("chantierId").ValueKind); }
            finally { await using var db = api.Db(); (await db.Parametres.FirstAsync()).BtpActive = true; await db.SaveChangesAsync(); }
            await f.Post(route + $"/{Id(consumption)}/valider", new { version = Version(consumption) }); Equal(after, await f.Ledger());
            await using (var db = api.Db())
            {
                var movements = await db.Mouvements.Where(x => x.ConsommationChantierId == Id(consumption)).ToListAsync();
                Equal(1, movements.Count); Equal(TypeMouvement.ConsommationChantier, movements[0].Type); Equal(-3m, movements[0].Quantite);
                (await db.Articles.FindAsync(f.Material))!.CoutMoyen = 99; await db.SaveChangesAsync();
            }
            try { Equal(7.035m, Amount(await f.Detail(id), "coutReelHt"), "historical cost must not follow catalogue CMUP"); }
            finally { await using var db = api.Db(); (await db.Articles.FindAsync(f.Material))!.CoutMoyen = 2.345m; await db.SaveChangesAsync(); }
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Terrain, HttpMethod.Post, route + $"/{Id(consumption)}/valider", new { version = Version(consumption) }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route + $"/{Id(consumption)}", f.ConsumptionPayload(1, Version(saved))));
        });

        await Check("simultaneous cancellation and replay restore original stock exactly once", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var before = await f.Ledger(); var consumption = await f.Post(route, f.ConsumptionPayload(2.5m));
            var validated = await f.Post(route + $"/{Id(consumption)}/valider", new { version = Version(consumption) });
            var responses = await ConcurrentBlocked(api, "Chantiers", id,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(consumption)}/annuler", new { version = Version(validated), motif = "Retour QA" }));
            foreach (var response in responses) response.RequireSuccess();
            Equal(Version(responses[0].Body), Version(responses[1].Body));
            var after = await f.Ledger(); Equal(before.Stock, after.Stock); Equal(before.Movements + 2, after.Movements);
            Equal(0m, Amount(await f.Detail(id), "coutMateriauxHt"));
            await f.Post(route + $"/{Id(consumption)}/annuler", new { version = Version(validated), motif = "Retour QA" }); Equal(after, await f.Ledger());
            await using var db = api.Db();
            var movements = await db.Mouvements.Where(x => x.ConsommationChantierId == Id(consumption)).OrderBy(x => x.Id).ToListAsync();
            Equal(2, movements.Count); Equal(TypeMouvement.RetourChantier, movements[1].Type); Equal(0m, movements.Sum(x => x.Quantite));
            Equal(movements[0].CoutUnitaire, movements[1].CoutUnitaire); Equal(movements[0].DepotId, movements[1].DepotId);
        });

        await Check("different projects cannot concurrently consume the same last available stock", async () =>
        {
            var firstProject = await f.RunningProject("Stock partagé A"); var secondProject = await f.RunningProject("Stock partagé B");
            var firstRoute = $"/btp/chantiers/{Id(firstProject)}/consommations"; var secondRoute = $"/btp/chantiers/{Id(secondProject)}/consommations";
            var payload = new { date = Fixtures.Date(Fixtures.Today), lignes = new[] { new { articleId = f.RareMaterial, quantite = .2m } } };
            var first = await f.Post(firstRoute, payload); var second = await f.Post(secondRoute, payload); var before = await f.Ledger();
            Equal(.2m, before.RareStock);
            var responses = await ConcurrentBlocked(api, "Articles", f.RareMaterial,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, firstRoute + $"/{Id(first)}/valider", new { version = Version(first) }),
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, secondRoute + $"/{Id(second)}/valider", new { version = Version(second) }));
            Equal(1, responses.Count(x => x.Ok)); Equal(1, responses.Count(x => x.Status == HttpStatusCode.BadRequest));
            var after = await f.Ledger(); Equal(0m, after.RareStock); Equal(before.Movements + 1, after.Movements);
            var winner = responses.Single(x => x.Ok).Body; var winnerRoute = Id(winner) == Id(first) ? firstRoute : secondRoute;
            await f.Post(winnerRoute + $"/{Id(winner)}/annuler", new { version = Version(winner), motif = "Restitution stock partagé QA" });
            Equal(before.RareStock, (await f.Ledger()).RareStock);
        });

        await Check("lot and serial allocations preserve exact individual costs on return", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var consumption = await f.Post(route, new { date = Fixtures.Date(Fixtures.Today), lignes = new object[] {
                new { articleId = f.TrackedMaterial, quantite = 1m, lotStockId = f.Lot },
                new { articleId = f.SerialMaterial, quantite = 2m, numerosSerie = "QA-BTP-SN-1\nQA-BTP-SN-2" } } });
            var valid = await f.Post(route + $"/{Id(consumption)}/valider", new { version = Version(consumption) });
            var saved = Child(await f.Detail(id), "consommations", Id(consumption));
            Equal(15.346m, saved.GetProperty("coutTotalHt").GetDecimal());
            Equal(12.221m, saved.GetProperty("lignes").EnumerateArray().Single(x => x.GetProperty("articleId").GetInt32() == f.SerialMaterial).GetProperty("coutTotalHt").GetDecimal(), "sum individual serial costs, not rounded mean multiplied by 2");
            await using (var db = api.Db())
            {
                True(await db.NumerosSerie.Where(x => x.ArticleId == f.SerialMaterial).AllAsync(x => x.Statut != StatutSerie.EnStock), "serials stayed available after consumption");
                Equal(9m, await db.Stocks.Where(x => x.ArticleId == f.TrackedMaterial && x.LotId == f.Lot && x.DepotId == f.DepotA).SumAsync(x => x.Quantite));
            }
            await f.Post(route + $"/{Id(consumption)}/annuler", new { version = Version(valid), motif = "Retour exact QA" });
            await using (var db = api.Db())
            {
                var series = await db.NumerosSerie.Where(x => x.ArticleId == f.SerialMaterial).OrderBy(x => x.Numero).ToListAsync();
                True(series.All(x => x.Statut == StatutSerie.EnStock && x.DepotId == f.DepotA), "serial state/depot not restored");
                Equal(5.555m, series[0].CoutUnitaire); Equal(6.666m, series[1].CoutUnitaire);
                Equal(10m, await db.Stocks.Where(x => x.ArticleId == f.TrackedMaterial && x.LotId == f.Lot && x.DepotId == f.DepotA).SumAsync(x => x.Quantite));
                Equal(2m, await db.Stocks.Where(x => x.ArticleId == f.SerialMaterial && x.DepotId == f.DepotA).SumAsync(x => x.Quantite));
            }
        });

        await Check("duplicate serials, blocked lots and future validations are rejected atomically", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] {
                new { articleId = f.SerialMaterial, quantite = 1, numerosSerie = "QA-BTP-SN-1" }, new { articleId = f.SerialMaterial, quantite = 1, numerosSerie = "QA-BTP-SN-1" } } }));
            await using (var db = api.Db()) { (await db.Lots.FindAsync(f.Lot))!.Bloque = true; await db.SaveChangesAsync(); }
            try
            {
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] {
                    new { articleId = f.TrackedMaterial, quantite = 1, lotStockId = f.Lot } } }));
            }
            finally { await using var db = api.Db(); (await db.Lots.FindAsync(f.Lot))!.Bloque = false; await db.SaveChangesAsync(); }
            Equal(before, await f.Ledger());
            var future = await f.Post(route, f.ConsumptionPayload(date: Fixtures.Today.AddDays(1))); var draftLedger = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(future)}/valider", new { version = Version(future) }));
            Equal(draftLedger, await f.Ledger());
        });

        await Check("expired serials and automatic blocked-lot allocation cannot bypass stock validation", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}/consommations";
            var lotDraft = await f.Post(route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] { new { articleId = f.TrackedMaterial, quantite = 1 } } });
            var serialDraft = await f.Post(route, new { date = Fixtures.Date(Fixtures.Today), lignes = new[] { new { articleId = f.SerialMaterial, quantite = 1, numerosSerie = "QA-BTP-SN-1" } } });
            var before = await f.Ledger(); decimal trackedBefore;
            await using (var db = api.Db())
            {
                trackedBefore = await db.Stocks.Where(x => x.ArticleId == f.TrackedMaterial && x.DepotId == f.DepotA).SumAsync(x => x.Quantite);
                (await db.Parametres.FirstAsync()).StockAutoriserNegatif = true;
                (await db.Lots.FindAsync(f.Lot))!.Bloque = true;
                (await db.NumerosSerie.SingleAsync(x => x.ArticleId == f.SerialMaterial && x.Numero == "QA-BTP-SN-1")).DateExpiration = Fixtures.Today.AddDays(-1);
                await db.SaveChangesAsync();
            }
            try
            {
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(lotDraft)}/valider", new { version = Version(lotDraft) }));
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/{Id(serialDraft)}/valider", new { version = Version(serialDraft) }));
                Equal(before, await f.Ledger());
                await using var verify = api.Db();
                Equal(trackedBefore, await verify.Stocks.Where(x => x.ArticleId == f.TrackedMaterial && x.DepotId == f.DepotA).SumAsync(x => x.Quantite));
                Equal(StatutSerie.EnStock, (await verify.NumerosSerie.SingleAsync(x => x.ArticleId == f.SerialMaterial && x.Numero == "QA-BTP-SN-1")).Statut);
            }
            finally
            {
                await using var db = api.Db();
                (await db.Parametres.FirstAsync()).StockAutoriserNegatif = false;
                (await db.Lots.FindAsync(f.Lot))!.Bloque = false;
                (await db.NumerosSerie.SingleAsync(x => x.ArticleId == f.SerialMaterial && x.Numero == "QA-BTP-SN-1")).DateExpiration = null;
                await db.SaveChangesAsync();
            }
        });

        await DocumentChecks.Run(suite, api, f, prefix);

        await Check("concurrent field progress permits one edit and rejects the stale writer", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project);
            var lot = await f.Post($"/btp/chantiers/{id}/lots", Fixtures.LotPayload());
            var responses = await ConcurrentBlocked(api, "Chantiers", id,
                () => ApiResponse.Send(f.Terrain, HttpMethod.Post, $"/btp/terrain/chantiers/{id}/lots/{Id(lot)}/avancement", new { version = Version(lot), avancementPct = 25 }));
            Equal(1, responses.Count(x => x.Ok)); Equal(1, responses.Count(x => x.Status == HttpStatusCode.Conflict));
            var saved = Child(await f.Detail(id), "lots", Id(lot)); Equal(Version(lot) + 1, Version(saved)); Equal(25m, saved.GetProperty("avancementPct").GetDecimal());
        });

        await Check("completion requires finished work and resolved drafts, then locks every edit", async () =>
        {
            var project = await f.NewProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/etat", new { version = Version(project), statut = "Termine" }));
            project = await f.Post(route + "/etat", new { version = Version(project), statut = "Planifie" });
            await f.Post(route + "/etat", new { version = Version(project), statut = "EnCours" });
            var lot = await f.Post(route + "/lots", Fixtures.LotPayload());
            var task = await f.Post(route + "/taches", Fixtures.TaskPayload(Id(lot)));
            project = await f.Detail(id);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/etat", new { version = Version(project), statut = "Termine" }));
            await f.Post($"/btp/terrain/chantiers/{id}/lots/{Id(lot)}/avancement", new { version = Version(lot), avancementPct = 100 }, f.Terrain);
            await f.Post($"/btp/terrain/chantiers/{id}/taches/{Id(task)}/avancement", new { version = Version(task), statut = "Terminee", avancementPct = 100 }, f.Terrain);
            var expense = await f.Post(route + "/depenses", f.ExpensePayload());
            project = await f.Detail(id);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/etat", new { version = Version(project), statut = "Termine" }));
            var valid = await f.Post(route + $"/depenses/{Id(expense)}/valider", new { version = Version(expense) });
            project = await f.Detail(id); var closed = await f.Post(route + "/etat", new { version = Version(project), statut = "Termine" });
            var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.ProjectPayload(version: Version(closed))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/lots", Fixtures.LotPayload("NEW")));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/depenses", f.ExpensePayload()));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/consommations", f.ConsumptionPayload()));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Terrain, HttpMethod.Post, $"/btp/terrain/chantiers/{id}/journal", Fixtures.JournalPayload()));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + $"/depenses/{Id(expense)}/annuler", new { version = Version(valid), motif = "Interdit après clôture" }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/etat", new { version = Version(closed), statut = "EnCours" }));
            Equal(before, await f.Ledger()); Equal(Version(closed), Version(await f.Detail(id)));
        });

        await Check("cancellation cannot hide validated costs and terminal project stays immutable", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            var consumption = await f.Post(route + "/consommations", f.ConsumptionPayload());
            var valid = await f.Post(route + $"/consommations/{Id(consumption)}/valider", new { version = Version(consumption) });
            project = await f.Detail(id); var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/annuler", new { version = Version(project), motif = "Annulation projet QA" }));
            Equal(before, await f.Ledger());
            await f.Post(route + $"/consommations/{Id(consumption)}/annuler", new { version = Version(valid), motif = "Restitution préalable QA" });
            project = await f.Detail(id);
            var cancelled = await f.Post(route + "/annuler", new { version = Version(project), motif = "Annulation projet QA" });
            await f.Post(route + "/annuler", new { version = Version(project), motif = "Annulation projet QA" });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.ProjectPayload(version: Version(cancelled))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route + "/consommations", f.ConsumptionPayload()));
            Equal("Annule", (await f.Detail(id)).GetProperty("statut").GetString());
        });
    }
}
