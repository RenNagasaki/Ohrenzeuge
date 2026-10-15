namespace Ohrenzeuge.Web.Rooms;

/// <summary>Ein Platz im Raum, wie ihn alle sehen. Die Id ist nicht geheim (Entfernen, Anzeige).</summary>
public sealed record PlayerView(string Id, string Name, bool Connected, bool IsHost);

/// <summary>Stand eines Raums für alle Geräte im Raum. Enthält nie Wiederbeitritts-Schlüssel.</summary>
public sealed record RoomView(
    string Code,
    string State,
    string HostId,
    IReadOnlyList<string> Editions,
    RoomSettings Settings,
    IReadOnlyList<PlayerView> Players,
    int MinPlayers,
    int MaxPlayers);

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
