using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Web.Favorites;

/// <summary>Momentaufnahme beim Merken und Abgleich beim Abrufen (SPEC 19.3), Links nach außen (SPEC 19.4).</summary>
public static class FavoriteViews
{
    public static FavoriteItem Snapshot(Edition edition, Card card, IOverrideStore overrides, DateTimeOffset now) =>
        new(edition.Slug, card.Number, now, card.Title, card.Artist, card.PlayYear, card.Work, card.Type,
            edition.Name, edition.Code, edition.Color, AppleIdOf(edition, card, overrides), card.YouTubeId, card.SpotifyId);

    /// <summary>
    /// Gibt es die Karte noch und passen Titel und Interpret, gelten ihre aktuellen Daten (so erscheinen später ergänzte
    /// Links auch bei alten Favoriten); sonst die Momentaufnahme.
    /// </summary>
    public static FavoriteDto ToDto(FavoriteItem item, IEditionCatalog catalog, IOverrideStore overrides)
    {
        var edition = catalog.Find(item.Edition);
        var card = edition?.FindCard(item.Card);
        var current = edition is not null && card is not null && SameSong(item, card);
        var shown = current ? Snapshot(edition!, card!, overrides, item.Added) : item;
        return new FavoriteDto(shown.Edition, shown.EditionName, shown.Code, shown.Color, shown.Card, shown.Title,
            shown.Artist, shown.Year, shown.Work, shown.Type, item.Added,
            shown.AppleId is { } apple ? AppleMusicUrl(apple) : null,
            shown.YouTubeId is { } video ? $"https://www.youtube.com/watch?v={video}" : null,
            shown.SpotifyId is { } track ? SpotifyTrack.Url(track) : null,
            current);
    }

    /// <summary>Deutsche Oberfläche; Apple leitet in andere Länder weiter.</summary>
    public static string AppleMusicUrl(string appleId) => $"https://music.apple.com/de/song/{Uri.EscapeDataString(appleId)}";

    private static string? AppleIdOf(Edition edition, Card card, IOverrideStore overrides) =>
        EffectiveAppleId.For(card, overrides.GetForEdition(edition.Slug).GetValueOrDefault(card.Number)).AppleId;

    private static bool SameSong(FavoriteItem item, Card card) =>
        string.Equals(item.Title.Trim(), card.Title.Trim(), StringComparison.OrdinalIgnoreCase)
        && string.Equals(item.Artist.Trim(), card.Artist.Trim(), StringComparison.OrdinalIgnoreCase);
}
