using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.WorkImages;

namespace Ohrenzeuge.Web.Editions;

/// <summary><c>PlayableCount</c>: Karten mit gültiger Apple-ID; nur diese zieht der Multiplayer (SPEC 17.6).</summary>
public sealed record EditionSummaryDto(
    string Slug, string Code, string Name, string? Description, string Color, int CardCount, int PlayableCount);

/// <summary><c>Year</c>: Erscheinungsjahr des Songs (für die Apple-Suche); <c>PlayYear</c>: das Jahr, das im Spiel zählt.</summary>
public sealed record CardDto(
    int Card, string Title, string Artist, int Year, int PlayYear, string? Work, string? Type, int? WorkYear, bool Cast,
    string? AppleId, string? AppleIdSource, string? WorkImage);

public static class EditionEndpoints
{
    public static IEndpointRouteBuilder MapEditionEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/editions");

        api.MapGet("/", (IEditionCatalog catalog, IOverrideStore overrides) => catalog.Editions.Select(e =>
            new EditionSummaryDto(e.Slug, e.Code, e.Name, e.Description, e.Color, e.Cards.Count, EffectiveAppleId.CountPlayable(e, overrides))));

        // Karten zusammengeführt mit overrides.json (Vorrang siehe EffectiveAppleId). workImage ist die Adresse des
        // abgelegten Titelbilds (nicht die Quelle aus der Editionsdatei); null, solange keins da ist.
        api.MapGet("/{slug}/cards", (string slug, IEditionCatalog catalog, IOverrideStore overrides, IWorkImageStore images) =>
        {
            if (catalog.Find(slug) is not { } edition)
                return Results.NotFound(new { error = $"Die Edition \"{slug}\" gibt es nicht." });

            var stored = overrides.GetForEdition(edition.Slug);
            return Results.Ok(edition.Cards.Select(c =>
            {
                var apple = EffectiveAppleId.For(c, stored.GetValueOrDefault(c.Number));
                return new CardDto(c.Number, c.Title, c.Artist, c.Year, c.PlayYear, c.Work, c.Type, c.WorkYear, c.Cast,
                    apple.AppleId, apple.Source, c.Work is null ? null : images.GetUrl(WorkRef.KeyFor(c)));
            }));
        });

        return app;
    }
}
