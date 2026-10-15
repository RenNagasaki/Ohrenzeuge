using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>Zusätzlich eine Edition ohne jede Apple-ID (Raum damit lässt sich nicht eröffnen).</summary>
public sealed class RoomFactory : OhrenzeugeFactory
{
    public RoomFactory()
    {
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
    public Channel<string> Removed { get; } = Channel.CreateUnbounded<string>();

    private Device(HubConnection connection)
    {
        Connection = connection;
        connection.On<RoomView>(RoomHub.RoomUpdated, room => Updates.Writer.TryWrite(room));
        connection.On<string>(RoomHub.Removed, reason => Removed.Writer.TryWrite(reason));
    }

    public static async Task<Device> ConnectAsync(OhrenzeugeFactory factory)
    {
        var server = factory.Server;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, RoomHub.Path.TrimStart('/')), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.WebSocketFactory = async (context, ct) => await server.CreateWebSocketClient().ConnectAsync(context.Uri, ct);
            })
            .Build();
        var device = new Device(connection);
        await connection.StartAsync();
        return device;
    }

    public Task<HubReply> Invoke(string method, params object?[] args) =>
        Connection.InvokeCoreAsync<HubReply>(method, args);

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
