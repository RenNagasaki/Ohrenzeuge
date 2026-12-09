using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Edition „musik“ aus <see cref="MusicFactory"/> mit festem Zufall. Spielbar im Raum mit Dateien: 1, 2, 6 (Datei),
/// 3, 4 (Apple; 3s Datei fehlt, 5 ist kaputt). Ohne Vorgaben: Anna bekommt 6, Ben 4, Anna zieht 3, nach dem Verwerfen 2.
/// </summary>
public sealed class RoomMusicFactory : MusicFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IGameRandom>(new ScriptedRandom()));
    }
}

/// <summary>Eigene Musikdateien im Raum (SPEC 18.1, 18.5–18.7, Schritt 11c) über echte SignalR-Verbindungen.</summary>
public class RoomMusicHubTests(RoomMusicFactory factory) : IClassFixture<RoomMusicFactory>
{
    private static string TitleOf(int card) => card switch
    {
        1 => "Eins", 2 => "Zwei", 3 => "Drei", 4 => "Vier", 5 => "Fünf", _ => "Sechs",
    };

    private async Task<string> MusicCookie()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/music/unlock", new { code = MusicFactory.Code });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var header = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("oz-music-access="));
        return header[..header.IndexOf(';')];
    }

    private static async Task<RoomView> Do(Device device, string method, params object?[] args)
    {
        var reply = await device.Invoke(method, args);
        Assert.True(reply.Ok, reply.Error);
        return reply.Room!;
    }

    [Fact]
    public async Task RoomWithoutMusicCode_PlaysOnlyApple()
    {
        await using var anna = await Device.ConnectAsync(factory);
        var room = await Do(anna, "CreateRoom", new CreateRoomRequest("Anna", ["musik"], null));

        Assert.False(room.Files);
        await using var ben = await Device.ConnectAsync(factory);
        await Do(ben, "JoinRoom", room.Code, "Ben");
        // Ohne Dateien bleiben nur die Apple-Karten 3 und 4: zu wenig für zwei Spieler.
        var start = await anna.Invoke("StartGame");
        Assert.Equal(RoomErrors.NotEnoughCards, start.ErrorCode);
        await anna.Invoke("LeaveRoom");
        await ben.Invoke("LeaveRoom");
    }

    [Fact]
    public async Task RoomWithMusicCode_StreamsFilesByTokenOnly()
    {
        await using var anna = await Device.ConnectAsync(factory, await MusicCookie());
        await using var ben = await Device.ConnectAsync(factory);   // Mitspieler brauchen keinen Code
        var room = await Do(anna, "CreateRoom", new CreateRoomRequest("Anna", ["musik"], null));
        Assert.True(room.Files);
        await Do(ben, "JoinRoom", room.Code, "Ben");

        // Erste Ziehung: Karte 3, Datei fehlt → Apple.
        var game = (await Do(anna, "StartGame")).Game!;
        Assert.Equal((3, "333", (string?)null), (game.Draw!.Card, game.Draw.AppleId, game.Draw.Audio));

        // Verwerfen: Karte 2 mit Datei, ohne Apple-ID und ohne Dateinamen in der Ziehung.
        game = (await Do(anna, "DiscardCard")).Game!;
        var draw = game.Draw!;
        Assert.Equal(2, draw.Card);
        Assert.Null(draw.AppleId);
        Assert.Matches("^api/rooms/audio/[A-Za-z0-9_-]{22}$", draw.Audio);
        Assert.Null(draw.Clip);

        var stranger = factory.CreateClient();   // ohne Cookie, wie ein Mitspieler-Gerät
        var audio = await stranger.GetAsync("/" + draw.Audio);
        Assert.Equal(HttpStatusCode.OK, audio.StatusCode);
        Assert.Equal("audio/mpeg", audio.Content.Headers.ContentType!.MediaType);
        Assert.Null(audio.Content.Headers.ContentDisposition);
        Assert.Equal((byte)0xFF, (await audio.Content.ReadAsByteArrayAsync())[0]);   // MPEG-Frame, kein Tag davor

        var range = new HttpRequestMessage(HttpMethod.Get, "/" + draw.Audio) { Headers = { Range = new RangeHeaderValue(0, 99) } };
        var partial = await stranger.SendAsync(range);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal(100, (await partial.Content.ReadAsByteArrayAsync()).Length);

        // Cover erst nach dem Auflösen.
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/" + draw.Audio + "/cover")).StatusCode);

        await Do(anna, "PlaceCard", 0);
        await Do(anna, "AnswerBonus", false);
        var reveal = (await Do(ben, "PassChallenge")).Game!.Reveal!;
        Assert.True(reveal.File);
        Assert.Equal(("Zwei", draw.Audio + "/cover"), (reveal.Title, reveal.Cover));
        Assert.Null(reveal.Album);   // Karte 2 hat keine Tags
        var cover = await stranger.GetAsync("/" + reveal.Cover);
        Assert.Equal(HttpStatusCode.OK, cover.StatusCode);
        Assert.Equal("image/jpeg", cover.Content.Headers.ContentType!.MediaType);

        // Nächster Zug: Die alte Adresse gilt nicht mehr.
        await Do(anna, "NextTurn");
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/" + draw.Audio)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync("/" + draw.Audio + "/cover")).StatusCode);

        foreach (var message in anna.Raw.Concat(ben.Raw))
            Spoilers.AssertNone(message, TitleOf, n => $"Interpret {n}");   // alle heißen „Band“: nur die Titel taugen
        await anna.Invoke("LeaveRoom");
        await ben.Invoke("LeaveRoom");
    }

    [Fact]
    public async Task UnknownToken_IsNotFound()
    {
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/rooms/audio/AAAAAAAAAAAAAAAAAAAAAA")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/rooms/audio/AAAAAAAAAAAAAAAAAAAAAA/cover")).StatusCode);
    }
}
