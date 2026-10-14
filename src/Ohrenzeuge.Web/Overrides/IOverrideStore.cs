namespace Ohrenzeuge.Web.Overrides;

public enum SetOverrideOutcome
{
    /// <summary>Zuordnung gespeichert (neu oder geändert).</summary>
    Saved,

    /// <summary>Ein automatischer Treffer wurde verworfen, weil es eine manuelle Zuordnung gibt.</summary>
    KeptManual,
}

public sealed record SetOverrideResult(SetOverrideOutcome Outcome, AppleIdOverride Current);

/// <summary>
/// Song-Zuordnungen je Edition und Karte (overrides.json unter App:DataPath).
/// Schlüssel ist immer Edition + Kartennummer, weil Nummern nur innerhalb einer Edition eindeutig sind.
/// </summary>
public interface IOverrideStore
{
    /// <summary>Alle Zuordnungen einer Edition (leer, wenn es keine gibt).</summary>
    IReadOnlyDictionary<int, AppleIdOverride> GetForEdition(string slug);

    /// <summary>Speichert eine Zuordnung. Ein "auto"-Treffer überschreibt nie eine manuelle Zuordnung.</summary>
    Task<SetOverrideResult> SetAsync(string slug, int card, AppleIdOverride value, CancellationToken ct = default);

    /// <summary>Entfernt eine Zuordnung. Liefert false, wenn es keine gab.</summary>
    Task<bool> RemoveAsync(string slug, int card, CancellationToken ct = default);
}
