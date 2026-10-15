using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>
/// Für ein ganzes Spiel über den Hub: eine Edition mit 20 spielbaren Karten (Jahr steigt mit der Nummer), Zeit zum
/// Vorstellen (Zugfrist) und Zufall ohne Vorgaben (Reihenfolge bleibt, gezogen wird von hinten).
/// </summary>
public sealed class RoomGameFactory : OhrenzeugeFactory
{
    public const string Edition = "zeitleiste";
    public static string TitleOf(int card) => $"Zeittitel {card}";
    public static string ArtistOf(int card) => $"Zeitband {card}";
    public static int YearOf(int card) => 1950 + 2 * card;

    internal ManualTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public RoomGameFactory()
    {
        var cards = string.Join(",", Enumerable.Range(1, 20).Select(n =>
            $$"""{ "card": {{n}}, "title": "{{TitleOf(n)}}", "artist": "{{ArtistOf(n)}}", "year": {{YearOf(n)}}, "appleId": "70{{n}}" }"""));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(DataPath)!, $"{Edition}.json"),
            $$"""{ "slug": "{{Edition}}", "code": "ZL", "name": "Zeitleiste", "color": "#336633", "cards": [ {{cards}} ] }""");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IGameRandom>(new ScriptedRandom());
        });
    }
}

public class RoomGameHubTests(RoomGameFactory factory) : IClassFixture<RoomGameFactory>
{
    private readonly List<JsonElement> _replies = [];

    /// <summary>Aufruf, der gelingen muss; die rohe Antwort kommt mit in den Spoiler-Test.</summary>
    private async Task<RoomView> Do(Device device, string method, params object?[] args)
    {
        var reply = await device.InvokeRaw(method, args);
        lock (_replies) _replies.Add(reply);
        Assert.True(reply.GetProperty("ok").GetBoolean(), reply.GetRawText());
        return reply.GetProperty("room").Deserialize<RoomView>(JsonSerializerOptions.Web)!;
    }

    /// <summary>Lücke in der eigenen Zeitleiste; der Test kennt das Jahr über die Kartennummer.</summary>
    private static int Gap(RoomView room, bool right)
    {
        var game = room.Game!;
        var year = RoomGameFactory.YearOf(game.Draw!.Card);
        var line = game.Timelines.Single(t => t.PlayerId == game.Turn).Cards;
        var correct = line.Count(c => c.Year < year);
        return right ? correct : correct == 0 ? line.Count : 0;
    }

    [Fact]
    public async Task WholeGameUntilWin_WithTimeoutAndSkip_RevealsSongOnlyAfterPlacing()
    {
        await using var anna = await Device.ConnectAsync(factory);
        await using var ben = await Device.ConnectAsync(factory);
        var settings = new { target = 5, turnSeconds = 60 };
        var created = await Do(anna, "CreateRoom", new { name = "Anna", editions = new[] { RoomGameFactory.Edition }, settings });
        var annaId = created.HostId;
        await Do(ben, "JoinRoom", created.Code, "Ben");

        // Reihenfolge Anna, Ben. Anna hat Karte 20, Ben 19, Anna zieht 18.
        var room = await Do(anna, "StartGame");
        Assert.Equal(annaId, room.Game!.Turn);
        Assert.Equal([20], room.Game.Timelines[0].Cards.Select(c => c.Number));
        Assert.Null(room.Game.Deadline);   // Frist erst ab Ton bei Anna
        Assert.Equal(RoomErrors.NotYourTurn, (await ben.Invoke("PlaceCard", 0)).ErrorCode);

        // Anna überlegt laut: Ben sieht die gewählte Lücke, bevor sie legt.
        await Do(anna, "SelectGap", 1);
        Assert.Equal(1, (await ben.NextUpdate(r => r.Game?.Selection is not null)).Game!.Selection);
        Assert.Equal(RoomErrors.NotYourTurn, (await ben.Invoke("SelectGap", 0)).ErrorCode);

        // Zug 1, Anna richtig. Ben sieht die Auflösung mit Jahr, Titel und Interpret.
        var seq = room.Game.Draw.Seq;
        await Do(anna, "PlaceCard", Gap(room, right: true));
        var reveal = (await ben.NextUpdate(r => r.Game?.Reveal?.Seq == seq)).Game!.Reveal!;
        Assert.Equal((18, RoomGameFactory.YearOf(18), RoomGameFactory.TitleOf(18), RoomGameFactory.ArtistOf(18), RevealOutcomes.Correct),
            (reveal.Card, reveal.Year, reveal.Title, reveal.Artist, reveal.Outcome));

        // Zug 2, Ben falsch: Die Karte ist weg. Weiter tippt, wer gelegt hat.
        Assert.Equal(RoomErrors.NotYourTurn, (await ben.Invoke("NextTurn")).ErrorCode);
        room = await Do(anna, "NextTurn");
        room = await Do(ben, "PlaceCard", Gap(room, right: false));
        Assert.Equal(RevealOutcomes.Wrong, room.Game!.Reveal!.Outcome);
        Assert.Single(room.Game.Timelines[1].Cards);

        // Zug 3, Anna legt nicht: Nach Ablauf der Frist löst der Server selbst auf.
        room = await Do(ben, "NextTurn");
        seq = room.Game!.Draw!.Seq;
        Assert.Null(room.Game.Deadline);
        room = await Do(anna, "SongHeard", seq);   // Annas Gerät hört den Song: die Frist startet
        Assert.Equal(60_000, room.Game!.Deadline - factory.Time.Now.ToUnixTimeMilliseconds());
        // Der Wert auf der Leitung ist auf Millisekunden gekürzt, die Frist selbst nicht: eine Sekunde drüber.
        factory.Time.Now = DateTimeOffset.FromUnixTimeMilliseconds(room.Game.Deadline!.Value) + TimeSpan.FromSeconds(1);
        var timedOut = (await ben.NextUpdate(r => r.Game?.Reveal?.Seq == seq)).Game!;
        Assert.Equal(RevealOutcomes.Timeout, timedOut.Reveal!.Outcome);
        Assert.Null(timedOut.Reveal.Gap);
        Assert.Equal(RoomErrors.WrongPhase, (await anna.Invoke("PlaceCard", 0)).ErrorCode);

        // Zug 4, Ben ist dran, die Spielleiterin überspringt ihn.
        room = await Do(anna, "NextTurn");
        Assert.Equal(RoomErrors.NotHost, (await ben.Invoke("SkipTurn")).ErrorCode);
        room = await Do(anna, "SkipTurn");
        Assert.Equal(annaId, room.Game!.Turn);
        Assert.Null(room.Game.Reveal);

        // Weiter, bis Anna 5 Karten hat: Anna legt immer richtig, Ben abwechselnd richtig und falsch.
        var benRight = true;
        while (true)
        {
            var annaTurn = room.Game!.Turn == annaId;
            var right = annaTurn || benRight;
            if (!annaTurn)
                benRight = !benRight;
            room = await Do(annaTurn ? anna : ben, "PlaceCard", Gap(room, right));
            if (room.Game!.Phase == GamePhases.Over)
                break;
            room = await Do(annaTurn ? anna : ben, "NextTurn");
        }

        var end = room.Game;
        Assert.Equal(GameEndReasons.Target, end.Result!.Reason);
        Assert.Equal([annaId], end.Result.Winners);
        Assert.Equal(5, end.Timelines.Single(t => t.PlayerId == annaId).Cards.Count);
        var years = end.Timelines.SelectMany(t => t.Cards.Select(c => c.Year).Zip(t.Cards.Skip(1).Select(c => c.Year)));
        Assert.All(years, pair => Assert.True(pair.First <= pair.Second));   // aufsteigend nach Jahr
        Assert.Equal(GamePhases.Over, (await ben.NextUpdate(r => r.Game?.Phase == GamePhases.Over)).Game!.Phase);

        // Zurück in die Lobby: nur die Spielleiterin.
        Assert.Equal(RoomErrors.NotHost, (await ben.Invoke("BackToLobby")).ErrorCode);
        room = await Do(anna, "BackToLobby");
        Assert.Equal(RoomStates.Lobby, room.State);
        Assert.Null((await ben.NextUpdate(r => r.State == RoomStates.Lobby)).Game);

        // Spoiler-Schutz über alle Nachrichten des Spiels.
        var messages = new List<JsonElement>();
        lock (_replies) messages.AddRange(_replies);
        lock (anna.Raw) messages.AddRange(anna.Raw);
        lock (ben.Raw) messages.AddRange(ben.Raw);
        Assert.Contains(messages, m => m.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.Object
            && g.GetProperty("phase").GetString() == GamePhases.Guess);
        foreach (var message in messages)
            Spoilers.AssertNone(message, RoomGameFactory.TitleOf, RoomGameFactory.ArtistOf);

        await Do(ben, "LeaveRoom");
        await Do(anna, "LeaveRoom");
    }
}
