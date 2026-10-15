namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Spielablauf eines Raums (SPEC 17.4, Schritt 10c): Reihenfolge, Startkarten, Ziehen reihum, Karte verwerfen.
/// Ohne SignalR und ohne eigenes Lock (<see cref="RoomManager"/> ruft nur unter seinem Lock auf), Zeit über
/// <see cref="TimeProvider"/>, Zufall über <see cref="IGameRandom"/>, damit sich alles mit xUnit festnageln lässt.
/// </summary>
public sealed class Game
{
    private readonly TimeProvider _time;
    private readonly IGameRandom _random;
    private readonly TimeSpan _playLead;
    private readonly List<DeckCard> _stack;
    private readonly List<string> _order;
    private readonly Dictionary<string, DeckCard> _startCards = new(StringComparer.Ordinal);
    private int _turn;
    private int _seq;
    private Drawn? _current;

    private sealed record Drawn(DeckCard Card, string PlayerId, int Seq, DateTimeOffset StartsAt);

    private Game(TimeProvider time, IGameRandom random, TimeSpan playLead, IEnumerable<DeckCard> deck, IEnumerable<string> players)
    {
        _time = time;
        _random = random;
        _playLead = playLead;
        _stack = [.. deck];
        _order = [.. players];
    }

    /// <summary>Mindestens eine Startkarte je Spieler und eine Karte zum Ziehen.</summary>
    public static int CardsNeeded(int players) => players + 1;

    /// <summary>
    /// Lost die Reihenfolge aus, gibt jedem eine aufgedeckte Startkarte und zieht die erste Karte für den ersten
    /// Spieler. Der Aufrufer prüft vorher <see cref="CardsNeeded"/>.
    /// </summary>
    public static Game Start(IReadOnlyList<string> players, IReadOnlyList<DeckCard> deck, TimeProvider time, IGameRandom random, TimeSpan playLead)
    {
        if (players.Count == 0 || deck.Count < CardsNeeded(players.Count))
            throw new ArgumentException("Zu wenige Spieler oder Karten.");
        var game = new Game(time, random, playLead, deck, players);
        game.Shuffle();
        foreach (var player in game._order)
            game._startCards[player] = game.Take()!;
        game.DrawFor(game._order[0]);
        return game;
    }

    /// <summary>Spieler am Zug, <c>null</c> ohne Spieler.</summary>
    public string? Turn => _order.Count > 0 ? _order[_turn] : null;

    /// <summary>Die aktuelle Karte, <c>null</c> = Stapel leer. Nur für den Server (Auflösen in 10d), nie an die Geräte.</summary>
    public DeckCard? Current => _current?.Card;

    public int CardsLeft => _stack.Count;

    /// <summary>Karte verwerfen (SPEC 17.6): neue Karte, derselbe Spieler. <c>false</c>, wenn der Stapel leer ist.</summary>
    public bool Discard() => Turn is { } player && DrawFor(player);

    /// <summary>Der nächste Spieler in der Reihenfolge ist am Zug und bekommt eine neue Karte.</summary>
    public bool NextTurn()
    {
        if (_order.Count == 0)
            return false;
        _turn = (_turn + 1) % _order.Count;
        return DrawFor(_order[_turn]);
    }

    /// <summary>
    /// Spieler verlässt das Spiel (verlassen oder entfernt). War er am Zug, ist der Nächste dran und bekommt eine
    /// neue Karte; die alte ist verbraucht.
    /// </summary>
    public void RemovePlayer(string playerId)
    {
        var index = _order.IndexOf(playerId);
        if (index < 0)
            return;
        var wasTurn = index == _turn;
        _order.RemoveAt(index);
        _startCards.Remove(playerId);
        if (_order.Count == 0)
        {
            _turn = 0;
            _current = null;
            return;
        }
        if (index < _turn)
            _turn--;
        if (wasTurn)
        {
            _turn %= _order.Count;
            DrawFor(_order[_turn]);
        }
    }

    public GameView View() => new(
        [.. _order],
        Turn,
        _order.Select(StartCard).ToArray(),
        _current is { } c
            ? new DrawView(c.Seq, c.PlayerId, c.Card.Edition, c.Card.Number, c.Card.AppleId, c.StartsAt.ToUnixTimeMilliseconds())
            : null,
        _stack.Count);

    // Startkarten sind aufgedeckt (SPEC 17.4): Jahr, Titel und Interpret dürfen an alle.
    private StartCardView StartCard(string playerId)
    {
        var card = _startCards[playerId];
        return new StartCardView(playerId, card.Edition, card.Number, card.Year, card.Title, card.Artist);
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
        _current = card is null ? null : new Drawn(card, player, _seq, _time.GetUtcNow() + _playLead);
        return card is not null;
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
