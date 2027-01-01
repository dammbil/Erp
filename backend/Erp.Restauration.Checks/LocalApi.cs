using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

public sealed class LocalApi : IAsyncDisposable
{
    readonly LocalProcess process;
    readonly string password = Guid.NewGuid().ToString("N") + "aA1!";
    readonly List<HttpClient> clients = [];
    public const string AdminLogin = "restauration-check-admin";
    public Uri BaseAddress { get; }
    public string ConnectionString { get; }
    public HttpClient Admin { get; private set; } = null!;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    LocalApi(EphemeralPostgres pg)
    {
        ConnectionString = pg.ConnectionString;
        BaseAddress = new Uri($"http://127.0.0.1:{LocalProcess.FreeLoopbackPort()}");
        var configuration = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration ?? "Debug";
        var apiAssembly = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Erp.Api/bin", configuration, "net10.0/Erp.Api.dll"));
        if (!File.Exists(apiAssembly)) throw new FileNotFoundException("Build the referenced API before running checks.", apiAssembly);
        var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
            ?? (Environment.GetEnvironmentVariable("DOTNET_ROOT") is string root ? Path.Combine(root, "dotnet") : "dotnet");
        process = new LocalProcess(dotnet, [apiAssembly], Path.GetDirectoryName(apiAssembly)!, new Dictionary<string, string> {
            ["ConnectionStrings__Erp"] = ConnectionString, ["ASPNETCORE_URLS"] = BaseAddress.ToString(), ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["ERP_ADMIN_LOGIN"] = AdminLogin, ["ERP_ADMIN_PASSWORD"] = password, ["XDG_DATA_HOME"] = Path.Combine(pg.DirectoryPath, "app-data"),
            ["Logging__LogLevel__Default"] = "Warning", ["Logging__LogLevel__Microsoft"] = "Warning"
        });
    }

    public static async Task<LocalApi> Start(EphemeralPostgres pg)
    {
        var api = new LocalApi(pg);
        try
        {
            using var probe = new HttpClient { BaseAddress = api.BaseAddress, Timeout = TimeSpan.FromSeconds(2) };
            var ready = false;
            for (var i = 0; i < 150; i++)
            {
                if (api.process.HasExited) throw new InvalidOperationException("Test API exited before readiness: " + api.process.Output);
                try { if ((await probe.GetAsync("/api/sante")).IsSuccessStatusCode) { ready = true; break; } }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                await Task.Delay(200);
            }
            if (!ready) throw new InvalidOperationException("Test API not ready: " + api.process.Output);
            api.Admin = await api.Login(AdminLogin);
            return api;
        }
        catch { await api.DisposeAsync(); throw; }
    }

    /// <summary>Fin de la sortie du serveur de test (exceptions), à joindre aux messages d'échec.</summary>
    public string Sortie(int n = 2000) { var o = process.Output; return o.Length <= n ? o : o[^n..]; }

    public ErpDbContext Db() => new(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task<HttpClient> Login(string login)
    {
        var handler = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false };
        var client = new HttpClient(handler) { BaseAddress = BaseAddress, Timeout = TimeSpan.FromSeconds(30) };
        clients.Add(client);
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { login, motDePasse = password }, Json);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"Test login {login} failed with {(int)response.StatusCode}");
        return client;
    }

    public async Task<HttpClient> CreateUser(string login, int depotId, params ProfilDroit[] rights)
    {
        await using var db = Db();
        var profile = new Profil { Nom = login, Droits = rights.ToList() };
        var user = new Utilisateur { Login = login, NomComplet = "Compte de test", Role = RoleUtilisateur.Utilisateur, Actif = true, TousDepots = false,
            Profil = profile, Depots = [new UtilisateurDepot { DepotId = depotId }] };
        user.PasswordHash = new PasswordHasher<Utilisateur>().HashPassword(user, password);
        db.Utilisateurs.Add(user); await db.SaveChangesAsync();
        return await Login(login);
    }

    /// <summary>Runs a trusted local browser script against this owned API. Credentials stay in child environment variables.</summary>
    public async Task RunBrowser(string script, string nodeExecutable)
    {
        script = Path.GetFullPath(script);
        if (!File.Exists(script)) throw new FileNotFoundException("Browser check script not found.", script);
        await using var browser = new LocalProcess(nodeExecutable, [script], Path.GetDirectoryName(script)!, new Dictionary<string, string> {
            ["RESTAURATION_API_URL"] = BaseAddress.ToString().TrimEnd('/'), ["RESTAURATION_LOGIN"] = AdminLogin,
            ["RESTAURATION_PASSWORD"] = password, ["RESTAURATION_ALLOW_TEST_WRITES"] = "1",
            ["RESTAURATION_VITE_PORT"] = LocalProcess.FreeLoopbackPort().ToString()
        });
        await browser.Wait(TimeSpan.FromMinutes(2));
        Console.WriteLine(browser.Output);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in clients) client.Dispose();
        await process.DisposeAsync();
    }
}

public sealed record ApiResponse(HttpStatusCode Status, JsonElement Body, string Raw)
{
    public bool Ok => (int)Status is >= 200 and < 300;
    public static async Task<ApiResponse> Send(HttpClient client, HttpMethod method, string route, object? body = null)
    {
        using var request = new HttpRequestMessage(method, "/api" + route);
        if (body != null) request.Content = JsonContent.Create(body, options: LocalApi.Json);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var element = string.IsNullOrWhiteSpace(text) ? default : JsonSerializer.Deserialize<JsonElement>(text);
        return new(response.StatusCode, element, text);
    }
    public JsonElement RequireSuccess()
    {
        if (!Ok) throw new InvalidOperationException($"HTTP {(int)Status}: {Raw}");
        return Body;
    }
}
