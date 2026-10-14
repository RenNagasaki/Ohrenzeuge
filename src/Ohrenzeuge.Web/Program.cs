using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.MusicKit;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.Configure<MusicKitOptions>(builder.Configuration.GetSection(MusicKitOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IEditionCatalog, EditionCatalog>();
builder.Services.AddSingleton<IMusicKitTokenService, MusicKitTokenService>();

var app = builder.Build();

// Editionen beim Start laden, damit Fehler sofort im Log stehen.
var catalog = app.Services.GetRequiredService<IEditionCatalog>();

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
app.MapMusicKitEndpoints();

// Unbekannte API-Pfade als JSON-Fehler statt leerer 404.
app.Map("/api/{**rest}", () => Results.NotFound(new { error = "Diesen API-Pfad gibt es nicht." }));

app.Run();

public partial class Program;
