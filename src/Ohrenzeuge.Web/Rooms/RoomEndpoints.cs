using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Hosting;
using Ohrenzeuge.Web.Print;

namespace Ohrenzeuge.Web.Rooms;

public static class RoomEndpoints
{
    /// <summary>Beitrittslink aus dem QR-Code (SPEC 17.3).</summary>
    public static string LinkFor(string baseUrl, string code) => $"{baseUrl.TrimEnd('/')}/r/{code}";

    public static IEndpointRouteBuilder MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        // Vorschau für die Beitrittsseite. Unbekannte Codes zählen für die Bremse wie beim Beitritt über den Hub.
        app.MapGet("/api/rooms/{code}", (string code, IRoomManager rooms, IJoinAttemptLimiter limiter, HttpContext http) =>
        {
            var ip = http.Connection.RemoteIpAddress;
            if (limiter.Blocked(ip) is { } left)
            {
                var seconds = (int)Math.Ceiling(left.TotalSeconds);
                http.Response.Headers.RetryAfter = seconds.ToString();
                return Results.Json(new { error = $"Zu viele unbekannte Raumcodes. Bitte in {seconds} Sekunden erneut versuchen." },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }
            if (rooms.Preview(code) is not { } preview)
            {
                limiter.UnknownCode(ip);
                return Results.NotFound(new { error = "Einen Raum mit diesem Code gibt es nicht (mehr)." });
            }
            return Results.Ok(preview);
        });

        // QR-Code mit dem Beitrittslink; verrät nichts über den Raum, deshalb ohne Bremse.
        app.MapGet("/api/rooms/{code}/qr.svg", (string code, IOptions<AppOptions> options, HttpContext http) =>
            RoomCode.Normalize(code) is { } normalized
                ? Results.Text(QrSvg.Render(LinkFor(PublicUrl.Base(options.Value, http.Request), normalized)), "image/svg+xml")
                : Results.BadRequest(new { error = "Das ist kein gültiger Raumcode." }));

        // Musikdatei der aktuellen Ziehung (SPEC 18.6): Das Token (128 Bit, je Ziehung neu) ist die Berechtigung, ohne
        // Cookie und ohne Platz-Schlüssel in der Adresse. Ausgeliefert wie im Einzelspiel: ohne Tags, mit Range.
        app.MapGet("/api/rooms/audio/{token}", (string token, IRoomManager rooms, IAudioLibrary library) =>
        {
            if (rooms.FindAudio(token) is not { } found || library.Find(found.Edition, found.Card) is not { } track)
                return GoneAudio();
            var stream = new SubStream(File.OpenRead(track.FullPath), track.Start, track.Length);
            return Results.File(stream, "audio/mpeg", enableRangeProcessing: true);
        });

        // Cover erst nach dem Auflösen, vorher 404 wie ein unbekanntes Token (SPEC 18.5).
        app.MapGet("/api/rooms/audio/{token}/cover", (string token, IRoomManager rooms, ICoverStore covers) =>
            rooms.FindAudio(token) is { Revealed: true } found && covers.Find(found.Edition, found.Card) is { } cover
                ? Results.File(cover.Path, cover.ContentType)
                : GoneAudio());

        return app;
    }

    private static IResult GoneAudio() =>
        Results.NotFound(new { error = "Diesen Song gibt es hier nicht (mehr)." });
}
