using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Erp.Api.Data;
using Erp.Api.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;

// Installation Windows : lancé comme service Windows, le dossier de l'application (wwwroot, appsettings) est celui de l'exécutable.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});
builder.Host.UseWindowsService(o => o.ServiceName = "ERP");
// Fichier de configuration hors du dossier de l'application (installation Windows : chaîne de connexion, compte admin initial),
// conservé lors des mises à jour.
if (builder.Configuration["ERP_CONFIG_FILE"] is { Length: > 0 } fichierConfig)
    builder.Configuration.AddJsonFile(fichierConfig, optional: true, reloadOnChange: false);
var cfg = builder.Configuration;

var cs = cfg.GetConnectionString("Erp")
         ?? $"Host={cfg["POSTGRES_HOST"] ?? "localhost"};Port={cfg["POSTGRES_PORT"] ?? "5432"};" +
            $"Database={cfg["POSTGRES_DB"] ?? "erp"};Username={cfg["POSTGRES_USER"] ?? "erp"};Password={cfg["POSTGRES_PASSWORD"] ?? "erp"}";
builder.Services.AddDbContext<ErpDbContext>(o => o.UseNpgsql(cs)
    .ConfigureWarnings(w => w.Log(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));

builder.Services.AddScoped<SequenceService>();
builder.Services.AddScoped<TierService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<BonStockService>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<ContratService>();
builder.Services.AddScoped<CommunicationService>();
builder.Services.AddScoped<AssistantCreation>();
builder.Services.AddHttpClient<PasserelleSms>(c => c.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddHttpClient<DolibarrClient>();
builder.Services.AddSingleton<EtatReprise>();
builder.Services.AddSingleton<RepriseDolibarr>();
builder.Services.AddHttpClient<Erp.Api.Services.Reprise.OdooClient>();
builder.Services.AddSingleton<Erp.Api.Services.Reprise.MoteurReprise>();
builder.Services.AddScoped<Erp.Api.Services.Reprise.ExcelDonnees>();
builder.Services.AddScoped<ReglementService>();
builder.Services.AddScoped<EfactureService>();
builder.Services.AddScoped<JoFotaraService>();
builder.Services.AddHttpClient<JoFotaraClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AccesDepots>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<ArticleService>();
builder.Services.AddScoped<InventaireService>();
builder.Services.AddScoped<AchatService>();
builder.Services.AddScoped<FactureAchatService>();
builder.Services.AddScoped<ChargeService>();
builder.Services.AddScoped<BanqueService>();
builder.Services.AddScoped<FabricationService>();
builder.Services.AddScoped<PresenceService>();
builder.Services.AddScoped<RhService>();
builder.Services.AddScoped<PointeuseService>();
builder.Services.AddScoped<PaieService>();
builder.Services.AddHostedService<CollectePointeusesJob>();
builder.Services.AddScoped<CaisseService>();
builder.Services.AddScoped<PosService>();
builder.Services.AddScoped<RestaurationService>();
builder.Services.AddScoped<BtpService>();
builder.Services.AddScoped<GmaoService>();
builder.Services.AddScoped<SupervisionService>();
builder.Services.AddScoped<ImmobilisationService>();
builder.Services.AddScoped<ParcService>();
builder.Services.AddScoped<ExcelGestion>();
builder.Services.AddScoped<DocumentsRh>();
builder.Services.AddScoped<OrdresPaiementService>();
builder.Services.AddHostedService<SupervisionJob>();
builder.Services.AddHostedService<SupervisionMqttJob>();
builder.Services.AddHostedService<SupervisionSyslogJob>();
builder.Services.AddScoped<AnalytiqueService>();
builder.Services.AddScoped<ComptabiliteService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<AssistantOutils>();
builder.Services.AddScoped<AssistantService>();
builder.Services.AddHttpClient<AssistantLlm>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<TejService>();
builder.Services.AddSingleton<Secrets>();
builder.Services.AddHttpClient<TtnClient>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHostedService<EfactureConsultationJob>();
builder.Services.AddHostedService<ChargesRecurrentesJob>();
builder.Services.AddHostedService<ContratsJob>();
builder.Services.AddHostedService<CommunicationJob>();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<Droits>();
builder.Services.AddSingleton<LimiteConnexions>();
builder.Services.AddControllers(o => { o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true; o.Filters.Add<DroitsFilter>(); })
    .AddJsonOptions(o =>
{
    o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
});

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "erp.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
        // Compte désactivé ou mot de passe changé depuis la connexion : la session est fermée
        o.Events.OnValidatePrincipal = SessionConnexion.Valider;
    });
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Clés de chiffrement des secrets : dossier fixe si ERP_KEYS_DIR est défini (installation Windows), sinon emplacement par défaut.
var dp = builder.Services.AddDataProtection().SetApplicationName("erp");
if (cfg["ERP_KEYS_DIR"] is { Length: > 0 } dossierCles) dp.PersistKeysToFileSystem(new DirectoryInfo(dossierCles));

// Réponses compressées (Brotli, sinon gzip) : scripts, styles et listes JSON 4 à 8 fois plus légers sur le réseau
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["image/svg+xml", "application/problem+json"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

var app = builder.Build();

// Erreurs : messages métier lisibles côté React.
app.UseExceptionHandler(e => e.Run(async ctx =>
{
    var ex = ctx.Features.Get<IExceptionHandlerFeature>()?.Error;
    (int code, string msg) = ex switch
    {
        ErreurMetier m => (400, m.Message),
        Erp.Core.Services.ErreurRestauration r => (400, r.Message),
        Erp.Core.Services.ErreurBtp b => (400, b.Message),
        Erp.Core.Services.ErreurAnalytique a => (400, a.Message),
        ErreurDroit d => (403, d.Message),
        ConflitRestauration c => (409, c.Message),
        ConflitBtp b => (409, b.Message),
        ConflitGmao g => (409, g.Message),
        ConflitAnalytique a => (409, a.Message),
        DbUpdateConcurrencyException => (409, "Cet élément a été modifié entre-temps. Actualisez avant de recommencer."),
        DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505", ConstraintName: "UX_Restauration_TableOccupee" } } =>
            (409, "Cette table est déjà occupée. Actualisez le plan de salle."),
        DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23503" } } =>
            (409, "Opération impossible : cet élément est utilisé ailleurs. Désactivez-le plutôt."),
        DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505", ConstraintName: { } c } } when c.EndsWith("_Numero") =>
            (409, "Ce numéro de pièce existe déjà : vérifiez le prochain numéro de la séquence (Paramétrage › Numérotation)."),
        DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } } =>
            (409, "Ce code / numéro existe déjà."),
        _ => (500, "Erreur interne du serveur.")
    };
    if (code == 500) app.Logger.LogError(ex, "Erreur non gérée");
    ctx.Response.StatusCode = code;
    ctx.Response.ContentType = "application/json";
    await ctx.Response.WriteAsync(JsonSerializer.Serialize(new { message = msg }));
}));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
    for (var essai = 1; ; essai++)
    {
        try
        {
            await MiseAJourBase.Executer(db, app.Logger);
            break;
        }
        catch (Exception ex) when (essai < 10)
        {
            app.Logger.LogWarning("Base indisponible ({Msg}), nouvel essai dans 3 s…", ex.Message);
            await Task.Delay(3000);
        }
    }
    await Seed.Executer(db, cfg);
    await BanqueService.Rattraper(db);
}

// Le navigateur ne devine jamais le type d'une réponse (fichiers déposés, exports) : pas d'exécution d'un contenu déguisé
app.Use(async (ctx, next) => { ctx.Response.Headers["X-Content-Type-Options"] = "nosniff"; await next(); });
app.UseResponseCompression();
app.UseDefaultFiles();
// Fichiers de l'interface : ceux de /assets portent une empreinte dans leur nom → cache d'un an ;
// index.html est toujours revalidé, pour qu'une mise à jour de l'ERP soit vue au rechargement
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c =>
    {
        var h = c.Context.Response.Headers;
        if (c.Context.Request.Path.StartsWithSegments("/assets")) h.CacheControl = "public, max-age=31536000, immutable";
        else if (c.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) h.CacheControl = "no-cache";
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.Use(SessionConnexion.BloquerSiAChanger);
app.MapControllers();
app.MapGet("/api/sante", () => Results.Ok(new { statut = "ok" })).AllowAnonymous();
// Application React (build copié dans wwwroot)
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache"
}).AllowAnonymous();

app.Run();
