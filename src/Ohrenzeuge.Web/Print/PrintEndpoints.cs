using System.Globalization;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Print;

public static class PrintEndpoints
{
    public static IEndpointRouteBuilder MapPrintEndpoints(this IEndpointRouteBuilder app)
    {
        // Parameter als Text, damit auch „from=abc“ eine deutsche Fehlermeldung bekommt statt einer leeren 400.
        app.MapGet("/api/editions/{slug}/cards.pdf", async (string slug, string? from, string? to, string? rules,
            IEditionCatalog catalog, ICardPdfRenderer renderer, IOptions<AppOptions> options, HttpContext http, ILoggerFactory logs) =>
        {
            if (catalog.Find(slug) is not { } edition)
                return Results.NotFound(new { error = $"Die Edition \"{slug}\" gibt es nicht." });
            if (!TryParseNumber(from, out var first) || !TryParseNumber(to, out var last))
                return Results.BadRequest(new { error = "Von und bis müssen Kartennummern sein." });

            var cards = edition.Cards
                .Where(c => (first is null || c.Number >= first) && (last is null || c.Number <= last))
                .OrderBy(c => c.Number)
                .ToArray();
            if (first > last)
                return Results.BadRequest(new { error = "„Von“ ist größer als „bis“." });
            if (cards.Length == 0)
                return Results.BadRequest(new { error = "In diesem Bereich gibt es keine Karten." });

            // Ohne PublicBaseUrl die Adresse, unter der das PDF gerade abgerufen wird.
            var baseUrl = options.Value.PublicBaseUrl is { Length: > 0 } configured
                ? configured
                : $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}";

            byte[] pdf;
            try
            {
                var request = new CardPrintRequest(edition, cards, baseUrl, IsTrue(rules));
                pdf = await Task.Run(() => renderer.Render(request), http.RequestAborted);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                logs.CreateLogger(nameof(PrintEndpoints)).LogError(ex, "App:CardSizeMm ist ungültig.");
                return Results.Json(new { error = $"Die Kartengröße (App:CardSizeMm = {options.Value.CardSizeMm}) ist ungültig." },
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            // inline: Der Browser zeigt das PDF an, gedruckt wird aus dem Viewer.
            var name = $"ohrenzeuge-{edition.Slug}-{cards[0].Number:0000}-{cards[^1].Number:0000}.pdf";
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{name}\"";
            return Results.File(pdf, "application/pdf");
        });

        return app;
    }

    private static bool TryParseNumber(string? text, out int? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return false;
        value = number;
        return true;
    }

    private static bool IsTrue(string? text) => text is "1" or "true" or "on" or "yes";
}
