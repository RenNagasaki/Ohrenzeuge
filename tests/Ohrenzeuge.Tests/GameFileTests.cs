using Ohrenzeuge.Web.Audio;
using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>Musikdateien im Stapel, nur lesend; Pfade sind erfunden, gelesen wird nichts.</summary>
internal sealed class FakeAudioLibrary(Dictionary<(string, int), AudioTrack> tracks) : IAudioLibrary
{
    public Task Ready => Task.CompletedTask;
    public string? Root => "/audio";
    public AudioTrack? Find(string slug, int card) => tracks.GetValueOrDefault((slug, card));
    public int CountFiles(Edition edition) => edition.Cards.Count(c => tracks.ContainsKey((edition.Slug, c.Number)));

    public static AudioTrack Track(string path, int durationMs = 200_000, string? album = null, int? year = null) =>
        new(path, 0, 1000, durationMs, album, year, false, null);
}

internal sealed class FakeCovers(params (string, int)[] cards) : ICoverStore
{
    public CoverFile? Find(string slug, int card) => cards.Contains((slug, card)) ? new CoverFile("/c.jpg", "image/jpeg") : null;
    public Task<CoverExtractResult> ExtractAsync(Edition edition, CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>Eigene Musikdateien im Online-Spiel (SPEC 18.2, 18.6, 18.7, Schritt 11c).</summary>
public class GameFileTests
{
    private static readonly TimeSpan Lead = TimeSpan.FromSeconds(2);
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 17, 12, 0, 0, TimeSpan.Zero));

    private static DeckCard FileCard(int n, int durationMs = 200_000, string? appleId = null) =>
        new("ed", n, appleId, 1960 + n, $"Titel {n}", $"Band {n}", new DeckFile(durationMs, $"Album {n}", 1950 + n, n % 2 == 0));

    // Ohne Vorgaben zieht das Spiel immer die letzte Karte: A bekommt die letzte als Startkarte, B die vorletzte,
    // A zieht die drittletzte.
    private Game Start(IReadOnlyList<DeckCard> deck, bool clips = false, Func<string, bool>? autoStart = null, IGameRandom? random = null) =>
        Game.Start(["A", "B"], deck, _time, random ?? new ScriptedRandom(),
            new GameRules(10, TimeSpan.Zero, Lead, Bonus: false, FileClips: clips), autoStart);

    [Theory]
    [InlineData(200_000, 0, 5_000, 35_000)]          // frühester Start: nie die ersten 5 s
    [InlineData(200_000, 160_000, 165_000, 195_000)] // spätester Start: endet 5 s vor Schluss
    [InlineData(40_000, 0, 5_000, 35_000)]           // genau 40 s: nur ein möglicher Start
    public void Clip_StaysAwayFromFades(int durationMs, int random, long start, long end) =>
        Assert.Equal(new ClipView(start, end), GameRules.Clip(durationMs, new ScriptedRandom(random)));

    [Fact]
    public void Clip_ShortSongs()
    {
        Assert.Equal(new ClipView(5_000, 25_000), GameRules.Clip(30_000, new ScriptedRandom()));   // unter 40 s: Rand weg
        Assert.Null(GameRules.Clip(14_999, new ScriptedRandom()));                                 // unter 15 s: ganz
    }

    [Fact]
    public void Clip_StartIsUniformOverTheWholeRange()
    {
        // Der Zufall bekommt den ganzen Bereich [0, Dauer − 40 s] (ScriptedRandom prüft die Obergrenze).
        var clip = GameRules.Clip(100_000, new ScriptedRandom(60_000))!;
        Assert.Equal(65_000, clip.StartMs);
        Assert.Throws<Xunit.Sdk.InRangeException>(() => GameRules.Clip(100_000, new ScriptedRandom(60_001)));
    }

    [Fact]
    public void FileDraw_HasTokenAddressAndNoAppleId()
    {
        var game = Start([FileCard(1, appleId: "111"), FileCard(2), FileCard(3)]);
        var draw = game.View().Draw!;

        Assert.Equal(1, draw.Card);
        Assert.Null(draw.AppleId);   // die ID wäre nur der Rückfall für Songdetails
        Assert.Matches("^api/rooms/audio/[A-Za-z0-9_-]{22}$", draw.Audio);
        Assert.Equal(Game.AudioUrl(game.AudioToken!), draw.Audio);
        Assert.Null(draw.Clip);   // ohne Regel „Nur 30-Sekunden-Vorschau“ der ganze Song
    }

    [Fact]
    public void AppleDraw_HasNoToken()
    {
        var game = Start(GameTests.Deck(4));
        var draw = game.View().Draw!;

        Assert.Equal("id2", draw.AppleId);
        Assert.Null(draw.Audio);
        Assert.Null(game.AudioToken);
    }

    [Fact]
    public void EveryDraw_GetsANewToken()
    {
        var game = Start([FileCard(1), FileCard(2), FileCard(3), FileCard(4)]);
        var first = game.AudioToken;

        Assert.Null(game.Discard());

        Assert.NotNull(game.AudioToken);
        Assert.NotEqual(first, game.AudioToken);
    }

    [Fact]
    public void ClipRule_PicksAClipAndStartsPlaybackThere()
    {
        // Karten 4, 3 sind Startkarten; gezogen wird Karte 2, das Stück würfelt der nächste Zufallswert.
        var random = new ScriptedRandom(1, 3, 2, 1, 70_000);   // Reihenfolge, zwei Startkarten, Ziehung, Stück
        var game = Start([FileCard(1), FileCard(2), FileCard(3), FileCard(4)], clips: true, random: random);
        var view = game.View();

        Assert.Equal(new ClipView(75_000, 105_000), view.Draw!.Clip);
        // Position zählt ab Song-Anfang: Zum Startsignal steht sie am Anfang des Stücks.
        Assert.Equal(view.Draw.StartsAt - 75_000, view.Playback!.StartsAt);
        Assert.True(view.Playback.Playing);
    }

    [Fact]
    public void ClipRule_WithoutAutoStart_WaitsAtTheClip()
    {
        var game = Start([FileCard(1), FileCard(2), FileCard(3)], clips: true, autoStart: _ => false);
        var view = game.View();

        Assert.False(view.Playback!.Playing);
        Assert.Equal(view.Draw!.Clip!.StartMs, view.Playback.Position);
    }

    [Fact]
    public void ClipRule_DoesNotTouchAppleCards()
    {
        var game = Start(GameTests.Deck(4), clips: true);
        var view = game.View();

        Assert.Null(view.Draw!.Clip);
        Assert.Equal(view.Draw.StartsAt, view.Playback!.StartsAt);
    }

    [Fact]
    public void Reveal_FileCard_CarriesTagDetailsCoverAndAppleFallback()
    {
        // Gezogen: Karte 2 (gerade Nummer = Cover vorhanden), mit Apple-ID für fehlende Details.
        var game = Start([FileCard(1), FileCard(2, appleId: "222"), FileCard(3), FileCard(4)]);
        Assert.False(game.CurrentRevealed);

        Assert.Null(game.Place("A", 0));
        Assert.Null(game.ResolveChallenges());

        var reveal = game.View().Reveal!;
        Assert.True(game.CurrentRevealed);
        Assert.True(reveal.File);
        Assert.Equal(("Album 2", 1952), (reveal.Album, reveal.ReleaseYear));
        Assert.Equal(Game.AudioUrl(game.AudioToken!) + "/cover", reveal.Cover);
        Assert.Equal("222", reveal.AppleId);
    }

    [Fact]
    public void Reveal_FileCardWithoutCover_HasNoCoverAddress()
    {
        var game = Start([FileCard(1), FileCard(2), FileCard(3)]);   // gezogen: Karte 1 (ungerade = ohne Cover)
        Assert.Null(game.Place("A", 0));
        Assert.Null(game.ResolveChallenges());

        Assert.Null(game.View().Reveal!.Cover);
    }

    [Fact]
    public void Reveal_AppleCard_HasNoFileDetails()
    {
        var game = Start(GameTests.Deck(4));
        Assert.Null(game.Place("A", 0));
        Assert.Null(game.ResolveChallenges());

        var reveal = game.View().Reveal!;
        Assert.False(reveal.File);
        Assert.Null(reveal.Cover);
        Assert.Null(reveal.Album);
    }

    // ---------- Stapel (SPEC 18.2) ----------

    private static Card Card(int n, string? appleId = null) => new(n, $"T{n}", $"A{n}", 1990 + n, null, null, null, false, appleId);

    [Fact]
    public void Deck_WithFiles_FileFirstAppleAsFallback()
    {
        var edition = new Edition("ed", "ED", "Ed", null, "#123456", [Card(1, "100"), Card(2), Card(3, "300"), Card(4)]);
        var library = new FakeAudioLibrary(new()
        {
            [("ed", 1)] = FakeAudioLibrary.Track("/a/1.mp3", 180_000, "Album", 1991),
            [("ed", 2)] = FakeAudioLibrary.Track("/a/2.mp3"),
        });

        var deck = GameDeck.Build([edition], new FixedOverrides(new()), library, new FakeCovers(("ed", 2)));

        Assert.Equal([1, 2, 3], deck.Select(c => c.Number));   // 4 hat weder Datei noch Apple-ID
        Assert.Equal(new DeckFile(180_000, "Album", 1991, false), deck[0].File);
        Assert.Equal("100", deck[0].AppleId);
        Assert.True(deck[1].File!.HasCover);
        Assert.Null(deck[2].File);
    }

    [Fact]
    public void Deck_WithoutFiles_IgnoresTheLibrary()
    {
        var edition = new Edition("ed", "ED", "Ed", null, "#123456", [Card(1, "100"), Card(2)]);

        var deck = GameDeck.Build([edition], new FixedOverrides(new()));

        Assert.Equal([1], deck.Select(c => c.Number));
        Assert.Null(deck[0].File);
    }

    [Fact]
    public void Deck_SameSongTwice_OnlyOnce()
    {
        // Gleiche Datei in zwei Editionen; gleiche Apple-ID bei einer Datei-Karte und einer Apple-Karte.
        var first = new Edition("eins", "E1", "Eins", null, "#123456", [Card(1), Card(2, "200")]);
        var second = new Edition("zwei", "E2", "Zwei", null, "#654321", [Card(1), Card(2, "200"), Card(3, "300")]);
        var library = new FakeAudioLibrary(new()
        {
            [("eins", 1)] = FakeAudioLibrary.Track("/a/song.mp3"),
            [("zwei", 1)] = FakeAudioLibrary.Track("/a/song.mp3"),
            [("eins", 2)] = FakeAudioLibrary.Track("/a/other.mp3"),
        });

        var deck = GameDeck.Build([first, second], new FixedOverrides(new()), library);

        Assert.Equal([("eins", 1), ("eins", 2), ("zwei", 3)], deck.Select(c => (c.Edition, c.Number)));
    }
}
