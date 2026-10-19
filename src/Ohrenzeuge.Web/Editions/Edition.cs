namespace Ohrenzeuge.Web.Editions;

/// <summary>
/// Eine geladene und validierte Edition.
/// BonusText: was man für den Bonus-Chip im Online-Spiel kennen muss (SPEC 4.1, 17.11), immer ausgefüllt.
/// </summary>
public sealed record Edition(
    string Slug,
    string Code,
    string Name,
    string? Description,
    string Color,
    IReadOnlyList<Card> Cards,
    string BonusText = Edition.DefaultBonusText)
{
    /// <summary>Gilt, wenn die Editionsdatei kein <c>bonusText</c> setzt.</summary>
    public const string DefaultBonusText = "Titel und Interpret";

    private readonly Dictionary<int, Card> _byNumber = Cards.ToDictionary(c => c.Number);

    public Card? FindCard(int number) => _byNumber.GetValueOrDefault(number);
}

/// <summary>
/// Eine Karte. Nummern sind nur innerhalb ihrer Edition eindeutig.
/// WorkImage: optionales Titelbild des Werks (https-URL), beim Auflösen statt des Apple-Covers.
/// YearFromWork: Die Edition setzt <c>"yearFrom": "work"</c>, gespielt wird dann mit dem Werkjahr (Film, Serie).
/// Audio: optionale eigene MP3, relativ zu <c>{App:AudioPath}/{slug}/</c> (SPEC 18.3); hat Vorrang vor Apple.
/// YouTubeId: optionales Video zur Karte (Feld <c>youtube</c>), nur beim Auflösen als eingebetteter Player (SPEC 4.1).
/// SpotifyId: optionaler Spotify-Track (Feld <c>spotify</c>), nur als Link in der Favoritenliste (SPEC 19.4).
/// </summary>
public sealed record Card(
    int Number,
    string Title,
    string Artist,
    int Year,
    string? Work,
    string? Type,
    int? WorkYear,
    bool Cast,
    string? AppleId,
    string? WorkImage = null,
    bool YearFromWork = false,
    string? Audio = null,
    string? YouTubeId = null,
    string? SpotifyId = null)
{
    /// <summary>Das Jahr, das im Spiel zählt: groß auf der Rückseite, in der Zeitleiste, beim Auflösen.</summary>
    public int PlayYear => YearFromWork && WorkYear is { } work ? work : Year;
}
