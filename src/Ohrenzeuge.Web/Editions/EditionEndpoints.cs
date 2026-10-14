namespace Ohrenzeuge.Web.Editions;

public sealed record EditionSummaryDto(string Slug, string Code, string Name, string? Description, string Color, int CardCount);

public sealed record CardDto(
    int Card, string Title, string Artist, int Year, string? Work, string? Type, int? WorkYear, bool Cast,
    string? AppleId, string? AppleIdSource);

public static class EditionEndpoints
{
    public static IEndpointRouteBuilder MapEditionEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/editions");

        api.MapGet("/", (IEditionCatalog catalog) =>
            catalog.Editions.Select(e => new EditionSummaryDto(e.Slug, e.Code, e.Name, e.Description, e.Color, e.Cards.Count)));

        // Zusammenführen mit overrides.json folgt in Meilenstein 3; bis dahin zählt nur die appleId aus der Edition.
        api.MapGet("/{slug}/cards", (string slug, IEditionCatalog catalog) =>
            catalog.Find(slug) is { } edition
                ? Results.Ok(edition.Cards.Select(c => new CardDto(
                    c.Number, c.Title, c.Artist, c.Year, c.Work, c.Type, c.WorkYear, c.Cast, c.AppleId, null)))
                : Results.NotFound(new { error = $"Die Edition \"{slug}\" gibt es nicht." }));

        return app;
    }
}
