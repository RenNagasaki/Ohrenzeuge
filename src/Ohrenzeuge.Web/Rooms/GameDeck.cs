using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.WorkImages;

namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Eine Karte im Stapel eines Raums. Titel, Interpret und Jahr bleiben auf dem Server, bis aufgelöst wird.
/// <c>Year</c> ist das Spieljahr (<see cref="Card.PlayYear"/>). <c>File</c>: Die Karte läuft über die eigene Datei
/// (SPEC 18.2), <c>AppleId</c> ist dann nur noch der Rückfall für fehlende Songdetails beim Auflösen.
/// </summary>
/// <c>Work</c>: Schlüssel des Werks (<see cref="WorkRef.KeyFor(Card)"/>), ohne Werk <c>null</c>. <c>WorkName</c>: Name des
/// Werks für die aufgedeckte Zeitleiste (Film, Serie, Spiel).
public sealed record DeckCard(string Edition, int Number, string? AppleId, int Year, string Title, string Artist, DeckFile? File = null,
    string? Work = null, string? WorkName = null);

/// <summary>Eigene Musikdatei einer Karte im Stapel: Dauer (fürs Zufallsstück), Album und Jahr aus den Tags, Cover vorhanden.</summary>
public sealed record DeckFile(int DurationMs, string? Album, int? ReleaseYear, bool HasCover);

public static class GameDeck
{
    /// <summary>
    /// Alle spielbaren Karten der Editionen, Stand beim Spielstart: mit <paramref name="library"/> (Raum mit eigenen
    /// Musikdateien, SPEC 18.1) zuerst über die Datei, sonst mit gültiger Apple-ID (SPEC 17.6). Kommt derselbe Song in
    /// zwei Editionen vor (gleiche Apple-ID oder gleiche Datei), zählt er nur einmal, damit er im Raum nicht doppelt läuft.
    /// </summary>
    public static IReadOnlyList<DeckCard> Build(IEnumerable<Edition> editions, IOverrideStore overrides,
        IAudioLibrary? library = null, ICoverStore? covers = null)
    {
        var deck = new List<DeckCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edition in editions)
        {
            var stored = overrides.GetForEdition(edition.Slug);
            foreach (var card in edition.Cards)
            {
                var appleId = EffectiveAppleId.For(card, stored.GetValueOrDefault(card.Number)).AppleId;
                var track = library?.Find(edition.Slug, card.Number);
                if (track is not null)
                {
                    var fileSeen = !seen.Add("file:" + track.FullPath);
                    var appleSeen = appleId is not null && !seen.Add("apple:" + appleId);
                    if (fileSeen || appleSeen)
                        continue;
                    var file = new DeckFile(track.DurationMs, track.Album, track.ReleaseYear,
                        covers?.Find(edition.Slug, card.Number) is not null);
                    deck.Add(new DeckCard(edition.Slug, card.Number, appleId, card.PlayYear, card.Title, card.Artist, file, WorkOf(card), card.Work));
                }
                else if (appleId is not null && seen.Add("apple:" + appleId))
                {
                    deck.Add(new DeckCard(edition.Slug, card.Number, appleId, card.PlayYear, card.Title, card.Artist, Work: WorkOf(card), WorkName: card.Work));
                }
            }
        }
        return deck;
    }

    private static string? WorkOf(Card card) => card.Work is null ? null : WorkRef.KeyFor(card);

    /// <summary>
    /// Raumregel „Ein Song je Werk“: Von den Karten desselben Werks (auch über Editionen hinweg) bleibt eine per Zufall,
    /// in jedem Spiel neu gewürfelt. Karten ohne Werk bleiben alle, die Reihenfolge bleibt.
    /// </summary>
    public static IReadOnlyList<DeckCard> OnePerWork(IReadOnlyList<DeckCard> deck, IGameRandom random)
    {
        var keep = deck.Where(c => c.Work is not null).GroupBy(c => c.Work)
            .Select(g => g.ElementAt(random.Next(g.Count())))
            .ToHashSet();
        return deck.Where(c => c.Work is null || keep.Contains(c)).ToArray();
    }

    /// <summary>Spielbare Karten einer Edition im Raum, wie <see cref="Build"/> sie zählt (ohne Doppelte über Editionen).</summary>
    public static int CountPlayable(Edition edition, IOverrideStore overrides, IAudioLibrary? library) =>
        Build([edition], overrides, library).Count;
}

/// <summary>Zufall für Reihenfolge und Ziehen; in den Tests durch eine feste Folge ersetzbar.</summary>
public interface IGameRandom
{
    /// <summary>Zahl in [0, <paramref name="maxExclusive"/>).</summary>
    int Next(int maxExclusive);
}

/// <summary>Kryptografischer Zufall: Die nächste Karte lässt sich nicht aus den bisherigen vorhersagen.</summary>
public sealed class SecureGameRandom : IGameRandom
{
    public int Next(int maxExclusive) => System.Security.Cryptography.RandomNumberGenerator.GetInt32(maxExclusive);
}
