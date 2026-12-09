using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Ohrenzeuge.Web.Rooms;

public interface IRoomManager
{
    /// <summary>
    /// Raum eröffnen; der Aufrufer wird Spielleiter. <paramref name="editions"/> prüft der Aufrufer gegen den Katalog.
    /// <paramref name="files"/>: Der Eröffnende hat den Musik-Code, der Raum spielt eigene Musikdateien (SPEC 18.1).
    /// </summary>
    RoomResult Create(string connectionId, string? clientIp, string? name, IReadOnlyList<string> editions, RoomSettings settings,
        bool files = false);

    /// <summary>
    /// Mehrere Spieler an einem Gerät (SPEC 20.2): Raum mit allen Plätzen an dieser Verbindung, der erste Name leitet.
    /// Beitreten geht nicht; gestartet wird wie sonst mit <c>Start</c>.
    /// </summary>
    RoomResult CreateLocal(string connectionId, string? clientIp, IReadOnlyList<string?> names, IReadOnlyList<string> editions,
        RoomSettings settings, bool files = false);

    RoomResult Join(string connectionId, string? code, string? name);

    /// <summary>Zurück auf den eigenen Platz, etwa nach Neuladen oder Verbindungsverlust.</summary>
    RoomResult Rejoin(string connectionId, string? code, string? key);

    /// <summary>Raum freiwillig verlassen; der Platz ist danach weg. Der letzte Spieler beendet den Raum.</summary>
    RoomResult Leave(string connectionId);

    /// <summary>Nur der Spielleiter: einen Spieler entfernen (auch einen getrennten).</summary>
    RoomResult Kick(string connectionId, string? playerId);

    /// <summary>
    /// Nur der Spielleiter, nur in der Lobby: Editionen und Regeln ändern (SPEC 20.5), damit für eine neue Runde kein
    /// neuer Raum nötig ist. <paramref name="editions"/> prüft der Aufrufer gegen den Katalog.
    /// </summary>
    RoomResult Update(string connectionId, IReadOnlyList<string> editions, RoomSettings settings);

    /// <summary>
    /// Nur der Spielleiter, nur in der Lobby, ab <see cref="MinPlayers"/> Spielern: Spiel starten (SPEC 17.4).
    /// <paramref name="deckFor"/> baut aus den Editionen des Raums den Stapel (nur Karten mit Apple-ID).
    /// </summary>
    RoomResult Start(string connectionId, Func<IReadOnlyList<string>, IReadOnlyList<DeckCard>> deckFor);

    /// <summary>Wie <see cref="Start(string, Func{IReadOnlyList{string}, IReadOnlyList{DeckCard}})"/>; <paramref name="deckFor"/> bekommt dazu <c>room.files</c>.</summary>
    RoomResult Start(string connectionId, Func<IReadOnlyList<string>, bool, IReadOnlyList<DeckCard>> deckFor);

    /// <summary>
    /// Musikdatei zum Token einer Ziehung (SPEC 18.6): Edition, Karte und ob schon aufgelöst ist. <c>null</c>, wenn das
    /// Token zu keiner aktuellen Ziehung gehört (nächste Ziehung, Spiel oder Raum vorbei).
    /// </summary>
    (string Edition, int Card, bool Revealed)? FindAudio(string token);

    /// <summary>Nur der Spielleiter, nur vor dem Legen: Karte verwerfen; neue Karte, derselbe Spieler (SPEC 17.6).</summary>
    RoomResult Discard(string connectionId);

    /// <summary>Nur der Spieler am Zug, nur vor dem Legen: Karte in eine Lücke seiner Zeitleiste legen; danach ist aufgelöst.</summary>
    RoomResult Place(string connectionId, int gap);

    /// <summary>Nur der Spieler am Zug, vor dem Legen: gewählte Lücke für alle sichtbar machen (<c>null</c> = keine).</summary>
    RoomResult Select(string connectionId, int? gap);
    RoomResult Heard(string connectionId, int seq);

    /// <summary>Nach dem Legen, nur die anderen Spieler: Lücke anzweifeln (1 Chip).</summary>
    RoomResult Challenge(string connectionId, int gap);

    /// <summary>Nach dem Legen, nur die anderen Spieler: „Kein Zweifel“.</summary>
    RoomResult Pass(string connectionId);

    /// <summary>Nur an einem Gerät (SPEC 20.2): Spieler <paramref name="playerId"/> zweifelt Lücke <paramref name="gap"/> an.</summary>
    RoomResult ChallengeFor(string connectionId, string? playerId, int gap);

    /// <summary>Nur an einem Gerät (SPEC 20.2): Spieler <paramref name="playerId"/> hat keinen Zweifel.</summary>
    RoomResult PassFor(string connectionId, string? playerId);

    /// <summary>Nur der Spielleiter: Anzweifeln beenden und auflösen.</summary>
    RoomResult ResolveChallenges(string connectionId);

    /// <summary>Nur der Spieler am Zug, vor dem Legen: Song überspringen (1 Chip).</summary>
    RoomResult SkipSong(string connectionId);

    /// <summary>Nur der Spieler am Zug, vor dem Legen: Karte kaufen (3 Chips).</summary>
    RoomResult BuyCard(string connectionId);

    /// <summary>Nur der Spieler am Zug, vor dem Auflösen: „Ich kenne Titel und Interpret“.</summary>
    RoomResult AnswerBonus(string connectionId, bool knows);

    /// <summary>Spieler am Zug oder Spielleiter, während der Ansage: fertig, jetzt wird aufgelöst.</summary>
    RoomResult EndAnnouncement(string connectionId);

    /// <summary>Nur der Spielleiter, nach dem Auflösen: Bonus bestätigen oder ablehnen.</summary>
    RoomResult ConfirmBonus(string connectionId, bool confirmed);

    /// <summary>Nur der Spielleiter, jederzeit im Spiel: Chips geben oder nehmen.</summary>
    RoomResult AdjustChips(string connectionId, string? playerId, int delta);

    /// <summary>Nach dem Auflösen: Der nächste Spieler oder der Spielleiter startet den nächsten Zug.</summary>
    RoomResult Next(string connectionId);

    /// <summary>Nur der Spielleiter, nur vor dem Legen: Zug überspringen (Spieler abwesend); die Karte ist weg.</summary>
    RoomResult Skip(string connectionId);

    /// <summary>Nur der Spielleiter: Spiel beenden, ohne Sieger.</summary>
    RoomResult End(string connectionId);

    /// <summary>Nur der Spielleiter, nur nach Spielende: alle zurück in die Lobby; ein neues Spiel kann beginnen.</summary>
    RoomResult BackToLobby(string connectionId);

    /// <summary>
    /// Das Gerät meldet, ob es ganze Songs spielen kann (bei Apple Music angemeldet). Liefert nur bei einer Änderung
    /// einen neuen Stand.
    /// </summary>
    RoomResult SetFullSongs(string connectionId, bool fullSongs);

    /// <summary>Gerät meldet, ob es Ton ohne Tipp startet (Autoplay).</summary>
    RoomResult SetAutoplay(string connectionId, bool autoplay);

    /// <summary>Eigene Farbe wählen (<see cref="PlayerColors.All"/>); eine Farbe, die ein anderer hat, ist vergeben.</summary>
    RoomResult SetColor(string connectionId, string? color);

    /// <summary>Nur der Spieler am Zug: Song für alle starten bzw. anhalten.</summary>
    RoomResult PlaySong(string connectionId, long positionMs);

    RoomResult PauseSong(string connectionId, long positionMs);

    /// <summary>Song der Ziehung <paramref name="seq"/> ist beim Gerät mit Ton für den Spieler am Zug zu Ende.</summary>
    RoomResult SongEnded(string connectionId, int seq);

    /// <summary>Verbindung weg; der Platz bleibt für den Wiederbeitritt. Liefert den neuen Stand oder <c>null</c>.</summary>
    RoomView? Disconnected(string connectionId);

    /// <summary>
    /// Abgelaufene Räume beenden, die Leitung getrennter Spielleiter weitergeben und abgelaufene Zugfristen auflösen.
    /// </summary>
    SweepResult Sweep();

    RoomPreview? Preview(string? code);

    /// <summary>Raumcode der Verbindung, <c>null</c> = in keinem Raum.</summary>
    string? CodeOf(string connectionId);

    int Count { get; }
}

/// <summary>
/// Räume und Plätze im Speicher (SPEC 17.3, 17.6). Ohne SignalR, Zeit über <see cref="TimeProvider"/>, damit sich alles
/// mit xUnit testen lässt; <see cref="RoomHub"/> reicht nur weiter. Ein Lock für alles: Es gibt höchstens 20 Räume mit je
/// 8 Spielern, und jede Aktion ist kurz.
/// </summary>
public sealed class RoomManager(TimeProvider time, IOptions<RoomOptions> options, IGameRandom random) : IRoomManager
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 8;
    public const int MaxNameLength = 20;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Room> _rooms = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Room Room, Player Player)> _connections = new(StringComparer.Ordinal);

    private RoomOptions Limits => options.Value;

    private sealed class Room(string code, string? creatorIp, IReadOnlyList<string> editions, RoomSettings settings, DateTimeOffset now,
        bool files, bool local = false)
    {
        public string Code { get; } = code;

        /// <summary>Alle Spieler an einem Gerät (SPEC 20.2): Nur der Spielleiter hat eine Verbindung, sie gilt für alle.</summary>
        public bool Local { get; } = local;
        public bool Files { get; } = files;
        public string? CreatorIp { get; } = creatorIp;
        public IReadOnlyList<string> Editions { get; set; } = editions;
        public RoomSettings Settings { get; set; } = settings;
        public DateTimeOffset CreatedAt { get; } = now;
        public DateTimeOffset LastActivity { get; set; } = now;
        public List<Player> Players { get; } = [];
        public Player? Host { get; set; }
        public Game? Game { get; set; }
    }

    private sealed class Player(string id, string name, byte[] key, string color)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public byte[] Key { get; } = key;
        public string Color { get; set; } = color;
        public string? ConnectionId { get; set; }
        public DateTimeOffset? DisconnectedAt { get; set; }

        /// <summary>Bis das Gerät sich meldet: nur Vorschau (die sichere Annahme für den gemeinsamen Ausschnitt).</summary>
        public bool FullSongs { get; set; }

        /// <summary>Bis das Gerät sich meldet: kein Autoplay (dann startet der Spieler am Zug, das klappt immer).</summary>
        public bool Autoplay { get; set; }
    }

    public int Count
    {
        get { lock (_gate) return _rooms.Count; }
    }

    public RoomResult Create(string connectionId, string? clientIp, string? name, IReadOnlyList<string> editions, RoomSettings settings,
        bool files = false)
    {
        lock (_gate)
        {
            if (_connections.ContainsKey(connectionId))
                return AlreadyInRoom();
            if (NormalizeName(name) is not { } displayName)
                return InvalidName();
            if (CannotOpen(clientIp, editions, settings) is { } refused)
                return refused;

            var code = NewCode();
            var room = new Room(code, clientIp, editions.Distinct().ToArray(), settings, time.GetUtcNow(), files);
            _rooms[code] = room;
            var player = Seat(room, connectionId, displayName);
            room.Host = player;
            return Success(room, player);
        }
    }

    public RoomResult CreateLocal(string connectionId, string? clientIp, IReadOnlyList<string?> names, IReadOnlyList<string> editions,
        RoomSettings settings, bool files = false)
    {
        lock (_gate)
        {
            if (_connections.ContainsKey(connectionId))
                return AlreadyInRoom();
            if (names.Count is < MinPlayers or > MaxPlayers)
                return RoomResult.Fail(RoomErrors.NotEnoughPlayers, $"An einem Gerät spielen {MinPlayers} bis {MaxPlayers} Spieler.");
            var displayNames = new List<string>();
            foreach (var name in names)
            {
                if (NormalizeName(name) is not { } displayName)
                    return InvalidName();
                if (displayNames.Any(n => string.Equals(n, displayName, StringComparison.OrdinalIgnoreCase)))
                    return RoomResult.Fail(RoomErrors.NameTaken, $"Den Namen „{displayName}“ gibt es zweimal. Bitte die Spieler unterscheidbar nennen.");
                displayNames.Add(displayName);
            }
            // Der Ton kommt ohnehin nur aus diesem Gerät; die Wahl aus SPEC 20.1 gibt es hier nicht.
            settings = settings with { HostAudio = false };
            if (CannotOpen(clientIp, editions, settings) is { } refused)
                return refused;

            var code = NewCode();
            var room = new Room(code, clientIp, editions.Distinct().ToArray(), settings, time.GetUtcNow(), files, local: true);
            _rooms[code] = room;
            var device = Seat(room, connectionId, displayNames[0]);
            room.Host = device;
            foreach (var name in displayNames.Skip(1))
                room.Players.Add(new Player(NewPlayerId(room), name, RandomNumberGenerator.GetBytes(16), FreeColor(room)));
            return Success(room, device);
        }
    }

    private RoomResult? CannotOpen(string? clientIp, IReadOnlyList<string> editions, RoomSettings settings)
    {
        if (editions.Count == 0)
            return RoomResult.Fail(RoomErrors.InvalidEditions, "Bitte mindestens eine Edition wählen.");
        if (settings.Validate() is { } invalid)
            return RoomResult.Fail(RoomErrors.InvalidSettings, invalid);
        if (_rooms.Count >= Limits.MaxRooms)
            return RoomResult.Fail(RoomErrors.TooManyRooms, "Auf dem Server sind gerade zu viele Räume offen. Bitte später noch einmal versuchen.");
        if (clientIp is not null && _rooms.Values.Count(r => r.CreatorIp == clientIp) >= Limits.MaxRoomsPerIp)
            return RoomResult.Fail(RoomErrors.TooManyRoomsFromIp, $"Von deinem Anschluss sind schon {Limits.MaxRoomsPerIp} Räume offen. Erst einen davon beenden.");
        return null;
    }

    public RoomResult Join(string connectionId, string? code, string? name)
    {
        lock (_gate)
        {
            if (_connections.ContainsKey(connectionId))
                return AlreadyInRoom();
            if (FindRoom(code) is not { } room)
                return UnknownRoom();
            if (room.Local)
                return RoomResult.Fail(RoomErrors.LocalRoom, "Dieser Raum wird an einem Gerät gespielt.");
            if (room.Game is not null)
                return RoomResult.Fail(RoomErrors.GameRunning, "In diesem Raum läuft das Spiel schon. Beitreten geht nur vor dem Start.");
            if (NormalizeName(name) is not { } displayName)
                return InvalidName();
            if (room.Players.Count >= MaxPlayers)
                return RoomResult.Fail(RoomErrors.RoomFull, $"Der Raum ist voll ({MaxPlayers} Spieler).");
            if (room.Players.Any(p => string.Equals(p.Name, displayName, StringComparison.OrdinalIgnoreCase)))
                return RoomResult.Fail(RoomErrors.NameTaken, $"Den Namen „{displayName}“ gibt es in diesem Raum schon. Bitte einen anderen wählen.");

            var player = Seat(room, connectionId, displayName);
            return Success(room, player);
        }
    }

    public RoomResult Rejoin(string connectionId, string? code, string? key)
    {
        lock (_gate)
        {
            if (FindRoom(code) is not { } room)
                return UnknownRoom();
            var player = FindByKey(room, key);
            if (player is null)
                return RoomResult.Fail(RoomErrors.UnknownSeat, "Dein Platz in diesem Raum ist nicht mehr frei. Du kannst neu beitreten.");
            if (_connections.TryGetValue(connectionId, out var current) && current.Player != player)
                return AlreadyInRoom();

            // Dasselbe Gerät in einem zweiten Fenster (gleicher Schlüssel): Das neue übernimmt den Platz.
            var displaced = player.ConnectionId is { } old && old != connectionId ? old : null;
            if (displaced is not null)
                _connections.Remove(displaced);
            player.ConnectionId = connectionId;
            player.DisconnectedAt = null;
            _connections[connectionId] = (room, player);
            room.LastActivity = time.GetUtcNow();
            return Success(room, player) with { Displaced = displaced, DisplacedReason = displaced is null ? null : RoomReasons.Elsewhere };
        }
    }

    public RoomResult Leave(string connectionId)
    {
        lock (_gate)
        {
            if (!_connections.Remove(connectionId, out var seat))
                return NotInRoom();
            var (room, player) = seat;
            // An einem Gerät: Wer das Gerät weglegt, beendet die Runde für alle.
            if (room.Local)
                CloseRoom(room);
            else
                RemovePlayer(room, player);
            return new RoomResult(Room: _rooms.ContainsKey(room.Code) ? View(room) : null);
        }
    }

    public RoomResult Kick(string connectionId, string? playerId)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, caller) = seat;
            if (room.Host != caller)
                return RoomResult.Fail(RoomErrors.NotHost, "Nur der Spielleiter kann Spieler entfernen.");
            var target = room.Players.FirstOrDefault(p => p.Id == playerId);
            if (target is null || target == caller)
                return RoomResult.Fail(RoomErrors.UnknownPlayer, "Diesen Spieler gibt es im Raum nicht (mehr).");

            if (target.ConnectionId is { } targetConnection)
                _connections.Remove(targetConnection);
            RemovePlayer(room, target);
            return new RoomResult(Room: View(room), Displaced: target.ConnectionId, DisplacedReason: RoomReasons.Kicked);
        }
    }

    public RoomResult Update(string connectionId, IReadOnlyList<string> editions, RoomSettings settings)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, caller) = seat;
            if (room.Host != caller)
                return RoomResult.Fail(RoomErrors.NotHost, "Nur der Spielleiter kann die Regeln ändern.");
            if (room.Game is not null)
                return RoomResult.Fail(RoomErrors.GameRunning, "Die Regeln lassen sich nur in der Lobby ändern, nicht während des Spiels.");
            if (editions.Count == 0)
                return RoomResult.Fail(RoomErrors.InvalidEditions, "Bitte mindestens eine Edition wählen.");
            if (room.Local)
                settings = settings with { HostAudio = false };
            if (settings.Validate() is { } invalid)
                return RoomResult.Fail(RoomErrors.InvalidSettings, invalid);
            room.Editions = editions.Distinct().ToArray();
            room.Settings = settings;
            room.LastActivity = time.GetUtcNow();
            return new RoomResult(Room: View(room));
        }
    }

    public RoomResult Start(string connectionId, Func<IReadOnlyList<string>, IReadOnlyList<DeckCard>> deckFor) =>
        Start(connectionId, (editions, _) => deckFor(editions));

    public (string Edition, int Card, bool Revealed)? FindAudio(string token)
    {
        lock (_gate)
        {
            foreach (var room in _rooms.Values)
            {
                if (room.Game is { AudioToken: { } current, Current: { } card } game && CryptographicOperations.FixedTimeEquals(
                        Encoding.ASCII.GetBytes(current), Encoding.ASCII.GetBytes(token)))
                    return (card.Edition, card.Number, game.CurrentRevealed);
            }
            return null;
        }
    }

    public RoomResult Start(string connectionId, Func<IReadOnlyList<string>, bool, IReadOnlyList<DeckCard>> deckFor)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, caller) = seat;
            if (room.Host != caller)
                return RoomResult.Fail(RoomErrors.NotHost, "Nur der Spielleiter kann das Spiel starten.");
            if (room.Game is not null)
                return RoomResult.Fail(RoomErrors.GameRunning, "Das Spiel läuft schon.");
            if (room.Players.Count < MinPlayers)
                return RoomResult.Fail(RoomErrors.NotEnoughPlayers, $"Zum Starten braucht es mindestens {MinPlayers} Spieler.");
            var deck = deckFor(room.Editions, room.Files);
            if (room.Settings.OnePerWork)
                deck = GameDeck.OnePerWork(deck, random);
            if (deck.Count < Game.CardsNeeded(room.Players.Count))
                return RoomResult.Fail(RoomErrors.NotEnoughCards,
                    $"Die Editionen haben zu wenige spielbare Karten ({deck.Count}). Erst im Einzelspiel „Karten vorbereiten“ ausführen.");

            room.Game = Game.Start(room.Players.Select(p => p.Id).ToArray(), deck, time, random, GameRules.From(room.Settings, Limits),
                player => AutoStart(room, player));
            room.LastActivity = time.GetUtcNow();
            return new RoomResult(Room: View(room));
        }
    }

    public RoomResult Discard(string connectionId) =>
        GameAction(connectionId, "Nur der Spielleiter kann eine Karte verwerfen.", (_, _, game) => game.Discard());

    public RoomResult Place(string connectionId, int gap) =>
        GameAction(connectionId, null, (_, player, game) => game.Place(player.Id, gap));

    public RoomResult Select(string connectionId, int? gap) =>
        GameAction(connectionId, null, (_, player, game) => game.Select(player.Id, gap));

    /// <summary>
    /// Ton beim Spieler am Zug (startet die Zugfrist). Ohne Änderung (andere Ziehung, schon gemeldet) bleibt
    /// <see cref="RoomResult.Room"/> leer, damit der Hub nichts verschickt.
    /// </summary>
    public RoomResult Heard(string connectionId, int seq)
    {
        var changed = false;
        var result = GameAction(connectionId, null, (room, player, game) =>
        {
            // Ton nur beim Spielleiter (SPEC 20.1): Sein Ton zählt für den Spieler am Zug, die anderen Geräte schweigen.
            var heardFor = !room.Settings.HostAudio ? player.Id : room.Host == player ? game.Turn : null;
            changed = heardFor is not null && game.Heard(heardFor, seq);
            return null;
        });
        return result.Ok && !changed ? result with { Room = null } : result;
    }

    public RoomResult Challenge(string connectionId, int gap) =>
        GameAction(connectionId, null, (_, player, game) => game.Challenge(player.Id, gap));

    public RoomResult Pass(string connectionId) =>
        GameAction(connectionId, null, (_, player, game) => game.Pass(player.Id));

    public RoomResult ChallengeFor(string connectionId, string? playerId, int gap) =>
        LocalAction(connectionId, playerId, (game, player) => game.Challenge(player.Id, gap));

    public RoomResult PassFor(string connectionId, string? playerId) =>
        LocalAction(connectionId, playerId, (game, player) => game.Pass(player.Id));

    // Anzweifeln an einem Gerät (SPEC 20.2): Das Gerät sagt, für wen es tippt.
    private RoomResult LocalAction(string connectionId, string? playerId, Func<Game, Player, string?> action) =>
        GameAction(connectionId, null, (room, _, game) =>
        {
            if (!room.Local)
                return RoomErrors.NotLocal;
            return room.Players.FirstOrDefault(p => p.Id == playerId) is { } player ? action(game, player) : RoomErrors.UnknownPlayer;
        });

    public RoomResult ResolveChallenges(string connectionId) =>
        GameAction(connectionId, "Nur der Spielleiter kann das Anzweifeln beenden.", (_, _, game) => game.ResolveChallenges());

    public RoomResult SkipSong(string connectionId) =>
        GameAction(connectionId, null, (_, player, game) => game.SkipSong(player.Id));

    public RoomResult BuyCard(string connectionId) =>
        GameAction(connectionId, null, (_, player, game) => game.BuyCard(player.Id));

    // Ja/Nein nur der Spieler am Zug; der Spielleiter kann ohne Bonus weitermachen (etwa wenn der nicht reagiert).
    public RoomResult AnswerBonus(string connectionId, bool knows) =>
        GameAction(connectionId, null, (room, player, game) =>
        {
            if (game.Phase != GamePhases.Bonus)
                return RoomErrors.WrongPhase;
            if (game.Turn != player.Id && !(room.Host == player && !knows))
                return RoomErrors.NotYourTurn;
            return game.AnswerBonus(knows);
        });

    public RoomResult EndAnnouncement(string connectionId) =>
        GameAction(connectionId, null, (room, player, game) =>
        {
            if (game.Phase != GamePhases.Announce)
                return RoomErrors.WrongPhase;
            if (room.Host != player && game.Turn != player.Id)
                return RoomErrors.NotYourTurn;
            return game.EndAnnouncement();
        });

    public RoomResult ConfirmBonus(string connectionId, bool confirmed) =>
        GameAction(connectionId, "Nur der Spielleiter kann den Bonus bestätigen.", (_, _, game) => game.ConfirmBonus(confirmed));

    public RoomResult AdjustChips(string connectionId, string? playerId, int delta) =>
        GameAction(connectionId, "Nur der Spielleiter kann Chips vergeben.", (_, _, game) =>
            playerId is null ? RoomErrors.UnknownPlayer : game.AdjustChips(playerId, delta));

    public RoomResult Next(string connectionId) =>
        GameAction(connectionId, null, (room, player, game) =>
        {
            if (game.Phase != GamePhases.Reveal)
                return RoomErrors.WrongPhase;
            if (room.Host != player && game.RevealedFor != player.Id)
                return RoomErrors.NotYourTurn;
            game.NextTurn();   // leerer Stapel beendet das Spiel
            return null;
        });

    public RoomResult Skip(string connectionId) =>
        GameAction(connectionId, "Nur der Spielleiter kann einen Zug überspringen.", (_, _, game) => game.Skip());

    public RoomResult End(string connectionId) =>
        GameAction(connectionId, "Nur der Spielleiter kann das Spiel beenden.", (_, _, game) => game.End());

    public RoomResult BackToLobby(string connectionId) =>
        GameAction(connectionId, "Nur der Spielleiter kann zurück in die Lobby.", (room, _, game) =>
        {
            if (game.Phase != GamePhases.Over)
                return RoomErrors.WrongPhase;
            room.Game = null;
            return null;
        });

    /// <summary>
    /// Gemeinsamer Rahmen der Spielaktionen: im Raum, im Spiel, mit <paramref name="hostOnly"/> nur der Spielleiter.
    /// <paramref name="action"/> liefert eine Kennung aus <see cref="RoomErrors"/> oder <c>null</c> = erledigt.
    /// </summary>
    private RoomResult GameAction(string connectionId, string? hostOnly, Func<Room, Player, Game, string?> action)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, caller) = seat;
            if (hostOnly is not null && room.Host != caller)
                return RoomResult.Fail(RoomErrors.NotHost, hostOnly);
            if (room.Game is not { } game)
                return RoomResult.Fail(RoomErrors.NotPlaying, "Das Spiel hat noch nicht begonnen.");
            // An einem Gerät handelt das Gerät für den Spieler am Zug (SPEC 20.2); Spielleiter-Rechte hat es ohnehin.
            var actor = room.Local ? room.Players.FirstOrDefault(p => p.Id == game.Turn) ?? caller : caller;
            if (action(room, actor, game) is { } error)
                return RoomResult.Fail(error, GameError(error, game));
            room.LastActivity = time.GetUtcNow();
            return new RoomResult(Room: View(room));
        }
    }

    private static string GameError(string code, Game game) => code switch
    {
        RoomErrors.NotYourTurn when game.Phase == GamePhases.Reveal => "Weiter geht es mit dem nächsten Spieler oder dem Spielleiter.",
        RoomErrors.NotYourTurn when game.Phase == GamePhases.Bonus => "Die Frage beantwortet der Spieler am Zug.",
        RoomErrors.NotYourTurn when game.Phase == GamePhases.Announce => "Weiter geht es, wenn der Spieler am Zug oder der Spielleiter die Ansage beendet.",
        RoomErrors.NotYourTurn => "Du bist nicht am Zug.",
        RoomErrors.InvalidGap => "Diese Lücke gibt es in der Zeitleiste nicht.",
        RoomErrors.NoChips => "Dafür hast du nicht genug Chips.",
        RoomErrors.ChipLimit => "So viele Chips gehen nicht (0 bis zum Höchstmaß).",
        RoomErrors.GapTaken => "Diese Lücke ist schon vergeben. Bitte eine andere wählen.",
        RoomErrors.AlreadyDecided => "Du hast dich schon entschieden.",
        RoomErrors.OwnCard => "Deine eigene Karte kannst du nicht anzweifeln.",
        RoomErrors.RuleOff => "Das ist in diesem Raum ausgeschaltet.",
        RoomErrors.NoBonus => "Es gibt keinen Bonus zu bestätigen.",
        RoomErrors.OnlyTurnPlays => "Nur der Spieler am Zug startet und pausiert den Song.",
        RoomErrors.SongEnded => "Der Song ist zu Ende. Noch einmal hören ist in diesem Raum aus.",
        RoomErrors.UnknownPlayer => "Du spielst in dieser Runde nicht mit.",
        _ => game.Phase switch
        {
            GamePhases.Guess => "Erst muss die Karte gelegt werden.",
            GamePhases.Bonus => "Die Karte liegt schon; gleich wird angezweifelt.",
            GamePhases.Challenge => "Die Karte liegt schon; gerade wird angezweifelt.",
            GamePhases.Reveal => "Die Karte ist schon aufgelöst.",
            _ => "Das Spiel ist vorbei.",
        },
    };

    // Ton nur beim Spielleiter (SPEC 20.1): Spieler am Zug und Spielleiter steuern. Der Spielleiter meldet Play erst mit
    // eigenem Ton; Play vom Spieler am Zug ist ein Auftrag an das Gerät des Spielleiters und startet nach dem Vorlauf.
    public RoomResult PlaySong(string connectionId, long positionMs) =>
        GameAction(connectionId, null, (room, player, game) => room.Settings.HostAudio && room.Host == player
            ? game.PlaySong(game.Turn ?? player.Id, positionMs)
            : game.PlaySong(player.Id, positionMs, delayed: room.Settings.HostAudio));

    public RoomResult PauseSong(string connectionId, long positionMs) =>
        GameAction(connectionId, null, (room, player, game) =>
            game.PauseSong(room.Settings.HostAudio && room.Host == player ? game.Turn ?? player.Id : player.Id, positionMs));

    // Wie Heard: Bei Ton nur beim Spielleiter zählt nur sein Gerät (für den Spieler am Zug), sonst das des Spielers am Zug.
    public RoomResult SongEnded(string connectionId, int seq)
    {
        var changed = false;
        var result = GameAction(connectionId, null, (room, player, game) =>
        {
            var endedFor = !room.Settings.HostAudio ? player.Id : room.Host == player ? game.Turn : null;
            changed = endedFor is not null && game.SongEnded(endedFor, seq);
            return null;
        });
        return result.Ok && !changed ? result with { Room = null } : result;
    }

    public RoomResult SetAutoplay(string connectionId, bool autoplay)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, player) = seat;
            if (player.Autoplay == autoplay)
                return new RoomResult();
            player.Autoplay = autoplay;
            return new RoomResult(Room: View(room));
        }
    }

    public RoomResult SetColor(string connectionId, string? color)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, player) = seat;
            if (PlayerColors.Find(color) is not { } chosen)
                return RoomResult.Fail(RoomErrors.InvalidColor, "Diese Farbe gibt es nicht.");
            if (player.Color == chosen)
                return new RoomResult();
            if (room.Players.Any(p => p != player && p.Color == chosen))
                return RoomResult.Fail(RoomErrors.ColorTaken, "Diese Farbe hat schon jemand anderes.");
            player.Color = chosen;
            room.LastActivity = time.GetUtcNow();
            return new RoomResult(Room: View(room));
        }
    }

    // Song startet von selbst, wenn der Raum es will und das Gerät des Spielers am Zug Autoplay kann (User-Entscheidung
    // 16.10.2026). Andere Geräte ohne Autoplay steigen per „Mithören“ ein; kann es der Spieler am Zug nicht (iPhone
    // ohne Tipp seit dem Laden), startet er den Song mit Play für alle. Ohne Spieler am Zug (Lobby): nur die Einstellung.
    // Ton nur beim Spielleiter bzw. alle an einem Gerät (SPEC 20): Es zählt das Gerät des Spielleiters.
    private static bool SoundAtHost(Room room) => room.Settings.HostAudio || room.Local;

    private static bool AutoStart(Room room, string? turn) =>
        room.Settings.AutoPlay && (SoundAtHost(room)
            ? room.Host?.Autoplay == true
            : turn is null || room.Players.FirstOrDefault(p => p.Id == turn)?.Autoplay == true);

    // Vorschau für alle, sobald ein Gerät mit Ton keine ganzen Songs kann (SPEC 17.2); bei Ton nur beim Spielleiter nur sein Gerät.
    private static bool PreviewOnly(Room room) =>
        room.Settings.AlwaysPreview || (SoundAtHost(room)
            ? room.Host?.FullSongs != true
            : room.Players.Any(p => !p.FullSongs));

    public RoomResult SetFullSongs(string connectionId, bool fullSongs)
    {
        lock (_gate)
        {
            if (!_connections.TryGetValue(connectionId, out var seat))
                return NotInRoom();
            var (room, player) = seat;
            if (player.FullSongs == fullSongs)
                return new RoomResult();
            player.FullSongs = fullSongs;
            return new RoomResult(Room: View(room));
        }
    }

    public RoomView? Disconnected(string connectionId)
    {
        lock (_gate)
        {
            if (!_connections.Remove(connectionId, out var seat))
                return null;
            var (room, player) = seat;
            player.ConnectionId = null;
            player.DisconnectedAt = time.GetUtcNow();
            return View(room);
        }
    }

    public SweepResult Sweep()
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            var closed = new List<ClosedRoom>();
            var changed = new List<RoomView>();
            foreach (var room in _rooms.Values.ToArray())
            {
                var reason = now - room.CreatedAt >= Limits.MaxLifetime ? RoomReasons.Lifetime
                    : now - room.LastActivity >= Limits.IdleTimeout ? RoomReasons.Idle
                    : null;
                if (reason is not null)
                {
                    closed.Add(new ClosedRoom(room.Code, reason, CloseRoom(room)));
                    continue;
                }

                var hostMoved = false;
                if (!room.Local && room.Host is { ConnectionId: null, DisconnectedAt: { } since } host
                    && now - since >= Limits.HostGrace
                    && NextHost(room, host, connectedOnly: true) is { } next)
                {
                    room.Host = next;
                    hostMoved = true;
                }

                // Zugfrist abgelaufen (SPEC 17.6): Die Karte ist weg, aufgelöst wird trotzdem. Frist zum Anzweifeln
                // abgelaufen: auflösen.
                var timedOut = room.Game?.Tick() == true;
                if (timedOut)
                    room.LastActivity = now;
                if (hostMoved || timedOut)
                    changed.Add(View(room));
            }
            return new SweepResult(closed, changed);
        }
    }

    public RoomPreview? Preview(string? code)
    {
        lock (_gate)
        {
            return FindRoom(code) is { Local: false } room
                ? new RoomPreview(room.Code, StateOf(room), room.Editions, room.Players.Count, MaxPlayers)
                : null;
        }
    }

    public string? CodeOf(string connectionId)
    {
        lock (_gate) return _connections.TryGetValue(connectionId, out var seat) ? seat.Room.Code : null;
    }

    // ---------- intern (immer unter _gate) ----------

    private Player Seat(Room room, string connectionId, string name)
    {
        var player = new Player(NewPlayerId(room), name, RandomNumberGenerator.GetBytes(16), FreeColor(room)) { ConnectionId = connectionId };
        room.Players.Add(player);
        room.LastActivity = time.GetUtcNow();
        _connections[connectionId] = (room, player);
        return player;
    }

    // Erste Farbe, die im Raum noch keiner hat (es gibt so viele Farben wie Plätze).
    private static string FreeColor(Room room) =>
        PlayerColors.All.FirstOrDefault(c => room.Players.All(p => p.Color != c)) ?? PlayerColors.All[0];

    private void RemovePlayer(Room room, Player player)
    {
        if (room.Host == player)
            room.Host = NextHost(room, player, connectedOnly: true) ?? NextHost(room, player, connectedOnly: false);
        room.Players.Remove(player);
        room.Game?.RemovePlayer(player.Id);
        room.LastActivity = time.GetUtcNow();
        if (room.Players.Count == 0)
            CloseRoom(room);
    }

    /// <summary>Der nächste Spieler nach <paramref name="current"/> in Beitrittsreihenfolge, ringsum.</summary>
    private static Player? NextHost(Room room, Player current, bool connectedOnly)
    {
        var start = room.Players.IndexOf(current);
        for (var i = 1; i < room.Players.Count; i++)
        {
            var candidate = room.Players[(start + i) % room.Players.Count];
            if (!connectedOnly || candidate.ConnectionId is not null)
                return candidate;
        }
        return null;
    }

    private List<string> CloseRoom(Room room)
    {
        var connections = room.Players.Select(p => p.ConnectionId).OfType<string>().ToList();
        foreach (var connection in connections)
            _connections.Remove(connection);
        _rooms.Remove(room.Code);
        return connections;
    }

    private Room? FindRoom(string? code) =>
        RoomCode.Normalize(code) is { } normalized && _rooms.TryGetValue(normalized, out var room) ? room : null;

    private static Player? FindByKey(Room room, string? key)
    {
        byte[] sent;
        try
        {
            sent = key is { Length: > 0 } ? Base64Url.DecodeFromChars(key) : [];
        }
        catch (FormatException)
        {
            return null;
        }
        return sent.Length == 16 ? room.Players.FirstOrDefault(p => CryptographicOperations.FixedTimeEquals(p.Key, sent)) : null;
    }

    private string NewCode()
    {
        string code;
        do code = RoomCode.Generate();
        while (_rooms.ContainsKey(code));
        return code;
    }

    private static string NewPlayerId(Room room)
    {
        string id;
        do id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        while (room.Players.Any(p => p.Id == id));
        return id;
    }

    /// <summary>1–20 Zeichen (Emoji zählen als eins), ohne Steuerzeichen, Leerraum innen auf ein Zeichen gekürzt.</summary>
    internal static string? NormalizeName(string? name)
    {
        if (name is null)
            return null;
        var trimmed = string.Join(' ', name.Normalize(NormalizationForm.FormC)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (trimmed.Length == 0 || trimmed.Any(char.IsControl))
            return null;
        var length = new StringInfo(trimmed).LengthInTextElements;
        return length <= MaxNameLength ? trimmed : null;
    }

    private RoomResult Success(Room room, Player player) =>
        new(Room: View(room), You: new Seat(player.Id, Base64Url.EncodeToString(player.Key)));

    private static string StateOf(Room room) => room.Game is null ? RoomStates.Lobby : RoomStates.Playing;

    private RoomView View(Room room) => new(
        room.Code,
        StateOf(room),
        room.Host?.Id ?? "",
        room.Editions,
        room.Settings,
        room.Players.Select(p => new PlayerView(p.Id, p.Name, (room.Local ? room.Host : p)?.ConnectionId is not null, p == room.Host,
            p.FullSongs, p.Autoplay, p.Color)).ToArray(),
        MinPlayers,
        MaxPlayers,
        time.GetUtcNow().ToUnixTimeMilliseconds(),
        PreviewOnly(room),
        room.Game?.View(),
        AutoStart(room, room.Game?.Turn),
        room.Files,
        room.Local ? RoomKinds.Local : RoomKinds.Online);

    private static RoomResult InvalidName() =>
        RoomResult.Fail(RoomErrors.InvalidName, $"Bitte einen Namen mit 1 bis {MaxNameLength} Zeichen eingeben.");

    private static RoomResult UnknownRoom() =>
        RoomResult.Fail(RoomErrors.UnknownRoom, "Einen Raum mit diesem Code gibt es nicht (mehr).");

    private static RoomResult NotInRoom() =>
        RoomResult.Fail(RoomErrors.NotInRoom, "Du bist in keinem Raum.");

    private static RoomResult AlreadyInRoom() =>
        RoomResult.Fail(RoomErrors.AlreadyInRoom, "Du bist schon in einem Raum. Erst verlassen, dann neu beitreten.");
}
