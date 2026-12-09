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

    private Game Start(string[] players, int cards = 10, IGameRandom? random = null, int target = 10, int turnSeconds = 0) =>
        Start(players, Deck(cards), random, target, turnSeconds);

    private Game Start(string[] players, IReadOnlyList<DeckCard> deck, IGameRandom? random = null, int target = 10, int turnSeconds = 0) =>
        Game.Start(players, deck, _time, random ?? new ScriptedRandom(), new GameRules(target, TimeSpan.FromSeconds(turnSeconds), Lead, Bonus: false));

    /// <summary>Legen und gleich auflösen, ohne dass jemand anzweifelt (Spielleiter tippt „Auflösen“).</summary>
    private static string? Placed(Game game, string player, int gap)
    {
        if (game.Place(player, gap) is { } error)
            return error;
        Assert.Equal(GamePhases.Challenge, game.Phase);
        if (game.ResolveChallenges() is { } resolveError)
            return resolveError;
        return game.Phase == GamePhases.Announce ? game.EndAnnouncement() : null;   // nach angesagtem Bonus
    }

    private static int[] Timeline(Game game, string player) =>
        game.View().Timelines.Single(t => t.PlayerId == player).Cards.Select(c => c.Number).ToArray();

    [Fact]
    public void Start_ShufflesOrderDealsStartCardsAndDrawsForFirstPlayer()
    {
        // Fisher-Yates: i=2 tauscht mit 0 → C,B,A; i=1 tauscht mit 0 → B,C,A. Danach immer die letzte Karte.
        var game = Start(["A", "B", "C"], cards: 6, new ScriptedRandom(0, 0));
        var view = game.View();

        Assert.Equal(["B", "C", "A"], view.Order);
        Assert.Equal("B", view.Turn);
        Assert.Equal([("B", 6, 1966), ("C", 5, 1965), ("A", 4, 1964)],
            view.Timelines.Select(t => (t.PlayerId, Assert.Single(t.Cards).Number, t.Cards[0].Year)));
        Assert.Equal("Titel 6", view.Timelines[0].Cards[0].Title);   // Startkarten sind aufgedeckt
        Assert.Equal(GamePhases.Guess, view.Phase);
        Assert.Null(view.Reveal);
        Assert.Null(view.Result);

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
        var seen = game.View().Timelines.Select(t => t.Cards[0].Number).Append(game.View().Draw!.Card).ToList();

        _time.Now += TimeSpan.FromSeconds(30);
        while (true)
        {
            Assert.Null(game.Discard());
            if (game.View().Draw is not { } draw)
                break;
            Assert.Equal(turn, draw.PlayerId);
            Assert.Equal((_time.Now + Lead).ToUnixTimeMilliseconds(), draw.StartsAt);
            seen.Add(draw.Card);
        }

        Assert.Equal(Enumerable.Range(1, 8), seen.Order());   // jede Karte genau einmal
        var empty = game.View();
        Assert.Null(empty.Draw);
        Assert.Equal(0, empty.CardsLeft);
        Assert.Equal(turn, empty.Turn);
        Assert.Equal(GamePhases.Over, empty.Phase);
        Assert.Equal(GameEndReasons.DeckEmpty, empty.Result!.Reason);
        Assert.Equal(RoomErrors.WrongPhase, game.Discard());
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
        Assert.DoesNotContain(view.Timelines, t => t.PlayerId == "A");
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
        // Spoiler-Schutz (SPEC 17.5): vor dem Auflösen nur, was zum Abspielen nötig ist. Audio und Clip (SPEC 18.6)
        // tragen nur ein Zufallstoken und Millisekunden; GameFileTests und Spoilers.AssertNone prüfen den Inhalt.
        Assert.Equal(["Seq", "PlayerId", "Edition", "Card", "AppleId", "StartsAt", "Audio", "Clip"],
            typeof(DrawView).GetProperties().Select(p => p.Name));
    }

    // ---------- Legen und Auflösen (10d) ----------
    // Ohne Vorgaben bleibt die Reihenfolge, und gezogen wird immer die letzte Karte: Bei Deck(10) bekommt A die 10
    // (1970), B die 9 (1969), und A zieht die 8 (1968).

    [Fact]
    public void Place_Correct_InsertsCardAndRevealsSong()
    {
        var game = Start(["A", "B"]);
        var draw = game.View().Draw!;

        Assert.Null(Placed(game, "A", 0));

        var view = game.View();
        Assert.Equal(GamePhases.Reveal, view.Phase);
        Assert.Equal([8, 10], Timeline(game, "A"));
        Assert.Equal(new RevealView(draw.Seq, "A", "ed", 8, "id8", 1968, "Titel 8", "Band 8", 0, RevealOutcomes.Correct, "A", []),
            view.Reveal! with { Challenges = [] });
        Assert.Empty(view.Reveal.Challenges);
        Assert.Equal(draw, view.Draw);   // der Song läuft beim Auflösen weiter
        Assert.Equal("A", view.Turn);
        Assert.Null(view.Deadline);
    }

    [Fact]
    public void Place_Wrong_CardIsGone()
    {
        var game = Start(["A", "B"]);

        Assert.Null(Placed(game, "A", 1));   // 1968 nach 1970

        Assert.Equal([10], Timeline(game, "A"));
        Assert.Equal(RevealOutcomes.Wrong, game.View().Reveal!.Outcome);
        Assert.Equal(1, game.View().Reveal!.Gap);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Place_SameYearNextToIt_CountsOnBothSides(int gap)
    {
        // Von hinten gezogen: A bekommt Karte 5 (1980), B Karte 4, A zieht Karte 3 (auch 1980).
        static DeckCard Card(int n, int year) => new("ed", n, $"id{n}", year, $"T{n}", $"B{n}");
        var game = Start(["A", "B"], [Card(1, 1990), Card(2, 1970), Card(3, 1980), Card(4, 1975), Card(5, 1980)]);

        Assert.Null(Placed(game, "A", gap));

        Assert.Equal(RevealOutcomes.Correct, game.View().Reveal!.Outcome);
        Assert.Equal(gap == 0 ? [3, 5] : [5, 3], Timeline(game, "A"));
    }

    [Fact]
    public void Place_OnlyPlayerAtTurnOnlyOnceOnlyIntoExistingGap()
    {
        var game = Start(["A", "B"]);

        Assert.Equal(RoomErrors.NotYourTurn, game.Place("B", 0));
        Assert.Equal(RoomErrors.InvalidGap, game.Place("A", -1));
        Assert.Equal(RoomErrors.InvalidGap, Placed(game, "A", 2));
        Assert.Equal(GamePhases.Guess, game.Phase);

        Assert.Null(Placed(game, "A", 0));
        Assert.Equal(RoomErrors.WrongPhase, Placed(game, "A", 0));
        Assert.Equal(RoomErrors.WrongPhase, game.Discard());
        Assert.Equal(RoomErrors.WrongPhase, game.Skip());
    }

    [Fact]
    public void Select_ShowsChosenGapUntilPlacedOrNewCard()
    {
        var game = Start(["A", "B"]);
        Assert.Null(game.View().Selection);

        Assert.Equal(RoomErrors.NotYourTurn, game.Select("B", 0));
        Assert.Equal(RoomErrors.InvalidGap, game.Select("A", 2));
        Assert.Null(game.Select("A", 1));
        Assert.Equal(1, game.View().Selection);
        Assert.Null(game.Select("A", 0));
        Assert.Equal(0, game.View().Selection);
        Assert.Null(game.Select("A", null));
        Assert.Null(game.View().Selection);

        game.Select("A", 1);
        game.Discard();   // neue Karte, neue Überlegung
        Assert.Null(game.View().Selection);

        game.Select("A", 1);
        Placed(game, "A", 0);   // gelegt zählt die gelegte Lücke, nicht die Auswahl
        Assert.Null(game.View().Selection);
        Assert.Equal(0, game.View().Reveal!.Gap);
        Assert.Equal(RoomErrors.WrongPhase, game.Select("A", 0));
    }

    [Fact]
    public void NextTurn_AfterReveal_NextPlayerDrawsAndRevealIsGone()
    {
        var game = Start(["A", "B", "C"]);
        Assert.Equal("B", game.NextPlayer);
        Placed(game, "A", 0);

        Assert.True(game.NextTurn());

        var view = game.View();
        Assert.Equal("B", view.Turn);
        Assert.Equal("C", game.NextPlayer);
        Assert.Equal(GamePhases.Guess, view.Phase);
        Assert.Null(view.Reveal);
        Assert.Equal("B", view.Draw!.PlayerId);
    }

    [Fact]
    public void Deadline_FromSongStart_TimeoutLosesCardButReveals()
    {
        var game = Start(["A", "B"], turnSeconds: 60);
        var draw = game.View().Draw!;
        _time.Now += TimeSpan.FromMinutes(5);   // ohne Ton keine Frist
        Assert.Null(game.View().Deadline);
        Assert.False(game.Tick());

        Assert.False(game.Heard("B", draw.Seq));       // nur der Spieler am Zug
        Assert.False(game.Heard("A", draw.Seq + 1));   // nur die laufende Ziehung
        Assert.True(game.Heard("A", draw.Seq));
        var deadline = (_time.Now + TimeSpan.FromSeconds(60)).ToUnixTimeMilliseconds();
        Assert.Equal(deadline, game.View().Deadline);
        _time.Now += TimeSpan.FromSeconds(30);
        Assert.False(game.Heard("A", draw.Seq));       // neu laden startet die Frist nicht neu
        Assert.Equal(deadline, game.View().Deadline);

        _time.Now = DateTimeOffset.FromUnixTimeMilliseconds(deadline - 1);
        Assert.False(game.Tick());
        _time.Now = DateTimeOffset.FromUnixTimeMilliseconds(deadline);
        Assert.True(game.Tick());

        var view = game.View();
        Assert.Equal(GamePhases.Reveal, view.Phase);
        Assert.Equal(new RevealView(draw.Seq, "A", "ed", 8, "id8", 1968, "Titel 8", "Band 8", null, RevealOutcomes.Timeout, null, []), view.Reveal);
        Assert.Equal([10], Timeline(game, "A"));
        Assert.Null(view.Deadline);
        Assert.False(game.Tick());
        Assert.Equal(RoomErrors.WrongPhase, Placed(game, "A", 0));
    }

    [Fact]
    public void Deadline_Off_NeverTimesOut()
    {
        var game = Start(["A", "B"], turnSeconds: 0);
        Assert.Null(game.View().Deadline);
        _time.Now += TimeSpan.FromHours(1);
        Assert.False(game.Tick());
        Assert.Equal(GamePhases.Guess, game.Phase);
    }

    [Fact]
    public void Deadline_NewDrawStartsNewDeadline()
    {
        var game = Start(["A", "B"], turnSeconds: 90);
        game.Heard("A", game.View().Draw!.Seq);
        _time.Now += TimeSpan.FromSeconds(80);
        game.Discard();
        Assert.Null(game.View().Deadline);   // neue Karte: Frist wartet wieder auf den Ton
        Assert.True(game.Heard("A", game.View().Draw!.Seq));
        Assert.Equal((_time.Now + TimeSpan.FromSeconds(90)).ToUnixTimeMilliseconds(), game.View().Deadline);
    }

    [Fact]
    public void Target_ReachedAfterCorrectPlacement_Wins()
    {
        var game = Start(["A", "B"], target: 2);

        Placed(game, "A", 0);

        var view = game.View();
        Assert.Equal(GamePhases.Over, view.Phase);
        Assert.Equal(GameEndReasons.Target, view.Result!.Reason);
        Assert.Equal(["A"], view.Result.Winners);
        Assert.Equal(RevealOutcomes.Correct, view.Reveal!.Outcome);   // die letzte Auflösung bleibt sichtbar
        Assert.False(game.NextTurn());
        Assert.Equal(RoomErrors.WrongPhase, game.End());
    }

    [Fact]
    public void Target_NotReachedByWrongPlacement()
    {
        var game = Start(["A", "B"], target: 2);
        Placed(game, "A", 1);
        Assert.Equal(GamePhases.Reveal, game.Phase);
    }

    [Fact]
    public void DeckEmpty_MostCardsWin_TieIsPossible()
    {
        // Deck(3): A hat 3, B hat 2, A zieht 1.
        var winner = Start(["A", "B"], cards: 3);
        Placed(winner, "A", 0);
        Assert.False(winner.NextTurn());
        Assert.Equal(GamePhases.Over, winner.Phase);
        Assert.Equal(["A"], winner.View().Result!.Winners);
        Assert.Equal(GameEndReasons.DeckEmpty, winner.View().Result!.Reason);
        Assert.Null(winner.View().Draw);

        var tie = Start(["A", "B"], cards: 3);
        Placed(tie, "A", 1);
        tie.NextTurn();
        Assert.Equal(["A", "B"], tie.View().Result!.Winners);
    }

    [Fact]
    public void Skip_CardIsGoneWithoutRevealNextPlayerDraws()
    {
        var game = Start(["A", "B"]);
        var before = game.View().Draw!;

        Assert.Null(game.Skip());

        var view = game.View();
        Assert.Equal("B", view.Turn);
        Assert.Equal(GamePhases.Guess, view.Phase);
        Assert.Null(view.Reveal);
        Assert.Equal(before.Seq + 1, view.Draw!.Seq);
        Assert.Equal([10], Timeline(game, "A"));
    }

    [Fact]
    public void End_ByHost_NoWinner()
    {
        var game = Start(["A", "B"]);

        Assert.Null(game.End());

        Assert.Equal(GamePhases.Over, game.Phase);
        Assert.Equal(GameEndReasons.Host, game.View().Result!.Reason);
        Assert.Empty(game.View().Result!.Winners);
        Assert.Equal(RoomErrors.WrongPhase, Placed(game, "A", 0));
    }

    [Fact]
    public void RemovePlayer_AtTurnAfterReveal_NextTurnGoesToFollower()
    {
        var game = Start(["A", "B", "C"]);
        Placed(game, "A", 0);

        game.RemovePlayer("A");

        Assert.Equal(GamePhases.Reveal, game.Phase);   // keine neue Karte, bis jemand „Weiter“ tippt
        Assert.Equal("B", game.NextPlayer);
        game.NextTurn();
        Assert.Equal("B", game.Turn);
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

    [Fact]
    public void Deck_UsesPlayYear()
    {
        var film = new Card(1, "T", "A", 1939, "Film", "Film", 1994, false, "100", YearFromWork: true);
        var edition = new Edition("film", "FI", "Film", null, "#123456", [film]);

        var deck = GameDeck.Build([edition], new FixedOverrides(new()));

        Assert.Equal(1994, Assert.Single(deck).Year);
    }

    // ---------- Chips und Anzweifeln (10e) ----------
    // Drei Spieler ohne Vorgaben: A hat Karte 10 (1970), B 9 (1969), C 8 (1968), A zieht 7 (1967).
    // In As Zeitleiste [1970] ist Lücke 0 richtig, Lücke 1 falsch.

    private Game StartChips(int startChips = 2, int maxChips = 5, int challengeSeconds = 0, bool buyCard = true, bool bonus = false,
        int target = 10, IReadOnlyList<DeckCard>? deck = null, string[]? players = null, int turnSeconds = 0) =>
        Game.Start(players ?? ["A", "B", "C"], deck ?? Deck(10), _time, new ScriptedRandom(),
            new GameRules(target, TimeSpan.FromSeconds(turnSeconds), Lead, TimeSpan.FromSeconds(challengeSeconds), startChips, maxChips, buyCard, bonus));

    private static int Chips(Game game, string player) => game.View().Timelines.Single(t => t.PlayerId == player).Chips;

    [Fact]
    public void Start_GivesStartChips()
    {
        var game = StartChips(startChips: 3);
        Assert.All(game.View().Timelines, t => Assert.Equal(3, t.Chips));
    }

    [Fact]
    public void Place_OpensChallengeStep_NothingRevealedYet()
    {
        var game = StartChips(challengeSeconds: 15);

        Assert.Null(game.Place("A", 1));

        var view = game.View();
        Assert.Equal(GamePhases.Challenge, view.Phase);
        Assert.Equal(1, view.PlacedGap);
        Assert.Null(view.Reveal);
        Assert.Equal([10], Timeline(game, "A"));   // die Karte liegt noch nicht in der Zeitleiste
        Assert.Equal((_time.Now + TimeSpan.FromSeconds(15)).ToUnixTimeMilliseconds(), view.Deadline);
        Assert.Equal(RoomErrors.WrongPhase, game.Select("A", 0));
        Assert.Equal(RoomErrors.WrongPhase, game.Discard());
        Assert.Equal(RoomErrors.WrongPhase, game.Skip());
        Assert.Equal(RoomErrors.WrongPhase, game.SkipSong("A"));
        Assert.Equal(RoomErrors.WrongPhase, game.BuyCard("A"));
    }

    [Fact]
    public void Challenge_FirstComeEachGapOnce_CardGoesToRightChallenger()
    {
        var game = StartChips();
        game.Place("A", 1);   // falsch: 1967 nach 1970

        Assert.Equal(RoomErrors.OwnCard, game.Challenge("A", 0));
        Assert.Equal(RoomErrors.InvalidGap, game.Challenge("B", 2));
        Assert.Equal(RoomErrors.GapTaken, game.Challenge("B", 1));   // die gelegte Lücke
        Assert.Null(game.Challenge("B", 0));
        Assert.Equal(1, Chips(game, "B"));   // der Chip ist sofort weg
        Assert.Equal(RoomErrors.AlreadyDecided, game.Challenge("B", 0));
        Assert.Equal(RoomErrors.AlreadyDecided, game.Pass("B"));
        Assert.Equal(RoomErrors.GapTaken, game.Challenge("C", 0));
        Assert.Equal([new ChallengeView("B", 0)], game.View().Challenges);
        Assert.Equal(GamePhases.Challenge, game.Phase);

        Assert.Null(game.Pass("C"));   // alle haben entschieden → aufgelöst

        var view = game.View();
        Assert.Equal(GamePhases.Reveal, view.Phase);
        Assert.Equal(RevealOutcomes.Wrong, view.Reveal!.Outcome);
        Assert.Equal("B", view.Reveal.TakenBy);
        Assert.Equal([new ChallengeResultView("B", 0, true)], view.Reveal.Challenges);
        Assert.Equal([10], Timeline(game, "A"));
        Assert.Equal([7, 9], Timeline(game, "B"));   // sortiert in Bs Zeitleiste
        Assert.Empty(view.Challenges);
        Assert.Null(view.PlacedGap);
    }

    [Fact]
    public void Challenge_RightPlacement_CardStaysChallengerLosesChip()
    {
        var game = StartChips();
        game.Place("A", 0);
        game.Challenge("C", 1);
        game.Pass("B");

        var reveal = game.View().Reveal!;
        Assert.Equal(RevealOutcomes.Correct, reveal.Outcome);
        Assert.Equal("A", reveal.TakenBy);
        Assert.Equal([new ChallengeResultView("C", 1, false)], reveal.Challenges);
        Assert.Equal([7, 10], Timeline(game, "A"));
        Assert.Equal([8], Timeline(game, "C"));
        Assert.Equal(1, Chips(game, "C"));
    }

    [Fact]
    public void Challenge_WrongPlacementNobodyRight_CardIsGone()
    {
        var game = StartChips();
        game.Place("A", 1);
        game.Pass("B");
        game.Pass("C");

        Assert.Equal(RevealOutcomes.Wrong, game.View().Reveal!.Outcome);
        Assert.Null(game.View().Reveal!.TakenBy);
        Assert.Equal([10], Timeline(game, "A"));
    }

    [Fact]
    public void Challenge_NobodyElseHasChips_ResolvesRightAway()
    {
        // Wer keinen Chip hat, muss nicht „Kein Zweifel“ tippen (User-Entscheidung 2026-10-23).
        var game = StartChips(startChips: 0);
        game.Place("A", 1);

        Assert.Equal(GamePhases.Reveal, game.Phase);
        Assert.Empty(game.View().Reveal!.Challenges);
    }

    [Fact]
    public void Challenge_OnlyPlayersWithChipsDecide()
    {
        var game = StartChips(startChips: 1);
        Assert.Null(game.AdjustChips("C", -1));
        game.Place("A", 1);

        Assert.Equal(GamePhases.Challenge, game.Phase);
        Assert.Equal(RoomErrors.NoChips, game.Challenge("C", 0));
        Assert.Null(game.Pass("B"));
        Assert.Equal(GamePhases.Reveal, game.Phase);
    }

    [Fact]
    public void AdjustChips_WithinZeroAndMax()
    {
        var game = StartChips(startChips: 2, maxChips: 3);

        Assert.Null(game.AdjustChips("B", 1));
        Assert.Equal(3, Chips(game, "B"));
        Assert.Equal(RoomErrors.ChipLimit, game.AdjustChips("B", 1));
        Assert.Null(game.AdjustChips("B", -3));
        Assert.Equal(0, Chips(game, "B"));
        Assert.Equal(RoomErrors.ChipLimit, game.AdjustChips("B", -1));
        Assert.Equal(RoomErrors.ChipLimit, game.AdjustChips("B", 0));
        Assert.Equal(RoomErrors.UnknownPlayer, game.AdjustChips("X", 1));

        Assert.Null(game.End());
        Assert.Equal(RoomErrors.WrongPhase, game.AdjustChips("A", -1));
    }

    [Fact]
    public void AdjustChips_DuringChallenge_ChangesWhoMustDecide()
    {
        var game = StartChips(startChips: 1);
        Assert.Null(game.AdjustChips("C", -1));
        game.Place("A", 1);

        Assert.Null(game.AdjustChips("C", 1));   // C darf jetzt noch anzweifeln
        Assert.Null(game.Pass("B"));
        Assert.Equal(GamePhases.Challenge, game.Phase);

        Assert.Null(game.AdjustChips("C", -1));  // der letzte Unentschiedene ohne Chip: auflösen
        Assert.Equal(GamePhases.Reveal, game.Phase);
    }

    [Fact]
    public void Challenge_TwoRightGaps_FirstChallengerGetsCard()
    {
        // Gezogen wird von hinten: Startkarten A 1980, B 2000, C 2000; A zieht 1990, B 1950, C 1950, A 1980.
        static DeckCard Card(int n, int year) => new("ed", n, $"id{n}", year, $"T{n}", $"B{n}");
        var deck = new[] { Card(1, 1980), Card(2, 1950), Card(3, 1950), Card(4, 1990), Card(5, 2000), Card(6, 2000), Card(7, 1980) };
        var game = StartChips(deck: deck);
        Placed(game, "A", 1);   // [1980, 1990]
        game.NextTurn();
        Placed(game, "B", 0);
        game.NextTurn();
        Placed(game, "C", 0);
        game.NextTurn();
        Assert.Equal([7, 4], Timeline(game, "A"));

        game.Place("A", 2);       // 1980 nach 1990: falsch
        game.Challenge("B", 1);   // zwischen 1980 und 1990: richtig
        game.Challenge("C", 0);   // vor 1980: wegen gleichen Jahres auch richtig

        var reveal = game.View().Reveal!;
        Assert.Equal("B", reveal.TakenBy);
        Assert.Equal([true, true], reveal.Challenges.Select(c => c.Correct));
        Assert.Equal([3, 1, 6], Timeline(game, "B"));
    }

    [Fact]
    public void Challenge_ChallengerReachingTargetWins()
    {
        var game = StartChips(target: 2);
        game.Place("A", 1);
        game.Challenge("B", 0);
        game.Pass("C");

        Assert.Equal(GamePhases.Over, game.Phase);
        Assert.Equal(["B"], game.View().Result!.Winners);
    }

    [Fact]
    public void Challenge_DeadlineResolves_OffWaitsForHost()
    {
        var game = StartChips(challengeSeconds: 10);
        game.Place("A", 1);
        game.Challenge("B", 0);
        var deadline = game.Deadline!.Value;

        _time.Now = deadline - TimeSpan.FromMilliseconds(1);
        Assert.False(game.Tick());
        _time.Now = deadline;
        Assert.True(game.Tick());
        Assert.Equal("B", game.View().Reveal!.TakenBy);

        var off = StartChips(challengeSeconds: 0);
        off.Place("A", 0);
        Assert.Null(off.View().Deadline);
        _time.Now += TimeSpan.FromHours(1);
        Assert.False(off.Tick());
        Assert.Equal(GamePhases.Challenge, off.Phase);
        Assert.Null(off.ResolveChallenges());   // der Spielleiter löst auf
        Assert.Equal(RevealOutcomes.Correct, off.View().Reveal!.Outcome);
        Assert.Equal(RoomErrors.WrongPhase, off.ResolveChallenges());
    }

    [Fact]
    public void Challenge_TurnPlayerLeaves_ChipsBackNextPlayerDraws()
    {
        var game = StartChips();
        var seq = game.View().Draw!.Seq;
        game.Place("A", 1);
        game.Challenge("B", 0);

        game.RemovePlayer("A");

        var view = game.View();
        Assert.Equal(2, Chips(game, "B"));
        Assert.Equal("B", view.Turn);
        Assert.Equal(GamePhases.Guess, view.Phase);
        Assert.Equal(seq + 1, view.Draw!.Seq);
        Assert.Empty(view.Challenges);
    }

    [Fact]
    public void Challenge_UndecidedPlayerLeaves_ResolvesWhenRestDecided()
    {
        var game = StartChips();
        game.Place("A", 1);
        game.Challenge("B", 0);

        game.RemovePlayer("C");

        Assert.Equal(GamePhases.Reveal, game.Phase);
        Assert.Equal("B", game.View().Reveal!.TakenBy);
    }

    [Fact]
    public void SkipSong_CostsChipNewCardSameTurn()
    {
        var game = StartChips(startChips: 1);
        var before = game.View().Draw!;

        Assert.Equal(RoomErrors.NotYourTurn, game.SkipSong("B"));
        Assert.Null(game.SkipSong("A"));

        var view = game.View();
        Assert.Equal("A", view.Turn);
        Assert.Equal(before.Seq + 1, view.Draw!.Seq);
        Assert.NotEqual(before.Card, view.Draw.Card);
        Assert.Null(view.Reveal);
        Assert.Equal(0, Chips(game, "A"));
        Assert.Equal(RoomErrors.NoChips, game.SkipSong("A"));
    }

    [Fact]
    public void BuyCard_ThreeChips_RightPlaceWithoutChallenge()
    {
        Assert.Equal(RoomErrors.NoChips, StartChips(startChips: 2).BuyCard("A"));
        Assert.Equal(RoomErrors.RuleOff, StartChips(startChips: 3, buyCard: false).BuyCard("A"));

        var game = StartChips(startChips: 4);
        Assert.Equal(RoomErrors.NotYourTurn, game.BuyCard("B"));
        Assert.Null(game.BuyCard("A"));

        var view = game.View();
        Assert.Equal(GamePhases.Reveal, view.Phase);
        Assert.Equal(RevealOutcomes.Bought, view.Reveal!.Outcome);
        Assert.Equal(0, view.Reveal.Gap);
        Assert.Equal("A", view.Reveal.TakenBy);
        Assert.Equal([7, 10], Timeline(game, "A"));
        Assert.Equal(1, Chips(game, "A"));
    }

    [Fact]
    public void BuyCard_ReachingTargetWins()
    {
        var game = StartChips(startChips: 3, target: 2);
        game.BuyCard("A");
        Assert.Equal(["A"], game.View().Result!.Winners);
    }

    [Fact]
    public void Bonus_AskedAfterPlacing_ThenChallenge_HostConfirms_CappedAtMax()
    {
        var game = StartChips(startChips: 2, maxChips: 3, bonus: true, challengeSeconds: 20);
        Assert.Equal(RoomErrors.WrongPhase, game.AnswerBonus(true));   // erst nach dem Legen
        game.Place("A", 0);
        var view = game.View();
        Assert.Equal(GamePhases.Bonus, view.Phase);
        Assert.Equal(0, view.PlacedGap);   // alle sehen schon, wo gelegt wurde
        Assert.Null(view.Deadline);        // die Frist zum Anzweifeln läuft erst nach der Antwort
        Assert.Null(view.Bonus);
        Assert.Equal(RoomErrors.WrongPhase, game.Challenge("B", 1));
        Assert.Equal(RoomErrors.WrongPhase, game.ResolveChallenges());
        _time.Now += TimeSpan.FromMinutes(5);
        Assert.False(game.Tick());

        Assert.Null(game.AnswerBonus(true));
        view = game.View();
        Assert.Equal((GamePhases.Challenge, BonusStates.Claimed), (view.Phase, view.Bonus));
        Assert.Equal(_time.Now + TimeSpan.FromSeconds(20), DateTimeOffset.FromUnixTimeMilliseconds(view.Deadline!.Value));
        Assert.Equal(RoomErrors.WrongPhase, game.AnswerBonus(true));
        Assert.Equal(RoomErrors.WrongPhase, game.ConfirmBonus(true));   // erst nach dem Auflösen
        game.ResolveChallenges();
        Assert.Equal(GamePhases.Announce, game.Phase);
        Assert.Equal(RoomErrors.WrongPhase, game.ConfirmBonus(true));   // auch nicht in der Ansage
        game.EndAnnouncement();

        Assert.Null(game.ConfirmBonus(true));
        Assert.Equal(3, Chips(game, "A"));
        Assert.Equal(BonusStates.Confirmed, game.View().Bonus);
        Assert.Equal(RoomErrors.NoBonus, game.ConfirmBonus(true));

        // Nächster Zug: Bonus zurückgesetzt. Mit „Nein“ gibt es nichts anzusagen und nichts zu bestätigen.
        game.NextTurn();
        Assert.Null(game.View().Bonus);
        game.Place("B", 0);
        Assert.Null(game.AnswerBonus(false));
        Assert.Equal(GamePhases.Challenge, game.Phase);
        game.ResolveChallenges();
        Assert.Equal(GamePhases.Reveal, game.Phase);
        Assert.Null(game.View().Bonus);
        Assert.Equal(RoomErrors.NoBonus, game.ConfirmBonus(true));

        // A ist beim Höchstmaß: kein Chip mehr dazu.
        game.NextTurn();
        game.Place("C", 0);
        game.AnswerBonus(false);
        game.ResolveChallenges();
        game.NextTurn();
        game.Place("A", 0);
        game.AnswerBonus(true);
        game.ResolveChallenges();
        game.EndAnnouncement();
        Assert.Null(game.ConfirmBonus(true));
        Assert.Equal(3, Chips(game, "A"));
    }

    [Fact]
    public void Bonus_RejectedOrOff()
    {
        var game = StartChips(bonus: true);
        game.Place("A", 0);
        game.AnswerBonus(true);
        game.ResolveChallenges();
        game.EndAnnouncement();
        Assert.Null(game.ConfirmBonus(false));
        Assert.Equal(BonusStates.Rejected, game.View().Bonus);
        Assert.Equal(2, Chips(game, "A"));

        // Ohne Bonus-Regel keine Frage: gleich zum Anzweifeln.
        var off = StartChips(bonus: false);
        off.Place("A", 0);
        Assert.Equal(GamePhases.Challenge, off.Phase);
        Assert.Equal(RoomErrors.WrongPhase, off.AnswerBonus(true));
    }

    [Fact]
    public void Bonus_AloneInGame_ResolvesAfterAnswer()
    {
        var game = StartChips(bonus: true, players: ["A"]);
        game.Place("A", 0);
        Assert.Equal(GamePhases.Bonus, game.Phase);
        game.AnswerBonus(false);
        Assert.Equal(GamePhases.Reveal, game.Phase);   // niemand zum Anzweifeln
    }

    [Fact]
    public void Announce_AfterChallenges_BeforeReveal_NoDeadline_NothingElse()
    {
        var game = StartChips(turnSeconds: 60, challengeSeconds: 20, bonus: true);
        game.Heard("A", game.View().Draw!.Seq);
        Assert.Equal(RoomErrors.WrongPhase, game.EndAnnouncement());

        game.Place("A", 1);
        game.AnswerBonus(true);
        game.Challenge("B", 0);
        Assert.Null(game.Pass("C"));
        var view = game.View();
        Assert.Equal(GamePhases.Announce, view.Phase);
        Assert.Null(view.Deadline);
        Assert.Null(view.Reveal);
        Assert.Equal(1, view.PlacedGap);
        Assert.Single(view.Challenges);
        Assert.Single(Timeline(game, "A"));   // noch nicht eingeordnet
        Assert.Equal(RoomErrors.WrongPhase, game.ResolveChallenges());
        Assert.Equal(RoomErrors.WrongPhase, game.AnswerBonus(true));
        Assert.Equal(RoomErrors.WrongPhase, game.Discard());
        Assert.Equal(RoomErrors.WrongPhase, game.Skip());
        _time.Now += TimeSpan.FromMinutes(5);
        Assert.False(game.Tick());   // ohne Frist

        Assert.Null(game.EndAnnouncement());
        view = game.View();
        Assert.Equal(GamePhases.Reveal, view.Phase);
        Assert.Equal(1, view.Reveal!.Gap);
        Assert.Single(view.Reveal.Challenges);
        Assert.Equal(BonusStates.Claimed, view.Bonus);
        Assert.Equal(RoomErrors.WrongPhase, game.EndAnnouncement());
    }

    [Fact]
    public void Announce_WithoutClaim_RevealsDirectly()
    {
        var game = StartChips(bonus: true);
        game.Place("A", 0);
        game.AnswerBonus(false);
        game.ResolveChallenges();
        Assert.Equal(GamePhases.Reveal, game.Phase);
    }

    [Fact]
    public void Bonus_TimeoutWithoutQuestion_BuyAsksToo()
    {
        // Zugfrist um: gelegt ist nichts, also keine Frage; aufgelöst wird sofort.
        var timed = StartChips(turnSeconds: 60, bonus: true);
        timed.Heard("A", timed.View().Draw!.Seq);
        _time.Now += TimeSpan.FromSeconds(61);
        Assert.True(timed.Tick());
        Assert.Equal(RevealOutcomes.Timeout, timed.View().Reveal!.Outcome);

        // Kaufen: Frage, dann (mit „Ja“) Ansage, dann aufgelöst; angezweifelt wird nicht.
        var bought = StartChips(startChips: 3, bonus: true);
        bought.BuyCard("A");
        Assert.Equal(GamePhases.Bonus, bought.Phase);
        Assert.Equal(0, Chips(bought, "A"));
        Assert.Null(bought.View().PlacedGap);
        bought.AnswerBonus(true);
        Assert.Equal(GamePhases.Announce, bought.Phase);
        Assert.Single(Timeline(bought, "A"));
        bought.EndAnnouncement();
        Assert.Equal(RevealOutcomes.Bought, bought.View().Reveal!.Outcome);
        Assert.Equal(2, Timeline(bought, "A").Length);

        var plain = StartChips(startChips: 3, bonus: true);
        plain.BuyCard("A");
        plain.AnswerBonus(false);
        Assert.Equal(RevealOutcomes.Bought, plain.View().Reveal!.Outcome);
    }

    [Fact]
    public void Announce_ChallengerLeaves_DoesNotCount()
    {
        var game = StartChips(bonus: true);
        game.Place("A", 1);
        game.AnswerBonus(true);
        game.Challenge("B", 0);
        game.Pass("C");
        game.RemovePlayer("B");
        Assert.Equal(GamePhases.Announce, game.Phase);
        Assert.Empty(game.View().Challenges);
        game.EndAnnouncement();
        Assert.Empty(game.View().Reveal!.Challenges);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bonus_PlayerAtTurnLeaves_NextDraws(bool inAnnouncement)
    {
        var game = StartChips(bonus: true);
        var seq = game.View().Draw!.Seq;
        game.Place("A", 0);
        if (inAnnouncement)
        {
            game.AnswerBonus(true);
            game.ResolveChallenges();
            Assert.Equal(GamePhases.Announce, game.Phase);
        }
        game.RemovePlayer("A");
        var view = game.View();
        Assert.Equal((GamePhases.Guess, "B", seq + 1), (view.Phase, view.Turn, view.Draw!.Seq));
        Assert.Null(view.Bonus);
        Assert.Equal(RoomErrors.WrongPhase, game.EndAnnouncement());
        Assert.Equal(RoomErrors.WrongPhase, game.AnswerBonus(true));
    }

    // ---------- Gemeinsame Wiedergabe (User-Entscheidung 16.10.2026) ----------

    [Fact]
    public void Playback_AutoStart_RunsFromStartSignal()
    {
        var game = Start(["A", "B"]);
        var view = game.View();
        Assert.Equal(new PlaybackView(true, view.Draw!.StartsAt, 0), view.Playback);
    }

    [Fact]
    public void Playback_WithoutAutoStart_WaitsForPlayerAtTurn_OnlyHeControls()
    {
        var auto = false;
        var game = Game.Start(["A", "B"], Deck(10), _time, new ScriptedRandom(), new GameRules(10, TimeSpan.Zero, Lead, Bonus: false), _ => auto);
        Assert.Equal(new PlaybackView(false, null, 0), game.View().Playback);

        Assert.Equal(RoomErrors.OnlyTurnPlays, game.PlaySong("B", 0));   // auch der Spielleiter nicht
        Assert.Null(game.PlaySong("A", 1_500));
        Assert.Equal(new PlaybackView(true, (_time.Now - TimeSpan.FromMilliseconds(1_500)).ToUnixTimeMilliseconds(), 0), game.View().Playback);

        _time.Now += TimeSpan.FromSeconds(10);
        Assert.Equal(RoomErrors.OnlyTurnPlays, game.PauseSong("B", 0));
        Assert.Null(game.PauseSong("A", 11_400));
        Assert.Equal(new PlaybackView(false, null, 11_400), game.View().Playback);
        Assert.Null(game.PauseSong("A", -5));   // nie vor den Anfang
        Assert.Equal(0, game.View().Playback!.Position);

        // Nach dem Auflösen darf er weiter steuern (der Song läuft weiter); der neue Zug fragt erneut.
        Placed(game, "A", 0);
        Assert.Null(game.PlaySong("A", 0));
        auto = true;
        game.NextTurn();
        Assert.True(game.View().Playback!.Playing);
    }

    // ---------- Noch einmal hören und Ein Song je Werk (User-Wunsch 28.10.2026) ----------

    private Game StartPlayback(bool replay) =>
        Game.Start(["A", "B"], Deck(10), _time, new ScriptedRandom(), new GameRules(10, TimeSpan.Zero, Lead, Bonus: false, Replay: replay), _ => false);

    [Fact]
    public void SongEnded_StopsAtStart_ReplayAllowedByDefault()
    {
        var game = StartPlayback(replay: true);
        var seq = game.View().Draw!.Seq;
        Assert.Null(game.PlaySong("A", 0));

        Assert.False(game.SongEnded("B", seq));        // nur für den Spieler am Zug
        Assert.False(game.SongEnded("A", seq + 1));    // veraltete Ziehung
        Assert.True(game.SongEnded("A", seq));
        Assert.Equal(new PlaybackView(false, null, 0, Ended: true), game.View().Playback);
        Assert.False(game.SongEnded("A", seq));        // nur einmal

        Assert.Null(game.PlaySong("A", 0));            // Neustart erlaubt, „zu Ende“ ist damit vorbei
        Assert.True(game.View().Playback!.Playing);
        Assert.Null(game.PauseSong("A", 3_000));
        Assert.False(game.View().Playback!.Ended);
    }

    [Fact]
    public void SongEnded_WithoutReplay_BlocksPlayUntilReveal()
    {
        var game = StartPlayback(replay: false);
        var seq = game.View().Draw!.Seq;
        Assert.Null(game.PlaySong("A", 0));
        Assert.Null(game.PauseSong("A", 5_000));
        Assert.Null(game.PlaySong("A", 5_000));        // Pause und weiter geht
        Assert.True(game.SongEnded("A", seq));

        Assert.Equal(RoomErrors.SongEnded, game.PlaySong("A", 0));
        Assert.False(game.View().Playback!.Playing);

        // Nach dem Auflösen ist das Geheimnis gelüftet: Der Song darf wieder laufen.
        Placed(game, "A", 0);
        Assert.Null(game.PlaySong("A", 0));

        // Der nächste Zug beginnt ohne „zu Ende“.
        game.NextTurn();
        Assert.False(game.View().Playback!.Ended);
        Assert.Null(game.PlaySong("B", 0));
    }

    [Fact]
    public void SongEnded_WithClip_StandsAtClipStart()
    {
        var file = new DeckFile(200_000, null, null, false);
        var deck = Deck(4).Select(c => c with { File = file }).ToArray();
        var game = Game.Start(["A", "B"], deck, _time, new ScriptedRandom(), new GameRules(10, TimeSpan.Zero, Lead, Bonus: false, FileClips: true));
        var draw = game.View().Draw!;
        Assert.True(game.SongEnded(draw.PlayerId, draw.Seq));
        Assert.Equal(draw.Clip!.StartMs, game.View().Playback!.Position);
    }

    [Fact]
    public void OnePerWork_KeepsOneRandomCardPerWork()
    {
        DeckCard Card(int n, string? work) => new("ed", n, $"id{n}", 1990 + n, $"T{n}", $"B{n}", Work: work);
        var deck = new[] { Card(1, "film-a-1990"), Card(2, null), Card(3, "film-a-1990"), Card(4, "serie-b-2000"), Card(5, "film-a-1990"), Card(6, null) };

        // Werk A: drei Karten, gewürfelt wird Index 1 (Karte 3); Werk B: nur eine.
        var kept = GameDeck.OnePerWork(deck, new ScriptedRandom(1, 0));

        Assert.Equal([2, 3, 4, 6], kept.Select(c => c.Number));
    }

    [Fact]
    public void Deck_CarriesWorkKey_AcrossEditions()
    {
        var a = new Card(1, "T1", "A", 1977, "Star Wars", "Film", 1977, false, "100");
        var b = new Card(1, "T2", "A", 1977, "Star Wars", "Film", 1977, false, "200");
        var c = new Card(2, "T3", "A", 1980, null, null, null, false, "300");
        var deck = GameDeck.Build([new Edition("eins", "E1", "Eins", null, "#123456", [a, c]), new Edition("zwei", "E2", "Zwei", null, "#123456", [b])],
            new FixedOverrides(new()));

        Assert.Equal(["film-star-wars-1977", null, "film-star-wars-1977"], deck.Select(d => d.Work));
        Assert.Equal(2, GameDeck.OnePerWork(deck, new ScriptedRandom()).Count);
    }

    [Fact]
    public void Timeline_ShowsWorkName()
    {
        var deck = Deck(10).Select(c => c.Number == 10 ? c with { WorkName = "Star Wars" } : c).ToArray();
        deck[8] = deck[8] with { WorkName = null };

        var view = Start(["A", "B"], deck).View();

        // Ohne Vorgaben ziehen die Startkarten von hinten: A bekommt 10, B 9.
        Assert.Equal("Star Wars", view.Timelines[0].Cards[0].Work);
        Assert.Null(view.Timelines[1].Cards[0].Work);
    }

    [Fact]
    public void Playback_NoneWhenOver()
    {
        var game = Start(["A", "B"]);
        game.End();
        Assert.Null(game.View().Playback);
        Assert.Equal(RoomErrors.WrongPhase, game.PlaySong("A", 0));
    }
}
