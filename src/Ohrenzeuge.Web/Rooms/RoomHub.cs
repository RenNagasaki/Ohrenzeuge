using Microsoft.AspNetCore.SignalR;
using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;

namespace Ohrenzeuge.Web.Rooms;

/// <summary>Anfrage „Raum eröffnen“. Fehlende Einstellungen gelten mit ihrem Standard.</summary>
public sealed record CreateRoomRequest(string? Name, string[]? Editions, RoomSettings? Settings);

/// <summary>
/// Anfrage „Mehrere an diesem Gerät“ (SPEC 20.2): alle Namen, der erste leitet. <c>Autoplay</c> und <c>FullSongs</c>
/// meldet das Gerät gleich mit, weil das Spiel sofort startet und schon der erste Song davon abhängt.
/// </summary>
public sealed record CreateLocalGameRequest(string?[]? Names, string[]? Editions, RoomSettings? Settings, bool Autoplay = false,
    bool FullSongs = false);

/// <summary>
/// Antwort auf jeden Hub-Aufruf. <c>RetryAfter</c> (Sekunden) nur bei <see cref="RoomErrors.RateLimited"/>, das Gegenstück
/// zur 429 von <c>GET /api/rooms/{code}</c>.
/// </summary>
public sealed record HubReply(bool Ok, string? ErrorCode = null, string? Error = null, RoomView? Room = null, Seat? You = null, int? RetryAfter = null)
{
    public static HubReply From(RoomResult result) => new(result.Ok, result.ErrorCode, result.Error, result.Room, result.You);
}

/// <summary>
/// Echtzeit für den Multiplayer (SPEC 17.5). Reicht nur an <see cref="IRoomManager"/> weiter und verteilt den neuen
/// Stand an die Gruppe des Raums (Gruppenname = Raumcode). Ereignisse an die Geräte: <see cref="RoomUpdated"/>,
/// <see cref="RoomClosed"/> (an alle im Raum) und <see cref="Removed"/> (an ein Gerät, das seinen Platz verloren hat).
/// Das Startsignal ist kein eigenes Ereignis: <see cref="RoomUpdated"/> trägt den Spielstand, und eine neue
/// <see cref="DrawView.Seq"/> heißt „neue Karte, ab <see cref="DrawView.StartsAt"/> abspielen“.
/// </summary>
public sealed class RoomHub(IRoomManager rooms, IJoinAttemptLimiter limiter, IEditionCatalog catalog, IOverrideStore overrides, TimeProvider time,
    IAudioLibrary library, ICoverStore covers, IMusicAccess access) : Hub
{
    public const string Path = "/hub/rooms";
    public const string RoomUpdated = nameof(RoomUpdated);
    public const string RoomClosed = nameof(RoomClosed);
    public const string Removed = nameof(Removed);

    /// <summary>
    /// Raum eröffnen. Hat der Eröffnende den Musik-Code (Cookie, SPEC 18.1), spielt der Raum eigene Musikdateien
    /// (<see cref="RoomView.Files"/>); Mitspieler brauchen ihn nicht.
    /// </summary>
    public async Task<HubReply> CreateRoom(CreateRoomRequest request)
    {
        if (CheckEditions(request.Editions, out var editions, out var files) is { } refused)
            return refused;
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString();
        var result = rooms.Create(Context.ConnectionId, ip, request.Name, editions, request.Settings ?? new RoomSettings(), files);
        return await Publish(result);
    }

    /// <summary>
    /// Mehrere an diesem Gerät (SPEC 20.2): Raum mit allen Namen eröffnen und das Spiel gleich starten. Scheitert der
    /// Start (zu wenige Karten), ist der Raum wieder weg.
    /// </summary>
    public async Task<HubReply> CreateLocalGame(CreateLocalGameRequest request)
    {
        if (CheckEditions(request.Editions, out var editions, out var files) is { } refused)
            return refused;
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString();
        var created = rooms.CreateLocal(Context.ConnectionId, ip, request.Names ?? [], editions, request.Settings ?? new RoomSettings(), files);
        if (!created.Ok)
            return HubReply.From(created);
        rooms.SetAutoplay(Context.ConnectionId, request.Autoplay);
        rooms.SetFullSongs(Context.ConnectionId, request.FullSongs);
        var started = rooms.Start(Context.ConnectionId, BuildDeck);
        if (!started.Ok)
        {
            rooms.Leave(Context.ConnectionId);
            return HubReply.From(started);
        }
        return await Publish(started with { You = created.You });
    }

    // Editionen gegen den Katalog prüfen; mindestens eine Karte muss spielbar sein. files: Der Eröffnende hat den Musik-Code.
    private HubReply? CheckEditions(string[]? slugs, out List<string> editions, out bool files)
    {
        var http = Context.GetHttpContext();
        files = http is not null && access.IsUnlocked(http);
        editions = [];
        var playable = 0;
        foreach (var slug in slugs ?? [])
        {
            if (catalog.Find(slug) is not { } edition)
                return new HubReply(false, RoomErrors.InvalidEditions, $"Die Edition „{slug}“ gibt es nicht.");
            if (editions.Contains(edition.Slug))
                continue;
            editions.Add(edition.Slug);
            playable += GameDeck.CountPlayable(edition, overrides, files ? library : null);
        }
        if (editions.Count > 0 && playable == 0)
            return new HubReply(false, RoomErrors.InvalidEditions,
                "In den gewählten Editionen hat noch keine Karte einen Song. Erst im Einzelspiel „Karten vorbereiten“ ausführen.");
        return null;
    }

    public Task<HubReply> JoinRoom(string? code, string? name) =>
        Guarded(() => rooms.Join(Context.ConnectionId, code, name));

    public Task<HubReply> Rejoin(string? code, string? key) =>
        Guarded(() => rooms.Rejoin(Context.ConnectionId, code, key));

    public async Task<HubReply> LeaveRoom()
    {
        var code = rooms.CodeOf(Context.ConnectionId);
        var result = rooms.Leave(Context.ConnectionId);
        if (!result.Ok)
            return HubReply.From(result);
        if (code is not null)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, code);
        if (result.Room is { } room)
            await Clients.Group(room.Code).SendAsync(RoomUpdated, room);
        return new HubReply(true);
    }

    public Task<HubReply> KickPlayer(string? playerId) => Publish(rooms.Kick(Context.ConnectionId, playerId));

    /// <summary>Spielleiter in der Lobby: Editionen und Regeln ändern (SPEC 20.5). <c>Name</c> der Anfrage zählt nicht.</summary>
    public async Task<HubReply> UpdateRoom(CreateRoomRequest request)
    {
        if (CheckEditions(request.Editions, out var editions, out _) is { } refused)
            return refused;
        return await Publish(rooms.Update(Context.ConnectionId, editions, request.Settings ?? new RoomSettings()));
    }

    /// <summary>
    /// Spiel starten (SPEC 17.4). Der Stapel entsteht jetzt aus Katalog, Zuordnungen und, wenn der Raum sie spielt,
    /// den eigenen Musikdateien (SPEC 18.2); später vorbereitete Karten kommen erst im nächsten Spiel dazu.
    /// </summary>
    public Task<HubReply> StartGame() => Publish(rooms.Start(Context.ConnectionId, BuildDeck));

    private IReadOnlyList<DeckCard> BuildDeck(IReadOnlyList<string> slugs, bool files) =>
        GameDeck.Build(slugs.Select(catalog.Find).OfType<Edition>(), overrides, files ? library : null, files ? covers : null);

    public Task<HubReply> DiscardCard() => Publish(rooms.Discard(Context.ConnectionId));

    /// <summary>
    /// Der Spieler am Zug legt die Karte in Lücke <paramref name="gap"/> seiner Zeitleiste (SPEC 17.4). Der neue Stand
    /// trägt die Auflösung (<see cref="GameView.Reveal"/>): erst jetzt Jahr, Titel und Interpret.
    /// </summary>
    public Task<HubReply> PlaceCard(int gap) => Publish(rooms.Place(Context.ConnectionId, gap));

    /// <summary>Der Spieler am Zug wählt eine Lücke, ohne zu legen; alle sehen, wo er überlegt (<c>null</c> = keine).</summary>
    public Task<HubReply> SelectGap(int? gap) => Publish(rooms.Select(Context.ConnectionId, gap));

    /// <summary>
    /// Serveruhr in Unix-Millisekunden für den Uhrabgleich der Geräte (SPEC 17.5): Mit Sende- und Empfangszeit schätzt
    /// das Gerät den Abstand seiner Uhr, damit Startsignal und Restzeit auf allen Geräten gleich laufen. Ohne Raum.
    /// </summary>
    public long ServerTime() => time.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>Das Gerät des Spielers am Zug hört die Ziehung <paramref name="seq"/>: Die Zugfrist startet.</summary>
    public Task<HubReply> SongHeard(int seq) => Publish(rooms.Heard(Context.ConnectionId, seq));

    /// <summary>Nach dem Auflösen: nächster Zug (nächster Spieler oder Spielleiter); neue Ziehung = Startsignal.</summary>
    public Task<HubReply> NextTurn() => Publish(rooms.Next(Context.ConnectionId));

    /// <summary>Nach dem Legen: Lücke <paramref name="gap"/> in der Zeitleiste des Spielers am Zug anzweifeln (1 Chip).</summary>
    public Task<HubReply> ChallengeCard(int gap) => Publish(rooms.Challenge(Context.ConnectionId, gap));

    /// <summary>Nach dem Legen: „Kein Zweifel“. Haben alle entschieden, wird aufgelöst.</summary>
    public Task<HubReply> PassChallenge() => Publish(rooms.Pass(Context.ConnectionId));

    /// <summary>Nur an einem Gerät (SPEC 20.2): Spieler <paramref name="playerId"/> zweifelt Lücke <paramref name="gap"/> an.</summary>
    public Task<HubReply> ChallengeCardFor(string? playerId, int gap) => Publish(rooms.ChallengeFor(Context.ConnectionId, playerId, gap));

    /// <summary>Nur an einem Gerät (SPEC 20.2): Spieler <paramref name="playerId"/> hat keinen Zweifel.</summary>
    public Task<HubReply> PassChallengeFor(string? playerId) => Publish(rooms.PassFor(Context.ConnectionId, playerId));

    /// <summary>Spielleiter: Anzweifeln beenden und auflösen (etwa wenn jemand nicht reagiert).</summary>
    public Task<HubReply> ResolveChallenges() => Publish(rooms.ResolveChallenges(Context.ConnectionId));

    /// <summary>Spieler am Zug: Song überspringen (1 Chip), neue Karte, der Zug bleibt.</summary>
    public Task<HubReply> SkipSong() => Publish(rooms.SkipSong(Context.ConnectionId));

    /// <summary>Spieler am Zug: Karte kaufen (3 Chips), sie kommt ohne Anzweifeln an die richtige Stelle.</summary>
    public Task<HubReply> BuyCard() => Publish(rooms.BuyCard(Context.ConnectionId));

    /// <summary>
    /// Spieler am Zug nach dem Legen bzw. Kaufen: „Kennst du Titel und Interpret?“ Ja/Nein; der Spielleiter kann mit
    /// Nein weitermachen. Den Bonus bestätigt der Spielleiter nach dem Auflösen.
    /// </summary>
    public Task<HubReply> AnswerBonus(bool knows) => Publish(rooms.AnswerBonus(Context.ConnectionId, knows));

    /// <summary>Spieler am Zug oder Spielleiter: Ansage fertig, jetzt wird aufgelöst.</summary>
    public Task<HubReply> EndAnnouncement() => Publish(rooms.EndAnnouncement(Context.ConnectionId));

    /// <summary>Spielleiter: Bonus bestätigen (+1 Chip) oder ablehnen.</summary>
    public Task<HubReply> ConfirmBonus(bool confirmed) => Publish(rooms.ConfirmBonus(Context.ConnectionId, confirmed));

    /// <summary>Spielleiter: einem Spieler Chips geben (<paramref name="delta"/> &gt; 0) oder nehmen, jederzeit im Spiel.</summary>
    public Task<HubReply> AdjustChips(string? playerId, int delta) => Publish(rooms.AdjustChips(Context.ConnectionId, playerId, delta));

    public Task<HubReply> SkipTurn() => Publish(rooms.Skip(Context.ConnectionId));

    public Task<HubReply> EndGame() => Publish(rooms.End(Context.ConnectionId));

    public Task<HubReply> BackToLobby() => Publish(rooms.BackToLobby(Context.ConnectionId));

    /// <summary>Ganze Songs oder nur Vorschau auf diesem Gerät (SPEC 17.2): Sobald einer nur die Vorschau hat, spielen alle sie.</summary>
    public Task<HubReply> SetFullSongs(bool fullSongs) => Publish(rooms.SetFullSongs(Context.ConnectionId, fullSongs));

    /// <summary>Startet dieses Gerät Ton ohne Tipp? Kann eins es nicht, startet der Spieler am Zug jeden Song.</summary>
    public Task<HubReply> SetAutoplay(bool autoplay) => Publish(rooms.SetAutoplay(Context.ConnectionId, autoplay));

    /// <summary>Eigene Farbe wählen (Lobby); jede Farbe hat im Raum höchstens einer.</summary>
    public Task<HubReply> SetColor(string? color) => Publish(rooms.SetColor(Context.ConnectionId, color));

    /// <summary>Nur der Spieler am Zug: Song für alle ab <paramref name="position"/> ms starten.</summary>
    public Task<HubReply> PlaySong(long position) => Publish(rooms.PlaySong(Context.ConnectionId, position));

    /// <summary>Nur der Spieler am Zug: Song für alle bei <paramref name="position"/> ms anhalten.</summary>
    public Task<HubReply> PauseSong(long position) => Publish(rooms.PauseSong(Context.ConnectionId, position));

    /// <summary>Song der Ziehung <paramref name="seq"/> ist auf diesem Gerät zu Ende gelaufen (Raumregel „Noch einmal hören“).</summary>
    public Task<HubReply> SongEnded(int seq) => Publish(rooms.SongEnded(Context.ConnectionId, seq));

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (rooms.Disconnected(Context.ConnectionId) is { } room)
            await Clients.Group(room.Code).SendAsync(RoomUpdated, room);
        await base.OnDisconnectedAsync(exception);
    }

    // Unbekannte Codes zählen für die Beitritts-Bremse (SPEC 17.6), auch beim Wiederbeitritt: Sonst ließe sich über
    // „unbekannter Raum“ vs. „unbekannter Platz“ ausprobieren, welche Codes es gibt.
    private async Task<HubReply> Guarded(Func<RoomResult> action)
    {
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        if (limiter.Blocked(ip) is { } left)
        {
            var seconds = (int)Math.Ceiling(left.TotalSeconds);
            return new HubReply(false, RoomErrors.RateLimited,
                $"Zu viele unbekannte Raumcodes. Bitte in {seconds} Sekunden erneut versuchen.", RetryAfter: seconds);
        }
        var result = action();
        if (result.ErrorCode == RoomErrors.UnknownRoom)
            limiter.UnknownCode(ip);
        return await Publish(result);
    }

    private async Task<HubReply> Publish(RoomResult result)
    {
        if (result is { Ok: true, Room: { } room })
        {
            if (result.You is not null)
                await Groups.AddToGroupAsync(Context.ConnectionId, room.Code);
            if (result is { Displaced: { } displaced, DisplacedReason: { } reason })
            {
                await Groups.RemoveFromGroupAsync(displaced, room.Code);
                await Clients.Client(displaced).SendAsync(Removed, reason);
            }
            await Clients.Group(room.Code).SendAsync(RoomUpdated, room);
        }
        return HubReply.From(result);
    }
}
