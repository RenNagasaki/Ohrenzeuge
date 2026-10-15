namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Spielregeln eines Raums mit den Standards aus SPEC 17.6. <c>AutoPlay</c> werten seit 10c die Geräte aus, die
/// übrigen Regeln nutzt das Spiel ab 10d/10e.
/// <c>AlwaysPreview</c>: Alle hören nur die 30-Sekunden-Vorschau, auch wenn alle angemeldet sind (schwerer). <c>TurnSeconds</c> = 0 heißt „keine Zugfrist“.
/// </summary>
public sealed record RoomSettings(
    int Target = 10,
    int TurnSeconds = 90,
    int ChallengeSeconds = 15,
    int StartChips = 2,
    int MaxChips = 5,
    bool BuyCard = true,
    bool Bonus = true,
    bool AutoPlay = true,
    bool AlwaysPreview = false)
{
    public static readonly int[] TurnSecondsChoices = [0, 60, 90, 120];

    /// <summary>Erste Regelverletzung als Meldung für die Oberfläche, sonst <c>null</c>.</summary>
    public string? Validate()
    {
        if (Target is < 5 or > 15) return "Die Zielzahl muss zwischen 5 und 15 Karten liegen.";
        if (!TurnSecondsChoices.Contains(TurnSeconds)) return "Die Zugfrist muss aus, 60, 90 oder 120 Sekunden sein.";
        if (ChallengeSeconds is < 10 or > 30) return "Die Frist zum Anzweifeln muss zwischen 10 und 30 Sekunden liegen.";
        if (StartChips is < 0 or > 5) return "Zu Beginn gibt es 0 bis 5 Chips.";
        if (MaxChips is < 3 or > 10) return "Das Höchstmaß an Chips muss zwischen 3 und 10 liegen.";
        if (StartChips > MaxChips) return "Zu Beginn kann es nicht mehr Chips geben als das Höchstmaß.";
        return null;
    }
}
