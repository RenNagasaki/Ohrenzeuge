using Ohrenzeuge.Web.Editions;

namespace Ohrenzeuge.Web.Overrides;

/// <summary>Die Apple-ID, die für eine Karte tatsächlich gilt, und woher sie stammt.</summary>
public sealed record EffectiveAppleId(string? AppleId, string? Source)
{
    /// <summary>
    /// Vorrang: manuelle Zuordnung, dann die in der Edition fest hinterlegte <c>appleId</c>,
    /// dann ein automatischer Treffer. Die feste ID der Edition ist bewusst kuratiert und
    /// schlägt deshalb einen älteren Suchtreffer; korrigieren lässt sie sich nur manuell.
    /// <c>Source</c> ist null, wenn die ID aus der Edition kommt oder es keine gibt.
    /// </summary>
    public static EffectiveAppleId For(Card card, AppleIdOverride? stored) => stored switch
    {
        { Source: AppleIdSource.Manual } => new(stored.AppleId, AppleIdSources.Manual),
        _ when card.AppleId is not null => new(card.AppleId, null),
        not null => new(stored.AppleId, AppleIdSources.Auto),
        _ => new(null, null),
    };

    /// <summary>Karten der Edition mit gültiger Apple-ID; nur diese zieht der Multiplayer (SPEC 17.6).</summary>
    public static int CountPlayable(Edition edition, IOverrideStore overrides)
    {
        var stored = overrides.GetForEdition(edition.Slug);
        return edition.Cards.Count(c => For(c, stored.GetValueOrDefault(c.Number)).AppleId is not null);
    }
}
