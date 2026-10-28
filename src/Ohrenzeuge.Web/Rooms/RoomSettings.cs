namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Spielregeln eines Raums mit den Standards aus SPEC 17.6. <c>AutoPlay</c> werten seit 10c die Geräte aus,
/// <c>Target</c> und <c>TurnSeconds</c> nutzt das Spiel seit 10d (<see cref="GameRules"/>), die Chip-Regeln seit 10e.
/// <c>HostAudio</c>: Nur das Gerät des Spielleiters spielt den Ton, alle sitzen zusammen (SPEC 20.1).
/// <c>Replay</c>: Ein zu Ende gelaufener Song darf vor dem Auflösen noch einmal laufen, und es gibt „Von vorn“
/// (Standard, User-Wunsch 28.10.2026). <c>OnePerWork</c>: Je Werk (Film, Serie, Spiel) kommt in einem Spiel nur einer
/// seiner Songs in den Stapel, per Zufall (<see cref="GameDeck.OnePerWork"/>).
/// <c>AlwaysPreview</c>: Alle hören nur die 30-Sekunden-Vorschau, auch wenn alle angemeldet sind (schwerer). <c>TurnSeconds</c> = 0 heißt „keine Zugfrist“, sonst frei zwischen <see cref="MinTurnSeconds"/> und <see cref="MaxTurnSeconds"/>. <c>ChallengeSeconds</c> = 0 heißt „Anzweifeln ohne Frist“ (User 15.10.2026): Der Schritt endet, wenn alle entschieden haben oder der Spielleiter auflöst.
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
    bool AlwaysPreview = false,
    bool HostAudio = false,
    bool Replay = true,
    bool OnePerWork = false)
{
    public const int MinTurnSeconds = 15;
    public const int MaxTurnSeconds = 600;

    /// <summary>Erste Regelverletzung als Meldung für die Oberfläche, sonst <c>null</c>.</summary>
    public string? Validate()
    {
        if (Target is < 5 or > 15) return "Die Zielzahl muss zwischen 5 und 15 Karten liegen.";
        if (TurnSeconds != 0 && TurnSeconds is < MinTurnSeconds or > MaxTurnSeconds)
            return $"Die Zugfrist muss aus sein oder zwischen {MinTurnSeconds} und {MaxTurnSeconds} Sekunden liegen.";
        if (ChallengeSeconds != 0 && ChallengeSeconds is < 10 or > 30)
            return "Die Frist zum Anzweifeln muss aus sein oder zwischen 10 und 30 Sekunden liegen.";
        if (StartChips is < 0 or > 5) return "Zu Beginn gibt es 0 bis 5 Chips.";
        if (MaxChips is < 3 or > 10) return "Das Höchstmaß an Chips muss zwischen 3 und 10 liegen.";
        if (StartChips > MaxChips) return "Zu Beginn kann es nicht mehr Chips geben als das Höchstmaß.";
        return null;
    }
}
