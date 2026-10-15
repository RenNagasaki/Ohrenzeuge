using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Eine Karte im Stapel eines Raums. Titel, Interpret und Jahr bleiben auf dem Server, bis aufgelöst wird.
/// <c>Year</c> ist das Spieljahr (<see cref="Card.PlayYear"/>).
/// </summary>
public sealed record DeckCard(string Edition, int Number, string AppleId, int Year, string Title, string Artist);

public static class GameDeck
{
    /// <summary>
    /// Alle Karten der Editionen mit gültiger Apple-ID (SPEC 17.6), Stand beim Spielstart. Kommt derselbe Song in zwei
    /// Editionen vor, zählt er nur einmal, damit er im Raum nicht doppelt läuft.
    /// </summary>
    public static IReadOnlyList<DeckCard> Build(IEnumerable<Edition> editions, IOverrideStore overrides)
    {
        var deck = new List<DeckCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edition in editions)
        {
            var stored = overrides.GetForEdition(edition.Slug);
            foreach (var card in edition.Cards)
            {
                if (EffectiveAppleId.For(card, stored.GetValueOrDefault(card.Number)).AppleId is { } id && seen.Add(id))
                    deck.Add(new DeckCard(edition.Slug, card.Number, id, card.PlayYear, card.Title, card.Artist));
            }
        }
        return deck;
    }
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
