using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Favorites;
using Ohrenzeuge.Web.Hosting;
using Ohrenzeuge.Web.MusicKit;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.Print;
using Ohrenzeuge.Web.Rooms;
using Ohrenzeuge.Web.WorkImages;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Audio;

// Docker-HEALTHCHECK: fragt nur /healthz der laufenden Instanz ab, startet keinen eigenen Server.
if (HealthCheckCommand.IsRequested(args))
    return await HealthCheckCommand.RunAsync();

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddLocalSettings();

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.Configure<MusicKitOptions>(builder.Configuration.GetSection(MusicKitOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IEditionCatalog, EditionCatalog>();
builder.Services.AddSingleton<IMusicKitTokenService, MusicKitTokenService>();
builder.Services.AddSingleton<IOverrideStore, JsonFileOverrideStore>();
builder.Services.AddSingleton<IPinAttemptLimiter, PinAttemptLimiter>();
builder.Services.AddSingleton<ICardPdfRenderer, CardPdfRenderer>();
builder.Services.AddSingleton<ICardImageRenderer, CardImageRenderer>();

// Eigene Musikdateien (SPEC 18): Abgleich beim Start, Musik-Code mit Cookie. Die Schlüssel für das Cookie liegen im
// Daten-Volume, damit es einen Neustart des Containers übersteht.
builder.Services.AddSingleton<IAudioLibrary, AudioLibrary>();
builder.Services.AddSingleton<ICoverStore, CoverStore>();
builder.Services.AddSingleton<IMusicAccess, MusicAccess>();
builder.Services.AddKeyedSingleton<IPinAttemptLimiter, PinAttemptLimiter>(MusicEndpoints.LimiterKey);
builder.Services.AddDataProtection().SetApplicationName("Ohrenzeuge");
// "No XML encryptor configured": gewollt. Die Schlüssel schützen nur das Musik-Cookie und liegen im Daten-Volume,
// das ohnehin nur dem Server gehört; ohne Filter warnt jeder neue Schlüssel (alle 90 Tage).
builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection.KeyManagement.XmlKeyManager", LogLevel.Error);
builder.Services.AddOptions<KeyManagementOptions>()
    .Configure<IOptions<AppOptions>, IHostEnvironment, ILoggerFactory>((o, app, env, loggers) =>
        o.XmlRepository = new FileSystemXmlRepository(
            new DirectoryInfo(Path.Combine(ContentPaths.Resolve(env.ContentRootPath, app.Value.DataPath), "keys")), loggers));

// Favoriten (SPEC 19): Listen mit Name und PIN in favorites.json, Cookie über dieselbe Data Protection.
builder.Services.AddFavorites();

// Online-Multiplayer (SPEC 17): Räume nur im Speicher, Echtzeit über SignalR.
builder.Services.Configure<RoomOptions>(builder.Configuration.GetSection(RoomOptions.Section));
builder.Services.AddSingleton<IRoomManager, RoomManager>();
builder.Services.AddSingleton<IGameRandom, SecureGameRandom>();
builder.Services.AddSingleton<IJoinAttemptLimiter, JoinAttemptLimiter>();
builder.Services.AddHostedService<RoomSweeper>();
builder.Services.AddSignalR();

// Titelbilder der Werke: Suche auf Wikipedia im Hintergrund, Ablage unter App:DataPath/work-images.
builder.Services.AddSingleton<IWorkImageStore, FileWorkImageStore>();
builder.Services.AddSingleton<IRequestPacer, RequestPacer>();
builder.Services.AddTransient<PoliteHttpHandler>();
builder.Services.AddHttpClient(WikipediaWorkImageFinder.ClientName, (sp, client) =>
    {
        // Wikimedia verlangt einen beschreibenden User-Agent; die öffentliche Adresse dient als Kontakt.
        var baseUrl = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AppOptions>>().Value.PublicBaseUrl;
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Ohrenzeuge/1.0 (+{(string.IsNullOrWhiteSpace(baseUrl) ? "private" : baseUrl)}; private card game)");
        client.Timeout = TimeSpan.FromSeconds(30);
    })
    .AddHttpMessageHandler<PoliteHttpHandler>()
    .RemoveAllLoggers();   // sonst vier Zeilen je Wikipedia-Anfrage; was zählt, loggen Suche und PoliteHttpHandler selbst
builder.Services.AddSingleton<IWorkImageFinder, WikipediaWorkImageFinder>();
builder.Services.AddHostedService<WorkImageSyncService>();

// Hinter einem Reverse Proxy (SPEC 10): Besucher-IP und https aus den Headern vertrauenswürdiger Proxys übernehmen.
var forwarded = new ForwardedHeadersOptions();
var invalidProxies = TrustedProxies.Apply(forwarded, builder.Configuration[$"{AppOptions.Section}:{nameof(AppOptions.TrustedProxies)}"]);

var app = builder.Build();

if (invalidProxies.Count > 0)
    app.Logger.LogWarning("App:TrustedProxies: ungültige Einträge werden ignoriert: {Entries}", string.Join(", ", invalidProxies));
app.UseForwardedHeaders(forwarded);

// Editionen und Zuordnungen beim Start laden, damit Fehler sofort im Log stehen
// und overrides.json angelegt wird, falls sie fehlt.
var catalog = app.Services.GetRequiredService<IEditionCatalog>();
app.Services.GetRequiredService<IOverrideStore>();
app.Services.GetRequiredService<IFavoriteStore>();
var audio = app.Services.GetRequiredService<IAudioLibrary>();
app.Services.GetRequiredService<ICoverStore>();
// Die Musikdateien liest AudioLibrary im Hintergrund ein (Minuten auf langsamer Platte); die Warnung kommt danach.
var musicAccess = app.Services.GetRequiredService<IMusicAccess>();
_ = audio.Ready.ContinueWith(_ =>
{
    if (!musicAccess.Configured && catalog.Editions.Any(e => audio.CountFiles(e) > 0))
        app.Logger.LogWarning("App:MusicCode ist leer: Eigene Musikdateien sind gesperrt, alle Karten laufen über Apple Music");
}, TaskScheduler.Default);

// Alles unter /api/ und der Healthcheck sind nie cachebar (Proxys, Browser, Service Worker).
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/healthz"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseAudioReadyGate();

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = StaticCachePolicy.For(ctx.Context.Request.Path.Value ?? ""),
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<IWorkImageStore>().FilesDirectory),
    RequestPath = FileWorkImageStore.RequestPath,
    // Die URL trägt eine Version (?v=…), ein ersetztes Bild bekommt also eine neue Adresse.
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public, max-age=86400",
});

app.MapGet("/healthz", () => Results.Ok(new { status = "ok", editions = catalog.Editions.Count }));
app.MapEditionEndpoints();
app.MapOverrideEndpoints();
app.MapPrintEndpoints();
app.MapMusicKitEndpoints();
app.MapMusicEndpoints();
app.MapFavoriteEndpoints();
app.MapRoomEndpoints();
app.MapHub<RoomHub>(RoomHub.Path);

// Kartenlinks aus den QR-Codes (SPEC 8.4): /c/{slug}/{card} öffnet die App, die Karte liest das Frontend aus
// dem Pfad. Auch kaputte Links bekommen die App, die dann eine verständliche Meldung zeigt. index.html
// verweist per <base href="/"> auf die Wurzel, sonst lägen style.css und app.js unter /c/{slug}/.
app.MapFallbackToFile("/c/{**path}", "index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = StaticCachePolicy.Revalidate,
});

// Beitrittslinks /r/{code} (SPEC 17.3): wie Kartenlinks die App, den Code liest das Frontend aus dem Pfad.
app.MapFallbackToFile("/r/{**path}", "index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = StaticCachePolicy.Revalidate,
});

// Unbekannte API-Pfade als JSON-Fehler statt leerer 404.
app.Map("/api/{**rest}", () => Results.NotFound(new { error = "Diesen API-Pfad gibt es nicht." }));

await app.RunAsync();
return 0;

public partial class Program;
