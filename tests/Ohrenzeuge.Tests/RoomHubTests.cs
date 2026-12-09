using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Zusätzlich eine Edition ohne jede Apple-ID (Raum damit lässt sich nicht eröffnen) und eine mit sechs spielbaren
/// Karten, deren Titel, Interpreten und Jahre sich in den Nachrichten leicht wiederfinden lassen.
/// </summary>
public sealed class RoomFactory : OhrenzeugeFactory
{
    public static string TitleOf(int card) => $"Geheimtitel {card}";
    public static string ArtistOf(int card) => $"Geheimband {card}";

    public RoomFactory()
    {
        var cards = string.Join(",", Enumerable.Range(1, 6).Select(n =>
            $$"""{ "card": {{n}}, "title": "{{TitleOf(n)}}", "artist": "{{ArtistOf(n)}}", "year": {{1970 + n}}, "appleId": "50{{n}}" }"""));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(DataPath)!, "mit-songs.json"),
            $$"""{ "slug": "mit-songs", "code": "MS", "name": "Mit Songs", "color": "#993366", "cards": [ {{cards}} ] }""");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(DataPath)!, "ohne-songs.json"), """
            { "slug": "ohne-songs", "code": "OS", "name": "Ohne Songs", "color": "#336699",
              "cards": [ { "card": 1, "title": "Song", "artist": "Band", "year": 1990 } ] }
            """);
    }
}

/// <summary>Ein Gerät: echte SignalR-Verbindung über WebSockets gegen den Testserver, Ereignisse in Warteschlangen.</summary>
internal sealed class Device : IAsyncDisposable
{
    public HubConnection Connection { get; }
    public Channel<RoomView> Updates { get; } = Channel.CreateUnbounded<RoomView>();

    /// <summary>Jede Nachricht <see cref="RoomHub.RoomUpdated"/> so, wie sie über die Leitung kam (Spoiler-Test).</summary>
    public List<JsonElement> Raw { get; } = [];
    public Channel<string> Removed { get; } = Channel.CreateUnbounded<string>();

    private Device(HubConnection connection)
    {
        Connection = connection;
        connection.On<JsonElement>(RoomHub.RoomUpdated, json =>
        {
            lock (Raw) Raw.Add(json.Clone());
            Updates.Writer.TryWrite(json.Deserialize<RoomView>(JsonSerializerOptions.Web)!);
        });
        connection.On<string>(RoomHub.Removed, reason => Removed.Writer.TryWrite(reason));
    }

    /// <param name="cookie">Optional ein Cookie für den WebSocket-Aufbau (Musik-Code, SPEC 18.1).</param>
    public static async Task<Device> ConnectAsync(OhrenzeugeFactory factory, string? cookie = null)
    {
        var server = factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, RoomHub.Path.TrimStart('/')), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.WebSocketFactory = async (context, ct) =>
                {
                    var client = server.CreateWebSocketClient();
                    if (cookie is not null)
                        client.ConfigureRequest = request => request.Headers.Cookie = cookie;
                    return await client.ConnectAsync(context.Uri, ct);
                };
            })
            .Build();
        var device = new Device(connection);
        await connection.StartAsync();
        return device;
    }

    public Task<HubReply> Invoke(string method, params object?[] args) =>
        Connection.InvokeCoreAsync<HubReply>(method, args);

    public Task<JsonElement> InvokeRaw(string method, params object?[] args) =>
        Connection.InvokeCoreAsync<JsonElement>(method, args);

    /// <summary>Wartet auf den nächsten Stand, der die Bedingung erfüllt (ältere werden übersprungen).</summary>
    public async Task<RoomView> NextUpdate(Func<RoomView, bool> match)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (true)
        {
            var room = await Updates.Reader.ReadAsync(timeout.Token);
            if (match(room))
                return room;
        }
    }

    public async Task<string> NextRemoved()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await Removed.Reader.ReadAsync(timeout.Token);
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}

public class RoomHubTests(RoomFactory factory) : IClassFixture<RoomFactory>
{
    private static object Request(string name, params string[] editions) =>
        new { name, editions, settings = new { target = 8, autoPlay = false } };

    [Fact]
    public async Task CreateJoinKickAndRejoin_OverRealSignalR()
    {
        await using var anna = await Device.ConnectAsync(factory);
        await using var ben = await Device.ConnectAsync(factory);
        await using var cleo = await Device.ConnectAsync(factory);

        var created = await anna.Invoke("CreateRoom", Request("Anna", "test-edition", "kino-serie"));
        Assert.True(created.Ok, created.Error);
        var code = created.Room!.Code;
        Assert.Equal(["test-edition", "kino-serie"], created.Room.Editions);
        Assert.Equal(new RoomSettings(Target: 8, AutoPlay: false), created.Room.Settings);   // Rest Standard

        var joined = await ben.Invoke("JoinRoom", code.ToLowerInvariant(), "Ben");
        Assert.True(joined.Ok, joined.Error);
        var seen = await anna.NextUpdate(r => r.Players.Count == 2);
        Assert.Equal(["Anna", "Ben"], seen.Players.Select(p => p.Name));

        Assert.Equal(RoomErrors.NameTaken, (await cleo.Invoke("JoinRoom", code, "ben")).ErrorCode);
        var cleoSeat = (await cleo.Invoke("JoinRoom", code, "Cleo")).You!;

        // Nicht-Spielleiter darf nicht entfernen; der Spielleiter schon, und das Gerät erfährt es.
        Assert.Equal(RoomErrors.NotHost, (await ben.Invoke("KickPlayer", cleoSeat.PlayerId)).ErrorCode);
        Assert.True((await anna.Invoke("KickPlayer", cleoSeat.PlayerId)).Ok);
        Assert.Equal(RoomReasons.Kicked, await cleo.NextRemoved());
        await ben.NextUpdate(r => r.Players.Count == 2 && r.Players.All(p => p.Name != "Cleo"));

        // Ben verliert die Verbindung (Neuladen) und kommt mit seinem Schlüssel zurück.
        var benSeat = joined.You!;
        await ben.Connection.StopAsync();
        await anna.NextUpdate(r => r.Players.Any(p => p.Name == "Ben" && !p.Connected));

        await using var benAgain = await Device.ConnectAsync(factory);
        var back = await benAgain.Invoke("Rejoin", code, benSeat.Key);
        Assert.True(back.Ok, back.Error);
        Assert.Equal(benSeat, back.You);
        await anna.NextUpdate(r => r.Players.Any(p => p.Name == "Ben" && p.Connected));

        // Zweites Fenster mit demselben Schlüssel übernimmt den Platz.
        await using var benThird = await Device.ConnectAsync(factory);
        Assert.True((await benThird.Invoke("Rejoin", code, benSeat.Key)).Ok);
        Assert.Equal(RoomReasons.Elsewhere, await benAgain.NextRemoved());

        // Spielleiter geht: Ben übernimmt sofort.
        Assert.True((await anna.Invoke("LeaveRoom")).Ok);
        var afterLeave = await benThird.NextUpdate(r => r.Players.Count == 1);
        Assert.True(afterLeave.Players.Single().IsHost);
        Assert.True((await benThird.Invoke("LeaveRoom")).Ok);
    }

    [Fact]
    public async Task CreateLocalGame_StartsAtOnce_NobodyJoins_ChallengeByName()
    {
        await using var device = await Device.ConnectAsync(factory);
        await using var stranger = await Device.ConnectAsync(factory);

        // Zu wenige spielbare Karten (test-edition hat eine): Der Raum ist danach wieder weg.
        var tooFew = await device.Invoke("CreateLocalGame", new { names = new[] { "Anna", "Ben" }, editions = new[] { "test-edition" } });
        Assert.Equal(RoomErrors.NotEnoughCards, tooFew.ErrorCode);

        var created = await device.Invoke("CreateLocalGame",
            new { names = new[] { "Anna", "Ben" }, editions = new[] { "mit-songs" }, settings = new { bonus = false } });
        Assert.True(created.Ok, created.Error);
        var room = created.Room!;
        Assert.Equal(RoomKinds.Local, room.Kind);
        Assert.Equal(RoomStates.Playing, room.State);
        Assert.NotNull(created.You);
        Assert.Equal(RoomErrors.LocalRoom, (await stranger.Invoke("JoinRoom", room.Code, "Cleo")).ErrorCode);

        var other = room.Players.Single(p => p.Id != room.Game!.Turn).Id;
        Assert.True((await device.Invoke("PlaceCard", 0)).Ok);
        Assert.True((await device.Invoke("PassChallengeFor", other)).Ok);
        Assert.Equal(GamePhases.Reveal, (await device.NextUpdate(r => r.Game?.Phase == GamePhases.Reveal)).Game!.Phase);

        Assert.True((await device.Invoke("LeaveRoom")).Ok);
        Assert.Equal(RoomErrors.UnknownRoom, (await stranger.Invoke("JoinRoom", room.Code, "Cleo")).ErrorCode);
    }

    [Fact]
    public async Task CreateRoom_ValidatesEditions()
    {
        await using var anna = await Device.ConnectAsync(factory);

        var unknown = await anna.Invoke("CreateRoom", Request("Anna", "gibt-es-nicht"));
        var empty = await anna.Invoke("CreateRoom", Request("Anna"));
        var noSongs = await anna.Invoke("CreateRoom", Request("Anna", "ohne-songs"));

        Assert.Equal(RoomErrors.InvalidEditions, unknown.ErrorCode);
        Assert.Equal(RoomErrors.InvalidEditions, empty.ErrorCode);
        Assert.Equal(RoomErrors.InvalidEditions, noSongs.ErrorCode);
        Assert.Contains("Karten vorbereiten", noSongs.Error);
    }

    [Fact]
    public async Task Preview_AndQrCode()
    {
        await using var anna = await Device.ConnectAsync(factory);
        var code = (await anna.Invoke("CreateRoom", Request("Anna", "test-edition"))).Room!.Code;
        var client = factory.CreateClient();

        var preview = await client.GetFromJsonAsync<JsonElement>($"/api/rooms/{code.ToLowerInvariant()}");
        Assert.Equal(code, preview.GetProperty("code").GetString());
        Assert.Equal(1, preview.GetProperty("players").GetInt32());

        var qr = await client.GetAsync($"/api/rooms/{code}/qr.svg");
        Assert.Equal(HttpStatusCode.OK, qr.StatusCode);
        Assert.Equal("image/svg+xml", qr.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("<svg", await qr.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/rooms/I0/qr.svg")).StatusCode);

        // Beitrittslink liefert die App.
        var page = await client.GetAsync($"/r/{code}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("<base href=\"/\">", await page.Content.ReadAsStringAsync());
        Assert.True((await anna.Invoke("LeaveRoom")).Ok);
    }

    [Fact]
    public async Task StartAndDiscard_SendNoSongDataBeforeReveal()
    {
        await using var anna = await Device.ConnectAsync(factory);
        await using var ben = await Device.ConnectAsync(factory);
        await using var cleo = await Device.ConnectAsync(factory);

        var code = (await anna.Invoke("CreateRoom", Request("Anna", "mit-songs"))).Room!.Code;
        Assert.Equal(RoomErrors.NotEnoughPlayers, (await anna.Invoke("StartGame")).ErrorCode);
        var benSeat = (await ben.Invoke("JoinRoom", code, "Ben")).You!;
        Assert.Equal(RoomErrors.NotHost, (await ben.Invoke("StartGame")).ErrorCode);

        // Ganze Songs nur, wenn alle angemeldet sind (SPEC 17.2).
        Assert.True((await anna.Invoke("SetFullSongs", true)).Room!.PreviewOnly);
        Assert.False((await ben.Invoke("SetFullSongs", true)).Room!.PreviewOnly);
        Assert.True((await anna.NextUpdate(r => !r.PreviewOnly)).Players.All(p => p.FullSongs));

        var startReply = await anna.InvokeRaw("StartGame");
        Assert.True(startReply.GetProperty("ok").GetBoolean());
        var started = await ben.NextUpdate(r => r.State == RoomStates.Playing);
        var draw = started.Game!.Draw!;
        Assert.Equal(2, started.Game.Timelines.Count);
        Assert.Equal("mit-songs", draw.Edition);
        Assert.Equal($"50{draw.Card}", draw.AppleId);
        Assert.InRange(draw.StartsAt - started.ServerTime, 1000, 5000);   // Vorlauf zum Vorbereiten

        // Kein Beitritt mehr, Wiederbeitritt schon.
        Assert.Equal(RoomErrors.GameRunning, (await cleo.Invoke("JoinRoom", code, "Cleo")).ErrorCode);
        await ben.Connection.StopAsync();
        await using var benAgain = await Device.ConnectAsync(factory);
        var back = await benAgain.InvokeRaw("Rejoin", code, benSeat.Key);
        Assert.Equal(draw.Seq, back.GetProperty("room").GetProperty("game").GetProperty("draw").GetProperty("seq").GetInt32());

        // Verwerfen: nur der Spielleiter, derselbe Spieler, neue Karte.
        Assert.Equal(RoomErrors.NotHost, (await benAgain.Invoke("DiscardCard")).ErrorCode);
        var discardReply = await anna.InvokeRaw("DiscardCard");
        var next = (await benAgain.NextUpdate(r => r.Game?.Draw?.Seq == draw.Seq + 1)).Game!.Draw!;
        Assert.Equal(draw.PlayerId, next.PlayerId);
        Assert.NotEqual(draw.Card, next.Card);

        // Spoiler-Schutz (SPEC 17.5): In keiner Nachricht stehen Titel, Interpret oder Jahr der gezogenen Karten.
        // Jahr, Titel und Interpret gibt es nur in den Zeitleisten (aufgedeckte Startkarten).
        var messages = new List<JsonElement> { startReply, back, discardReply };
        lock (anna.Raw) messages.AddRange(anna.Raw);
        lock (benAgain.Raw) messages.AddRange(benAgain.Raw);
        Assert.Contains(messages, m => m.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.Object);
        foreach (var message in messages)
        {
            Spoilers.AssertNone(message, RoomFactory.TitleOf, RoomFactory.ArtistOf);
            foreach (var card in new[] { draw.Card, next.Card })
                Assert.DoesNotContain(RoomFactory.TitleOf(card), message.GetRawText());
        }

        Assert.True((await benAgain.Invoke("LeaveRoom")).Ok);
        Assert.True((await anna.Invoke("LeaveRoom")).Ok);
    }
}

/// <summary>
/// Spoiler-Schutz (SPEC 17.5) für eine Nachricht (Stand oder Hub-Antwort): Jahr, Titel und Interpret stehen nur in den
/// Zeitleisten und in der Auflösung. Solange die gezogene Karte nicht aufgelöst ist, steht von ihr gar nichts darin,
/// und die Ziehung hat nur die Felder zum Abspielen.
/// </summary>
internal static class Spoilers
{
    public static void AssertNone(JsonElement message, Func<int, string> titleOf, Func<int, string> artistOf)
    {
        SongDataOnlyRevealed(message, revealed: false);
        var room = message.TryGetProperty("room", out var inner) ? inner : message;
        if (room.ValueKind != JsonValueKind.Object || !room.TryGetProperty("game", out var game) || game.ValueKind != JsonValueKind.Object)
            return;
        if (game.GetProperty("draw") is not { ValueKind: JsonValueKind.Object } draw)
            return;
        Assert.Equal(["seq", "playerId", "edition", "card", "appleId", "startsAt", "audio", "clip"], draw.EnumerateObject().Select(p => p.Name));
        // Datei-Adresse nur mit Zufallstoken (kein Dateiname), Stück nur als Zahlen (SPEC 18.6).
        if (draw.GetProperty("audio") is { ValueKind: JsonValueKind.String } audio)
            Assert.Matches("^api/rooms/audio/[A-Za-z0-9_-]{22}$", audio.GetString());
        if (draw.GetProperty("clip") is { ValueKind: JsonValueKind.Object } clip)
            Assert.Equal(["startMs", "endMs"], clip.EnumerateObject().Select(p => p.Name));
        var revealed = game.GetProperty("reveal") is { ValueKind: JsonValueKind.Object } reveal
            && reveal.GetProperty("seq").GetInt32() == draw.GetProperty("seq").GetInt32();
        if (revealed)
            return;
        var card = draw.GetProperty("card").GetInt32();
        var text = message.GetRawText();
        Assert.DoesNotContain(JsonSerializer.Serialize(titleOf(card)), text);
        Assert.DoesNotContain(JsonSerializer.Serialize(artistOf(card)), text);
    }

    private static void SongDataOnlyRevealed(JsonElement element, bool revealed)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    Assert.False(!revealed && property.Name is "year" or "title" or "artist",
                        $"„{property.Name}“ außerhalb von Zeitleiste und Auflösung: {element.GetRawText()}");
                    SongDataOnlyRevealed(property.Value, revealed || property.Name is "timelines" or "reveal");
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    SongDataOnlyRevealed(item, revealed);
                break;
        }
    }
}

// Eigene Fixture: Die Bremse zählt je IP, und im Testserver haben alle dieselbe (keine).
public class RoomRateLimitTests(OhrenzeugeFactory factory) : IClassFixture<OhrenzeugeFactory>
{
    [Fact]
    public async Task UnknownCodes_AreLimitedForHubAndHttp()
    {
        await using var device = await Device.ConnectAsync(factory);
        var client = factory.CreateClient();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/rooms/ZZZZ")).StatusCode);
        for (var i = 0; i < 4; i++)
            Assert.Equal(RoomErrors.UnknownRoom, (await device.Invoke("JoinRoom", "ZZZZ", "Anna")).ErrorCode);
        Assert.Equal(RoomErrors.UnknownRoom, (await device.Invoke("Rejoin", "YYYY", "x")).ErrorCode);

        var limited = await device.Invoke("JoinRoom", "ZZZZ", "Anna");
        Assert.Equal(RoomErrors.RateLimited, limited.ErrorCode);
        Assert.InRange(limited.RetryAfter!.Value, 1, 60);

        var http = await client.GetAsync("/api/rooms/ZZZZ");
        Assert.Equal(HttpStatusCode.TooManyRequests, http.StatusCode);
        Assert.NotNull(http.Headers.RetryAfter);
    }
}
