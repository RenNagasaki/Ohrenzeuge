using System.Text.RegularExpressions;
using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Overrides;

public sealed record SetAppleIdRequest(string? AppleId, string? Source);

public sealed record AppleIdDto(int Card, string? AppleId, string? AppleIdSource);

public static partial class OverrideEndpoints
{
    // Katalog-IDs sind Ziffernfolgen; etwas Spielraum für andere Apple-Formate, aber keine beliebigen Zeichen.
    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex AppleIdPattern();

    public static IEndpointRouteBuilder MapOverrideEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/editions/{slug}/cards/{card:int}/apple-id")
            .AddEndpointFilter<AdminPinFilter>();

        api.MapPut("/", async (string slug, int card, SetAppleIdRequest? body, IEditionCatalog catalog, IOverrideStore store,
            CancellationToken ct) =>
        {
            if (FindCard(catalog, slug, card) is not (var edition, { } found))
                return CardNotFound(catalog, slug, card);

            var appleId = body?.AppleId?.Trim();
            if (string.IsNullOrEmpty(appleId) || !AppleIdPattern().IsMatch(appleId))
                return BadRequest("\"appleId\" fehlt oder ist ungültig.");
            if (!AppleIdSources.TryParse(body!.Source, out var source))
                return BadRequest("\"source\" muss \"auto\" oder \"manual\" sein.");

            var result = await store.SetAsync(edition.Slug, card, new AppleIdOverride(appleId, source), ct);
            var effective = ToDto(found, result.Current);
            return result.Outcome == SetOverrideOutcome.KeptManual
                ? Results.Json(new
                {
                    error = "Für diese Karte gibt es schon eine manuelle Zuordnung. Ein automatischer Treffer ersetzt sie nicht.",
                    effective.Card, effective.AppleId, effective.AppleIdSource,
                }, statusCode: StatusCodes.Status409Conflict)
                : Results.Ok(effective);
        });

        // Idempotent: auch ohne gespeicherte Zuordnung 200 mit dem nun gültigen Stand.
        api.MapDelete("/", async (string slug, int card, IEditionCatalog catalog, IOverrideStore store, CancellationToken ct) =>
        {
            if (FindCard(catalog, slug, card) is not (var edition, { } found))
                return CardNotFound(catalog, slug, card);

            await store.RemoveAsync(edition.Slug, card, ct);
            return Results.Ok(ToDto(found, null));
        });

        return app;
    }

    private static AppleIdDto ToDto(Card card, AppleIdOverride? stored)
    {
        var effective = EffectiveAppleId.For(card, stored);
        return new(card.Number, effective.AppleId, effective.Source);
    }

    private static (Edition Edition, Card? Card)? FindCard(IEditionCatalog catalog, string slug, int number) =>
        catalog.Find(slug) is { } edition ? (edition, edition.FindCard(number)) : null;

    private static IResult CardNotFound(IEditionCatalog catalog, string slug, int card) =>
        Results.NotFound(new
        {
            error = catalog.Find(slug) is { } e
                ? $"Die Karte {e.Code}-{card:0000} gibt es nicht."
                : $"Die Edition \"{slug}\" gibt es nicht.",
        });

    private static IResult BadRequest(string error) => Results.BadRequest(new { error });
}
