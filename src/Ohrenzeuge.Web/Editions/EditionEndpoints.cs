using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.WorkImages;

namespace Ohrenzeuge.Web.Editions;

/// <summary>
/// <c>PlayableCount</c>: Karten mit eigener Datei (nur mit Musik-Code, SPEC 18.2) oder gültiger Apple-ID.
/// <c>FileCount</c>: Karten mit vorhandener eigener Datei, unabhängig vom Musik-Code.
/// <c>BonusText</c>: was man für den Bonus-Chip kennen muss (SPEC 17.11), immer ausgefüllt.
/// </summary>
public sealed record EditionSummaryDto(
    string Slug, string Code, string Name, string? Description, string Color, int CardCount, int PlayableCount, int FileCount,
    string BonusText);

/// <summary>
/// <c>Year</c>: Erscheinungsjahr des Songs (für die Apple-Suche); <c>PlayYear</c>: das Jahr, das im Spiel zählt.
/// <c>HasAudio</c>: eigene Datei vorhanden und Musik-Code gültig, dann spielt die Datei statt Apple (SPEC 18.2);
/// <c>DurationMs</c> nur dann. <c>HasCover</c>: Cover zur Datei (SPEC 18.7), sonst ggf. das Apple-Cover.
/// <c>YouTubeId</c>: Video für den Player beim Auflösen (SPEC 4.1); die App zeigt es nie vorher.
/// </summary>
public sealed record CardDto(
    int Card, string Title, string Artist, int Year, int PlayYear, string? Work, string? Type, int? WorkYear, bool Cast,
    string? AppleId, string? AppleIdSource, string? WorkImage, bool HasAudio, int? DurationMs, bool HasCover,
    string? YouTubeId);

public static class EditionEndpoints
{
    public static IEndpointRouteBuilder MapEditionEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/editions");

        api.MapGet("/", (HttpContext http, IEditionCatalog catalog, IOverrideStore overrides, IAudioLibrary library,
            IMusicAccess access) =>
        {
            var files = access.IsUnlocked(http);
            return catalog.Editions.Select(e =>
            {
                var stored = overrides.GetForEdition(e.Slug);
                var playable = e.Cards.Count(c => (files && library.Find(e.Slug, c.Number) is not null)
                                                 || EffectiveAppleId.For(c, stored.GetValueOrDefault(c.Number)).AppleId is not null);
                return new EditionSummaryDto(e.Slug, e.Code, e.Name, e.Description, e.Color, e.Cards.Count, playable,
                    library.CountFiles(e), e.BonusText);
            });
        });

        // Karten zusammengeführt mit overrides.json (Vorrang siehe EffectiveAppleId). workImage ist die Adresse des
        // abgelegten Titelbilds (nicht die Quelle aus der Editionsdatei); null, solange keins da ist.
        api.MapGet("/{slug}/cards", (string slug, HttpContext http, IEditionCatalog catalog, IOverrideStore overrides,
            IWorkImageStore images, IAudioLibrary library, ICoverStore covers, IMusicAccess access) =>
        {
            if (catalog.Find(slug) is not { } edition)
                return Results.NotFound(new { error = $"Die Edition \"{slug}\" gibt es nicht." });

            var stored = overrides.GetForEdition(edition.Slug);
            var files = access.IsUnlocked(http);
            return Results.Ok(edition.Cards.Select(c =>
            {
                var apple = EffectiveAppleId.For(c, stored.GetValueOrDefault(c.Number));
                var track = files ? library.Find(edition.Slug, c.Number) : null;
                return new CardDto(c.Number, c.Title, c.Artist, c.Year, c.PlayYear, c.Work, c.Type, c.WorkYear, c.Cast,
                    apple.AppleId, apple.Source, c.Work is null ? null : images.GetUrl(WorkRef.KeyFor(c)),
                    track is not null, track?.DurationMs, track is not null && covers.Find(edition.Slug, c.Number) is not null,
                    c.YouTubeId);
            }));
        });

        return app;
    }
}
