namespace Ohrenzeuge.Web.Rooms;

/// <summary>
/// Regeln eines Spiels aus den Raumeinstellungen: Zielzahl, Zugfrist und Frist zum Anzweifeln (<see cref="TimeSpan.Zero"/>
/// = aus), Vorlauf, Chips zu Beginn und höchstens, Karte kaufen und Bonus an/aus (SPEC 17.6).
/// </summary>
public sealed record GameRules(
    int Target,
    TimeSpan TurnTime,
    TimeSpan PlayLead,
    TimeSpan ChallengeTime = default,
    int StartChips = 2,
    int MaxChips = 5,
    bool BuyCard = true,
    bool Bonus = true,
    bool FileClips = false,
    bool Replay = true)
{
    public const int ChallengeCost = 1;
    public const int SkipSongCost = 1;
    public const int BuyCardCost = 3;
    public const int BonusChips = 1;

    /// <summary>Länge des Zufallsstücks bei Dateien und der Rand am Anfang und Ende, der nie läuft (SPEC 18.6).</summary>
    public const int ClipMs = 30_000;
    public const int ClipMarginMs = 5_000;

    /// <summary>
    /// <c>FileClips</c>: Regel „Nur 30-Sekunden-Vorschau“ – Datei-Karten spielen ein Zufallsstück (SPEC 18.6).
    /// <c>Replay</c>: Ein zu Ende gelaufener Song darf vor dem Auflösen noch einmal starten.
    /// </summary>
    public static GameRules From(RoomSettings settings, RoomOptions options) =>
        new(settings.Target, TimeSpan.FromSeconds(settings.TurnSeconds), options.PlayLead,
            TimeSpan.FromSeconds(settings.ChallengeSeconds), settings.StartChips, settings.MaxChips, settings.BuyCard, settings.Bonus,
            settings.AlwaysPreview, settings.Replay);

    /// <summary>
    /// Zufälliges 30-Sekunden-Stück, nie in den ersten und letzten 5 s: Start gleichverteilt in [5 s, Dauer − 35 s].
    /// Unter 40 s von 5 s bis Dauer − 5 s, unter 15 s <c>null</c> (ganzer Song).
    /// </summary>
    public static ClipView? Clip(int durationMs, IGameRandom random)
    {
        if (durationMs < 3 * ClipMarginMs)
            return null;
        if (durationMs < ClipMs + 2 * ClipMarginMs)
            return new ClipView(ClipMarginMs, durationMs - ClipMarginMs);
        var start = ClipMarginMs + random.Next(durationMs - ClipMs - 2 * ClipMarginMs + 1);
        return new ClipView(start, start + ClipMs);
    }
}

/// <summary>
/// Spielablauf eines Raums (SPEC 17.4, Schritte 10c–10e): Reihenfolge, Zeitleisten mit Startkarte, Ziehen reihum,
/// Legen, Zugfrist, Anzweifeln, Auflösen, Chips, Sieg. Ohne SignalR und ohne eigenes Lock (<see cref="RoomManager"/>
/// ruft nur unter seinem Lock auf), Zeit über <see cref="TimeProvider"/>, Zufall über <see cref="IGameRandom"/>, damit
/// sich alles mit xUnit festnageln lässt.
/// <para>
/// Ein Zug: <see cref="GamePhases.Guess"/> (Song läuft, der Spieler am Zug legt) → <see cref="GamePhases.Bonus"/>
/// (nur mit der Bonus-Regel: das Spiel fragt ihn, ob er Titel und Interpret kennt) → <see cref="GamePhases.Challenge"/>
/// (gelegt; die anderen zweifeln an oder tippen „Kein Zweifel“) → <see cref="GamePhases.Reveal"/> (aufgelöst, der Song
/// läuft weiter) → <see cref="NextTurn"/>. Hat er mit „Ja“ geantwortet, kommt vor dem Auflösen
/// <see cref="GamePhases.Announce"/>: Er sagt Titel und Interpret an, bis er oder der Spielleiter
/// <see cref="EndAnnouncement"/> tippt. Kaufen und eine abgelaufene Zugfrist lösen ohne Anzweifeln auf. Das Spiel
/// endet in <see cref="GamePhases.Over"/>. Methoden mit Rückgabe <c>string?</c> liefern eine Kennung aus
/// <see cref="RoomErrors"/> oder <c>null</c> = erledigt.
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
    private readonly Dictionary<string, int> _chips = new(StringComparer.Ordinal);
    private readonly List<ChallengeView> _challenges = [];   // Reihenfolge des Eingangs
    private readonly List<string> _passed = [];
    private int _turn;
    private int _seq;
    private Drawn? _current;
    private string _phase = GamePhases.Guess;
    private RevealView? _reveal;
    private GameResultView? _result;
    private int? _selection;
    private DateTimeOffset? _heardAt;          // Ton beim Spieler am Zug; erst dann läuft die Zugfrist
    private int? _placedGap;                   // nur in Challenge
    private DateTimeOffset? _challengeEndsAt;  // nur in Challenge mit Frist
    private string? _bonus;
    private Action? _afterAnnouncement;        // nur in Announce: das aufgeschobene Auflösen
    private Action? _afterBonus;               // nur in Bonus: weiter nach der Antwort (Anzweifeln bzw. Kauf auflösen)
    private readonly Func<string, bool> _autoStart;    // Startet der Song für diesen Spieler am Zug von selbst?
    private bool _playing;                     // Abspielstand der aktuellen Karte für alle Geräte
    private DateTimeOffset _playStart;         // wenn _playing: Zeitpunkt der Position 0
    private TimeSpan _playPosition;            // wenn angehalten: Position
    private bool _ended;                       // Song (bzw. Zufallsstück) dieser Ziehung ist zu Ende gelaufen

    // Token: Zufallswert der Datei-Adresse dieser Ziehung (SPEC 18.6), Clip: das Zufallsstück; beide null bei Apple-Karten.
    private sealed record Drawn(DeckCard Card, string PlayerId, int Seq, DateTimeOffset StartsAt, string? Token, ClipView? Clip);

    private Game(TimeProvider time, IGameRandom random, GameRules rules, IEnumerable<DeckCard> deck, IEnumerable<string> players,
        Func<string, bool>? autoStart)
    {
        _autoStart = autoStart ?? (_ => true);
        _time = time;
        _random = random;
        _rules = rules;
        _stack = [.. deck];
        _order = [.. players];
    }

    /// <summary>Mindestens eine Startkarte je Spieler und eine Karte zum Ziehen.</summary>
    public static int CardsNeeded(int players) => players + 1;

    /// <summary>
    /// Lost die Reihenfolge aus, gibt jedem eine aufgedeckte Startkarte als Beginn seiner Zeitleiste und die Chips zu
    /// Beginn und zieht die erste Karte für den ersten Spieler. Der Aufrufer prüft vorher <see cref="CardsNeeded"/>.
    /// </summary>
    /// <param name="autoStart">
    /// Wird bei jeder Ziehung mit dem Spieler am Zug gefragt: <c>true</c> = der Song startet zum Startsignal von selbst
    /// auf allen Geräten, <c>false</c> = er wartet auf <see cref="PlaySong"/> des Spielers am Zug. Ohne Angabe immer
    /// von selbst.
    /// </param>
    public static Game Start(IReadOnlyList<string> players, IReadOnlyList<DeckCard> deck, TimeProvider time, IGameRandom random,
        GameRules rules, Func<string, bool>? autoStart = null)
    {
        if (players.Count == 0 || deck.Count < CardsNeeded(players.Count))
            throw new ArgumentException("Zu wenige Spieler oder Karten.");
        var game = new Game(time, random, rules, deck, players, autoStart);
        game.Shuffle();
        foreach (var player in game._order)
        {
            game._timelines[player] = [game.Take()!];
            game._chips[player] = rules.StartChips;
        }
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

    /// <summary>Token der Datei-Adresse der aktuellen Ziehung, <c>null</c> bei Apple-Karten oder leerem Stapel.</summary>
    public string? AudioToken => _current?.Token;

    /// <summary>Ist die aktuelle Karte aufgelöst? Erst dann ist ihr Cover abrufbar (SPEC 18.5).</summary>
    public bool CurrentRevealed => _current is not null && _reveal?.Seq == _current.Seq;

    /// <summary>Adresse der Datei bzw. des Covers einer Ziehung; relativ wie alle Adressen der App.</summary>
    public static string AudioUrl(string token) => $"api/rooms/audio/{token}";

    public int CardsLeft => _stack.Count;

    public int ChipsOf(string playerId) => _chips.GetValueOrDefault(playerId);

    /// <summary>
    /// In <see cref="GamePhases.Guess"/> das Ende der Zugfrist (SPEC 17.6: ab Songstart). Sie läuft erst, wenn das Gerät
    /// des Spielers am Zug Ton meldet (<see cref="Heard"/>); Vorbereiten, verweigerter Autostart und „Hören“ kosten also
    /// keine Zeit. In <see cref="GamePhases.Challenge"/> das Ende der Frist zum Anzweifeln (ab dem Legen).
    /// <c>null</c> ohne Frist, vor dem Ton oder in anderen Phasen.
    /// </summary>
    public DateTimeOffset? Deadline => _phase switch
    {
        GamePhases.Guess when _heardAt is { } heard && _rules.TurnTime > TimeSpan.Zero => heard + _rules.TurnTime,
        GamePhases.Challenge => _challengeEndsAt,
        _ => null,
    };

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
    /// ersten Karte, Anzahl = nach der letzten). Aufgelöst wird noch nicht: Erst dürfen die anderen anzweifeln
    /// (<see cref="GamePhases.Challenge"/>; nur wer einen Chip hat, muss entscheiden).
    /// </summary>
    public string? Place(string playerId, int gap)
    {
        if (TurnActionError(playerId) is { } error)
            return error;
        if (gap < 0 || gap > _timelines[playerId].Count)
            return RoomErrors.InvalidGap;

        _placedGap = gap;
        _selection = null;
        AskBonus(OpenChallenge);
        return null;
    }

    // Anzweifeln öffnen; die Frist läuft ab jetzt (nach der Bonus-Frage).
    private void OpenChallenge()
    {
        _phase = GamePhases.Challenge;
        _challengeEndsAt = _rules.ChallengeTime > TimeSpan.Zero ? _time.GetUtcNow() + _rules.ChallengeTime : null;
        if (AllDecided())   // niemand sonst mehr im Spiel oder keiner hat einen Chip
            ResolveChallenges();
    }

    // Nach dem Legen bzw. Kaufen fragt das Spiel den Spieler am Zug, ob er Titel und Interpret kennt (User-Entscheidung
    // 2026-10-20, ersetzt den Knopf „Ich kenne …“). Ohne Bonus-Regel geht es gleich weiter.
    private void AskBonus(Action next)
    {
        if (!_rules.Bonus)
        {
            next();
            return;
        }
        _afterBonus = next;
        _phase = GamePhases.Bonus;
    }

    /// <summary>
    /// Der Spieler am Zug überlegt laut (SPEC 17.10): gewählte, noch nicht gelegte Lücke, <c>null</c> = keine. Alle
    /// sehen sie; verraten wird dabei nichts über den Song.
    /// </summary>
    public string? Select(string playerId, int? gap)
    {
        if (TurnActionError(playerId) is { } error)
            return error;
        if (gap is { } g && (g < 0 || g > _timelines[playerId].Count))
            return RoomErrors.InvalidGap;
        _selection = gap;
        return null;
    }

    /// <summary>
    /// Anzweifeln (SPEC 17.4, 1 Chip): Ein anderer Spieler wählt eine andere Lücke in der Zeitleiste des Spielers am
    /// Zug. Jeder einmal, jede Lücke nur einmal; wer zuerst kommt, wählt zuerst (Reihenfolge des Eingangs unter dem
    /// Lock des <see cref="RoomManager"/>). Der Chip ist sofort weg. Haben alle anderen entschieden, wird aufgelöst.
    /// </summary>
    public string? Challenge(string playerId, int gap)
    {
        if (DecisionError(playerId) is { } error)
            return error;
        if (gap < 0 || gap > _timelines[Turn!].Count)
            return RoomErrors.InvalidGap;
        if (gap == _placedGap || _challenges.Any(c => c.Gap == gap))
            return RoomErrors.GapTaken;
        if (_chips[playerId] < GameRules.ChallengeCost)
            return RoomErrors.NoChips;

        _chips[playerId] -= GameRules.ChallengeCost;
        _challenges.Add(new ChallengeView(playerId, gap));
        if (AllDecided())
            ResolveChallenges();
        return null;
    }

    /// <summary>„Kein Zweifel“. Haben alle anderen entschieden, wird sofort aufgelöst.</summary>
    public string? Pass(string playerId)
    {
        if (DecisionError(playerId) is { } error)
            return error;
        _passed.Add(playerId);
        if (AllDecided())
            ResolveChallenges();
        return null;
    }

    /// <summary>
    /// Anzweifeln beenden und auflösen (alle haben entschieden, die Frist ist um oder der Spielleiter tippt „Auflösen“).
    /// Richtig gelegt → die Karte bleibt beim Spieler am Zug. Falsch → sie geht an den ersten Anzweifler mit richtiger
    /// Lücke (bei gleichen Jahren können zwei Lücken richtig sein) und kommt sortiert in seine Zeitleiste, sonst ist sie
    /// weg. Wer die Karte bekommt und damit die Zielzahl erreicht, gewinnt.
    /// </summary>
    public string? ResolveChallenges()
    {
        if (_phase != GamePhases.Challenge || _current is null || Turn is null)
            return RoomErrors.WrongPhase;
        Conclude(SettleChallenges);
        return null;
    }

    private void SettleChallenges()
    {
        var player = Turn!;
        var card = _current.Card;
        var line = _timelines[player];
        var gap = _placedGap!.Value;
        var results = _challenges.Select(c => new ChallengeResultView(c.PlayerId, c.Gap, Fits(line, c.Gap, card))).ToArray();

        string? taker = null;
        if (Fits(line, gap, card))
        {
            line.Insert(gap, card);
            taker = player;
        }
        else if (results.FirstOrDefault(c => c.Correct) is { } winner)
        {
            InsertSorted(_timelines[winner.PlayerId], card);
            taker = winner.PlayerId;
        }
        Resolve(taker == player ? RevealOutcomes.Correct : RevealOutcomes.Wrong, gap, taker, results);
        if (taker is not null && _timelines[taker].Count >= _rules.Target)
            Finish(GameEndReasons.Target, [taker]);
    }

    /// <summary>Song überspringen (1 Chip, SPEC 17.6): neue Karte, der Spieler bleibt am Zug.</summary>
    public string? SkipSong(string playerId)
    {
        if (TurnActionError(playerId) is { } error)
            return error;
        if (_chips[playerId] < GameRules.SkipSongCost)
            return RoomErrors.NoChips;
        _chips[playerId] -= GameRules.SkipSongCost;
        DrawFor(playerId);
        return null;
    }

    /// <summary>Karte kaufen (3 Chips, SPEC 17.4): Statt zu legen kommt die Karte an die richtige Stelle, ohne Anzweifeln.</summary>
    public string? BuyCard(string playerId)
    {
        if (TurnActionError(playerId) is { } error)
            return error;
        if (!_rules.BuyCard)
            return RoomErrors.RuleOff;
        if (_chips[playerId] < GameRules.BuyCardCost)
            return RoomErrors.NoChips;
        _chips[playerId] -= GameRules.BuyCardCost;
        _selection = null;
        AskBonus(() => Conclude(() =>
        {
            var gap = InsertSorted(_timelines[playerId], _current!.Card);
            Resolve(RevealOutcomes.Bought, gap, playerId, []);
            if (_timelines[playerId].Count >= _rules.Target)
                Finish(GameEndReasons.Target, [playerId]);
        }));
        return null;
    }

    /// <summary>
    /// Antwort auf „Kennst du Titel und Interpret?“ in <see cref="GamePhases.Bonus"/> (wer antworten darf, prüft der
    /// <see cref="RoomManager"/>). Ja: angesagt wird erst in <see cref="GamePhases.Announce"/> nach dem Anzweifeln,
    /// direkt vor dem Auflösen (User-Entscheidung 16.10.2026: Titel und Interpret helfen sonst den Anzweiflern).
    /// Danach geht es weiter wie ohne Frage.
    /// </summary>
    public string? AnswerBonus(bool knows)
    {
        if (_phase != GamePhases.Bonus || _afterBonus is not { } next)
            return RoomErrors.WrongPhase;
        _afterBonus = null;
        if (knows)
            _bonus = BonusStates.Claimed;
        next();
        return null;
    }

    /// <summary>
    /// Ansage fertig (Spieler am Zug oder Spielleiter, prüft der <see cref="RoomManager"/>): jetzt wird aufgelöst, so
    /// wie es vor der Ansage feststand (Anzweifeln, Kauf oder abgelaufene Zugfrist).
    /// </summary>
    public string? EndAnnouncement()
    {
        if (_phase != GamePhases.Announce || _afterAnnouncement is not { } resolve)
            return RoomErrors.WrongPhase;
        _afterAnnouncement = null;
        resolve();
        return null;
    }

    // Vor jedem Auflösen: Ist der Bonus angesagt, kommt erst der Schritt Announce ohne Frist, aufgelöst wird danach.
    private void Conclude(Action resolve)
    {
        if (_bonus != BonusStates.Claimed)
        {
            resolve();
            return;
        }
        _afterAnnouncement = resolve;
        _phase = GamePhases.Announce;
    }

    /// <summary>
    /// Nur der Spieler am Zug startet den Song für alle (User-Entscheidung 16.10.2026, damit alle möglichst gleichzeitig
    /// hören), auch nach einer Pause. <paramref name="positionMs"/> = Stelle, an der sein Gerät gerade loslegt; die
    /// anderen Geräte steigen an der passenden Stelle ein. Bis zum nächsten Zug in jeder Phase außer dem Spielende.
    /// <paramref name="delayed"/>: Auftrag von einem Gerät ohne Ton (SPEC 20.1, Ton nur beim Spielleiter); der Song
    /// startet erst nach dem Vorlauf, damit das Gerät mit Ton ihn vorbereiten kann.
    /// </summary>
    public string? PlaySong(string playerId, long positionMs, bool delayed = false)
    {
        if (PlaybackError(playerId) is { } error)
            return error;
        if (_ended && !_rules.Replay && _reveal is null)
            return RoomErrors.SongEnded;
        _ended = false;
        _playing = true;
        _playStart = _time.GetUtcNow() + (delayed ? _rules.PlayLead : TimeSpan.Zero) - TimeSpan.FromMilliseconds(Math.Max(0, positionMs));
        return null;
    }

    /// <summary>Nur der Spieler am Zug hält den Song für alle an, bei <paramref name="positionMs"/>.</summary>
    public string? PauseSong(string playerId, long positionMs)
    {
        if (PlaybackError(playerId) is { } error)
            return error;
        _playing = false;
        _playPosition = TimeSpan.FromMilliseconds(Math.Max(0, positionMs));
        return null;
    }

    /// <summary>
    /// Das Gerät, das den Ton für den Spieler am Zug spielt, meldet das Ende der Ziehung <paramref name="seq"/>: Der
    /// Song steht für alle wieder am Anfang (bzw. am Anfang des Zufallsstücks). Ohne <see cref="GameRules.Replay"/>
    /// startet ihn danach bis zum Auflösen niemand mehr. Veraltete Ziehung oder schon gemeldet: <c>false</c>.
    /// </summary>
    public bool SongEnded(string playerId, int seq)
    {
        if (PlaybackError(playerId) is not null || _current!.Seq != seq || _ended)
            return false;
        _ended = true;
        _playing = false;
        _playPosition = TimeSpan.FromMilliseconds(_current.Clip?.StartMs ?? 0);
        return true;
    }

    private string? PlaybackError(string playerId)
    {
        if (_phase == GamePhases.Over || _current is null)
            return RoomErrors.WrongPhase;
        return playerId == Turn ? null : RoomErrors.OnlyTurnPlays;
    }

    /// <summary>
    /// Der Spielleiter bestätigt den Bonus nach dem Auflösen oder lehnt ihn ab: +1 Chip, nie über das Höchstmaß.
    /// Entscheidet er bis zum nächsten Zug nicht, verfällt der Bonus.
    /// </summary>
    public string? ConfirmBonus(bool confirmed)
    {
        if (_phase != GamePhases.Reveal)
            return RoomErrors.WrongPhase;
        if (_bonus != BonusStates.Claimed || _reveal is not { } reveal)
            return RoomErrors.NoBonus;
        _bonus = confirmed ? BonusStates.Confirmed : BonusStates.Rejected;
        if (confirmed && _chips.TryGetValue(reveal.PlayerId, out var chips))
            _chips[reveal.PlayerId] = Math.Min(_rules.MaxChips, chips + GameRules.BonusChips);
        return null;
    }

    /// <summary>
    /// Der Spielleiter gibt einem Spieler Chips oder nimmt welche weg (User-Wunsch 2026-10-23: Fehlbedienung
    /// ausgleichen, eigene Sonderregeln), jederzeit bis zum Spielende, nie unter 0 und nie über das Höchstmaß. Wer
    /// beim Anzweifeln dadurch keinen Chip mehr hat, muss nicht mehr entscheiden; wer einen bekommt, darf noch.
    /// </summary>
    public string? AdjustChips(string playerId, int delta)
    {
        if (_phase == GamePhases.Over)
            return RoomErrors.WrongPhase;
        if (!_chips.TryGetValue(playerId, out var chips))
            return RoomErrors.UnknownPlayer;
        var target = chips + delta;
        if (delta == 0 || target < 0 || target > _rules.MaxChips)
            return RoomErrors.ChipLimit;
        _chips[playerId] = target;
        if (_phase == GamePhases.Challenge && AllDecided())
            ResolveChallenges();
        return null;
    }

    /// <summary>
    /// Frist abgelaufen. Zugfrist: Die Karte ist weg, aufgelöst wird trotzdem (ohne Anzweifeln, gelegt ist ja nichts).
    /// Frist zum Anzweifeln: auflösen. <c>true</c>, wenn sich etwas geändert hat.
    /// </summary>
    public bool Tick()
    {
        if (Deadline is not { } deadline || _time.GetUtcNow() < deadline)
            return false;
        if (_phase == GamePhases.Challenge)
            ResolveChallenges();
        else
            Conclude(() => Resolve(RevealOutcomes.Timeout, null, null, []));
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
    /// Spieler verlässt das Spiel (verlassen oder entfernt), seine Zeitleiste und Chips mit ihm. War er vor dem
    /// Auflösen am Zug, ist der Nächste dran und bekommt eine neue Karte; die alte ist verbraucht, und wer sie schon
    /// angezweifelt hat, bekommt seinen Chip zurück. Geht ein Anzweifler, zählt sein Zweifel nicht mehr. Nach dem
    /// Auflösen geht es mit <see cref="NextTurn"/> beim Spieler nach ihm weiter.
    /// </summary>
    public void RemovePlayer(string playerId)
    {
        var index = _order.IndexOf(playerId);
        if (index < 0)
            return;
        var wasTurn = index == _turn;
        _order.RemoveAt(index);
        _timelines.Remove(playerId);
        _chips.Remove(playerId);
        _challenges.RemoveAll(c => c.PlayerId == playerId);
        _passed.Remove(playerId);
        if (_order.Count == 0)
        {
            _turn = 0;
            _current = null;
            return;
        }
        if (index < _turn)
            _turn--;
        if (!wasTurn)
        {
            if (_phase == GamePhases.Challenge && AllDecided())
                ResolveChallenges();
            return;
        }
        if (_phase is GamePhases.Guess or GamePhases.Bonus or GamePhases.Challenge or GamePhases.Announce)
        {
            foreach (var challenge in _challenges)
                _chips[challenge.PlayerId] += GameRules.ChallengeCost;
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
            ? new DrawView(c.Seq, c.PlayerId, c.Card.Edition, c.Card.Number, c.Token is null ? c.Card.AppleId : null,
                c.StartsAt.ToUnixTimeMilliseconds(), c.Token is null ? null : AudioUrl(c.Token), c.Clip)
            : null,
        _stack.Count,
        Deadline?.ToUnixTimeMilliseconds(),
        _reveal,
        _result,
        _phase == GamePhases.Guess ? _selection : null,
        AfterPlacing ? _placedGap : null,
        AfterPlacing ? [.. _challenges] : [],
        AfterPlacing ? [.. _passed] : [],
        _bonus,
        _current is null || _phase == GamePhases.Over
            ? null
            : _playing
                ? new PlaybackView(true, _playStart.ToUnixTimeMilliseconds(), 0)
                : new PlaybackView(false, null, (long)_playPosition.TotalMilliseconds, _ended));

    // Gelegt, aber noch nicht aufgelöst: Die Ansage zeigt weiter, wo gelegt und angezweifelt wurde.
    private bool AfterPlacing => _phase is GamePhases.Bonus or GamePhases.Challenge or GamePhases.Announce;

    // Zeitleisten sind aufgedeckt (SPEC 17.4): Jahr, Titel und Interpret dürfen an alle. Die gelegte, noch nicht
    // aufgelöste Karte steht nicht darin, nur ihre Lücke (GameView.PlacedGap).
    private TimelineView Timeline(string playerId) => new(playerId,
        _timelines[playerId].Select(c => new TimelineCardView(c.Edition, c.Number, c.Year, c.Title, c.Artist, c.WorkName)).ToArray(),
        _chips.GetValueOrDefault(playerId));

    // Passt die Karte in Lücke gap? Die linke Nachbarkarte darf nicht später, die rechte nicht früher sein; ein
    // gleiches Jahr daneben zählt also auf beiden Seiten (SPEC 17.6).
    private static bool Fits(List<DeckCard> line, int gap, DeckCard card) =>
        (gap == 0 || line[gap - 1].Year <= card.Year) && (gap == line.Count || card.Year <= line[gap].Year);

    // An die richtige Stelle (hinter Karten mit gleichem Jahr); liefert die Lücke.
    private static int InsertSorted(List<DeckCard> line, DeckCard card)
    {
        var gap = line.FindIndex(c => c.Year > card.Year);
        if (gap < 0)
            gap = line.Count;
        line.Insert(gap, card);
        return gap;
    }

    private string? TurnActionError(string playerId)
    {
        if (_phase != GamePhases.Guess || _current is null)
            return RoomErrors.WrongPhase;
        return playerId == Turn ? null : RoomErrors.NotYourTurn;
    }

    private string? DecisionError(string playerId)
    {
        if (_phase != GamePhases.Challenge || _current is null)
            return RoomErrors.WrongPhase;
        if (playerId == Turn)
            return RoomErrors.OwnCard;
        if (!_chips.ContainsKey(playerId))
            return RoomErrors.UnknownPlayer;
        if (_passed.Contains(playerId) || _challenges.Any(c => c.PlayerId == playerId))
            return RoomErrors.AlreadyDecided;
        return null;
    }

    // Alle außer dem Spieler am Zug haben angezweifelt oder „Kein Zweifel“ getippt. Wer keinen Chip hat, muss nicht
    // entscheiden (User-Entscheidung 2026-10-23, ersetzt „der Schritt kommt immer“); haben alle anderen keine Chips,
    // wird gleich aufgelöst.
    private bool AllDecided() =>
        _order.Where(p => p != Turn).All(p => _passed.Contains(p) || _challenges.Any(c => c.PlayerId == p)
            || _chips[p] < GameRules.ChallengeCost);

    // Erst hier gehen Jahr, Titel und Interpret der gezogenen Karte an die Geräte (SPEC 17.5).
    private void Resolve(string outcome, int? gap, string? takenBy, IReadOnlyList<ChallengeResultView> challenges)
    {
        var c = _current!;
        var file = c.Token is null ? null : c.Card.File;
        _reveal = new RevealView(c.Seq, c.PlayerId, c.Card.Edition, c.Card.Number, c.Card.AppleId,
            c.Card.Year, c.Card.Title, c.Card.Artist, gap, outcome, takenBy, challenges,
            file is not null, file?.Album, file?.ReleaseYear, file is { HasCover: true } ? AudioUrl(c.Token!) + "/cover" : null);
        _phase = GamePhases.Reveal;
        ClearChallenge();
    }

    private void ClearChallenge()
    {
        _selection = null;
        _placedGap = null;
        _challengeEndsAt = null;
        _challenges.Clear();
        _passed.Clear();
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
        var clip = card?.File is { } file && _rules.FileClips ? GameRules.Clip(file.DurationMs, _random) : null;
        _current = card is null ? null : new Drawn(card, player, _seq, _time.GetUtcNow() + _rules.PlayLead,
            card.File is null ? null : NewToken(), clip);
        _heardAt = null;
        _reveal = null;
        _bonus = null;
        _afterAnnouncement = null;
        _afterBonus = null;
        // Die Position zählt ab Song-Anfang; mit Zufallsstück steht sie zum Startsignal an dessen Anfang.
        var clipStart = TimeSpan.FromMilliseconds(clip?.StartMs ?? 0);
        _playing = card is not null && _autoStart(player);
        _playStart = (_current?.StartsAt ?? default) - clipStart;
        _playPosition = clipStart;
        _ended = false;
        ClearChallenge();
        if (card is null)
        {
            var most = _order.Max(p => _timelines[p].Count);
            Finish(GameEndReasons.DeckEmpty, _order.Where(p => _timelines[p].Count == most).ToArray());
            return false;
        }
        _phase = GamePhases.Guess;
        return true;
    }

    // 128 Bit Zufall, Base64url: nicht erratbar, nur bis zur nächsten Ziehung gültig (SPEC 18.6).
    private static string NewToken() =>
        Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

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
