using Ohrenzeuge.Web.Editions;
using Ohrenzeuge.Web.Overrides;
using Ohrenzeuge.Web.Rooms;

namespace Ohrenzeuge.Tests;

/// <summary>Zufall für die Tests: erst die vorgegebenen Werte, danach immer der größte erlaubte (max − 1).</summary>
internal sealed class ScriptedRandom(params int[] values) : IGameRandom
{
    private readonly Queue<int> _values = new(values);

    public int Next(int maxExclusive)
    {
        var value = _values.Count > 0 ? _values.Dequeue() : maxExclusive - 1;
        Assert.InRange(value, 0, maxExclusive - 1);
        return value;
    }
}

/// <summary>Zuordnungen im Speicher, nur lesend.</summary>
internal sealed class FixedOverrides(Dictionary<string, Dictionary<int, AppleIdOverride>> data) : IOverrideStore
{
    public IReadOnlyDictionary<int, AppleIdOverride> GetForEdition(string slug) =>
        data.TryGetValue(slug, out var cards) ? cards : new Dictionary<int, AppleIdOverride>();

    public Task<SetOverrideResult> SetAsync(string slug, int card, AppleIdOverride value, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<bool> RemoveAsync(string slug, int card, CancellationToken ct = default) => throw new NotSupportedException();
}

public class GameTests
{
    private static readonly TimeSpan Lead = TimeSpan.FromSeconds(2);
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero));

    /// <summary>Karten 1…n; mit <see cref="ScriptedRandom"/> ohne Vorgaben zieht das Spiel immer die letzte.</summary>
    internal static DeckCard[] Deck(int count) =>
        Enumerable.Range(1, count).Select(n => new DeckCard("ed", n, $"id{n}", 1960 + n, $"Titel {n}", $"Band {n}")).ToArray();

    private Game Start(string[] players, int cards = 10, IGameRandom? random = null) =>
        Game.Start(players, Deck(cards), _time, random ?? new ScriptedRandom(), Lead);

    [Fact]
    public void Start_ShufflesOrderDealsStartCardsAndDrawsForFirstPlayer()
    {
        // Fisher-Yates: i=2 tauscht mit 0 → C,B,A; i=1 tauscht mit 0 → B,C,A. Danach immer die letzte Karte.
        var game = Start(["A", "B", "C"], cards: 6, new ScriptedRandom(0, 0));
        var view = game.View();

        Assert.Equal(["B", "C", "A"], view.Order);
        Assert.Equal("B", view.Turn);
        Assert.Equal([("B", 6, 1966), ("C", 5, 1965), ("A", 4, 1964)],
            view.StartCards.Select(s => (s.PlayerId, s.Number, s.Year)));
        Assert.Equal("Titel 6", view.StartCards[0].Title);   // Startkarten sind aufgedeckt

        var draw = view.Draw!;
        Assert.Equal(1, draw.Seq);
        Assert.Equal("B", draw.PlayerId);
        Assert.Equal(3, draw.Card);
        Assert.Equal("id3", draw.AppleId);
        Assert.Equal((_time.Now + Lead).ToUnixTimeMilliseconds(), draw.StartsAt);
        Assert.Equal(2, view.CardsLeft);
    }

    [Fact]
    public void Start_NeedsOneStartCardPerPlayerAndOneToDraw()
    {
        Assert.Equal(3, Game.CardsNeeded(2));
        Assert.Throws<ArgumentException>(() => Start(["A", "B"], cards: 2));
        Assert.NotNull(Start(["A", "B"], cards: 3).View().Draw);
    }

    [Fact]
    public void Discard_KeepsPlayerDrawsNewCardAndNeverRepeatsACard()
    {
        var game = Start(["A", "B"], cards: 8, new ScriptedRandom(0, 3, 1, 4, 0, 2, 1));
        var turn = game.Turn;
        var seen = game.View().StartCards.Select(s => s.Number).Append(game.View().Draw!.Card).ToList();

        _time.Now += TimeSpan.FromSeconds(30);
        while (game.Discard())
        {
            var draw = game.View().Draw!;
            Assert.Equal(turn, draw.PlayerId);
            Assert.Equal((_time.Now + Lead).ToUnixTimeMilliseconds(), draw.StartsAt);
            seen.Add(draw.Card);
        }

        Assert.Equal(Enumerable.Range(1, 8), seen.Order());   // jede Karte genau einmal
        var empty = game.View();
        Assert.Null(empty.Draw);
        Assert.Equal(0, empty.CardsLeft);
        Assert.Equal(turn, empty.Turn);
    }

    [Fact]
    public void Draw_SeqCountsEveryDraw()
    {
        var game = Start(["A", "B"]);
        game.Discard();
        game.NextTurn();
        Assert.Equal(3, game.View().Draw!.Seq);
    }

    [Fact]
    public void NextTurn_GoesRoundInOrder()
    {
        var game = Start(["A", "B", "C"], cards: 20);
        var order = game.View().Order;

        var turns = new List<string?> { game.Turn };
        for (var i = 0; i < 4; i++)
        {
            Assert.True(game.NextTurn());
            Assert.Equal(game.Turn, game.View().Draw!.PlayerId);
            turns.Add(game.Turn);
        }

        Assert.Equal([order[0], order[1], order[2], order[0], order[1]], turns);
    }

    [Fact]
    public void RemovePlayer_AtTurn_NextPlayerGetsNewCard()
    {
        var game = Start(["A", "B", "C"]);   // ohne Vorgaben bleibt die Reihenfolge A, B, C
        var before = game.View().Draw!;

        game.RemovePlayer("A");

        var view = game.View();
        Assert.Equal(["B", "C"], view.Order);
        Assert.Equal("B", view.Turn);
        Assert.Equal("B", view.Draw!.PlayerId);
        Assert.NotEqual(before.Card, view.Draw.Card);
        Assert.Equal(before.Seq + 1, view.Draw.Seq);
        Assert.DoesNotContain(view.StartCards, s => s.PlayerId == "A");
    }

    [Fact]
    public void RemovePlayer_LastInOrderAtTurn_WrapsToFirst()
    {
        var game = Start(["A", "B", "C"]);
        game.NextTurn();
        game.NextTurn();
        Assert.Equal("C", game.Turn);

        game.RemovePlayer("C");

        Assert.Equal("A", game.Turn);
        Assert.Equal("A", game.View().Draw!.PlayerId);
    }

    [Fact]
    public void RemovePlayer_NotAtTurn_KeepsTurnAndCard()
    {
        var game = Start(["A", "B", "C"]);
        game.NextTurn();
        var before = game.View().Draw;

        game.RemovePlayer("A");   // vor dem Spieler am Zug
        Assert.Equal("B", game.Turn);
        game.RemovePlayer("C");   // nach dem Spieler am Zug
        Assert.Equal("B", game.Turn);
        Assert.Equal(before, game.View().Draw);

        game.RemovePlayer("B");
        Assert.Null(game.Turn);
        Assert.Null(game.View().Draw);
    }

    [Fact]
    public void DrawView_CarriesNoSongData()
    {
        // Spoiler-Schutz (SPEC 17.5): vor dem Auflösen nur, was zum Abspielen nötig ist.
        Assert.Equal(["Seq", "PlayerId", "Edition", "Card", "AppleId", "StartsAt"],
            typeof(DrawView).GetProperties().Select(p => p.Name));
    }

    [Fact]
    public void Deck_TakesOnlyCardsWithAppleIdAndSkipsSameSongTwice()
    {
        static Card Card(int n, string? appleId = null) => new(n, $"T{n}", $"A{n}", 1990 + n, null, null, null, false, appleId);
        var first = new Edition("eins", "E1", "Eins", null, "#123456", [Card(1, "100"), Card(2), Card(3), Card(4)]);
        var second = new Edition("zwei", "E2", "Zwei", null, "#654321", [Card(1, "100"), Card(2, "200")]);
        var overrides = new FixedOverrides(new()
        {
            ["eins"] = new()
            {
                [2] = new AppleIdOverride("300", AppleIdSource.Auto),
                [3] = new AppleIdOverride("400", AppleIdSource.Manual),
                [1] = new AppleIdOverride("999", AppleIdSource.Auto),   // feste ID der Edition gewinnt gegen auto
            },
        });

        var deck = GameDeck.Build([first, second], overrides);

        Assert.Equal([("eins", 1, "100"), ("eins", 2, "300"), ("eins", 3, "400"), ("zwei", 2, "200")],
            deck.Select(c => (c.Edition, c.Number, c.AppleId)));
        Assert.Equal(("T3", "A3", 1993), (deck[2].Title, deck[2].Artist, deck[2].Year));
    }
}
