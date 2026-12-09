using System.Globalization;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Configuration;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Hosting;
using Ohrenzeuge.Web.Overrides;
using Microsoft.AspNetCore.Mvc;

namespace Ohrenzeuge.Web.Print;

public static class PrintEndpoints
{
    public static IEndpointRouteBuilder MapPrintEndpoints(this IEndpointRouteBuilder app)
    {
        // Parameter als Text, damit auch „from=abc“ eine deutsche Fehlermeldung bekommt statt einer leeren 400.
        app.MapGet("/api/editions/{slug}/cards.pdf", async (string slug, string? from, string? to, string? rules,
            IEditionCatalog catalog, ICardPdfRenderer renderer, IOptions<AppOptions> options, HttpContext http, ILoggerFactory logs) =>
        {
            if (Select(catalog, slug, from, to, out var edition, out var cards) is { } invalid)
                return invalid;

            var baseUrl = PublicUrl.Base(options.Value, http.Request);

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

        // Kartenbilder für Druckdienste (SPEC 11.1). POST, weil optional Hintergrundbilder mitkommen (multipart).
        app.MapPost("/api/editions/{slug}/cards.zip", async (string slug, string? from, string? to,
            IEditionCatalog catalog, ICardImageRenderer renderer, IOptions<AppOptions> options, HttpContext http) =>
        {
            if (Select(catalog, slug, from, to, out var edition, out var cards) is { } invalid)
                return invalid;

            var form = http.Request.HasFormContentType ? await http.Request.ReadFormAsync(http.RequestAborted) : null;
            var (front, frontError) = await ReadBackground(form, "front", "Vorderseite", http.RequestAborted);
            var (back, backError) = await ReadBackground(form, "back", "Rückseite", http.RequestAborted);
            using var backgrounds = new CardBackgrounds { Front = front, Back = back };
            if ((frontError ?? backError) is { } error)
                return Results.BadRequest(new { error });

            // Ab hier läuft der Download; ein Fehler bricht ihn ab, eine JSON-Antwort ginge nicht mehr.
            http.Response.ContentType = "application/zip";
            http.Response.Headers.ContentDisposition = $"attachment; filename=\"{CardImageNames.Zip(edition)}\"";
            await CardImageZip.WriteAsync(http.Response.Body, edition, cards, PublicUrl.Base(options.Value, http.Request),
                backgrounds, renderer, http.RequestAborted);
            return Results.Empty;
        })
        .AddEndpointFilter<AdminPinFilter>()
        .DisableAntiforgery()
        .WithMetadata(new RequestSizeLimitAttribute(2 * MaxBackgroundBytes + 1024 * 1024));

        return app;
    }

    public const int MaxBackgroundBytes = 20 * 1024 * 1024;

    // Karten einer Edition im Bereich von–bis, sortiert; sonst die deutsche Fehlerantwort.
    private static IResult? Select(IEditionCatalog catalog, string slug, string? from, string? to,
        out Edition edition, out Card[] cards)
    {
        edition = null!;
        cards = [];
        if (catalog.Find(slug) is not { } found)
            return Results.NotFound(new { error = $"Die Edition \"{slug}\" gibt es nicht." });
        if (!TryParseNumber(from, out var first) || !TryParseNumber(to, out var last))
            return Results.BadRequest(new { error = "Von und bis müssen Kartennummern sein." });
        if (first > last)
            return Results.BadRequest(new { error = "„Von“ ist größer als „bis“." });

        edition = found;
        cards = found.Cards
            .Where(c => (first is null || c.Number >= first) && (last is null || c.Number <= last))
            .OrderBy(c => c.Number)
            .ToArray();
        return cards.Length == 0 ? Results.BadRequest(new { error = "In diesem Bereich gibt es keine Karten." }) : null;
    }

    private static async Task<(QuestPDF.Infrastructure.Image? Image, string? Error)> ReadBackground(IFormCollection? form,
        string field, string label, CancellationToken cancel)
    {
        if (form?.Files.GetFile(field) is not { Length: > 0 } file)
            return (null, null);
        if (file.Length > MaxBackgroundBytes)
            return (null, $"Das Hintergrundbild für die {label} ist zu groß (höchstens {MaxBackgroundBytes / 1024 / 1024} MB).");

        using var data = new MemoryStream();
        await file.CopyToAsync(data, cancel);
        return CardBackgrounds.TryLoad(data.ToArray()) is { } image
            ? (image, null)
            : (null, $"Das Hintergrundbild für die {label} ist kein lesbares Bild (PNG, JPEG oder WebP).");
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
