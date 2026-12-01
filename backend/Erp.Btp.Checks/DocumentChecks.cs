using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Btp.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Btp.Checks;

internal static class DocumentChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("linked documents require native rights and coherent client/depot including mixed purchases", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            var quotes = await f.Get(route + "/pieces-disponibles?type=Devis", f.Restricted);
            True(quotes.EnumerateArray().Any(x => x.GetProperty("pieceId").GetInt32() == f.Quote), "matching quote missing");
            True(quotes.EnumerateArray().All(x => x.GetProperty("pieceId").GetInt32() != f.ForeignClientQuote), "other client quote leaked");
            var purchases = await f.Get(route + "/pieces-disponibles?type=FactureFournisseur", f.Restricted);
            True(purchases.EnumerateArray().Any(x => x.GetProperty("pieceId").GetInt32() == f.Purchase), "matching purchase missing");
            True(purchases.EnumerateArray().All(x => x.GetProperty("pieceId").GetInt32() != f.ForeignPurchase && x.GetProperty("pieceId").GetInt32() != f.MixedPurchase), "foreign/mixed-depot purchase leaked");
            foreach (var body in new[] { new { type = "Devis", pieceId = f.ForeignClientQuote }, new { type = "FactureClient", pieceId = f.ForeignDepotInvoice },
                new { type = "FactureFournisseur", pieceId = f.ForeignPurchase }, new { type = "FactureFournisseur", pieceId = f.MixedPurchase }, new { type = "FactureClient", pieceId = f.Quote } })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(f.Restricted, HttpMethod.Post, route + "/pieces", body));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutDocuments, HttpMethod.Get, route + "/pieces-disponibles?type=FactureClient"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutDocuments, HttpMethod.Post, route + "/pieces", new { type = "FactureClient", pieceId = f.Invoice }));
            var quote = await f.Post(route + "/pieces", new { type = "Devis", pieceId = f.Quote }, f.Restricted);
            await f.Post(route + "/pieces", new { type = "FactureClient", pieceId = f.Invoice }, f.Restricted);
            await f.Post(route + "/pieces", new { type = "FactureFournisseur", pieceId = f.Purchase }, f.Restricted);
            var other = await f.NewProject();
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/btp/chantiers/{Id(other)}/pieces", new { type = "Devis", pieceId = f.Quote }));
            var detail = await f.Detail(id); Equal(3, detail.GetProperty("pieces").GetArrayLength());
            Equal(0m, detail.GetProperty("synthese").GetProperty("coutReelHt").GetDecimal(), "commercial pieces are informative, not additional analytical costs");
            var consumption = await f.Post(route + "/consommations", f.ConsumptionPayload());
            await f.Post(route + $"/consommations/{Id(consumption)}/valider", new { version = Version(consumption) });
            detail = await f.Detail(id); Equal(4.69m, detail.GetProperty("synthese").GetProperty("coutReelHt").GetDecimal(), "purchase plus materials must not double-count the same goods");
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/pieces/{Id(quote)}?version=0"));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Reader, HttpMethod.Delete, route + $"/pieces/{Id(quote)}?version={Version(quote)}"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/btp/chantiers/{Id(other)}/pieces/{Id(quote)}?version={Version(quote)}"));
        });

        await Check("document details are redacted when native rights or source scope change", async () =>
        {
            var project = await f.RunningProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            int documentId;
            await using (var db = api.Db())
            {
                var doc = new Document { Type = TypeDocument.Facture, Numero = "QA-BTP-SECRET", TierId = f.ClientA, DepotId = f.DepotA,
                    Statut = StatutDocument.Valide, TotalHt = 1234.567m, TotalTtc = 1469.135m };
                db.Documents.Add(doc); await db.SaveChangesAsync(); documentId = doc.Id;
            }
            var link = await f.Post(route + "/pieces", new { type = "FactureClient", pieceId = documentId });
            var permitted = (await f.Detail(id, f.Restricted)).GetProperty("pieces")[0];
            True(permitted.GetProperty("accessible").GetBoolean(), "authorized document hidden"); Equal(1234.567m, permitted.GetProperty("totalHt").GetDecimal());
            static void Redacted(JsonElement piece)
            {
                Equal(false, piece.GetProperty("accessible").GetBoolean());
                foreach (var key in new[] { "pieceId", "numero", "tiers", "date", "totalHt", "statut", "creePar" })
                    True(!piece.TryGetProperty(key, out _), "unauthorized linked document exposes " + key);
            }
            Redacted((await f.Detail(id, f.WithoutDocuments)).GetProperty("pieces")[0]);
            await using (var db = api.Db()) { (await db.Documents.FindAsync(documentId))!.DepotId = f.DepotB; await db.SaveChangesAsync(); }
            Redacted((await f.Detail(id, f.Restricted)).GetProperty("pieces")[0]);
            await using (var db = api.Db()) { var doc = (await db.Documents.FindAsync(documentId))!; doc.DepotId = f.DepotA; doc.TierId = f.ClientB; await db.SaveChangesAsync(); }
            Redacted((await f.Detail(id, f.Restricted)).GetProperty("pieces")[0]);
            await using (var db = api.Db()) { var doc = (await db.Documents.FindAsync(documentId))!; doc.TierId = f.ClientA; doc.Statut = StatutDocument.Annule; await db.SaveChangesAsync(); }
            Redacted((await f.Detail(id, f.Restricted)).GetProperty("pieces")[0]);
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, route + $"/pieces/{Id(link)}?version={Version(link)}")).RequireSuccess();
            Equal(0, (await f.Detail(id)).GetProperty("pieces").GetArrayLength());
        });

        await Check("project history prevents moving client/depot and preserves child ownership", async () =>
        {
            var project = await f.NewProject(); var id = Id(project); var route = $"/btp/chantiers/{id}";
            var expense = await f.Post(route + "/depenses", f.ExpensePayload());
            project = await f.Detail(id);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.ProjectPayload(client: f.ClientB, version: Version(project))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, route, f.ProjectPayload(depot: f.DepotB, version: Version(project))));
            var other = await f.RunningProject();
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/btp/chantiers/{Id(other)}/depenses/{Id(expense)}/valider", new { version = Version(expense) }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/btp/chantiers/{Id(other)}/depenses/{Id(expense)}/annuler", new { version = Version(expense), motif = "Wrong parent QA" }));
            var saved = await f.Detail(id, f.Restricted); Equal(f.ClientA, saved.GetProperty("clientId").GetInt32()); Equal(f.DepotA, saved.GetProperty("depotId").GetInt32());
            Equal(Version(project), Version(saved)); Equal("Brouillon", saved.GetProperty("depenses")[0].GetProperty("statut").GetString());
        });
    }
}
