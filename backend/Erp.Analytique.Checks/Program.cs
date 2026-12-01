using Erp.Analytique.Checks;
using Erp.Restauration.Checks;

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    if (index >= 0 && (index + 1 >= args.Length || args[index + 1].StartsWith("--")))
        throw new ArgumentException($"A value is required for {name}.");
    return index >= 0 ? args[index + 1] : null;
}
var suite = new CheckSuite();
try
{
    var browserScript = Option("--browser-script");
    if (browserScript == null) await CoreChecks.Run(suite);
    var binaries = Option("--postgres-bin") ?? Environment.GetEnvironmentVariable("ANALYTIQUE_POSTGRES_BIN");
    if (browserScript != null && string.IsNullOrWhiteSpace(binaries))
        throw new ArgumentException("Browser checks require --postgres-bin PATH.");
    if (browserScript != null)
    {
        await using var postgres = await EphemeralPostgres.Start(binaries!);
        await using var api = await LocalApi.Start(postgres);
        var fixtures = new Fixtures(api);
        await fixtures.Create();
        await fixtures.Configure();
        await suite.Check("Browser / analytical accounting uses the real PostgreSQL API contract", () => api.RunBrowser(browserScript, Option("--node") ?? "node"));
    }
    else if (string.IsNullOrWhiteSpace(binaries))
        suite.Skip("PostgreSQL/API integration", "Supply --postgres-bin PATH for an owned local cluster. No external connection string is accepted.");
    else
    {
        foreach (var baseline in new string?[] { null, Option("--baseline-schema") }.Where((path, index) => index == 0 || path != null))
        {
            await using var postgres = await EphemeralPostgres.Start(binaries);
            if (baseline != null)
            {
                var sql = await File.ReadAllTextAsync(baseline);
                if (!sql.Contains("67ba27653de9deb754486edad0e78394b860047f"))
                    throw new ArgumentException("The upgrade baseline must be generated from exact pre-analytical commit 67ba27653de9deb754486edad0e78394b860047f and contain its provenance header.");
                await postgres.LoadBaseline(baseline);
            }
            await using var api = await LocalApi.Start(postgres);
            await IntegrationChecks.Run(suite, api, upgraded: baseline != null);
        }
    }
}
catch (Exception ex)
{
    await suite.Check("Test infrastructure", () => throw new InvalidOperationException(ex.ToString()));
}
finally
{
    if (Option("--report") is string report)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        suite.Save(report);
    }
    Console.WriteLine($"Analytique: {suite.Passed} passed, {suite.Failed} failed.");
}
return suite.Failed == 0 ? 0 : 1;
