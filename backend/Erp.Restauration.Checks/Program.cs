using Erp.Restauration.Checks;

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
var suite = new CheckSuite();
try
{
    var browserScript = Option("--browser-script");
    if (browserScript == null) await CoreChecks.Run(suite);
    var binaries = Option("--postgres-bin") ?? Environment.GetEnvironmentVariable("RESTAURATION_POSTGRES_BIN");
    if (browserScript != null && string.IsNullOrWhiteSpace(binaries)) throw new ArgumentException("Browser checks require --postgres-bin PATH.");
    if (browserScript != null)
    {
        await using var postgres = await EphemeralPostgres.Start(binaries!);
        await using var api = await LocalApi.Start(postgres);
        await new Fixtures(api).Create();
        await suite.Check("Browser / React components use the real PostgreSQL API contract", () => api.RunBrowser(browserScript, Option("--node") ?? "node"));
    }
    else if (string.IsNullOrWhiteSpace(binaries)) suite.Skip("PostgreSQL/API integration", "Supply --postgres-bin PATH to run a fresh, owned local cluster. No production connection string is accepted.");
    else
    {
        foreach (var baseline in new string?[] { null, Option("--baseline-schema") }.Where((path, i) => i == 0 || path != null))
        {
            await using var postgres = await EphemeralPostgres.Start(binaries);
            if (baseline != null) await postgres.LoadBaseline(baseline);
            await using var api = await LocalApi.Start(postgres);
            await IntegrationChecks.Run(suite, api, upgraded: baseline != null);
            if (baseline == null) await SecuriteChecks.Run(suite, api);
            if (baseline == null) await InventairesChecks.Run(suite, api);
            if (baseline == null) await ArticlesUsageChecks.Run(suite, api);
            if (baseline == null) await FiltresChecks.Run(suite, api);
            if (baseline == null) await FacturesAchatChecks.Run(suite, api);
            if (baseline == null) await AchatsModificationChecks.Run(suite, api);
            if (baseline == null) await DroitsChecks.Run(suite, api);
            if (baseline == null) await SalairesChecks.Run(suite, api);
            if (baseline == null) await TiersSaisieChecks.Run(suite, api);
            if (baseline == null) await GeographieChecks.Run(suite, api);
            if (baseline == null) await ComptabilisationChecks.Run(suite, api);
            if (baseline == null) await ArticlesInactifsChecks.Run(suite, api);
            if (baseline == null) await AssistantModulesChecks.Run(suite, api);
        }
    }
}
catch (Exception ex)
{
    await suite.Check("Test infrastructure", () => throw new InvalidOperationException(ex.ToString()));
}
finally
{
    if (Option("--report") is string report) suite.Save(report);
    Console.WriteLine($"Restauration: {suite.Passed} passed, {suite.Failed} failed.");
}
return suite.Failed == 0 ? 0 : 1;
