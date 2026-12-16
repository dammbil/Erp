using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Restauration.Checks;

public static class IntegrationChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, bool upgraded)
    {
        var prefix = upgraded ? "Upgrade/API" : "Fresh/API";
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("new schema, constraints and activation default", async () =>
        {
            await using var db = api.Db();
            Equal(false, (await db.Parametres.FirstAsync()).RestaurationActive, "module defaults off");
            Equal(0, await db.CommandesRestauration.CountAsync());
            await using var connection = new NpgsqlConnection(api.ConnectionString); await connection.OpenAsync();
            await using var index = new NpgsqlCommand("SELECT indexdef FROM pg_indexes WHERE indexname = 'UX_Restauration_TableOccupee'", connection);
            var definition = (string?)await index.ExecuteScalarAsync();
            True(definition != null && definition.Contains("UNIQUE") && definition.Contains("WHERE"), "partial unique table index missing");
            await using var foreignKeys = new NpgsqlCommand("SELECT COUNT(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid WHERE c.contype = 'f' AND t.relname IN ('TablesRestauration','CarteRestauration','CommandesRestauration','LignesCommandesRestauration')", connection);
            True((long)(await foreignKeys.ExecuteScalarAsync())! >= 10, "restaurant foreign keys missing");
            if (upgraded) True(await db.Tiers.AnyAsync(t => t.Code == "LEGACY_RESTAURATION_TEST" && t.RaisonSociale == "Legacy data preserved"), "legacy data lost during upgrade");
        });
        await Check("disabled module refuses reads and writes without creating rows", async () =>
        {
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, "/restauration/contexte"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/restauration/tables", new { code = "OFF", places = 2, depotId = 1 }));
            await using var db = api.Db(); Equal(0, await db.TablesRestauration.CountAsync());
        });
        var f = new Fixtures(api);
        await f.Create();

        await Check("authentication and read-only permissions enforced server-side", async () =>
        {
            using var anonymous = new HttpClient { BaseAddress = api.BaseAddress };
            Status(HttpStatusCode.Unauthorized, await ApiResponse.Send(anonymous, HttpMethod.Get, "/restauration/tables"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutRights, HttpMethod.Get, "/restauration/contexte"));
            (await ApiResponse.Send(f.Reader, HttpMethod.Get, "/restauration/tables")).RequireSuccess();
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Post, "/restauration/commandes", f.OrderPayload()));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Put, $"/restauration/tables/{f.TableA}", new { code = "A01", places = 4, depotId = f.DepotA, version = 1 }));
        });

        await Check("depot scope filters context and rejects foreign resource IDs", async () =>
        {
            var context = await f.Get("/restauration/contexte", f.Restricted);
            Equal(1, context.GetProperty("depots").GetArrayLength());
            Equal(f.DepotA, context.GetProperty("depots")[0].GetProperty("id").GetInt32());
            True(context.GetProperty("tables").EnumerateArray().All(t => t.GetProperty("depotId").GetInt32() == f.DepotA), "foreign tables leaked");
            var foreign = await f.NewOrder(depot: f.DepotB); var id = Id(foreign);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Get, $"/restauration/commandes/{id}"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/restauration/commandes", f.OrderPayload(depot: f.DepotB)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, $"/restauration/commandes/{id}/envoyer", new { version = Version(foreign) }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Get, $"/restauration/besoins?commandeId={id}"));
        });

        await Check("concurrent orders reserve a table once (two real blocked requests)", async () =>
        {
            var responses = await ConcurrentBlocked(api, "TablesRestauration", f.TableA,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, "/restauration/commandes", f.OrderPayload(mode: "SurPlace", table: f.TableA)));
            Equal(1, responses.Count(r => r.Ok)); Equal(1, responses.Count(r => r.Status == HttpStatusCode.Conflict));
            var order = responses.Single(r => r.Ok).Body;
            await using var db = api.Db();
            Equal(1, await db.CommandesRestauration.CountAsync(c => c.TableId == f.TableA && c.Statut != StatutCommandeRestauration.Encaissee && c.Statut != StatutCommandeRestauration.Annulee));
            await f.Post($"/restauration/commandes/{Id(order)}/annuler", new { version = Version(order), motif = "Libération test" });
            var next = await f.NewOrder(mode: "SurPlace", table: f.TableA);
            True(Id(next) != Id(order), "table should be reusable after cancellation");
        });

        await Check("stale revisions cannot overwrite order, card or table edits", async () =>
        {
            var order = await f.NewOrder(); var oldVersion = Version(order);
            var updated = await f.Put($"/restauration/commandes/{Id(order)}", f.OrderPayload(quantity: 3, version: oldVersion, lineId: order.GetProperty("lignes")[0].GetProperty("id").GetInt32()));
            Equal(oldVersion + 1, Version(updated));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/commandes/{Id(order)}", f.OrderPayload(quantity: 8, version: oldVersion)));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/envoyer", new { version = oldVersion }));
            Equal(3m, (await f.Get($"/restauration/commandes/{Id(order)}")).GetProperty("lignes")[0].GetProperty("quantite").GetDecimal());
            var card = (await f.Get("/restauration/carte")).EnumerateArray().Single(c => Id(c) == f.CardA);
            await f.Put($"/restauration/carte/{f.CardA}", f.CardPayload(f.DepotA, Version(card)));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/carte/{f.CardA}", f.CardPayload(f.DepotA, Version(card), 999)));
            var table = (await f.Get("/restauration/tables")).EnumerateArray().Single(t => Id(t) == f.TableB);
            var payload = new { code = "B01", libelle = "Table B01", salle = "Salle B", places = 6, depotId = f.DepotB, actif = true, version = Version(table) };
            await f.Put($"/restauration/tables/{f.TableB}", payload);
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/tables/{f.TableB}", payload));
        });

        await Check("kitchen workflow is restricted, private prices omitted, stock untouched", async () =>
        {
            var before = await f.Ledger(); var order = await f.NewOrder(); var id = Id(order);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{id}/etat", new { version = Version(order), statut = "Prete" }));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Kitchen, HttpMethod.Get, $"/restauration/commandes/{id}"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Kitchen, HttpMethod.Post, $"/restauration/cuisine/{id}/etat", new { version = Version(order), statut = "Envoyee" }));
            order = await f.Post($"/restauration/commandes/{id}/envoyer", new { version = Version(order) });
            var board = await f.Get("/restauration/cuisine?poste=Cuisine", f.Kitchen);
            var kitchenOrder = board.EnumerateArray().Single(c => Id(c) == id);
            True(!kitchenOrder.TryGetProperty("totalTtc", out _), "kitchen exposes total price");
            True(!kitchenOrder.GetProperty("lignes")[0].TryGetProperty("prixUnitaireTtc", out _), "kitchen exposes line price");
            order = await f.Post($"/restauration/cuisine/{id}/etat", new { version = Version(order), statut = "EnPreparation" }, f.Kitchen);
            order = await f.Post($"/restauration/cuisine/{id}/etat", new { version = Version(order), statut = "Prete" }, f.Kitchen);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Kitchen, HttpMethod.Post, $"/restauration/cuisine/{id}/etat", new { version = Version(order), statut = "Servie" }));
            await f.Post($"/restauration/commandes/{id}/etat", new { version = Version(order), statut = "Servie" });
            Equal(before, await f.Ledger(), "draft/preparation/service must not touch stock or tickets");
        });

        await Check("used table and card identities cannot move historical orders to another depot", async () =>
        {
            var table = await f.Post("/restauration/tables", new { code = "HISTORY", libelle = "Historique QA", salle = "Salle A", places = 6, depotId = f.DepotA });
            var order = await f.NewOrder(mode: "SurPlace", table: Id(table));
            await f.Post($"/restauration/commandes/{Id(order)}/annuler", new { version = Version(order), motif = "Historique fermé" });
            // The table is free: this exercises the history guard rather than the occupied-table guard.
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/tables/{Id(table)}",
                new { code = "HISTORY", libelle = "Historique QA", salle = "Salle B", places = 6, depotId = f.DepotB, version = Version(table) }));
            var card = (await f.Get("/restauration/carte")).EnumerateArray().Single(c => Id(c) == f.CardA);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/carte/{f.CardA}", f.CardPayload(f.DepotB, Version(card))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/restauration/carte/{f.CardA}",
                new { articleId = f.Ingredient, depotId = f.DepotA, categorie = "Plats", poste = "Cuisine", version = Version(card) }));
            await using var db = api.Db();
            var savedTable = await db.TablesRestauration.FindAsync(Id(table)); Equal(f.DepotA, savedTable!.DepotId); Equal(Version(table), savedTable.Version);
            var savedCard = await db.CarteRestauration.FindAsync(f.CardA); Equal(f.DepotA, savedCard!.DepotId); Equal(f.Dish, savedCard.ArticleId); Equal(Version(card), savedCard.Version);
            (await ApiResponse.Send(f.Restricted, HttpMethod.Get, $"/restauration/commandes/{Id(order)}")).RequireSuccess();
        });

        await Check("checkout requires POS create rights, ready state and an open session", async () =>
        {
            var order = await f.NewOrder(); var id = Id(order); var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{id}/encaisser", f.Payment(Version(order), 23.8m)));
            order = await f.Ready(order);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutPos, HttpMethod.Post, $"/restauration/commandes/{id}/encaisser", f.Payment(Version(order), 23.8m)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.WithoutSession, HttpMethod.Post, $"/restauration/commandes/{id}/encaisser", f.Payment(Version(order), 23.8m)));
            Equal(before, await f.Ledger());
        });

        await Check("insufficient payment rolls back ticket, payments and stock", async () =>
        {
            var order = await f.Ready(await f.NewOrder()); var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(order), 0.001m)));
            Equal(before, await f.Ledger());
            var unchanged = await f.Get($"/restauration/commandes/{Id(order)}"); Equal(Version(order), Version(unchanged)); Equal("Prete", unchanged.GetProperty("statut").GetString());
        });

        await Check("insufficient stock rolls back the entire POS checkout transaction", async () =>
        {
            var order = await f.Ready(await f.NewOrder(1000)); var before = await f.Ledger();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(order), 11900m)));
            Equal(before, await f.Ledger()); Equal(Version(order), Version(await f.Get($"/restauration/commandes/{Id(order)}")));
        });

        JsonElement concurrentOrder = default;
        int concurrentTicket = 0;
        await Check("concurrent/replayed checkout creates one ticket and one stock issue", async () =>
        {
            concurrentOrder = await f.Ready(await f.NewOrder()); var id = Id(concurrentOrder); var before = await f.Ledger();
            var responses = await ConcurrentBlocked(api, "CommandesRestauration", id,
                () => ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{id}/encaisser", f.Payment(Version(concurrentOrder), 23.8m)));
            foreach (var r in responses) r.RequireSuccess();
            concurrentTicket = Id(responses[0].Body); Equal(concurrentTicket, Id(responses[1].Body));
            Equal(1, responses.Count(r => r.Body.GetProperty("dejaEncaissee").GetBoolean()));
            var after = await f.Ledger(); Equal(before.Stock - 2, after.Stock); Equal(before.Tickets + 1, after.Tickets); Equal(before.Payments + 1, after.Payments); Equal(before.Movements + 1, after.Movements); Equal(before.NextTicketNumber + 1, after.NextTicketNumber);
            var replay = await f.Post($"/restauration/commandes/{id}/encaisser", f.Payment(Version(concurrentOrder), 23.8m));
            Equal(concurrentTicket, Id(replay)); Equal(true, replay.GetProperty("dejaEncaissee").GetBoolean()); Equal(after, await f.Ledger());
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutPos, HttpMethod.Post, $"/restauration/commandes/{id}/encaisser", f.Payment(Version(concurrentOrder), 23.8m)));
        });

        await Check("catering needs use recipe yield/losses, shortages and dates without stock writes", async () =>
        {
            var before = await f.Ledger(); var order = await f.NewOrder(20, "Traiteur");
            var needs = await f.Get($"/restauration/besoins?commandeId={Id(order)}");
            Equal(1, needs.GetProperty("commandes").GetInt32()); Equal(1, needs.GetProperty("lignes").GetArrayLength());
            var line = needs.GetProperty("lignes")[0]; Equal(f.Ingredient, line.GetProperty("articleId").GetInt32());
            Equal(1.1m, line.GetProperty("quantiteNecessaire").GetDecimal()); Equal(0.4m, line.GetProperty("stockDisponible").GetDecimal()); Equal(0.7m, line.GetProperty("manquant").GetDecimal());
            Equal(0, (await f.Get($"/restauration/besoins?commandeId={Id(order)}&au={DateTime.Today:yyyy-MM-dd}")).GetProperty("commandes").GetInt32());
            await f.Post($"/restauration/commandes/{Id(order)}/annuler", new { version = Version(order), motif = "Événement annulé" });
            Equal(0, (await f.Get($"/restauration/besoins?commandeId={Id(order)}")).GetProperty("commandes").GetInt32());
            Equal(before, await f.Ledger());
        });

        await Check("quote stays frozen through catalogue changes and forged POS fields", async () =>
        {
            var order = await f.NewOrder(); var before = await f.Ledger();
            var card = (await f.Get("/restauration/carte")).EnumerateArray().Single(c => Id(c) == f.CardA);
            await f.Put($"/restauration/carte/{f.CardA}", f.CardPayload(f.DepotA, Version(card), 55));
            await using (var db = api.Db()) { var article = await db.Articles.FindAsync(f.Dish); article!.TauxTvaId = f.Vat0; article.Designation = "Catalogue changé"; await db.SaveChangesAsync(); }
            try
            {
                order = await f.Put($"/restauration/commandes/{Id(order)}", f.OrderPayload(version: Version(order), lineId: order.GetProperty("lignes")[0].GetProperty("id").GetInt32()));
                Equal(23.8m, order.GetProperty("totalTtc").GetDecimal()); Equal(19m, order.GetProperty("lignes")[0].GetProperty("tauxTva").GetDecimal());
                order = await f.Ready(order);
                var result = (await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/encaisser", new { version = Version(order), paiements = new[] { new { modePaiementId = f.CashMode, montant = 23.8m } },
                    totalTtc = 0.001m, lignes = new[] { new { articleId = f.Ingredient, quantite = 999, prixUnitaireTtc = 0.001m, tauxTva = 0 } } })).RequireSuccess();
                await using var verify = api.Db(); var ticket = await verify.TicketsPos.Include(t => t.Lignes).SingleAsync(t => t.Id == Id(result));
                Equal(23.8m, ticket.TotalTtc); Equal(3.8m, ticket.TotalTva); Equal(f.Dish, ticket.Lignes.Single().ArticleId); Equal("Plat QA figé", ticket.Lignes.Single().Designation);
                Equal(before.Stock - 2, (await f.Ledger()).Stock);
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/annuler", new { version = Version(order) + 1, motif = "Must use POS" }));
            }
            finally
            {
                await using var db = api.Db(); var article = await db.Articles.FindAsync(f.Dish); article!.TauxTvaId = f.Vat19; article.Designation = "Plat QA figé";
                var restore = await db.CarteRestauration.FindAsync(f.CardA); restore!.PrixTtc = 11.9m; await db.SaveChangesAsync();
            }
        });

        await Check("normal POS sale, replacement and cancellation retain stock/accounting behavior", async () =>
        {
            var before = await f.Ledger();
            object Payload(decimal qty, int? replaced = null) => new { depotId = f.DepotA, remplaceTicketId = replaced,
                lignes = new[] { new { articleId = f.Dish, quantite = qty, prixUnitaireTtc = 11.9m, remisePct = 0 } },
                paiements = new[] { new { modePaiementId = f.CashMode, montant = qty * 11.9m } } };
            var first = await f.Post("/pos/tickets", Payload(1)); Equal(before.Stock - 1, (await f.Ledger()).Stock);
            var replacement = await f.Post("/pos/tickets", Payload(2, Id(first))); Equal(before.Stock - 2, (await f.Ledger()).Stock);
            await using (var db = api.Db()) { var old = await db.TicketsPos.FindAsync(Id(first)); Equal(StatutTicket.Annule, old!.Statut); Equal(Id(replacement), old.RemplaceParId); }
            await f.Post($"/pos/tickets/{Id(replacement)}/annuler", new { motif = "Annulation QA" }); Equal(before.Stock, (await f.Ledger()).Stock);
        });

        await Check("POS cancellation links restaurant history and frees the occupied table", async () =>
        {
            var order = await f.Ready(await f.NewOrder(mode: "SurPlace", table: f.TableB, depot: f.DepotB));
            var ticket = await f.Post($"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(order), 23.8m));
            await f.Post($"/pos/tickets/{Id(ticket)}/annuler", new { motif = "Annulation de la vente" });
            var cancelled = await f.Get($"/restauration/commandes/{Id(order)}"); Equal("Annulee", cancelled.GetProperty("statut").GetString()); Equal(Id(ticket), cancelled.GetProperty("ticketPosId").GetInt32());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(cancelled), 23.8m)));
            await f.NewOrder(mode: "SurPlace", table: f.TableB, depot: f.DepotB);
        });

        await Check("restaurant checkout adds the POS stamp to the amount due", async () =>
        {
            await using (var db = api.Db()) { var p = await db.Parametres.FirstAsync(); p.PosTimbreActif = true; p.PosTimbreMontant = 0.1m; p.PosTimbreSeuil = 0; await db.SaveChangesAsync(); }
            try
            {
                var order = await f.Ready(await f.NewOrder());
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(order), 23.8m)));
                var ticket = await f.Post($"/restauration/commandes/{Id(order)}/encaisser", f.Payment(Version(order), 23.9m));
                await using var db = api.Db();
                var t = await db.TicketsPos.FindAsync(Id(ticket));
                Equal(0.1m, t!.Timbre); Equal(23.9m, t.TotalTtc);
            }
            finally
            {
                await using var db = api.Db(); var p = await db.Parametres.FirstAsync(); p.PosTimbreActif = false; await db.SaveChangesAsync();
            }
        });

        await Check("session closure is preserved and a lost checkout response can still be replayed", async () =>
        {
            var expected = await f.Get($"/pos/sessions/{f.Session}/attendus");
            var amounts = expected.EnumerateArray().Select(e => new { modePaiementId = e.GetProperty("modePaiementId").GetInt32(), montant = e.GetProperty("theorique").GetDecimal() }).ToArray();
            var result = await f.Post($"/pos/sessions/{f.Session}/cloturer", new { comptes = amounts, notes = "Clôture QA" }); Equal("Cloturee", result.GetProperty("statut").GetString());
            var before = await f.Ledger();
            var replay = await f.Post($"/restauration/commandes/{Id(concurrentOrder)}/encaisser", f.Payment(Version(concurrentOrder), 23.8m));
            Equal(concurrentTicket, Id(replay)); Equal(true, replay.GetProperty("dejaEncaissee").GetBoolean()); Equal(before, await f.Ledger());
        });

        await Check("disabling the module takes effect on existing clients and stored orders", async () =>
        {
            await using (var db = api.Db()) { var p = await db.Parametres.FirstAsync(); p.RestaurationActive = false; await db.SaveChangesAsync(); }
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, "/restauration/cuisine"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/restauration/commandes/{Id(concurrentOrder)}"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/restauration/commandes", f.OrderPayload()));
        });
    }

    static int Id(JsonElement element) => element.GetProperty("id").GetInt32();
    static int Version(JsonElement element) => element.GetProperty("version").GetInt32();
    static void Status(HttpStatusCode expected, ApiResponse response) => Equal(expected, response.Status, response.Raw);

    /// <summary>A third connection holds the row lock until both independent HTTP requests are waiting in PostgreSQL.</summary>
    static async Task<ApiResponse[]> ConcurrentBlocked(LocalApi api, string table, int id, Func<Task<ApiResponse>> request)
    {
        if (table is not ("TablesRestauration" or "CommandesRestauration")) throw new ArgumentException("Unexpected test table.");
        await using var connection = new NpgsqlConnection(api.ConnectionString); await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var locked = new NpgsqlCommand($"SELECT \"Id\" FROM \"{table}\" WHERE \"Id\" = @id FOR UPDATE", connection, transaction))
        { locked.Parameters.AddWithValue("id", id); await locked.ExecuteScalarAsync(); }
        var first = request(); var second = request(); var blocked = 0L;
        try
        {
            for (var i = 0; i < 100; i++)
            {
                await using var inspect = new NpgsqlCommand("SELECT COUNT(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE @table", connection, transaction);
                inspect.Parameters.AddWithValue("table", "%\"" + table + "\"%FOR UPDATE%");
                blocked = (long)(await inspect.ExecuteScalarAsync())!;
                if (blocked >= 2) break;
                // Clear PostgreSQL's transaction-local statistics snapshot before polling again.
                await using var clear = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", connection, transaction); await clear.ExecuteNonQueryAsync();
                await Task.Delay(50);
            }
        }
        finally { await transaction.CommitAsync(); }
        var responses = await Task.WhenAll(first, second);
        True(blocked >= 2, "The two HTTP requests were not observed concurrently waiting on the row lock.");
        return responses;
    }
}
