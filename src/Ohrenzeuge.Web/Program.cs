using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.MusicKit;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.Print;
using Ohrenzeuge.Web.WorkImages;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddLocalSettings();

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.Configure<MusicKitOptions>(builder.Configuration.GetSection(MusicKitOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IEditionCatalog, EditionCatalog>();
builder.Services.AddSingleton<IMusicKitTokenService, MusicKitTokenService>();
builder.Services.AddSingleton<IOverrideStore, JsonFileOverrideStore>();
builder.Services.AddSingleton<ICardPdfRenderer, CardPdfRenderer>();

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
    .AddHttpMessageHandler<PoliteHttpHandler>();
builder.Services.AddSingleton<IWorkImageFinder, WikipediaWorkImageFinder>();
builder.Services.AddHostedService<WorkImageSyncService>();

var app = builder.Build();

// Editionen und Zuordnungen beim Start laden, damit Fehler sofort im Log stehen
// und overrides.json angelegt wird, falls sie fehlt.
var catalog = app.Services.GetRequiredService<IEditionCatalog>();
app.Services.GetRequiredService<IOverrideStore>();

// Alles unter /api/ ist nie cachebar (Cloudflare, Browser, Service Worker).
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
        context.Response.Headers.CacheControl = "no-store";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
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

// Kartenlinks aus den QR-Codes (SPEC 8.4): /c/{slug}/{card} öffnet die App, die Karte liest das Frontend aus
// dem Pfad. Auch kaputte Links bekommen die App, die dann eine verständliche Meldung zeigt. index.html
// verweist per <base href="/"> auf die Wurzel, sonst lägen style.css und app.js unter /c/{slug}/.
app.MapFallbackToFile("/c/{**path}", "index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

// Unbekannte API-Pfade als JSON-Fehler statt leerer 404.
app.Map("/api/{**rest}", () => Results.NotFound(new { error = "Diesen API-Pfad gibt es nicht." }));

app.Run();

public partial class Program;
