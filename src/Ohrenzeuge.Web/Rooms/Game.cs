namespace Ohrenzeuge.Web.Rooms;

/// <summary>Regeln eines Spiels aus den Raumeinstellungen: Zielzahl, Zugfrist (<see cref="TimeSpan.Zero"/> = aus), Vorlauf.</summary>
public sealed record GameRules(int Target, TimeSpan TurnTime, TimeSpan PlayLead)
{
    public static GameRules From(RoomSettings settings, RoomOptions options) =>
        new(settings.Target, TimeSpan.FromSeconds(settings.TurnSeconds), options.PlayLead);
}

/// <summary>
/// Spielablauf eines Raums (SPEC 17.4, Schritte 10c/10d): Reihenfolge, Zeitleisten mit Startkarte, Ziehen reihum,
/// Legen, Zugfrist, Auflösen, Sieg. Ohne SignalR und ohne eigenes Lock (<see cref="RoomManager"/> ruft nur unter seinem
/// Lock auf), Zeit über <see cref="TimeProvider"/>, Zufall über <see cref="IGameRandom"/>, damit sich alles mit xUnit
/// festnageln lässt.
/// <para>
/// Ein Zug: <see cref="GamePhases.Guess"/> (Song läuft, der Spieler am Zug legt) → <see cref="GamePhases.Reveal"/>
/// (aufgelöst, der Song läuft weiter) → <see cref="NextTurn"/>. Das Spiel endet in <see cref="GamePhases.Over"/>.
/// Methoden mit Rückgabe <c>string?</c> liefern eine Kennung aus <see cref="RoomErrors"/> oder <c>null</c> = erledigt.
/// </para>
/// </summary>
public sealed class Game
{
    private readonly TimeProvider _time;
    private readonly IGameRandom _random;
    private readonly GameRules _rules;
    private readonly List<DeckCard> _stack;
    private readonly List<string> _order;
    private readonly Dictionary<string, List<DeckCard>> _timelines = new(StringComparer.Ordinal);
    private int _turn;
    private int _seq;
    private Drawn? _current;
    private string _phase = GamePhases.Guess;
    private RevealView? _reveal;
    private GameResultView? _result;
    private int? _selection;
    private DateTimeOffset? _heardAt;   // Ton beim Spieler am Zug; erst dann läuft die Zugfrist

    private sealed record Drawn(DeckCard Card, string PlayerId, int Seq, DateTimeOffset StartsAt);

    private Game(TimeProvider time, IGameRandom random, GameRules rules, IEnumerable<DeckCard> deck, IEnumerable<string> players)
    {
        _time = time;
        _random = random;
        _rules = rules;
        _stack = [.. deck];
        _order = [.. players];
    }

    /// <summary>Mindestens eine Startkarte je Spieler und eine Karte zum Ziehen.</summary>
    public static int CardsNeeded(int players) => players + 1;

    /// <summary>
    /// Lost die Reihenfolge aus, gibt jedem eine aufgedeckte Startkarte als Beginn seiner Zeitleiste und zieht die
    /// erste Karte für den ersten Spieler. Der Aufrufer prüft vorher <see cref="CardsNeeded"/>.
    /// </summary>
    public static Game Start(IReadOnlyList<string> players, IReadOnlyList<DeckCard> deck, TimeProvider time, IGameRandom random, GameRules rules)
    {
        if (players.Count == 0 || deck.Count < CardsNeeded(players.Count))
            throw new ArgumentException("Zu wenige Spieler oder Karten.");
        var game = new Game(time, random, rules, deck, players);
        game.Shuffle();
        foreach (var player in game._order)
            game._timelines[player] = [game.Take()!];
        game.DrawFor(game._order[0]);
        return game;
    }

    /// <summary>Spieler am Zug, <c>null</c> ohne Spieler.</summary>
    public string? Turn => _order.Count > 0 ? _order[_turn] : null;

    /// <summary>Wer nach <see cref="Turn"/> drankommt.</summary>
    public string? NextPlayer => _order.Count > 0 ? _order[(_turn + 1) % _order.Count] : null;

    /// <summary>Wessen Karte gerade aufgelöst ist; darf in <see cref="GamePhases.Reveal"/> „Nächster Zug“ tippen.</summary>
    public string? RevealedFor => _reveal?.PlayerId;

    public string Phase => _phase;

    /// <summary>Die aktuelle Karte, <c>null</c> = Stapel leer. Nur für den Server, nie an die Geräte.</summary>
    public DeckCard? Current => _current?.Card;

    public int CardsLeft => _stack.Count;

    /// <summary>
    /// Ende der Zugfrist (SPEC 17.6: ab Songstart). Sie läuft erst, wenn das Gerät des Spielers am Zug Ton meldet
    /// (<see cref="Heard"/>); Vorbereiten, verweigerter Autostart und „Hören“ kosten also keine Zeit.
    /// <c>null</c> ohne Frist, vor dem Ton oder außerhalb von <see cref="GamePhases.Guess"/>.
    /// </summary>
    public DateTimeOffset? Deadline =>
        _phase == GamePhases.Guess && _heardAt is { } heard && _rules.TurnTime > TimeSpan.Zero ? heard + _rules.TurnTime : null;

    /// <summary>
    /// Das Gerät des Spielers am Zug hört Ziehung <paramref name="seq"/>: Ab jetzt läuft die Zugfrist. Nur die erste
    /// Meldung zählt (neu laden startet die Frist nicht neu). <c>true</c>, wenn sich etwas geändert hat.
    /// </summary>
    public bool Heard(string playerId, int seq)
    {
        if (_phase != GamePhases.Guess || _current is not { } c || c.Seq != seq || playerId != Turn || _heardAt is not null)
            return false;
        _heardAt = _time.GetUtcNow();
        return true;
    }

    /// <summary>
    /// Der Spieler am Zug legt die verdeckte Karte in Lücke <paramref name="gap"/> seiner Zeitleiste (0 = vor der
    /// ersten Karte, Anzahl = nach der letzten). Richtig, wenn die Nachbarn nicht später bzw. früher sind; ein gleiches
    /// Jahr daneben zählt also auf beiden Seiten (SPEC 17.6). Richtig → die Karte bleibt, falsch → sie ist weg. Danach
    /// ist aufgelöst; wer die Zielzahl erreicht, gewinnt.
    /// </summary>
    public string? Place(string playerId, int gap)
    {
        if (_phase != GamePhases.Guess || _current is null)
            return RoomErrors.WrongPhase;
        if (playerId != Turn)
            return RoomErrors.NotYourTurn;
        var line = _timelines[playerId];
        if (gap < 0 || gap > line.Count)
            return RoomErrors.InvalidGap;

        var card = _current.Card;
        var correct = (gap == 0 || line[gap - 1].Year <= card.Year) && (gap == line.Count || card.Year <= line[gap].Year);
        if (correct)
            line.Insert(gap, card);
        Resolve(correct ? RevealOutcomes.Correct : RevealOutcomes.Wrong, gap);
        if (correct && line.Count >= _rules.Target)
            Finish(GameEndReasons.Target, [playerId]);
        return null;
    }

    /// <summary>
    /// Der Spieler am Zug überlegt laut (SPEC 17.10): gewählte, noch nicht gelegte Lücke, <c>null</c> = keine. Alle
    /// sehen sie; verraten wird dabei nichts über den Song.
    /// </summary>
    public string? Select(string playerId, int? gap)
    {
        if (_phase != GamePhases.Guess || _current is null)
            return RoomErrors.WrongPhase;
        if (playerId != Turn)
            return RoomErrors.NotYourTurn;
        if (gap is { } g && (g < 0 || g > _timelines[playerId].Count))
            return RoomErrors.InvalidGap;
        _selection = gap;
        return null;
    }

    /// <summary>Zugfrist abgelaufen: Die Karte ist weg, aufgelöst wird trotzdem. <c>true</c>, wenn sich etwas geändert hat.</summary>
    public bool Tick()
    {
        if (Deadline is not { } deadline || _time.GetUtcNow() < deadline)
            return false;
        Resolve(RevealOutcomes.Timeout, null);
        return true;
    }

    /// <summary>Karte verwerfen (SPEC 17.6): neue Karte, derselbe Spieler. Nur vor dem Legen.</summary>
    public string? Discard()
    {
        if (_phase != GamePhases.Guess || Turn is not { } player)
            return RoomErrors.WrongPhase;
        DrawFor(player);
        return null;
    }

    /// <summary>Zug überspringen (Spielleiter, SPEC 17.6): Die Karte ist weg, ohne Auflösung; der Nächste zieht.</summary>
    public string? Skip()
    {
        if (_phase != GamePhases.Guess)
            return RoomErrors.WrongPhase;
        NextTurn();
        return null;
    }

    /// <summary>Spielleiter beendet das Spiel: ohne Sieger.</summary>
    public string? End()
    {
        if (_phase == GamePhases.Over)
            return RoomErrors.WrongPhase;
        Finish(GameEndReasons.Host, []);
        return null;
    }

    /// <summary>
    /// Der nächste Spieler in der Reihenfolge ist am Zug und bekommt eine neue Karte. Ist der Stapel leer, endet das
    /// Spiel; es gewinnt, wer die meisten Karten hat (Gleichstand möglich).
    /// </summary>
    public bool NextTurn()
    {
        if (_order.Count == 0 || _phase == GamePhases.Over)
            return false;
        _turn = (_turn + 1) % _order.Count;
        return DrawFor(_order[_turn]);
    }

    /// <summary>
    /// Spieler verlässt das Spiel (verlassen oder entfernt), seine Zeitleiste mit ihm. War er vor dem Legen am Zug,
    /// ist der Nächste dran und bekommt eine neue Karte; die alte ist verbraucht. Nach dem Auflösen geht es mit
    /// <see cref="NextTurn"/> beim Spieler nach ihm weiter.
    /// </summary>
    public void RemovePlayer(string playerId)
    {
        var index = _order.IndexOf(playerId);
        if (index < 0)
            return;
        var wasTurn = index == _turn;
        _order.RemoveAt(index);
        _timelines.Remove(playerId);
        if (_order.Count == 0)
        {
            _turn = 0;
            _current = null;
            return;
        }
        if (index < _turn)
            _turn--;
        if (!wasTurn)
            return;
        if (_phase == GamePhases.Guess)
        {
            _turn %= _order.Count;
            DrawFor(_order[_turn]);
        }
        else
        {
            // _turn zeigt schon auf den Nachfolger; NextTurn zählt eins weiter.
            _turn = (index - 1 + _order.Count) % _order.Count;
        }
    }

    public GameView View() => new(
        [.. _order],
        Turn,
        _phase,
        _order.Select(Timeline).ToArray(),
        _current is { } c
            ? new DrawView(c.Seq, c.PlayerId, c.Card.Edition, c.Card.Number, c.Card.AppleId, c.StartsAt.ToUnixTimeMilliseconds())
            : null,
        _stack.Count,
        Deadline?.ToUnixTimeMilliseconds(),
        _reveal,
        _result,
        _phase == GamePhases.Guess ? _selection : null);

    // Zeitleisten sind aufgedeckt (SPEC 17.4): Jahr, Titel und Interpret dürfen an alle.
    private TimelineView Timeline(string playerId) => new(playerId,
        _timelines[playerId].Select(c => new TimelineCardView(c.Edition, c.Number, c.Year, c.Title, c.Artist)).ToArray());

    // Erst hier gehen Jahr, Titel und Interpret der gezogenen Karte an die Geräte (SPEC 17.5).
    private void Resolve(string outcome, int? gap)
    {
        var c = _current!;
        _reveal = new RevealView(c.Seq, c.PlayerId, c.Card.Edition, c.Card.Number, c.Card.AppleId,
            c.Card.Year, c.Card.Title, c.Card.Artist, gap, outcome);
        _phase = GamePhases.Reveal;
        _selection = null;
    }

    private void Finish(string reason, IReadOnlyList<string> winners)
    {
        _phase = GamePhases.Over;
        _result = new GameResultView(reason, winners);
    }

    // Fisher-Yates mit dem eingespeisten Zufall.
    private void Shuffle()
    {
        for (var i = _order.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
    }

    private bool DrawFor(string player)
    {
        var card = Take();
        _seq++;
        _current = card is null ? null : new Drawn(card, player, _seq, _time.GetUtcNow() + _rules.PlayLead);
        _heardAt = null;
        _reveal = null;
        _selection = null;
        if (card is null)
        {
            var most = _order.Max(p => _timelines[p].Count);
            Finish(GameEndReasons.DeckEmpty, _order.Where(p => _timelines[p].Count == most).ToArray());
            return false;
        }
        _phase = GamePhases.Guess;
        return true;
    }

    // Gezogene Karten verlassen den Stapel: Im Raum kommt keine Karte zweimal.
    private DeckCard? Take()
    {
        if (_stack.Count == 0)
            return null;
        var index = _random.Next(_stack.Count);
        var card = _stack[index];
        _stack[index] = _stack[^1];
        _stack.RemoveAt(_stack.Count - 1);
        return card;
    }
}
