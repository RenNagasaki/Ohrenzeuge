using System.Net;
using Microsoft.Extensions.Options;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

public class RoomManagerTests
{
    private static readonly string[] Editions = ["kino-serie"];
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly RoomManager _rooms;

    public RoomManagerTests()
    {
        _rooms = new RoomManager(_time, Options.Create(new RoomOptions()), new ScriptedRandom());
    }

    private RoomResult Create(string connection = "host", string? ip = "10.0.0.1", string name = "Anna", RoomSettings? settings = null) =>
        _rooms.Create(connection, ip, name, Editions, settings ?? new RoomSettings());

    private (string Code, Seat Host) NewRoom()
    {
        var result = Create();
        Assert.True(result.Ok, result.Error);
        return (result.Room!.Code, result.You!);
    }

    [Fact]
    public void Create_MakesCallerHostWithSecretKey()
    {
        var result = Create();

        Assert.True(result.Ok);
        var room = result.Room!;
        Assert.Matches("^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{4}$", room.Code);
        Assert.Equal("lobby", room.State);
        Assert.Equal(["kino-serie"], room.Editions);
        var player = Assert.Single(room.Players);
        Assert.Equal("Anna", player.Name);
        Assert.True(player.IsHost);
        Assert.True(player.Connected);
        Assert.Equal(player.Id, room.HostId);
        Assert.Equal(player.Id, result.You!.PlayerId);
        Assert.Equal(16, Convert.FromBase64String(result.You.Key.Replace('-', '+').Replace('_', '/') + "==").Length);
        Assert.Equal(2, room.MinPlayers);
        Assert.Equal(8, room.MaxPlayers);
    }

    [Fact]
    public void Create_StoresSettings()
    {
        var settings = new RoomSettings(Target: 12, TurnSeconds: 0, ChallengeSeconds: 20, StartChips: 3, MaxChips: 6, BuyCard: false, Bonus: false, AutoPlay: false);

        var room = Create(settings: settings).Room!;

        Assert.Equal(settings, room.Settings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(45)]
    [InlineData(137)]
    [InlineData(600)]
    public void Create_TurnTimeIsOffOrFreeWithinRange(int seconds)
    {
        var result = Create(settings: new RoomSettings(TurnSeconds: seconds));

        Assert.True(result.Ok, result.Error);
        Assert.Equal(seconds, result.Room!.Settings.TurnSeconds);
    }

    [Theory]
    [InlineData(4, 90, 15, 2, 5)]
    [InlineData(16, 90, 15, 2, 5)]
    [InlineData(10, 14, 15, 2, 5)]
    [InlineData(10, 601, 15, 2, 5)]
    [InlineData(10, -1, 15, 2, 5)]
    [InlineData(10, 90, 9, 2, 5)]
    [InlineData(10, 90, 31, 2, 5)]
    [InlineData(10, 90, 15, 6, 10)]
    [InlineData(10, 90, 15, 2, 11)]
    [InlineData(10, 90, 15, 4, 3)]
    public void Create_RejectsSettingsOutsideTheRanges(int target, int turn, int challenge, int start, int max)
    {
        var result = Create(settings: new RoomSettings(target, turn, challenge, start, max));

        Assert.Equal(RoomErrors.InvalidSettings, result.ErrorCode);
        Assert.Equal(0, _rooms.Count);
    }

    [Fact]
    public void Create_NeedsAnEdition()
    {
        var result = _rooms.Create("host", null, "Anna", [], new RoomSettings());

        Assert.Equal(RoomErrors.InvalidEditions, result.ErrorCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901")]
    [InlineData("Anna\u0007")]
    public void Create_RejectsInvalidNames(string name)
    {
        Assert.Equal(RoomErrors.InvalidName, Create(name: name).ErrorCode);
    }

    [Fact]
    public void Names_AreTrimmedAndEmojiCountAsOneCharacter()
    {
        Assert.Equal("Anna Lena", RoomManager.NormalizeName("  Anna   Lena "));
        Assert.Equal(new string('a', 19) + "👍🏽", RoomManager.NormalizeName(new string('a', 19) + "👍🏽"));
    }

    [Fact]
    public void Create_LimitsRoomsPerIpAndInTotal()
    {
        var rooms = new RoomManager(_time, Options.Create(new RoomOptions { MaxRooms = 4, MaxRoomsPerIp = 2 }), new ScriptedRandom());
        RoomResult Open(int i, string ip) => rooms.Create($"c{i}", ip, "Anna", Editions, new RoomSettings());

        Assert.True(Open(1, "10.0.0.1").Ok);
        Assert.True(Open(2, "10.0.0.1").Ok);
        Assert.Equal(RoomErrors.TooManyRoomsFromIp, Open(3, "10.0.0.1").ErrorCode);
        Assert.True(Open(4, "10.0.0.2").Ok);
        Assert.True(Open(5, "10.0.0.3").Ok);
        Assert.Equal(RoomErrors.TooManyRooms, Open(6, "10.0.0.4").ErrorCode);
    }

    [Fact]
    public void Create_TwiceFromOneConnectionIsRejected()
    {
        NewRoom();

        Assert.Equal(RoomErrors.AlreadyInRoom, Create().ErrorCode);
    }

    [Fact]
    public void Join_CodeIsCaseInsensitive()
    {
        var (code, _) = NewRoom();

        var result = _rooms.Join("ben", $" {code.ToLowerInvariant()} ", "Ben");

        Assert.True(result.Ok, result.Error);
        Assert.Equal(["Anna", "Ben"], result.Room!.Players.Select(p => p.Name));
        Assert.False(result.Room.Players[1].IsHost);
    }

    [Fact]
    public void Join_UnknownCode()
    {
        NewRoom();

        Assert.Equal(RoomErrors.UnknownRoom, _rooms.Join("ben", "ZZZZ", "Ben").ErrorCode);
        Assert.Equal(RoomErrors.UnknownRoom, _rooms.Join("ben", "I0O1", "Ben").ErrorCode);
        Assert.Equal(RoomErrors.UnknownRoom, _rooms.Join("ben", null, "Ben").ErrorCode);
    }

    [Fact]
    public void Join_NamesAreUniqueIgnoringCase()
    {
        var (code, _) = NewRoom();

        Assert.Equal(RoomErrors.NameTaken, _rooms.Join("ben", code, " anna ").ErrorCode);
    }

    [Fact]
    public void Join_GivesEachPlayerAFreeColor()
    {
        var (code, _) = NewRoom();
        for (var i = 2; i <= 8; i++)
            _rooms.Join($"c{i}", code, $"Spieler {i}");

        var colors = _rooms.SetAutoplay("host", true).Room!.Players.Select(p => p.Color).ToArray();

        Assert.Equal(PlayerColors.All, colors);
    }

    [Fact]
    public void SetColor_ChoosesFreeColorAndRefusesTakenOrUnknown()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        var free = PlayerColors.All[5];

        var chosen = _rooms.SetColor("ben", free.ToLowerInvariant());

        Assert.True(chosen.Ok, chosen.Error);
        Assert.Equal(free, chosen.Room!.Players[1].Color);
        Assert.Equal(RoomErrors.ColorTaken, _rooms.SetColor("host", free).ErrorCode);
        Assert.Equal(RoomErrors.InvalidColor, _rooms.SetColor("host", "#000000").ErrorCode);
        Assert.Null(_rooms.SetColor("ben", free).Room);   // unverändert: kein neuer Stand
        Assert.Equal(RoomErrors.NotInRoom, _rooms.SetColor("fremd", free).ErrorCode);
    }

    [Fact]
    public void Join_AfterColorChange_TakesFirstFreeColor()
    {
        var (code, _) = NewRoom();
        _rooms.SetColor("host", PlayerColors.All[1]);

        var ben = _rooms.Join("ben", code, "Ben").Room!.Players[1];

        Assert.Equal(PlayerColors.All[0], ben.Color);
    }

    [Fact]
    public void Join_AtMostEightPlayers()
    {
        var (code, _) = NewRoom();
        for (var i = 2; i <= 8; i++)
            Assert.True(_rooms.Join($"c{i}", code, $"Spieler {i}").Ok);

        Assert.Equal(RoomErrors.RoomFull, _rooms.Join("c9", code, "Spieler 9").ErrorCode);
    }

    [Fact]
    public void Disconnect_KeepsTheSeatAndRejoinRestoresIt()
    {
        var (code, _) = NewRoom();
        var ben = _rooms.Join("ben-1", code, "Ben").You!;

        var afterDrop = _rooms.Disconnected("ben-1")!;
        Assert.False(afterDrop.Players.Single(p => p.Name == "Ben").Connected);
        Assert.Null(_rooms.CodeOf("ben-1"));

        var back = _rooms.Rejoin("ben-2", code.ToLowerInvariant(), ben.Key);
        Assert.True(back.Ok, back.Error);
        Assert.Equal(ben, back.You);
        Assert.True(back.Room!.Players.Single(p => p.Name == "Ben").Connected);
        Assert.Null(back.Displaced);
        Assert.Equal(code, _rooms.CodeOf("ben-2"));
    }

    [Fact]
    public void Rejoin_FromSecondWindowDisplacesTheFirst()
    {
        var (code, _) = NewRoom();
        var ben = _rooms.Join("ben-1", code, "Ben").You!;

        var result = _rooms.Rejoin("ben-2", code, ben.Key);

        Assert.True(result.Ok);
        Assert.Equal("ben-1", result.Displaced);
        Assert.Equal(RoomReasons.Elsewhere, result.DisplacedReason);
        Assert.Null(_rooms.CodeOf("ben-1"));
        Assert.Null(_rooms.Disconnected("ben-1"));   // die alte Verbindung hat keinen Platz mehr
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein-base64!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA")]
    public void Rejoin_WithWrongKeyFails(string key)
    {
        var (code, _) = NewRoom();

        Assert.Equal(RoomErrors.UnknownSeat, _rooms.Rejoin("x", code, key).ErrorCode);
    }

    [Fact]
    public void Rejoin_UnknownRoom()
    {
        var (_, host) = NewRoom();

        Assert.Equal(RoomErrors.UnknownRoom, _rooms.Rejoin("x", "ZZZZ", host.Key).ErrorCode);
    }

    [Fact]
    public void Leave_FreesTheSeatAndHandsOverTheHostRole()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        _rooms.Join("cleo", code, "Cleo");
        _rooms.Disconnected("ben");

        var result = _rooms.Leave("host");

        Assert.True(result.Ok);
        var room = result.Room!;
        Assert.Equal(["Ben", "Cleo"], room.Players.Select(p => p.Name));
        Assert.Equal("Cleo", room.Players.Single(p => p.IsHost).Name);   // Ben ist getrennt, Cleo verbunden
        Assert.Null(_rooms.CodeOf("host"));
        Assert.True(_rooms.Join("anna-neu", code, "Anna").Ok);              // Name ist wieder frei
    }

    [Fact]
    public void Leave_LastPlayerEndsTheRoom()
    {
        var (code, _) = NewRoom();

        var result = _rooms.Leave("host");

        Assert.True(result.Ok);
        Assert.Null(result.Room);
        Assert.Equal(0, _rooms.Count);
        Assert.Null(_rooms.Preview(code));
    }

    [Fact]
    public void Kick_OnlyByHost()
    {
        var (code, _) = NewRoom();
        var ben = _rooms.Join("ben", code, "Ben").You!;
        var cleo = _rooms.Join("cleo", code, "Cleo").You!;

        Assert.Equal(RoomErrors.NotHost, _rooms.Kick("ben", cleo.PlayerId).ErrorCode);
        Assert.Equal(RoomErrors.UnknownPlayer, _rooms.Kick("host", "gibtsnicht").ErrorCode);
        Assert.Equal(RoomErrors.NotInRoom, _rooms.Kick("fremd", ben.PlayerId).ErrorCode);

        var result = _rooms.Kick("host", ben.PlayerId);

        Assert.True(result.Ok);
        Assert.Equal("ben", result.Displaced);
        Assert.Equal(RoomReasons.Kicked, result.DisplacedReason);
        Assert.Equal(["Anna", "Cleo"], result.Room!.Players.Select(p => p.Name));
        Assert.Equal(RoomErrors.UnknownSeat, _rooms.Rejoin("ben-2", code, ben.Key).ErrorCode);
    }

    [Fact]
    public void Kick_WorksOnDisconnectedPlayers()
    {
        var (code, _) = NewRoom();
        var ben = _rooms.Join("ben", code, "Ben").You!;
        _rooms.Disconnected("ben");

        var result = _rooms.Kick("host", ben.PlayerId);

        Assert.True(result.Ok);
        Assert.Null(result.Displaced);
        Assert.Single(result.Room!.Players);
    }

    [Fact]
    public void Sweep_HandsOverHostAfterTwoMinutesDisconnected()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        _rooms.Join("cleo", code, "Cleo");
        _rooms.Disconnected("ben");
        _rooms.Disconnected("host");

        _time.Now += TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1);
        Assert.Empty(_rooms.Sweep().Changed);

        _time.Now += TimeSpan.FromSeconds(1);
        var changed = Assert.Single(_rooms.Sweep().Changed);
        Assert.Equal("Cleo", changed.Players.Single(p => p.IsHost).Name);   // nächster verbundener nach Anna
        Assert.Empty(_rooms.Sweep().Changed);
    }

    [Fact]
    public void Sweep_KeepsHostWhenNobodyElseIsConnected()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        _rooms.Disconnected("ben");
        _rooms.Disconnected("host");

        _time.Now += TimeSpan.FromMinutes(5);

        Assert.Empty(_rooms.Sweep().Changed);
    }

    [Fact]
    public void Sweep_HostBackInTimeKeepsTheRole()
    {
        var (code, host) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        _rooms.Disconnected("host");
        _time.Now += TimeSpan.FromMinutes(1);
        _rooms.Rejoin("host-2", code, host.Key);

        _time.Now += TimeSpan.FromMinutes(5);

        Assert.Empty(_rooms.Sweep().Changed);
    }

    [Fact]
    public void Sweep_ClosesIdleRoomsAfterThirtyMinutes()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");
        _time.Now += TimeSpan.FromMinutes(29);
        Assert.Empty(_rooms.Sweep().Closed);

        _time.Now += TimeSpan.FromMinutes(1);
        var closed = Assert.Single(_rooms.Sweep().Closed);

        Assert.Equal(code, closed.Code);
        Assert.Equal(RoomReasons.Idle, closed.Reason);
        Assert.Equal(["host", "ben"], closed.Connections);
        Assert.Equal(0, _rooms.Count);
        Assert.Null(_rooms.CodeOf("ben"));
    }

    [Fact]
    public void Sweep_ActivityKeepsTheRoomAliveButNotLongerThanSixHours()
    {
        var (code, host) = NewRoom();
        for (var i = 0; i < 6 * 4 - 1; i++)
        {
            _time.Now += TimeSpan.FromMinutes(15);
            Assert.True(_rooms.Rejoin("host", code, host.Key).Ok);
            Assert.Empty(_rooms.Sweep().Closed);
        }

        _time.Now += TimeSpan.FromMinutes(15);
        var closed = Assert.Single(_rooms.Sweep().Closed);

        Assert.Equal(RoomReasons.Lifetime, closed.Reason);
    }

    [Fact]
    public void Preview_ShowsPlayerCount()
    {
        var (code, _) = NewRoom();
        _rooms.Join("ben", code, "Ben");

        var preview = _rooms.Preview(code.ToLowerInvariant())!;

        Assert.Equal(code, preview.Code);
        Assert.Equal(2, preview.Players);
        Assert.Equal(8, preview.MaxPlayers);
        Assert.Equal(["kino-serie"], preview.Editions);
        Assert.Null(_rooms.Preview("ZZZZ"));
    }

    [Fact]
    public void RoomCode_NormalizesAndRejectsConfusableCharacters()
    {
        Assert.Equal("AB23", RoomCode.Normalize(" ab23 "));
        Assert.Null(RoomCode.Normalize("AB2"));
        Assert.Null(RoomCode.Normalize("ABO2"));
        Assert.Null(RoomCode.Normalize("AB12"));
        Assert.All(Enumerable.Range(0, 200).Select(_ => RoomCode.Generate()), c => Assert.Equal(c, RoomCode.Normalize(c)));
    }

    [Fact]
    public void JoinAttemptLimiter_BlocksAfterTenUnknownCodesPerMinute()
    {
        var limiter = new JoinAttemptLimiter(_time, Options.Create(new RoomOptions()));
        var ip = IPAddress.Parse("10.0.0.7");

        for (var i = 0; i < 9; i++)
            limiter.UnknownCode(ip);
        Assert.Null(limiter.Blocked(ip));

        limiter.UnknownCode(ip);
        Assert.Equal(TimeSpan.FromMinutes(1), limiter.Blocked(ip));
        Assert.Null(limiter.Blocked(IPAddress.Parse("10.0.0.8")));

        _time.Now += TimeSpan.FromSeconds(59);
        Assert.Equal(TimeSpan.FromSeconds(1), limiter.Blocked(ip));
        _time.Now += TimeSpan.FromSeconds(1);
        Assert.Null(limiter.Blocked(ip));
    }

    // ---------- Spiel (10c) ----------

    private static IReadOnlyList<DeckCard> Deck(IReadOnlyList<string> editions)
    {
        Assert.Equal(Editions, editions);   // der Stapel entsteht aus den Editionen des Raums
        return GameTests.Deck(10);
    }

    private static (string Code, Seat Guest) RoomWithTwo(RoomManager rooms)
    {
        // Ohne Bonus-Frage: Nach dem Legen kommt gleich das Anzweifeln (die Frage testen die Bonus-Tests unten).
        var created = rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(Bonus: false));
        Assert.True(created.Ok, created.Error);
        var guest = rooms.Join("guest", created.Room!.Code, "Ben");
        Assert.True(guest.Ok, guest.Error);
        return (created.Room.Code, guest.You!);
    }

    [Fact]
    public void Start_OnlyHostWithTwoPlayersAndEnoughCards()
    {
        var (code, _) = NewRoom();
        Assert.Equal(RoomErrors.NotEnoughPlayers, _rooms.Start("host", Deck).ErrorCode);
        Assert.Equal(RoomErrors.NotInRoom, _rooms.Start("fremd", Deck).ErrorCode);

        Assert.True(_rooms.Join("guest", code, "Ben").Ok);
        Assert.Equal(RoomErrors.NotHost, _rooms.Start("guest", Deck).ErrorCode);
        Assert.Equal(RoomErrors.NotEnoughCards, _rooms.Start("host", _ => GameTests.Deck(2)).ErrorCode);

        var started = _rooms.Start("host", Deck);
        Assert.True(started.Ok, started.Error);
        var room = started.Room!;
        Assert.Equal(RoomStates.Playing, room.State);
        Assert.Equal(_time.Now.ToUnixTimeMilliseconds(), room.ServerTime);
        var game = room.Game!;
        Assert.Equal(room.Players.Select(p => p.Id).Order(), game.Order.Order());
        Assert.Equal(2, game.Timelines.Count);
        Assert.Equal(GamePhases.Guess, game.Phase);
        Assert.Null(game.Deadline);   // Frist erst ab Ton beim Spieler am Zug
        Assert.Equal(game.Turn, game.Draw!.PlayerId);
        Assert.Equal((_time.Now + new RoomOptions().PlayLead).ToUnixTimeMilliseconds(), game.Draw.StartsAt);

        Assert.Equal(RoomErrors.GameRunning, _rooms.Start("host", Deck).ErrorCode);
        Assert.Equal(RoomStates.Playing, _rooms.Preview(code)!.State);
    }

    [Fact]
    public void Lobby_HasNoGame()
    {
        var room = Create().Room!;
        Assert.Equal(RoomStates.Lobby, room.State);
        Assert.Null(room.Game);
    }

    [Fact]
    public void Running_NoNewPlayersButRejoinWorks()
    {
        var (code, guest) = RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);

        Assert.Equal(RoomErrors.GameRunning, _rooms.Join("cleo", code, "Cleo").ErrorCode);

        _rooms.Disconnected("guest");
        var back = _rooms.Rejoin("guest-neu", code, guest.Key);
        Assert.True(back.Ok, back.Error);
        Assert.NotNull(back.Room!.Game!.Draw);
    }

    [Fact]
    public void AdjustChips_OnlyHost_AnyPhase()
    {
        var (_, guest) = RoomWithTwo(_rooms);
        Assert.Equal(RoomErrors.NotPlaying, _rooms.AdjustChips("host", guest.PlayerId, 1).ErrorCode);
        _rooms.Start("host", Deck);

        Assert.Equal(RoomErrors.NotHost, _rooms.AdjustChips("guest", guest.PlayerId, 1).ErrorCode);
        Assert.Equal(RoomErrors.UnknownPlayer, _rooms.AdjustChips("host", null, 1).ErrorCode);
        var room = _rooms.AdjustChips("host", guest.PlayerId, 1).Room!;
        Assert.Equal(3, room.Game!.Timelines.Single(t => t.PlayerId == guest.PlayerId).Chips);
    }

    [Fact]
    public void Discard_OnlyHostSamePlayerNewCard()
    {
        RoomWithTwo(_rooms);
        Assert.Equal(RoomErrors.NotPlaying, _rooms.Discard("host").ErrorCode);
        var before = _rooms.Start("host", Deck).Room!.Game!.Draw!;

        Assert.Equal(RoomErrors.NotHost, _rooms.Discard("guest").ErrorCode);
        var after = _rooms.Discard("host").Room!.Game!.Draw!;

        Assert.Equal(before.PlayerId, after.PlayerId);
        Assert.Equal(before.Seq + 1, after.Seq);
        Assert.NotEqual(before.Card, after.Card);
    }

    [Fact]
    public void Discard_WhenDeckIsEmpty_EndsGame()
    {
        RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", _ => GameTests.Deck(3)).Ok);   // 2 Startkarten + 1 gezogene

        var last = _rooms.Discard("host");
        Assert.True(last.Ok);
        var game = last.Room!.Game!;
        Assert.Null(game.Draw);
        Assert.Equal(GamePhases.Over, game.Phase);
        Assert.Equal(GameEndReasons.DeckEmpty, game.Result!.Reason);
        Assert.Equal(2, game.Result.Winners.Count);   // Gleichstand: je eine Karte
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Discard("host").ErrorCode);
    }

    [Fact]
    public void AutoStart_OnlyIfRoomWantsItAndPlayerAtTurnCanAutoplay()
    {
        RoomWithTwo(_rooms);
        var both = _rooms.SetAutoplay("guest", true).Room!;
        Assert.True(both.AutoStart);   // Lobby: nur die Einstellung
        Assert.Null(_rooms.SetAutoplay("guest", true).Room);   // keine Änderung

        // Anna ist am Zug und kann Autoplay, Bens iPhone nicht: Der Song startet trotzdem von selbst (Ben hört mit).
        Assert.True(_rooms.SetAutoplay("host", true).Ok);
        Assert.True(_rooms.SetAutoplay("guest", false).Ok);
        var started = _rooms.Start("host", Deck).Room!;
        Assert.Equal("Anna", started.Players.Single(p => p.Id == started.Game!.Turn).Name);
        Assert.True(started.AutoStart);
        Assert.True(started.Game!.Playback!.Playing);

        // Neues Spiel, jetzt hat Annas iPhone noch nicht getippt: Der Song wartet auf ihr Play, nur sie darf starten.
        Assert.True(_rooms.End("host").Ok);
        Assert.True(_rooms.BackToLobby("host").Ok);
        Assert.True(_rooms.SetAutoplay("host", false).Ok);
        Assert.True(_rooms.SetAutoplay("guest", true).Ok);
        started = _rooms.Start("host", Deck).Room!;
        Assert.Equal("Anna", started.Players.Single(p => p.Id == started.Game!.Turn).Name);
        Assert.False(started.AutoStart);
        Assert.False(started.Game!.Playback!.Playing);
        Assert.Equal(RoomErrors.OnlyTurnPlays, _rooms.PlaySong("guest", 0).ErrorCode);
        Assert.True(_rooms.PlaySong("host", 0).Room!.Game!.Playback!.Playing);
        Assert.False(_rooms.PauseSong("host", 3_000).Room!.Game!.Playback!.Playing);
        Assert.Equal(RoomErrors.NotInRoom, _rooms.SetAutoplay("fremd", true).ErrorCode);
    }

    // ---------- Ton nur beim Spielleiter (SPEC 20.1) ----------

    private void RoomWithHostAudio()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(Bonus: false, HostAudio: true));
        Assert.True(created.Ok, created.Error);
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        Assert.True(_rooms.Join("cleo", created.Room.Code, "Cleo").Ok);
    }

    [Fact]
    public void HostAudio_OnlyHostDeviceCountsForAutoStartAndPreview()
    {
        RoomWithHostAudio();
        Assert.True(_rooms.SetFullSongs("host", true).Ok);
        var room = _rooms.SetAutoplay("host", true).Room!;
        Assert.True(room.Settings.HostAudio);
        Assert.False(room.PreviewOnly);   // Ben und Cleo haben nichts gemeldet, spielen aber auch nichts

        // Ben ist am Zug, sein Gerät kann kein Autoplay: Der Song startet trotzdem von selbst beim Spielleiter.
        Assert.True(_rooms.Start("host", Deck).Ok);
        var benTurn = _rooms.Skip("host").Room!;
        Assert.Equal("Ben", benTurn.Players.Single(p => p.Id == benTurn.Game!.Turn).Name);
        Assert.True(benTurn.AutoStart);
        Assert.True(benTurn.Game!.Playback!.Playing);

        Assert.True(_rooms.SetAutoplay("host", false).Room!.AutoStart is false);
        Assert.True(_rooms.SetFullSongs("host", false).Room!.PreviewOnly);
    }

    [Fact]
    public void HostAudio_TurnPlayerAndHostControl_HostSoundStartsDeadline()
    {
        RoomWithHostAudio();
        Assert.True(_rooms.Start("host", Deck).Ok);
        var draw = _rooms.Skip("host").Room!.Game!.Draw!;   // Ben ist am Zug, kein Autoplay beim Spielleiter
        _time.Now = DateTimeOffset.FromUnixTimeMilliseconds(draw.StartsAt) + TimeSpan.FromSeconds(5);

        // Play von Ben ist ein Auftrag: Der Song läuft erst nach dem Vorlauf (das Gerät des Spielleiters bereitet vor).
        var played = _rooms.PlaySong("guest", 0).Room!.Game!.Playback!;
        Assert.True(played.Playing);
        Assert.Equal((_time.Now + new RoomOptions().PlayLead).ToUnixTimeMilliseconds(), played.StartsAt);
        Assert.Equal(RoomErrors.OnlyTurnPlays, _rooms.PlaySong("cleo", 0).ErrorCode);

        // Der Spielleiter pausiert und startet ohne Vorlauf (er meldet erst mit eigenem Ton).
        Assert.False(_rooms.PauseSong("host", 4_000).Room!.Game!.Playback!.Playing);
        var hostPlay = _rooms.PlaySong("host", 4_000).Room!.Game!.Playback!;
        Assert.Equal((_time.Now - TimeSpan.FromSeconds(4)).ToUnixTimeMilliseconds(), hostPlay.StartsAt);

        // Zugfrist: Bens Gerät schweigt, es zählt der Ton beim Spielleiter.
        Assert.Null(_rooms.Heard("guest", draw.Seq).Room);
        var heard = _rooms.Heard("host", draw.Seq).Room!;
        Assert.Equal(90_000, heard.Game!.Deadline - _time.Now.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void HostAudio_MovesWithHost()
    {
        RoomWithHostAudio();
        Assert.True(_rooms.SetAutoplay("guest", true).Ok);
        Assert.False(_rooms.Start("host", Deck).Room!.AutoStart);   // Annas Gerät kann noch kein Autoplay

        // Anna verlässt den Raum: Ben leitet und spielt den Ton, sein Gerät kann Autoplay.
        var room = _rooms.Leave("host").Room!;
        Assert.Equal("Ben", room.Players.Single(p => p.IsHost).Name);
        Assert.True(room.AutoStart);
        var draw = room.Game!.Draw!;
        Assert.NotNull(_rooms.Heard("guest", draw.Seq).Room);
    }

    // ---------- Regeln in der Lobby ändern (SPEC 20.5) ----------

    [Fact]
    public void Update_OnlyHostOnlyInLobby_Validated()
    {
        RoomWithTwo(_rooms);
        var changed = new RoomSettings(Target: 7, TurnSeconds: 0, HostAudio: true);

        Assert.Equal(RoomErrors.NotHost, _rooms.Update("guest", Editions, changed).ErrorCode);
        Assert.Equal(RoomErrors.InvalidEditions, _rooms.Update("host", [], changed).ErrorCode);
        Assert.Equal(RoomErrors.InvalidSettings, _rooms.Update("host", Editions, new RoomSettings(Target: 99)).ErrorCode);
        Assert.Equal(RoomErrors.NotInRoom, _rooms.Update("fremd", Editions, changed).ErrorCode);

        var room = _rooms.Update("host", ["kino-serie", "kino-serie"], changed).Room!;
        Assert.Equal(changed, room.Settings);
        Assert.Equal(Editions, room.Editions);

        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.GameRunning, _rooms.Update("host", Editions, new RoomSettings()).ErrorCode);
        Assert.True(_rooms.End("host").Ok);
        Assert.True(_rooms.BackToLobby("host").Ok);
        Assert.True(_rooms.Update("host", Editions, new RoomSettings()).Ok);   // nach dem Spiel wieder
    }

    // ---------- Mehrere an einem Gerät (SPEC 20.2) ----------

    // ---------- Noch einmal hören und Ein Song je Werk (User-Wunsch 28.10.2026) ----------

    [Fact]
    public void SongEnded_CountsFromTurnDevice_OrHostWithHostAudio()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(Bonus: false, AutoPlay: false, Replay: false));
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        var draw = _rooms.Start("host", Deck).Room!.Game!.Draw!;   // Anna ist am Zug
        Assert.Null(_rooms.SongEnded("guest", draw.Seq).Room);    // Bens Gerät zählt nicht
        Assert.True(_rooms.SongEnded("host", draw.Seq).Room!.Game!.Playback!.Ended);
        Assert.Equal(RoomErrors.SongEnded, _rooms.PlaySong("host", 0).ErrorCode);
    }

    [Fact]
    public void SongEnded_HostAudio_HostDeviceEndsForTurnPlayer()
    {
        RoomWithHostAudio();
        Assert.True(_rooms.Start("host", Deck).Ok);
        var draw = _rooms.Skip("host").Room!.Game!.Draw!;   // Ben ist am Zug, Ton bei Anna
        Assert.Null(_rooms.SongEnded("guest", draw.Seq).Room);
        Assert.True(_rooms.SongEnded("host", draw.Seq).Room!.Game!.Playback!.Ended);
        Assert.Null(_rooms.PlaySong("guest", 0).Error);   // Standard: noch einmal hören erlaubt
    }

    [Fact]
    public void Start_OnePerWork_FiltersDeck()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(Bonus: false, OnePerWork: true));
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        // Zehn Karten eines Werks und zwei ohne: übrig bleiben drei, genug für zwei Spieler.
        IReadOnlyList<DeckCard> OneWork(IReadOnlyList<string> _) =>
            [.. GameTests.Deck(10).Select(c => c with { Work = "film-x-1999" }), .. GameTests.Deck(12).Skip(10)];
        var game = _rooms.Start("host", OneWork).Room!.Game!;
        Assert.Equal(0, game.CardsLeft);   // 3 Karten: 2 Startkarten + 1 gezogene
    }

    private RoomView LocalRoom(RoomSettings? settings = null)
    {
        var created = _rooms.CreateLocal("device", "10.0.0.1", ["Anna", "Ben", "Cleo"], Editions, settings ?? new RoomSettings(Bonus: false));
        Assert.True(created.Ok, created.Error);
        return created.Room!;
    }

    private string IdOf(RoomView room, string name) => room.Players.Single(p => p.Name == name).Id;

    [Fact]
    public void CreateLocal_SeatsAllNamesOnOneDevice_NobodyCanJoin()
    {
        var room = LocalRoom(new RoomSettings(HostAudio: true));

        Assert.Equal(RoomKinds.Local, room.Kind);
        Assert.Equal(["Anna", "Ben", "Cleo"], room.Players.Select(p => p.Name));
        Assert.Equal(IdOf(room, "Anna"), room.HostId);
        Assert.All(room.Players, p => Assert.True(p.Connected));
        Assert.False(room.Settings.HostAudio);   // der Ton kommt ohnehin nur aus diesem Gerät
        Assert.Equal(RoomErrors.LocalRoom, _rooms.Join("fremd", room.Code, "Dora").ErrorCode);
        Assert.Null(_rooms.Preview(room.Code));
        Assert.Equal(RoomKinds.Online, Create(connection: "online").Room!.Kind);
    }

    [Theory]
    [InlineData(new[] { "Anna" }, RoomErrors.NotEnoughPlayers)]
    [InlineData(new[] { "Anna", "anna" }, RoomErrors.NameTaken)]
    [InlineData(new[] { "Anna", " " }, RoomErrors.InvalidName)]
    public void CreateLocal_ChecksNames(string[] names, string error)
    {
        Assert.Equal(error, _rooms.CreateLocal("device", "10.0.0.1", names, Editions, new RoomSettings()).ErrorCode);
        Assert.Equal(0, _rooms.Count);
    }

    [Fact]
    public void Local_DeviceActsForPlayerAtTurn_OthersChallengeByName()
    {
        var room = LocalRoom();
        var started = _rooms.Start("device", Deck).Room!;
        Assert.Equal("Anna", started.Players.Single(p => p.Id == started.Game!.Turn).Name);

        // Anna legt, Ben zweifelt an, Cleo nicht: alle entschieden, aufgelöst.
        Assert.Equal(GamePhases.Challenge, _rooms.Place("device", 0).Room!.Game!.Phase);
        Assert.Equal(RoomErrors.OwnCard, _rooms.ChallengeFor("device", IdOf(room, "Anna"), 1).ErrorCode);
        Assert.Equal(RoomErrors.UnknownPlayer, _rooms.ChallengeFor("device", "fremd", 1).ErrorCode);
        Assert.True(_rooms.ChallengeFor("device", IdOf(room, "Ben"), 1).Ok);
        var resolved = _rooms.PassFor("device", IdOf(room, "Cleo")).Room!.Game!;
        Assert.Equal(GamePhases.Reveal, resolved.Phase);
        Assert.Single(resolved.Reveal!.Challenges);

        // Nächster Zug: Jetzt handelt das Gerät für Ben.
        var next = _rooms.Next("device").Room!.Game!;
        Assert.Equal(IdOf(room, "Ben"), next.Turn);
        Assert.Equal(GamePhases.Challenge, _rooms.Place("device", 1).Room!.Game!.Phase);
        Assert.True(_rooms.PassFor("device", IdOf(room, "Anna")).Ok);

        // Im Online-Raum gibt es das nicht.
        RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.NotLocal, _rooms.PassFor("host", "egal").ErrorCode);
    }

    [Fact]
    public void Local_SoundSettingsFromDevice_LeaveClosesRoom_HostStays()
    {
        LocalRoom();
        Assert.True(_rooms.SetFullSongs("device", true).Ok);
        var room = _rooms.SetAutoplay("device", true).Room!;
        Assert.False(room.PreviewOnly);   // Ben und Cleo melden nie etwas, sie haben kein eigenes Gerät
        Assert.True(_rooms.Start("device", Deck).Room!.AutoStart);

        _rooms.Disconnected("device");
        _time.Now += TimeSpan.FromMinutes(5);
        Assert.Empty(_rooms.Sweep().Changed);   // die Leitung wandert nicht an einen Platz ohne Gerät
        Assert.False(_rooms.Rejoin("device-neu", room.Code, null).Ok);   // ohne Schlüssel kein Platz
    }

    [Fact]
    public void Local_RejoinAndLeave()
    {
        var created = _rooms.CreateLocal("device", "10.0.0.1", ["Anna", "Ben"], Editions, new RoomSettings());
        Assert.True(_rooms.Start("device", Deck).Ok);
        Assert.All(_rooms.Disconnected("device")!.Players, p => Assert.False(p.Connected));   // getrennt ist das Gerät, also alle

        var back = _rooms.Rejoin("device-neu", created.Room!.Code, created.You!.Key);
        Assert.True(back.Ok, back.Error);
        Assert.Equal(2, back.Room!.Game!.Timelines.Count);
        Assert.All(back.Room.Players, p => Assert.True(p.Connected));

        Assert.True(_rooms.Leave("device-neu").Ok);
        Assert.Equal(0, _rooms.Count);   // das Gerät weglegen beendet die Runde für alle
    }

    [Fact]
    public void PreviewOnly_AsSoonAsOnePlayerHasNoFullSongs()
    {
        RoomWithTwo(_rooms);

        Assert.True(_rooms.SetFullSongs("host", true).Room!.PreviewOnly);   // Ben hat sich noch nicht gemeldet
        var both = _rooms.SetFullSongs("guest", true).Room!;
        Assert.False(both.PreviewOnly);
        Assert.All(both.Players, p => Assert.True(p.FullSongs));

        Assert.Null(_rooms.SetFullSongs("guest", true).Room);   // keine Änderung, nichts zu verteilen
        var benWithout = _rooms.SetFullSongs("guest", false).Room!;
        Assert.True(benWithout.PreviewOnly);
        Assert.Equal(RoomErrors.NotInRoom, _rooms.SetFullSongs("fremd", true).ErrorCode);
    }

    [Fact]
    public void PreviewOnly_AlwaysWhenTheRoomSaysSo()
    {
        var room = Create(settings: new RoomSettings(AlwaysPreview: true)).Room!;
        Assert.True(room.PreviewOnly);
        Assert.True(room.Settings.AlwaysPreview);

        // Auch wenn der einzige Spieler ganze Songs kann.
        Assert.True(_rooms.SetFullSongs("host", true).Room!.PreviewOnly);
    }

    [Fact]
    public void Kick_PlayerAtTurn_NextPlayerDraws()
    {
        // Fisher-Yates mit 0, 0: Anna, Ben, Cleo → Ben, Cleo, Anna. Ben ist am Zug.
        var rooms = new RoomManager(_time, Options.Create(new RoomOptions()), new ScriptedRandom(0, 0));
        var (code, guest) = RoomWithTwo(rooms);
        Assert.True(rooms.Join("cleo", code, "Cleo").Ok);
        var before = rooms.Start("host", Deck).Room!.Game!;
        Assert.Equal(guest.PlayerId, before.Turn);

        var after = rooms.Kick("host", guest.PlayerId).Room!.Game!;

        Assert.Equal(2, after.Order.Count);
        Assert.DoesNotContain(guest.PlayerId, after.Order);
        Assert.Equal(before.Order[1], after.Turn);
        Assert.Equal(after.Turn, after.Draw!.PlayerId);
        Assert.Equal(before.Draw!.Seq + 1, after.Draw.Seq);
    }

    // ---------- Legen, Auflösen, Ende (10d) ----------
    // ScriptedRandom ohne Vorgaben: Reihenfolge Anna, Ben; Anna hat Karte 10 (1970), Ben 9 (1969), Anna zieht 8 (1968).

    [Fact]
    public void Place_OnlyPlayerAtTurn_ThenNextByPlacingPlayerOrHost()
    {
        var (_, guest) = RoomWithTwo(_rooms);
        Assert.Equal(RoomErrors.NotPlaying, _rooms.Place("host", 0).ErrorCode);
        Assert.True(_rooms.Start("host", Deck).Ok);

        Assert.Equal(RoomErrors.NotYourTurn, _rooms.Place("guest", 0).ErrorCode);
        Assert.Equal(RoomErrors.InvalidGap, _rooms.Place("host", 5).ErrorCode);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Next("host").ErrorCode);

        Assert.Equal(GamePhases.Challenge, _rooms.Place("host", 0).Room!.Game!.Phase);
        var placed = _rooms.Pass("guest").Room!.Game!;   // alle haben entschieden → aufgelöst
        Assert.Equal(GamePhases.Reveal, placed.Phase);
        Assert.Equal((8, 1968, "Titel 8", RevealOutcomes.Correct), (placed.Reveal!.Card, placed.Reveal.Year, placed.Reveal.Title, placed.Reveal.Outcome));
        Assert.Equal([8, 10], placed.Timelines[0].Cards.Select(c => c.Number));

        // Ben ist als Nächster dran, aber „Nächster Zug“ tippt, wer gelegt hat (oder die Spielleitung).
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.Next("guest").ErrorCode);
        var next = _rooms.Next("host");
        Assert.True(next.Ok, next.Error);
        var game = next.Room!.Game!;
        Assert.Equal(guest.PlayerId, game.Turn);
        Assert.Equal(GamePhases.Guess, game.Phase);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.Place("host", 0).ErrorCode);

        // Nach Bens Zug darf Ben selbst weiter.
        Assert.True(_rooms.Place("guest", 1).Ok);
        Assert.True(_rooms.Pass("host").Ok);
        Assert.True(_rooms.Next("guest").Ok);
    }

    [Fact]
    public void Select_OnlyPlayerAtTurn_VisibleForAll()
    {
        RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);

        Assert.Equal(RoomErrors.NotYourTurn, _rooms.Select("guest", 0).ErrorCode);
        Assert.Equal(RoomErrors.InvalidGap, _rooms.Select("host", 2).ErrorCode);
        Assert.Equal(1, _rooms.Select("host", 1).Room!.Game!.Selection);
        Assert.Null(_rooms.Select("host", null).Room!.Game!.Selection);
    }

    [Fact]
    public void Next_OthersMayNotContinue_HostMay()
    {
        var rooms = new RoomManager(_time, Options.Create(new RoomOptions()), new ScriptedRandom());
        var (code, _) = RoomWithTwo(rooms);
        Assert.True(rooms.Join("cleo", code, "Cleo").Ok);
        Assert.True(rooms.Start("host", Deck).Ok);
        Assert.True(rooms.Place("host", 0).Ok);   // Anna am Zug, danach Ben
        Assert.True(rooms.ResolveChallenges("host").Ok);
        Assert.True(rooms.Next("host").Ok);
        Assert.True(rooms.Place("guest", 0).Ok);   // Ben hat gelegt
        Assert.True(rooms.ResolveChallenges("host").Ok);

        Assert.Equal(RoomErrors.NotYourTurn, rooms.Next("cleo").ErrorCode);
        Assert.True(rooms.Next("host").Ok);
    }

    [Fact]
    public void Skip_OnlyHostBeforePlacing()
    {
        var (_, guest) = RoomWithTwo(_rooms);
        var before = _rooms.Start("host", Deck).Room!.Game!;

        Assert.Equal(RoomErrors.NotHost, _rooms.Skip("guest").ErrorCode);
        var skipped = _rooms.Skip("host").Room!.Game!;

        Assert.Equal(guest.PlayerId, skipped.Turn);
        Assert.Equal(before.Draw!.Seq + 1, skipped.Draw!.Seq);
        Assert.Null(skipped.Reveal);

        Assert.True(_rooms.Place("guest", 0).Ok);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Skip("host").ErrorCode);
    }

    [Fact]
    public void End_ThenBackToLobby_AllowsNewPlayersAndNewGame()
    {
        var (code, _) = RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.BackToLobby("host").ErrorCode);

        Assert.Equal(RoomErrors.NotHost, _rooms.End("guest").ErrorCode);
        var ended = _rooms.End("host").Room!;
        Assert.Equal(RoomStates.Playing, ended.State);
        Assert.Equal(GamePhases.Over, ended.Game!.Phase);
        Assert.Equal(GameEndReasons.Host, ended.Game.Result!.Reason);
        Assert.Equal(RoomErrors.GameRunning, _rooms.Join("cleo", code, "Cleo").ErrorCode);

        Assert.Equal(RoomErrors.NotHost, _rooms.BackToLobby("guest").ErrorCode);
        var lobby = _rooms.BackToLobby("host").Room!;
        Assert.Equal(RoomStates.Lobby, lobby.State);
        Assert.Null(lobby.Game);

        Assert.True(_rooms.Join("cleo", code, "Cleo").Ok);
        Assert.Equal(3, _rooms.Start("host", Deck).Room!.Game!.Timelines.Count);
    }

    [Fact]
    public void Target_WinEndsGame()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(Target: 5, Bonus: false));
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        // Karten 1…20, Jahre steigen mit der Nummer, gezogen wird von hinten: Ganz vorn ist immer richtig.
        Assert.True(_rooms.Start("host", _ => GameTests.Deck(20)).Ok);

        RoomView room = null!;
        for (var turn = 0; turn < 7; turn++)
        {
            var anna = turn % 2 == 0;
            Assert.True(_rooms.Place(anna ? "host" : "guest", anna ? 0 : 1).Ok);
            room = _rooms.Pass(anna ? "guest" : "host").Room!;
            if (room.Game!.Phase == GamePhases.Over)
                break;
            Assert.True(_rooms.Next(anna ? "host" : "guest").Ok);
        }

        var game = room.Game!;
        Assert.Equal(GamePhases.Over, game.Phase);
        Assert.Equal(new[] { created.You!.PlayerId }, game.Result!.Winners);
        Assert.Equal(5, game.Timelines.Single(t => t.PlayerId == created.You.PlayerId).Cards.Count);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Next("host").ErrorCode);
    }

    [Fact]
    public void Sweep_ResolvesExpiredTurnDeadline()
    {
        RoomWithTwo(_rooms);
        var draw = _rooms.Start("host", Deck).Room!.Game!.Draw!;
        _time.Now = DateTimeOffset.FromUnixTimeMilliseconds(draw.StartsAt) + TimeSpan.FromSeconds(30);
        Assert.Empty(_rooms.Sweep().Changed);   // noch kein Ton, keine Frist

        Assert.Null(_rooms.Heard("guest", draw.Seq).Room);   // nicht am Zug: nichts zu verschicken
        var heard = _rooms.Heard("host", draw.Seq);
        Assert.Equal(90_000, heard.Room!.Game!.Deadline - _time.Now.ToUnixTimeMilliseconds());   // Standard 90 s
        Assert.True(_rooms.Heard("host", draw.Seq) is { Ok: true, Room: null });   // zweite Meldung ändert nichts

        _time.Now += TimeSpan.FromSeconds(89);
        Assert.Empty(_rooms.Sweep().Changed);

        _time.Now += TimeSpan.FromSeconds(1);
        var room = Assert.Single(_rooms.Sweep().Changed);
        Assert.Equal(GamePhases.Reveal, room.Game!.Phase);
        Assert.Equal(RevealOutcomes.Timeout, room.Game.Reveal!.Outcome);
        Assert.Single(room.Game.Timelines[0].Cards);
        Assert.Empty(_rooms.Sweep().Changed);   // nur einmal
    }

    [Fact]
    public void Sweep_NoDeadlineWhenTurnTimeIsOff()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(TurnSeconds: 0, Bonus: false));
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        Assert.Null(_rooms.Start("host", Deck).Room!.Game!.Deadline);

        _time.Now += TimeSpan.FromMinutes(20);
        Assert.Empty(_rooms.Sweep().Changed);
    }

    // ---------- Chips (10e) ----------
    // Standards: 2 Chips, Frist zum Anzweifeln 15 s. Anna am Zug, Lücke 0 richtig, Lücke 1 falsch.

    [Fact]
    public void ChallengeSeconds_OffOr10To30()
    {
        Assert.Null(new RoomSettings(ChallengeSeconds: 0).Validate());
        Assert.Null(new RoomSettings(ChallengeSeconds: 30).Validate());
        Assert.NotNull(new RoomSettings(ChallengeSeconds: 5).Validate());
        Assert.NotNull(new RoomSettings(ChallengeSeconds: 31).Validate());
    }

    [Fact]
    public void Challenge_OthersOnly_HostResolves_SweepEndsDeadline()
    {
        RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Challenge("guest", 0).ErrorCode);

        var placed = _rooms.Place("host", 1).Room!.Game!;
        Assert.Equal(15_000, placed.Deadline - _time.Now.ToUnixTimeMilliseconds());
        Assert.Equal(RoomErrors.OwnCard, _rooms.Challenge("host", 0).ErrorCode);
        Assert.Equal(RoomErrors.NotHost, _rooms.ResolveChallenges("guest").ErrorCode);

        _time.Now += TimeSpan.FromSeconds(14);
        Assert.Empty(_rooms.Sweep().Changed);
        _time.Now += TimeSpan.FromSeconds(1);
        var room = Assert.Single(_rooms.Sweep().Changed);
        Assert.Equal(GamePhases.Reveal, room.Game!.Phase);
        Assert.Null(room.Game.Reveal!.TakenBy);
    }

    [Fact]
    public void Challenge_RightChallengerTakesCard()
    {
        var (_, guest) = RoomWithTwo(_rooms);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.True(_rooms.Place("host", 1).Ok);

        var room = _rooms.Challenge("guest", 0).Room!;   // Ben war der einzige andere: sofort aufgelöst

        Assert.Equal(guest.PlayerId, room.Game!.Reveal!.TakenBy);
        Assert.Equal(1, room.Game.Timelines.Single(t => t.PlayerId == guest.PlayerId).Chips);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Challenge("guest", 0).ErrorCode);
    }

    [Fact]
    public void AnswerBonus_PlayerAtTurn_HostOnlyWithoutBonus()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings());
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        Assert.True(_rooms.Join("third", created.Room!.Code, "Cleo").Ok);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.AnswerBonus("host", false).ErrorCode);

        // Reihenfolge Anna (Spielleitung), Ben, Cleo.
        Assert.Equal(GamePhases.Bonus, _rooms.Place("host", 0).Room!.Game!.Phase);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.Pass("guest").ErrorCode);
        Assert.Equal(GamePhases.Challenge, _rooms.AnswerBonus("host", false).Room!.Game!.Phase);
        _rooms.ResolveChallenges("host");
        _rooms.Next("host");

        // Ben ist am Zug: Cleo darf nicht antworten, die Spielleitung nur „ohne Bonus weiter“.
        _rooms.Place("guest", 0);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.AnswerBonus("third", false).ErrorCode);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.AnswerBonus("host", true).ErrorCode);
        var skipped = _rooms.AnswerBonus("host", false).Room!.Game!;
        Assert.Equal((GamePhases.Challenge, (string?)null), (skipped.Phase, skipped.Bonus));
    }

    [Fact]
    public void EndAnnouncement_PlayerAtTurnOrHost()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings());
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        Assert.True(_rooms.Join("third", created.Room!.Code, "Cleo").Ok);
        Assert.True(_rooms.Start("host", Deck).Ok);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.EndAnnouncement("host").ErrorCode);

        // Reihenfolge Anna (Spielleitung), Ben, Cleo. Ben sagt an und beendet selbst, bei Cleo beendet Anna.
        _rooms.Place("host", 0);
        _rooms.AnswerBonus("host", false);
        _rooms.ResolveChallenges("host");
        _rooms.Next("host");

        _rooms.Place("guest", 0);
        Assert.Equal(BonusStates.Claimed, _rooms.AnswerBonus("guest", true).Room!.Game!.Bonus);
        Assert.Equal(RoomErrors.WrongPhase, _rooms.AnswerBonus("guest", true).ErrorCode);
        Assert.Equal(GamePhases.Announce, _rooms.ResolveChallenges("host").Room!.Game!.Phase);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.EndAnnouncement("third").ErrorCode);
        Assert.Equal(GamePhases.Reveal, _rooms.EndAnnouncement("guest").Room!.Game!.Phase);
        _rooms.Next("guest");

        _rooms.Place("third", 0);
        _rooms.AnswerBonus("third", true);
        _rooms.ResolveChallenges("host");
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.EndAnnouncement("guest").ErrorCode);
        Assert.True(_rooms.EndAnnouncement("host").Ok);   // Spielleitung darf auch
    }

    [Fact]
    public void ChipActions_OnlyPlayerAtTurn_BonusOnlyHostConfirms()
    {
        var created = _rooms.Create("host", "10.0.0.1", "Anna", Editions, new RoomSettings(StartChips: 4));
        Assert.True(_rooms.Join("guest", created.Room!.Code, "Ben").Ok);
        Assert.True(_rooms.Start("host", Deck).Ok);
        var annaId = created.You!.PlayerId;

        Assert.Equal(RoomErrors.NotYourTurn, _rooms.SkipSong("guest").ErrorCode);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.BuyCard("guest").ErrorCode);

        Assert.True(_rooms.SkipSong("host").Ok);
        Assert.Equal(GamePhases.Bonus, _rooms.BuyCard("host").Room!.Game!.Phase);
        Assert.Equal(GamePhases.Announce, _rooms.AnswerBonus("host", true).Room!.Game!.Phase);
        Assert.Equal(RoomErrors.NotYourTurn, _rooms.EndAnnouncement("guest").ErrorCode);
        var bought = _rooms.EndAnnouncement("host").Room!.Game!;
        Assert.Equal(RevealOutcomes.Bought, bought.Reveal!.Outcome);
        Assert.Equal(0, bought.Timelines.Single(t => t.PlayerId == annaId).Chips);

        Assert.Equal(RoomErrors.NotHost, _rooms.ConfirmBonus("guest", true).ErrorCode);
        var confirmed = _rooms.ConfirmBonus("host", true).Room!.Game!;
        Assert.Equal(1, confirmed.Timelines.Single(t => t.PlayerId == annaId).Chips);
    }
}
