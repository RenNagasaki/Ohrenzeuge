using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Web.Audio;

public sealed record MusicUnlockRequest(string? Code);

/// <summary>Zusatzangaben beim Auflösen (SPEC 18.7). Fehlende Felder holt das Gerät über die Apple-ID, falls es eine gibt.</summary>
public sealed record CardDetailsDto(string? Album, int? ReleaseYear, string? Cover);

/// <summary>Eigene Musikdateien (SPEC 18): Musik-Code, Ausliefern ohne Tags, Cover und Songdetails.</summary>
public static class MusicEndpoints
{
    public const string LimiterKey = "music";

    public static IEndpointRouteBuilder MapMusicEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/music", (HttpContext http, IMusicAccess access) =>
            Results.Ok(new { configured = access.Configured, unlocked = access.IsUnlocked(http) }));

        app.MapPost("/api/music/unlock", (MusicUnlockRequest? body, HttpContext http, IMusicAccess access,
            [FromKeyedServices(LimiterKey)] IPinAttemptLimiter limiter) =>
        {
            if (!access.Configured)
                return Error("Auf diesem Server ist kein Musik-Code eingerichtet.", StatusCodes.Status503ServiceUnavailable);

            var client = http.Connection.RemoteIpAddress;
            if (limiter.Blocked(client) is { } left)
            {
                var minutes = (int)Math.Ceiling(left.TotalMinutes);
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(left.TotalSeconds)).ToString();
                return Error($"Zu viele falsche Musik-Codes. Bitte in {minutes} {(minutes == 1 ? "Minute" : "Minuten")} erneut versuchen.",
                    StatusCodes.Status429TooManyRequests);
            }

            if (string.IsNullOrWhiteSpace(body?.Code))
                return Error("Bitte den Musik-Code eingeben.", StatusCodes.Status400BadRequest);
            if (!access.CheckCode(body.Code))
            {
                limiter.Failed(client);
                return Error("Der Musik-Code ist falsch.", StatusCodes.Status401Unauthorized);
            }

            limiter.Succeeded(client);
            access.IssueCookie(http);
            return Results.Ok(new { configured = true, unlocked = true });
        });

        var card = app.MapGroup("/api/editions/{slug}/cards/{card:int}");

        // Nur die MPEG-Daten: Tags davor und dahinter verraten Titel, Interpret und Cover (SPEC 18.5).
        // Kein Dateiname, kein Content-Disposition; Range-Anfragen beantwortet Results.File.
        card.MapGet("/audio", (string slug, int card, HttpContext http, IEditionCatalog catalog, IAudioLibrary library,
            IMusicAccess access) =>
        {
            if (Check(slug, card, http, catalog, access) is { } problem) return problem;
            if (library.Find(slug, card) is not { } track)
                return Error("Zu dieser Karte gibt es keine Musikdatei.", StatusCodes.Status404NotFound);

            var stream = new SubStream(File.OpenRead(track.FullPath), track.Start, track.Length);
            return Results.File(stream, "audio/mpeg", enableRangeProcessing: true);
        });

        card.MapGet("/cover", (string slug, int card, HttpContext http, IEditionCatalog catalog, ICoverStore covers,
            IMusicAccess access) =>
        {
            if (Check(slug, card, http, catalog, access) is { } problem) return problem;
            return covers.Find(slug, card) is { } cover
                ? Results.File(cover.Path, cover.ContentType)
                : Error("Zu dieser Karte gibt es kein Cover.", StatusCodes.Status404NotFound);
        });

        card.MapGet("/details", (string slug, int card, HttpContext http, IEditionCatalog catalog, IAudioLibrary library,
            ICoverStore covers, IMusicAccess access) =>
        {
            if (Check(slug, card, http, catalog, access) is { } problem) return problem;
            if (library.Find(slug, card) is not { } track)
                return Error("Zu dieser Karte gibt es keine Musikdatei.", StatusCodes.Status404NotFound);

            var edition = catalog.Find(slug)!;
            return Results.Ok(new CardDetailsDto(track.Album, track.ReleaseYear,
                covers.Find(slug, card) is null ? null : CoverUrl(edition.Slug, card)));
        });

        app.MapPost("/api/editions/{slug}/covers/extract", async (string slug, IEditionCatalog catalog, ICoverStore covers,
            CancellationToken ct) =>
        {
            if (catalog.Find(slug) is not { } edition)
                return Error($"Die Edition \"{slug}\" gibt es nicht.", StatusCodes.Status404NotFound);
            return Results.Ok(await covers.ExtractAsync(edition, ct));
        }).AddEndpointFilter<AdminPinFilter>();

        return app;
    }

    /// <summary>Relativ wie die Werkbilder; index.html setzt &lt;base href="/"&gt;.</summary>
    public static string CoverUrl(string slug, int card) => $"api/editions/{slug}/cards/{card}/cover";

    private static IResult? Check(string slug, int number, HttpContext http, IEditionCatalog catalog, IMusicAccess access)
    {
        if (catalog.Find(slug) is not { } edition)
            return Error($"Die Edition \"{slug}\" gibt es nicht.", StatusCodes.Status404NotFound);
        if (edition.FindCard(number) is null)
            return Error($"Die Karte {edition.Code}-{number:0000} gibt es nicht.", StatusCodes.Status404NotFound);
        if (!access.IsUnlocked(http))
            return Error("Für eigene Musikdateien ist der Musik-Code nötig.", StatusCodes.Status401Unauthorized);
        return null;
    }

    private static IResult Error(string error, int status) => Results.Json(new { error }, statusCode: status);
}
