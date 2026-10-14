using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.MusicKit;
using Ohrenzeuge.Web.Overrides;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddLocalSettings();

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.Configure<MusicKitOptions>(builder.Configuration.GetSection(MusicKitOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IEditionCatalog, EditionCatalog>();
builder.Services.AddSingleton<IMusicKitTokenService, MusicKitTokenService>();
builder.Services.AddSingleton<IOverrideStore, JsonFileOverrideStore>();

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

app.MapGet("/healthz", () => Results.Ok(new { status = "ok", editions = catalog.Editions.Count }));
app.MapEditionEndpoints();
app.MapOverrideEndpoints();
app.MapMusicKitEndpoints();

// Unbekannte API-Pfade als JSON-Fehler statt leerer 404.
app.Map("/api/{**rest}", () => Results.NotFound(new { error = "Diesen API-Pfad gibt es nicht." }));

app.Run();

public partial class Program;
