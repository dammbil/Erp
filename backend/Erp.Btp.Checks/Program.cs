using Erp.Btp.Checks;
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
    var binaries = Option("--postgres-bin") ?? Environment.GetEnvironmentVariable("BTP_POSTGRES_BIN");
    if (browserScript != null && string.IsNullOrWhiteSpace(binaries))
        throw new ArgumentException("Browser checks require --postgres-bin PATH.");
    if (browserScript != null)
    {
        await using var postgres = await EphemeralPostgres.Start(binaries!);
        await using var api = await LocalApi.Start(postgres);
        await new Fixtures(api).Create();
        await suite.Check("Browser / BTP React uses the real PostgreSQL API contract", () => api.RunBrowser(browserScript, Option("--node") ?? "node"));
    }
    else if (string.IsNullOrWhiteSpace(binaries))
        suite.Skip("PostgreSQL/API integration", "Supply --postgres-bin PATH for an owned local cluster. No external database connection string is accepted.");
    else
    {
        foreach (var baseline in new string?[] { null, Option("--baseline-schema") }.Where((path, i) => i == 0 || path != null))
        {
            await using var postgres = await EphemeralPostgres.Start(binaries);
            if (baseline != null)
            {
                var sql = await File.ReadAllTextAsync(baseline);
                if (!sql.Contains("036f884346fa1b0dd04c435683ac68a247cc1174"))
                    throw new ArgumentException("The upgrade baseline must be generated from exact pre-BTP commit 036f884346fa1b0dd04c435683ac68a247cc1174 and contain its provenance header.");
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
    Console.WriteLine($"BTP: {suite.Passed} passed, {suite.Failed} failed.");
}
return suite.Failed == 0 ? 0 : 1;
