namespace Ohrenzeuge.Web.Favorites;

/// <summary>
/// Eine Favoritenliste (SPEC 19.1, 19.3): gehört zu Name und PIN, gespeichert wird nur der PIN-Hash.
/// Items in der Reihenfolge des Merkens (älteste zuerst).
/// </summary>
public sealed record FavoriteList(
    string Id,
    string Name,
    string Salt,
    string Hash,
    int Iterations,
    DateTimeOffset Created,
    IReadOnlyList<FavoriteItem> Items);

/// <summary>
/// Ein gemerkter Song: Edition + Karte und eine Momentaufnahme beim Merken, weil Editionen umnummeriert oder entfernt
/// werden können (SPEC 19.3). <c>Year</c> ist das Spieljahr (<c>Card.PlayYear</c>).
/// </summary>
public sealed record FavoriteItem(
    string Edition,
    int Card,
    DateTimeOffset Added,
    string Title,
    string Artist,
    int Year,
    string? Work,
    string? Type,
    string EditionName,
    string Code,
    string Color,
    string? AppleId,
    string? YouTubeId,
    string? SpotifyId);

/// <summary>Ein Eintrag, wie ihn <c>GET /api/favorites</c> liefert (SPEC 19.4). <c>Current</c> false = Momentaufnahme.</summary>
public sealed record FavoriteDto(
    string Edition,
    string EditionName,
    string Code,
    string Color,
    int Card,
    string Title,
    string Artist,
    int Year,
    string? Work,
    string? Type,
    DateTimeOffset Added,
    string? AppleMusicUrl,
    string? YouTubeUrl,
    string? SpotifyUrl,
    bool Current);

public enum CreateFavoriteListOutcome { Created, NameTaken, Full }

public sealed record CreateFavoriteListResult(CreateFavoriteListOutcome Outcome, FavoriteList? List);

public enum AddFavoriteOutcome { Added, Exists, Full, NoList }
