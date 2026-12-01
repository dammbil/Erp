using System.Net;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Analytique.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class SourceQueryChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        await suite.Check(prefix + " / SQL source discovery proves every receipt depot and excludes virtual depots", async () =>
        {
            int localPurchase; int partialPurchase; int virtualPurchase; int virtualSale; int virtualDepot;
            await using (var db = api.Db())
            {
                var depot = new Depot { Code = "QA-ANA-VIRT", Libelle = "Dépôt technique virtuel", Virtuel = true, Actif = true };
                db.Depots.Add(depot); await db.SaveChangesAsync(); virtualDepot = depot.Id;
                Reception Receipt(string number, int depotId) => new() { Numero = number, FournisseurId = f.Supplier, DepotId = depotId,
                    Lignes = [new() { ArticleId = f.ServiceArticle, Quantite = 1, CoutUnitaire = 1 }] };
                var local = Receipt("QA-PROOF-A", f.DepotA); var virtualReceipt = Receipt("QA-PROOF-VIRTUAL", virtualDepot);
                db.Receptions.AddRange(local, virtualReceipt); await db.SaveChangesAsync();
                FactureAchat Purchase(string number, params int?[] receiptLines) => new() { Numero = number, NumeroFournisseur = number,
                    FournisseurId = f.Supplier, Date = Fixtures.Today, Statut = StatutFactureAchat.Validee, TotalHt = receiptLines.Length, TotalTtc = receiptLines.Length,
                    Lignes = receiptLines.Select(id => new LigneFactureAchat { ArticleId = f.ServiceArticle, LigneReceptionId = id,
                        Designation = "Prestation justifiée QA", Quantite = 1, PrixUnitaireHt = 1, MontantHt = 1 }).ToList() };
                var proven = Purchase("QA-PROVEN-A", local.Lignes[0].Id);
                var partial = Purchase("QA-PROVEN-PARTIAL", local.Lignes[0].Id, null);
                var technical = Purchase("QA-PROVEN-VIRTUAL", virtualReceipt.Lignes[0].Id);
                var sale = new Document { Numero = "QA-SALE-VIRTUAL", Type = TypeDocument.Facture, Date = Fixtures.Today, TierId = f.Client,
                    DepotId = virtualDepot, Statut = StatutDocument.Valide, TotalHt = 1, TotalTtc = 1 };
                db.FacturesAchat.AddRange(proven, partial, technical); db.Documents.Add(sale); await db.SaveChangesAsync();
                localPurchase = proven.Id; partialPurchase = partial.Id; virtualPurchase = technical.Id; virtualSale = sale.Id;
            }
            var route = $"/analytique/sources?type=FactureAchat&axeId={f.Axe}&q=QA-PROVEN";
            var scoped = Items(await f.Get(route, f.Restricted));
            Equal(1, scoped.Length); Equal(localPurchase, Id(scoped[0]));
            var all = Items(await f.Get(route));
            True(all.Any(x => Id(x) == partialPurchase), "Global user lost unproven source.");
            True(all.All(x => Id(x) != virtualPurchase), "Virtual supplier source leaked.");
            var imported = await f.Import("FactureAchat", localPurchase, client: f.Restricted);
            Equal(1m, Amount(imported)); await f.Validate(imported, f.Restricted);
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureAchat", partialPurchase)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureAchat", virtualPurchase)));
            Equal(0, Items(await f.Get($"/analytique/sources?type=FactureVente&axeId={f.Axe}&q=QA-SALE-VIRTUAL")).Length);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", virtualSale)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/analytique/sources?type=FactureVente&axeId={f.Axe}&depotId={virtualDepot}"));
            foreach (var type in new[] { "", "Manuelle", "999", "DepenseBtp" })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/analytique/sources?type={type}&axeId={f.Axe}"));
        });

        await suite.Check(prefix + " / source search filters before the 200-row limit and keeps exact counts", async () =>
        {
            await using (var db = api.Db())
            {
                for (var index = 0; index < 205; index++) db.Documents.Add(new Document { Numero = $"QA-SOURCE-BULK-{index:000}",
                    Type = TypeDocument.Facture, Statut = StatutDocument.Valide, TierId = f.Client, DepotId = f.DepotA,
                    Date = Fixtures.Today, TotalHt = .001m, TotalTtc = .001m, ClientNom = "Source search QA" });
                await db.SaveChangesAsync();
            }
            var route = $"/analytique/sources?type=FactureVente&axeId={f.Axe}&depotId={f.DepotA}&q=";
            var result = await f.Get(route + "QA-SOURCE-BULK", f.Restricted);
            Equal(205, result.GetProperty("total").GetInt32()); Equal(200, Items(result).Length);
            True(result.GetProperty("tronque").GetBoolean(), "Truncated source list not signalled.");
            var oldest = await f.Get(route + "qa-source-bulk-000", f.Restricted);
            Equal(1, oldest.GetProperty("total").GetInt32()); Equal("QA-SOURCE-BULK-000", Items(oldest)[0].GetProperty("numero").GetString());
            Equal(0, Items(await f.Get(route + Uri.EscapeDataString("%"), f.Restricted)).Length);
            var sale = await f.AdditionalSale(); var imported = await f.Import("FactureVente", sale.Id);
            var lookup = Items(await f.Get(route + Uri.EscapeDataString(sale.Numero!), f.Restricted)).Single();
            True(lookup.GetProperty("importe").GetBoolean(), "Source reservation missing from result.");
            Equal(Id(imported), lookup.GetProperty("pieceId").GetInt32());
        });
    }
}
