namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Ein Platz im Raum, wie ihn alle sehen. Die Id ist nicht geheim (Entfernen, Anzeige). <c>FullSongs</c>: Das Gerät hat
/// gemeldet, dass es bei Apple Music angemeldet ist und ganze Songs spielen kann. <c>Autoplay</c>: Das Gerät startet
/// Ton ohne Tipp (nach dem ersten Tipp seit dem Laden, bis zur ersten Verweigerung). <c>Color</c>: Farbe des Spielers aus
/// <see cref="PlayerColors.All"/>, im Raum eindeutig (User-Wunsch 2026-10-28, in der Lobby wählbar).
/// </summary>
public sealed record PlayerView(string Id, string Name, bool Connected, bool IsHost, bool FullSongs, bool Autoplay = false,
    string Color = "");

/// <summary>Farben der Spieler (wie <c>OzRooms.PLAYER_COLORS</c>): so viele wie Plätze, gut lesbar auf dunklem Grund.</summary>
public static class PlayerColors
{
    public static readonly IReadOnlyList<string> All =
        ["#F87171", "#60A5FA", "#FBBF24", "#34D399", "#C084FC", "#F472B6", "#22D3EE", "#FB923C"];

    /// <summary>Farbe aus der Liste (ohne Groß/klein), sonst <c>null</c>.</summary>
    public static string? Find(string? color) =>
        All.FirstOrDefault(c => string.Equals(c, color?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Stand eines Raums für alle Geräte im Raum. Enthält nie Wiederbeitritts-Schlüssel. <c>State</c> ist
/// <see cref="RoomStates.Lobby"/> oder <see cref="RoomStates.Playing"/> (dann mit <c>Game</c>). <c>ServerTime</c>
/// (Unix-ms) dient den Geräten zum groben Abgleich ihrer Uhr mit <see cref="DrawView.StartsAt"/>.
/// <c>PreviewOnly</c>: Alle spielen die 30-Sekunden-Vorschau, weil der Raum es so eingestellt hat oder mindestens ein
/// Spieler nur sie spielen kann; so hören alle denselben Ausschnitt (SPEC 17.2). <c>AutoStart</c>: Ein neuer Song
/// startet von selbst (Einstellung <c>AutoPlay</c> an und das Gerät des Spielers am Zug kann Autoplay; in der Lobby nur
/// die Einstellung), sonst mit Play des Spielers am Zug. <c>Files</c>: Der Raum spielt eigene Musikdateien, weil der
/// Eröffnende den Musik-Code hatte (SPEC 18.1); bleibt so, auch wenn die Leitung wandert. <c>Kind</c>:
/// <see cref="RoomKinds.Online"/> oder <see cref="RoomKinds.Local"/> (alle Spieler an einem Gerät, SPEC 20.2).
/// </summary>
public sealed record RoomView(
    string Code,
    string State,
    string HostId,
    IReadOnlyList<string> Editions,
    RoomSettings Settings,
    IReadOnlyList<PlayerView> Players,
    int MinPlayers,
    int MaxPlayers,
    long ServerTime,
    bool PreviewOnly,
    GameView? Game = null,
    bool AutoStart = false,
    bool Files = false,
    string Kind = RoomKinds.Online);

/// <summary>Spielart eines Raums (SPEC 20): jeder an seinem Gerät oder alle an einem.</summary>
public static class RoomKinds
{
    public const string Online = "online";
    public const string Local = "local";
}

/// <summary>
/// Aufgedeckte Karte einer Zeitleiste (SPEC 17.4): Jahr, Titel und Interpret sind kein Geheimnis; <c>Work</c> = Film,
/// Serie oder Spiel der Karte (ohne Werk <c>null</c>).
/// </summary>
public sealed record TimelineCardView(string Edition, int Number, int Year, string Title, string Artist, string? Work = null);

/// <summary>Zeitleiste eines Spielers, aufsteigend nach Jahr; die erste Karte war seine Startkarte. Dazu seine Chips (10e).</summary>
public sealed record TimelineView(string PlayerId, IReadOnlyList<TimelineCardView> Cards, int Chips);

/// <summary>Ein Anzweifler und seine Lücke in der Zeitleiste des Spielers am Zug, in der Reihenfolge des Eingangs.</summary>
public sealed record ChallengeView(string PlayerId, int Gap);

/// <summary>Ein Anzweifler nach dem Auflösen: Lag seine Lücke richtig?</summary>
public sealed record ChallengeResultView(string PlayerId, int Gap, bool Correct);

/// <summary>
/// Die gezogene Karte vor dem Auflösen: nur, was zum Abspielen und Anzeigen der Nummer nötig ist (SPEC 17.5,
/// Spoiler-Schutz), nie Titel, Interpret oder Jahr. <c>Seq</c> zählt jede Ziehung hoch; ein neuer Wert ist das
/// Startsignal. <c>StartsAt</c> (Unix-ms, Serverzeit) ist der gemeinsame Startzeitpunkt.
/// <para>
/// Eigene Musikdatei (SPEC 18.6): <c>Audio</c> = Adresse mit Zufallstoken je Ziehung (<c>api/rooms/audio/{token}</c>),
/// <c>AppleId</c> ist dann <c>null</c>. <c>Clip</c> = das 30-Sekunden-Stück bei „Nur 30-Sekunden-Vorschau“, sonst
/// <c>null</c> (ganzer Song). Beides verrät nichts über den Song.
/// </para>
/// </summary>
public sealed record DrawView(int Seq, string PlayerId, string Edition, int Card, string? AppleId, long StartsAt,
    string? Audio = null, ClipView? Clip = null);

/// <summary>Ausschnitt einer Musikdatei in ms ab Song-Anfang (SPEC 18.6): Alle Geräte spielen genau dieses Stück.</summary>
public sealed record ClipView(long StartMs, long EndMs);

/// <summary>
/// Auflösung der gezogenen Karte (SPEC 17.4, Schritt 10d), ein eigenes Objekt neben <see cref="DrawView"/>: Erst hier
/// stehen Jahr, Titel und Interpret. <c>Seq</c> wie in der Ziehung. <c>Gap</c> = gelegte Lücke (<c>null</c> bei
/// abgelaufener Zugfrist; beim Kauf die Stelle, an die die Karte kam), <c>Outcome</c> aus <see cref="RevealOutcomes"/>.
/// <c>TakenBy</c>: wer die Karte bekommen hat (der Spieler am Zug, ein Anzweifler oder <c>null</c> = weg).
/// <c>Challenges</c>: alle Anzweifler in der Reihenfolge des Eingangs, mit richtig/falsch.
/// Eigene Musikdatei (SPEC 18.7): <c>Album</c>/<c>ReleaseYear</c> aus den Tags, <c>Cover</c> = Adresse des Covers (erst
/// ab jetzt abrufbar); was fehlt, holt das Gerät über <c>AppleId</c>, falls die Karte eine hat.
/// </summary>
public sealed record RevealView(
    int Seq, string PlayerId, string Edition, int Card, string? AppleId, int Year, string Title, string Artist, int? Gap, string Outcome,
    string? TakenBy, IReadOnlyList<ChallengeResultView> Challenges, bool File = false, string? Album = null, int? ReleaseYear = null,
    string? Cover = null);

/// <summary>Spielende: Grund aus <see cref="GameEndReasons"/> und die Sieger (leer, wenn der Spielleiter beendet hat).</summary>
public sealed record GameResultView(string Reason, IReadOnlyList<string> Winners);

/// <summary>
/// Spielstand für alle: Reihenfolge, wer am Zug ist, Phase (<see cref="GamePhases"/>), Zeitleisten, aktuelle Karte
/// (<c>null</c> = Stapel leer), Ende der Zugfrist (Unix-ms, <c>null</c> = keine), Auflösung, Ergebnis und die Lücke, die
/// der Spieler am Zug gerade gewählt, aber noch nicht gelegt hat (<c>null</c> = keine oder nicht in der Legephase).
/// <para>
/// Anzweifeln (10e, nur in <see cref="GamePhases.Challenge"/>): <c>PlacedGap</c> = Lücke, in die der Spieler am Zug
/// gelegt hat (die Karte steht noch nicht in seiner Zeitleiste), <c>Challenges</c> = Anzweifler mit Lücke,
/// <c>Passed</c> = wer „Kein Zweifel“ getippt hat. <c>Deadline</c> ist dort das Ende der Frist zum Anzweifeln.
/// <c>Bonus</c> aus <see cref="BonusStates"/> oder <c>null</c>.
/// </para>
/// <para>
/// Ansage (<see cref="GamePhases.Announce"/>, nur nach „Ja“ auf die Bonus-Frage, direkt vor dem Auflösen): keine <c>Deadline</c>;
/// <c>PlacedGap</c>, <c>Challenges</c> und <c>Passed</c> stehen weiter darin (nach Kauf oder Zeitablauf leer). Über den
/// Song steht noch nichts darin, die Karte ist noch in keiner Zeitleiste.
/// </para>
/// </summary>
public sealed record GameView(
    IReadOnlyList<string> Order,
    string? Turn,
    string Phase,
    IReadOnlyList<TimelineView> Timelines,
    DrawView? Draw,
    int CardsLeft,
    long? Deadline,
    RevealView? Reveal,
    GameResultView? Result,
    int? Selection,
    int? PlacedGap,
    IReadOnlyList<ChallengeView> Challenges,
    IReadOnlyList<string> Passed,
    string? Bonus,
    PlaybackView? Playback = null);

/// <summary>
/// Abspielstand der gezogenen Karte für alle Geräte (User-Entscheidung 16.10.2026: nur der Spieler am Zug startet und
/// pausiert). <c>Playing</c>: Der Song läuft seit <c>StartsAt</c> (Unix-ms Serverzeit, Position 0; kann in der Zukunft
/// liegen = Startsignal). Sonst steht er bei <c>Position</c> (ms); vor dem ersten Start 0. <c>Ended</c>: Er ist zu
/// Ende gelaufen (<see cref="Game.SongEnded"/>), bis zum nächsten Start. Keine Songdaten.
/// </summary>
public sealed record PlaybackView(bool Playing, long? StartsAt, long Position, bool Ended = false);

public static class GamePhases
{
    public const string Guess = "guess";
    public const string Bonus = "bonus";
    public const string Challenge = "challenge";
    public const string Announce = "announce";
    public const string Reveal = "reveal";
    public const string Over = "over";
}

public static class RevealOutcomes
{
    public const string Correct = "correct";
    public const string Wrong = "wrong";
    public const string Timeout = "timeout";
    public const string Bought = "bought";
}

/// <summary>Bonus für Titel und Interpret (SPEC 17.6): angesagt, vom Spielleiter bestätigt oder abgelehnt.</summary>
public static class BonusStates
{
    public const string Claimed = "claimed";
    public const string Confirmed = "confirmed";
    public const string Rejected = "rejected";
}

public static class GameEndReasons
{
    public const string Target = "target";
    public const string DeckEmpty = "deck-empty";
    public const string Host = "host";
}

public static class RoomStates
{
    public const string Lobby = "lobby";
    public const string Playing = "playing";
}

/// <summary>Der eigene Platz: Id und der geheime Wiederbeitritts-Schlüssel (128 Bit, nur in diesem Gerät gespeichert).</summary>
public sealed record Seat(string PlayerId, string Key);

/// <summary>Kurzinfo vor dem Beitritt (Vorschau unter /r/{code}).</summary>
public sealed record RoomPreview(string Code, string State, IReadOnlyList<string> Editions, int Players, int MaxPlayers);

/// <summary>Fehlerkennungen für Oberfläche und Tests; die Meldung steht daneben auf Deutsch.</summary>
public static class RoomErrors
{
    public const string InvalidName = "invalid-name";
    public const string NameTaken = "name-taken";
    public const string RoomFull = "room-full";
    public const string UnknownRoom = "unknown-room";
    public const string UnknownSeat = "unknown-seat";
    public const string TooManyRooms = "too-many-rooms";
    public const string TooManyRoomsFromIp = "too-many-rooms-ip";
    public const string InvalidSettings = "invalid-settings";
    public const string InvalidEditions = "invalid-editions";
    public const string NotHost = "not-host";
    public const string NotInRoom = "not-in-room";
    public const string AlreadyInRoom = "already-in-room";
    public const string UnknownPlayer = "unknown-player";
    public const string RateLimited = "rate-limited";
    public const string GameRunning = "game-running";
    public const string NotPlaying = "not-playing";
    public const string NotEnoughPlayers = "not-enough-players";
    public const string NotEnoughCards = "not-enough-cards";
    public const string NotYourTurn = "not-your-turn";
    public const string WrongPhase = "wrong-phase";
    public const string InvalidGap = "invalid-gap";
    public const string NoChips = "no-chips";
    public const string GapTaken = "gap-taken";
    public const string AlreadyDecided = "already-decided";
    public const string OwnCard = "own-card";
    public const string RuleOff = "rule-off";
    public const string NoBonus = "no-bonus";
    public const string OnlyTurnPlays = "only-turn-plays";
    public const string LocalRoom = "local-room";
    public const string NotLocal = "not-local";
    public const string ChipLimit = "chip-limit";
    public const string SongEnded = "song-ended";
    public const string InvalidColor = "invalid-color";
    public const string ColorTaken = "color-taken";
}

/// <summary>Warum ein Gerät seinen Platz oder den Raum verliert.</summary>
public static class RoomReasons
{
    public const string Kicked = "kicked";
    public const string Elsewhere = "elsewhere";
    public const string Idle = "idle";
    public const string Lifetime = "lifetime";
}

/// <summary>
/// Ergebnis einer Aktion. <see cref="Room"/> ist der neue Stand (für alle im Raum), <see cref="You"/> der Platz des
/// Aufrufers. <see cref="Displaced"/>: Verbindung, die ihren Platz verloren hat (entfernt oder in einem anderen Fenster
/// wieder beigetreten) und aus der Gruppe muss.
/// </summary>
public sealed record RoomResult(
    RoomView? Room = null,
    Seat? You = null,
    string? ErrorCode = null,
    string? Error = null,
    string? Displaced = null,
    string? DisplacedReason = null)
{
    public bool Ok => ErrorCode is null;

    public static RoomResult Fail(string code, string message) => new(ErrorCode: code, Error: message);
}

/// <summary>Ein beendeter Raum und die Verbindungen, die darüber Bescheid bekommen.</summary>
public sealed record ClosedRoom(string Code, string Reason, IReadOnlyList<string> Connections);

/// <summary>Ergebnis von <see cref="IRoomManager.Sweep"/>: beendete Räume und Räume mit neuem Spielleiter.</summary>
public sealed record SweepResult(IReadOnlyList<ClosedRoom> Closed, IReadOnlyList<RoomView> Changed);
