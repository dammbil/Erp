using System.Net;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Analytique.Checks.Assertions;
using static Erp.Restauration.Checks.CheckSuite;

namespace Erp.Analytique.Checks;

internal static class FinancialChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api, Fixtures f, string prefix)
    {
        Task Check(string name, Func<Task> test) => suite.Check(prefix + " / " + name, test);
        await Check("native source permissions and depot proof protect discovery and direct import", async () =>
        {
            var context = await f.Get("/analytique/contexte", f.WithoutSources);
            Equal(0, context.GetProperty("sources").GetArrayLength());
            foreach (var type in new[] { "FactureVente", "FactureAchat", "ConsommationBtp" })
                Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutSources, HttpMethod.Get, $"/analytique/sources?type={type}&axeId={f.Axe}&depotId={f.DepotA}"));
            var sales = Items(await f.Get($"/analytique/sources?type=FactureVente&axeId={f.Axe}&depotId={f.DepotA}", f.Restricted));
            True(sales.Any(x => Id(x) == f.Invoice), "Eligible invoice missing.");
            True(sales.All(x => Id(x) != f.ForeignInvoice && Id(x) != f.UnscopedInvoice && Id(x) != f.DraftInvoice && Id(x) != f.Quote), "Unscoped, foreign or non-accounting document leaked.");
            var purchases = Items(await f.Get($"/analytique/sources?type=FactureAchat&axeId={f.Axe}&depotId={f.DepotA}", f.Restricted));
            True(purchases.All(x => Id(x) != f.Purchase && Id(x) != f.ForeignPurchase), "Unproven supplier depot leaked.");
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutSources, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.Invoice)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.ForeignInvoice)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.UnscopedInvoice)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureAchat", f.Purchase)));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.Restricted, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureAchat", f.ForeignPurchase)));
        });

        await Check("sales invoice and credit import authoritative HT after global discount with correct signs", async () =>
        {
            await using (var db = api.Db())
            {
                var native = await db.Documents.Include(x => x.Lignes).SingleAsync(x => x.Id == f.Invoice);
                True(native.Lignes.Sum(x => x.MontantHt) > native.TotalHt, "Fixture does not exercise global discount.");
            }
            var before = Amount((await f.Report()).GetProperty("synthese"), "produits");
            var invoice = await f.Validate(await f.Import("FactureVente", f.Invoice));
            var credit = await f.Validate(await f.Import("FactureVente", f.Credit));
            Equal(f.InvoiceAmount, Amount(invoice)); Equal(-f.InvoiceAmount, Amount(credit));
            Equal("Produit", invoice.GetProperty("nature").GetString()); Equal("Produit", credit.GetProperty("nature").GetString());
            Equal(before, Amount((await f.Report()).GetProperty("synthese"), "produits"));
            Equal(f.InvoiceAmount, invoice.GetProperty("repartition").EnumerateArray().Sum(x => Amount(x)));
            var noSourceAccess = await f.Detail(Id(invoice), f.WithoutSources);
            Equal(JsonValueKind.Null, noSourceAccess.GetProperty("sourceUrl").ValueKind);
            Equal(f.InvoiceAmount, Amount(noSourceAccess));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.Quote)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.DraftInvoice)));
        });

        await Check("one source per axis prevents duplicates while independent axes never add together", async () =>
        {
            var before = Amount((await f.Report()).GetProperty("synthese"), "produits");
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", f.Invoice)));
            var other = await f.Validate(await f.Import("FactureVente", f.Invoice, centre: f.OtherCentre, axe: f.OtherAxe));
            Equal(f.InvoiceAmount, Amount(other));
            Equal(f.InvoiceAmount, Amount((await f.Report(axe: f.OtherAxe)).GetProperty("synthese"), "produits"));
            Equal(before, Amount((await f.Report()).GetProperty("synthese"), "produits"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/analytique/rapport?periodeId={f.Period}"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/analytique/rapport?axeId={f.Axe}"));
        });

        await Check("supplier charges use post-discount totals and reject stocked or mixed invoices", async () =>
        {
            var items = Items(await f.Get($"/analytique/sources?type=FactureAchat&axeId={f.Axe}&depotId={f.DepotA}"));
            True(items.Any(x => Id(x) == f.Purchase), "Valid non-stock expense missing.");
            True(items.All(x => Id(x) != f.StockPurchase && Id(x) != f.MixedPurchase && Id(x) != f.CancelledPurchase && Id(x) != f.ForeignPurchase), "Ineligible invoice offered for import.");
            foreach (var id in new[] { f.StockPurchase, f.MixedPurchase, f.CancelledPurchase })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureAchat", id)));
            var purchase = await f.Validate(await f.Import("FactureAchat", f.Purchase));
            var credit = await f.Validate(await f.Import("FactureAchat", f.PurchaseCredit));
            Equal(f.PurchaseAmount, Amount(purchase)); Equal(-f.PurchaseAmount, Amount(credit));
            Equal("Charge", purchase.GetProperty("nature").GetString());
            await using var db = api.Db();
            var native = await db.FacturesAchat.Include(x => x.Lignes).SingleAsync(x => x.Id == f.Purchase);
            True(native.Lignes.Sum(x => x.MontantHt) > native.TotalHt, "Purchase fixture does not exercise global discount.");
        });

        await Check("source values cannot be forged and validation rechecks status and native permissions", async () =>
        {
            var native = await f.AdditionalSale();
            var imported = await f.Import("FactureVente", native.Id);
            foreach (var invalid in new[] {
                f.PiecePayload(amount: native.TotalHt + .001m, account: f.ProductAccount, version: Version(imported), reference: native.Numero),
                f.PiecePayload(amount: native.TotalHt, account: f.ProductAccount, date: Fixtures.Today.AddDays(-1), version: Version(imported), reference: native.Numero),
                f.PiecePayload(amount: native.TotalHt, account: f.ProductAccount, axe: f.OtherAxe, centre: f.OtherCentre, version: Version(imported), reference: native.Numero) })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/analytique/pieces/{Id(imported)}", invalid));
            Status(HttpStatusCode.Forbidden, await ApiResponse.Send(f.WithoutSources, HttpMethod.Post, $"/analytique/pieces/{Id(imported)}/valider", new { version = Version(imported) }));
            await f.Validate(imported);
            var purchase = await f.AdditionalPurchase();
            var draft = await f.Import("FactureAchat", purchase.Id);
            await f.Post($"/achats/factures/{purchase.Id}/annuler", new { });
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(draft)}/valider", new { version = Version(draft) }));
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/analytique/pieces/{Id(draft)}?version={Version(draft)}")).RequireSuccess();
        });

        await Check("budgets are positive, unique, versioned and compared to signed actual amounts", async () =>
        {
            foreach (var payload in new[] { f.BudgetPayload(amount: -.001m, centre: f.Centre2), f.BudgetPayload(amount: 1.0001m, centre: f.Centre2) })
                Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/budgets", payload));
            var chargeBudget = await f.Post("/analytique/budgets", f.BudgetPayload(amount: 250.123m));
            await f.Post("/analytique/budgets", f.BudgetPayload(amount: 1000.456m, nature: "Produit"));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/budgets", f.BudgetPayload()));
            var updated = await f.Put($"/analytique/budgets/{Id(chargeBudget)}", f.BudgetPayload(amount: 350.123m, version: Version(chargeBudget)));
            Equal(Version(chargeBudget) + 1, Version(updated));
            Status(HttpStatusCode.Conflict, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/analytique/budgets/{Id(chargeBudget)}", f.BudgetPayload(version: Version(chargeBudget))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/analytique/budgets/{Id(chargeBudget)}", f.BudgetPayload(centre: f.Centre2, version: Version(updated))));
            var totals = (await f.Report(depot: f.DepotA)).GetProperty("synthese");
            Equal(350.123m, Amount(totals, "budgetCharges")); Equal(1000.456m, Amount(totals, "budgetProduits"));
            Equal(Amount(totals, "produits") - Amount(totals, "charges"), Amount(totals, "resultat"));
            Equal(350.123m - Amount(totals, "charges"), Amount(totals, "ecartCharges"));
            Equal(Amount(totals, "produits") - 1000.456m, Amount(totals, "ecartProduits"));
            Equal(Amount(totals, "resultat") - (1000.456m - 350.123m), Amount(totals, "ecartResultat"));
        });

        await Check("extourne retains original history and allocates the exact opposite in its chosen period", async () =>
        {
            var before = Amount((await f.Report()).GetProperty("synthese"), "charges");
            var piece = await f.Validate(await f.NewPiece(f.PiecePayload(amount: 12.345m, allocation: new[] {
                new { centreId = f.Centre1, pourcentage = 33.333m }, new { centreId = f.Centre2, pourcentage = 33.333m }, new { centreId = f.Centre3, pourcentage = 33.334m } })));
            var reverse = await f.Reverse(piece);
            Equal(-12.345m, Amount(reverse)); Equal(Id(piece), reverse.GetProperty("extourneDeId").GetInt32());
            var original = await f.Detail(Id(piece));
            Equal("Validee", original.GetProperty("statut").GetString()); Equal(12.345m, Amount(original));
            Equal(Id(reverse), original.GetProperty("extourneeParId").GetInt32());
            foreach (var line in original.GetProperty("repartition").EnumerateArray())
                Equal(0m, Amount(line) + Amount(reverse.GetProperty("repartition").EnumerateArray().Single(x => x.GetProperty("centreId").GetInt32() == line.GetProperty("centreId").GetInt32())));
            Equal(before, Amount((await f.Report()).GetProperty("synthese"), "charges"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(reverse)}/extourner", new {
                version = Version(reverse), periodeId = f.Period, date = Fixtures.Date(Fixtures.Today), motif = "Extourne d’une extourne interdite" }));
            var historicStart = Fixtures.MonthStart.AddMonths(-3);
            var historic = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-EXT-ORIGINE", historicStart, historicStart.AddMonths(1).AddDays(-1)));
            var another = await f.Validate(await f.NewPiece(f.PiecePayload(amount: 42.321m, period: Id(historic), date: historicStart)));
            await f.Reverse(another);
            Equal(before - 42.321m, Amount((await f.Report()).GetProperty("synthese"), "charges"));
            Equal(42.321m, Amount((await f.Report(period: Id(historic))).GetProperty("synthese"), "charges"));
        });

        await Check("native supplier cancellation waits for every analytical axis and survives module deactivation", async () =>
        {
            var purchase = await f.AdditionalPurchase();
            var first = await f.Validate(await f.Import("FactureAchat", purchase.Id));
            var second = await f.Validate(await f.Import("FactureAchat", purchase.Id, axe: f.OtherAxe, centre: f.OtherCentre));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{purchase.Id}/annuler"));
            await using (var db = api.Db()) { (await db.Parametres.FirstAsync()).AnalytiqueActive = false; await db.SaveChangesAsync(); }
            try { Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{purchase.Id}/annuler")); }
            finally { await using var db = api.Db(); (await db.Parametres.FirstAsync()).AnalytiqueActive = true; await db.SaveChangesAsync(); }
            await f.Reverse(first);
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/achats/factures/{purchase.Id}/annuler"));
            await f.Reverse(second);
            var corrected = await f.Import("FactureAchat", purchase.Id);
            Equal(purchase.TotalHt, Amount(corrected)); // Reservation is released; old entries remain in history.
            (await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/analytique/pieces/{Id(corrected)}?version={Version(corrected)}")).RequireSuccess();
            var cancelled = await f.Post($"/achats/factures/{purchase.Id}/annuler", new { });
            Equal("Annulee", cancelled.GetProperty("statut").GetString());
        });

        await Check("BTP actual consumption cost is frozen and stock reversal requires analytical reversal", async () =>
        {
            var (project, consumption) = await f.NewConsumption();
            var consumptionId = Id(consumption);
            var imported = await f.Validate(await f.Import("ConsommationBtp", consumptionId));
            Equal(Amount(consumption, "coutTotalHt"), Amount(imported));
            decimal stock;
            await using (var db = api.Db()) stock = await db.Stocks.Where(x => x.DepotId == f.DepotA && x.ArticleId == f.Material).SumAsync(x => x.Quantite);
            var route = $"/btp/chantiers/{project}/consommations/{consumptionId}/annuler";
            var body = new { version = Version(consumption), motif = "Retour chantier QA" };
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, route, body));
            await using (var db = api.Db()) Equal(stock, await db.Stocks.Where(x => x.DepotId == f.DepotA && x.ArticleId == f.Material).SumAsync(x => x.Quantite));
            await f.Reverse(imported);
            await f.Post(route, body);
            await using (var db = api.Db()) Equal(stock + 1.234m, await db.Stocks.Where(x => x.DepotId == f.DepotA && x.ArticleId == f.Material).SumAsync(x => x.Quantite));
        });

        await Check("period closure blocks drafts and all subsequent financial mutations", async () =>
        {
            var start = Fixtures.MonthStart.AddMonths(-6);
            var period = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-CLOSE", start, start.AddMonths(1).AddDays(-1)));
            var periodId = Id(period);
            var draft = await f.NewPiece(f.PiecePayload(period: periodId, date: start));
            var budget = await f.Post("/analytique/budgets", f.BudgetPayload(period: periodId));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/periodes/{periodId}/cloturer", new { version = Version(period) }));
            var piece = await f.Validate(draft);
            var closed = await f.Post($"/analytique/periodes/{periodId}/cloturer", new { version = Version(period) });
            Equal("Cloturee", (await f.Report(period: periodId)).GetProperty("periode").GetProperty("statut").GetString());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", f.PiecePayload(period: periodId, date: start)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/budgets", f.BudgetPayload(period: periodId, centre: f.Centre2)));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/analytique/budgets/{Id(budget)}", f.BudgetPayload(period: periodId, version: Version(budget))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Delete, $"/analytique/budgets/{Id(budget)}?version={Version(budget)}"));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, $"/analytique/pieces/{Id(piece)}/extourner", new {
                version = Version(piece), periodeId = periodId, date = Fixtures.Date(start), motif = "Closed period rejected" }));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Put, $"/analytique/periodes/{periodId}", Fixtures.PeriodPayload("QA-CLOSE", start, start.AddMonths(1).AddDays(-1), Version(closed))));
            var correctionPeriod = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-CORRECTION", start.AddMonths(1), start.AddMonths(2).AddDays(-1)));
            await f.Reverse(piece, Id(correctionPeriod), start.AddMonths(1));
        });

        await Check("late source keeps operation date and enters only the first following open period", async () =>
        {
            var oldStart = Fixtures.MonthStart.AddMonths(-2);
            var old = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-ANCIEN", oldStart, oldStart.AddMonths(1).AddDays(-1)));
            var following = await f.Post("/analytique/periodes", Fixtures.PeriodPayload("QA-RATTRAPAGE", oldStart.AddMonths(1), oldStart.AddMonths(2).AddDays(-1)));
            await f.Post($"/analytique/periodes/{Id(old)}/cloturer", new { version = Version(old) });
            var native = await f.AdditionalSale(date: oldStart.AddDays(10));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/importer", f.ImportPayload("FactureVente", native.Id, period: f.Period)));
            var imported = await f.Validate(await f.Import("FactureVente", native.Id, period: Id(following)));
            Equal(Fixtures.Date(oldStart.AddDays(10)), imported.GetProperty("dateOperation").GetString());
            Equal(Fixtures.Date(oldStart.AddMonths(1)), imported.GetProperty("date").GetString());
            Equal(native.TotalHt, Amount(imported));
        });

        await Check("CSV is authorized, spreadsheet-safe and report totals are not journal-limited", async () =>
        {
            var centre = await f.Post("/analytique/centres", f.CentrePayload("QA-CSV", "=1+1;\"Label\""));
            var piece = await f.Validate(await f.NewPiece(f.PiecePayload(centre: Id(centre), amount: .001m)));
            var before = Amount((await f.Report(depot: f.DepotA)).GetProperty("synthese"), "charges");
            // A large synthetic ledger tests the read model, without spending 500 HTTP writes on identical setup.
            await using (var db = api.Db())
            {
                var original = await db.Set<PieceAnalytique>().AsNoTracking().Include(x => x.Repartition).SingleAsync(x => x.Id == Id(piece));
                for (var index = 0; index < 503; index++) db.Add(new PieceAnalytique {
                    Numero = $"QA-BULK-{index:0000}", Date = Fixtures.Today, DateOperation = Fixtures.Today, PeriodeId = f.Period, AxeId = f.Axe, DepotId = f.DepotA,
                    CompteId = f.ChargeAccount, AxeCode = original.AxeCode, AxeLibelle = original.AxeLibelle, CompteCode = original.CompteCode, CompteLibelle = original.CompteLibelle,
                    Nature = NatureAnalytique.Charge, Libelle = "Bulk read-model fixture", Reference = "QA-BULK", Montant = .001m, Statut = StatutPieceAnalytique.Validee,
                    CreePar = "QA", ValideePar = "QA", ValideeLe = DateTime.UtcNow,
                    Repartition = [new() { CentreId = Id(centre), CentreCode = "QA-CSV", CentreLibelle = "=1+1;\"Label\"", Pourcentage = 100, Montant = .001m }] });
                await db.SaveChangesAsync();
            }
            var journal = await f.Get($"/analytique/pieces?axeId={f.Axe}&periodeId={f.Period}&depotId={f.DepotA}");
            Equal(500, Items(journal).Length); True(journal.GetProperty("tronque").GetBoolean(), "Truncated journal was not signalled.");
            True(journal.GetProperty("total").GetInt32() > 500, "True journal count lost.");
            Equal(before + .503m, Amount((await f.Report(depot: f.DepotA)).GetProperty("synthese"), "charges"));
            using var csvResponse = await f.Restricted.GetAsync($"/api/analytique/rapport.csv?axeId={f.Axe}&periodeId={f.Period}");
            Equal(HttpStatusCode.OK, csvResponse.StatusCode); var csv = await csvResponse.Content.ReadAsStringAsync();
            True(csv.Contains("'=1+1;\"\"Label\"\""), "CSV did not escape formula-like centre name and quotes.");
            True(!csv.Contains("Centre financier secret QA") && !csv.Contains("987654.321"), "Foreign financial data leaked through CSV.");
        });

        await Check("validated account and centre snapshots survive renaming and inactive references reject new work", async () =>
        {
            var centre = await f.Post("/analytique/centres", f.CentrePayload("QA-HISTORY", "Ancien libellé centre"));
            var account = await f.Post("/analytique/comptes", new { code = "606902", libelle = "Ancien libellé compte", nature = "Charge", actif = true });
            var piece = await f.Validate(await f.NewPiece(f.PiecePayload(centre: Id(centre), account: Id(account))));
            await f.Put($"/analytique/centres/{Id(centre)}", f.CentrePayload("QA-HISTORY", "Nouveau centre", version: Version(centre), active: false));
            await f.Put($"/analytique/comptes/{Id(account)}", new { code = "606902", libelle = "Nouveau compte", nature = "Charge", actif = false, version = Version(account) });
            var unchanged = await f.Detail(Id(piece));
            Equal("Ancien libellé compte", unchanged.GetProperty("compteLibelle").GetString());
            Equal("Ancien libellé centre", unchanged.GetProperty("repartition")[0].GetProperty("centreLibelle").GetString());
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", f.PiecePayload(centre: Id(centre))));
            Status(HttpStatusCode.BadRequest, await ApiResponse.Send(api.Admin, HttpMethod.Post, "/analytique/pieces", f.PiecePayload(account: Id(account))));
            // A frozen correction must remain possible after a reference is deactivated.
            var reversal = await f.Reverse(piece); Equal(-Amount(piece), Amount(reversal));
            Equal("Ancien libellé centre", reversal.GetProperty("repartition")[0].GetProperty("centreLibelle").GetString());
        });
    }
}
