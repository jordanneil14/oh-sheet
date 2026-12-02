using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.Rooms;

/// <summary>
/// One game in a private room, as the host's phone runs it. It holds the whole game, every hidden card included,
/// checks each player's moves with the rules engine, plays the bots, and after every change hands each real player
/// their own <see cref="GameUpdate"/> through <c>send</c>: the only way anything about the game leaves this class
/// (besides <see cref="Backup"/>, for the backup host). Who is connected where is the caller's business; here
/// players are just seat numbers.
/// </summary>
/// <remarks>
/// <para>Real players are never kicked. A turn left too long (<see cref="TurnTime"/>) is played by an Easy bot, that
/// turn only. A player who loses their connection is <see cref="LobbySeat.Away"/> for <see cref="AwayGrace"/>, then a
/// bot stands in for them until they come back. A player who leaves has a bot stand in for the rest of the game.</para>
/// <para>Moves can arrive from the relay on any thread while a bot is thinking, so every change happens under one
/// lock. <c>send</c> and <c>changed</c> are called under that lock, in order, and must not block.</para>
/// </remarks>
public sealed class RoomGame
{
    /// <summary>How long a player has for a turn online before an Easy bot plays it for them.</summary>
    public static readonly TimeSpan TurnTime = TimeSpan.FromSeconds(30);
    /// <summary>How long everyone has to choose their face-up cards online.</summary>
    public static readonly TimeSpan ChooseTime = TimeSpan.FromSeconds(30);
    /// <summary>How long a player who lost their connection has to come back before a bot stands in for them.</summary>
    public static readonly TimeSpan AwayGrace = TimeSpan.FromSeconds(60);

    private readonly object _gate = new();
    private readonly Action<int, GameUpdate> _send;
    private readonly Action? _changed;
    private readonly IBot _bot;
    private readonly EasyBot _timeout;   // plays a timed-out turn
    private readonly Random _rng;
    private readonly double _pace;
    private readonly TimeProvider _time;
    private readonly List<LobbySeat> _seats;
    private readonly List<string?> _tokens;
    private readonly HashSet<int> _standIn = [];
    private readonly Dictionary<int, CancellationTokenSource> _away = [];
    private GameState _state;
    private bool _stopped;
    private bool _placing;
    private int _step;   // bumped for every change sent out
    private DateTimeOffset _chooseBy;
    private DateTimeOffset? _deadline;
    private CancellationTokenSource? _timer;

    /// <param name="seats">Who sits where, in turn order. Seats that aren't bots are sent updates.</param>
    /// <param name="tokens">Who each seat belongs to (a player's token; null for a bot), kept for <see cref="Backup"/>.</param>
    /// <param name="number">Which game this is in the room (1 for the first), sent with every update.</param>
    /// <param name="changed">Called after every change, so the host can send the backup host a fresh <see cref="Backup"/>.</param>
    /// <param name="pace">Scales the bots' pauses: 1 plays at human speed, 0 as fast as possible (for tests).</param>
    /// <param name="time">The clock for timers and pauses; tests pass a fake one.</param>
    public RoomGame(IReadOnlyList<LobbySeat> seats, IReadOnlyList<string?> tokens, Difficulty difficulty, int dealer, int number,
        Action<int, GameUpdate> send, Action? changed = null, Random? rng = null, double pace = 1, TimeProvider? time = null)
        : this(seats, tokens, difficulty, number, 0, null, send, changed, rng, pace, time)
    {
        _state = Rules.NewGame(seats.Count, dealer, _rng);
    }

    private RoomGame(IReadOnlyList<LobbySeat> seats, IReadOnlyList<string?> tokens, Difficulty difficulty, int number, int step,
        GameState? state, Action<int, GameUpdate> send, Action? changed, Random? rng, double pace, TimeProvider? time)
    {
        if (seats.Count is < Rules.MinPlayers or > Rules.MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(seats), $"A game needs {Rules.MinPlayers}–{Rules.MaxPlayers} players.");
        if (tokens.Count != seats.Count) throw new ArgumentException("One token per seat.", nameof(tokens));
        _seats = [.. seats.Select(s => s with { Away = false, StandIn = false })];
        _tokens = [.. tokens];
        _send = send;
        _changed = changed;
        _rng = rng ?? new Random();
        _bot = BotFactory.Create(difficulty, new Random(_rng.Next()));
        _timeout = new EasyBot(new Random(_rng.Next()));
        _pace = pace;
        _time = time ?? TimeProvider.System;
        Difficulty = difficulty;
        Number = number;
        _step = step;
        _state = state!;
    }

    /// <summary>
    /// Carries on a game from the backup host's copy, after the host left. The players in <paramref name="away"/>
    /// (the old host) have a bot stand in for them until they come back.
    /// </summary>
    public static RoomGame Resume(GameBackup backup, Difficulty difficulty, IEnumerable<string?> away,
        Action<int, GameUpdate> send, Action? changed = null, Random? rng = null, double pace = 1, TimeProvider? time = null)
    {
        var game = new RoomGame(backup.Seats, backup.Tokens, difficulty, backup.Number, backup.Step, backup.State,
            send, changed, rng, pace, time);
        foreach (var seat in backup.StandIns) game._standIn.Add(seat);
        foreach (var token in away)
            if (token is not null && game._tokens.IndexOf(token) is >= 0 and var seat) game._standIn.Add(seat);
        return game;
    }

    public int Number { get; }
    public Difficulty Difficulty { get; }
    public IReadOnlyList<LobbySeat> Seats => _seats;
    public IReadOnlyList<string?> Tokens => _tokens;

    /// <summary>The whole game, hidden cards and all. Never sent anywhere as it is, except to the backup host.</summary>
    public GameState State { get { lock (_gate) return _state; } }

    /// <summary>The bot whose move is being worked out, if any; its seat shows "Thinking…".</summary>
    public int? Thinking { get; private set; }

    public bool IsOver => State.Phase == Phase.Over;

    /// <summary>The seat of the player with <paramref name="token"/>, or -1 if they're not in this game.</summary>
    public int SeatOf(string? token) => token is null ? -1 : _tokens.IndexOf(token);

    /// <summary>Whether a bot is playing <paramref name="seat"/>'s cards: a bot's seat, or a player who left or is long gone.</summary>
    public bool PlaysItself(int seat)
    {
        lock (_gate) return BotPlays(seat);
    }

    /// <summary>The game as it stands, for the backup host to take over from.</summary>
    public GameBackup Backup()
    {
        lock (_gate) return new GameBackup(Number, _step, _state, [.. _seats], [.. _tokens], [.. _standIn]);
    }

    /// <summary>Sends everyone the deal (or, after a takeover, the table as it stands) and sets the bots going.</summary>
    public void Start()
    {
        lock (_gate)
        {
            _chooseBy = _time.GetUtcNow() + ChooseTime;
            Timers();
            SendAll([], null);
            PlaceBotCards();
            RunBots();
        }
    }

    /// <summary>A real player's move. Returns why it was refused, or null once it's made.</summary>
    public string? Apply(int seat, Move move)
    {
        if (move is Forfeit) { Leave(seat); return null; }   // online, leaving hands your cards to a bot
        lock (_gate)
        {
            if (seat < 0 || seat >= _seats.Count) return "You're not in this game.";
            if (_seats[seat].IsBot) return "That seat is a bot's.";
            if (_stopped) return "This game has ended.";
            var result = Rules.Apply(_state, seat, move);
            if (!result.Ok) return result.Error;
            _standIn.Remove(seat);   // a player a bot stood in for takes their seat back by playing
            Commit(result, seat);
            return null;
        }
    }

    /// <summary>A player leaves the game on purpose: a bot plays their cards from now on, and the game carries on.</summary>
    public void Leave(int seat)
    {
        lock (_gate)
        {
            if (!IsPlayer(seat) || _state.Phase == Phase.Over) return;
            StopAway(seat);
            _standIn.Add(seat);
            Changed();
        }
    }

    /// <summary>A player lost their connection: their seat waits <see cref="AwayGrace"/>, then a bot stands in.</summary>
    public void Disconnected(int seat)
    {
        lock (_gate)
        {
            if (!IsPlayer(seat) || _state.Phase == Phase.Over || _standIn.Contains(seat) || _away.ContainsKey(seat)) return;
            var cts = new CancellationTokenSource();
            _away[seat] = cts;
            Changed();
            WaitForReturn(seat, cts.Token);
        }
    }

    /// <summary>A player is back (reconnected, or rejoined after a takeover): they have their seat back.</summary>
    public void Reconnected(int seat)
    {
        lock (_gate)
        {
            if (!IsPlayer(seat)) return;
            StopAway(seat);
            _standIn.Remove(seat);
            if (_state.Phase != Phase.Over) Changed();
            else _send(seat, Update(seat, [], null, SeatsNow()));
        }
    }

    /// <summary>Sends one player their view again, with nothing new to report (after they reconnect).</summary>
    public void Resend(int seat)
    {
        lock (_gate)
            if (IsPlayer(seat)) _send(seat, Update(seat, [], null, SeatsNow()));
    }

    public void ResendAll()
    {
        lock (_gate) SendAll([], null);
    }

    /// <summary>Stops the bots and timers for good, such as when the room closes. Further moves are refused.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _stopped = true;
            _timer?.Cancel();
            foreach (var cts in _away.Values) cts.Cancel();
        }
    }

    // ---------- inside the lock ----------

    private bool IsPlayer(int seat) => seat >= 0 && seat < _seats.Count && !_seats[seat].IsBot;
    private bool BotPlays(int seat) => _seats[seat].IsBot || _standIn.Contains(seat);

    private void Commit(MoveResult result, int actor)
    {
        _state = result.State;
        Thinking = null;
        Timers();
        SendAll([.. result.Events], actor);
        RunBots();
    }

    /// <summary>Who plays a seat changed: tell everyone, and let the bots carry on if it's now theirs to play.</summary>
    private void Changed()
    {
        Timers();
        SendAll([], null);
        PlaceBotCards();
        RunBots();
    }

    private void SendAll(List<GameEvent> events, int? actor)
    {
        _step++;
        var seats = SeatsNow();
        for (var seat = 0; seat < _seats.Count; seat++)
            if (!_seats[seat].IsBot) _send(seat, Update(seat, events, actor, seats));
        _changed?.Invoke();
    }

    private List<LobbySeat> SeatsNow() =>
        [.. _seats.Select((s, i) => s with { Away = _away.ContainsKey(i), StandIn = _standIn.Contains(i) })];

    private GameUpdate Update(int seat, List<GameEvent> events, int? actor, List<LobbySeat> seats) =>
        new(Number, _step, PlayerView.For(_state, seat), events, actor, Thinking, seats,
            _deadline is { } d ? Math.Max(0, (d - _time.GetUtcNow()).TotalSeconds) : null);

    private bool Live(GameState state) => !_stopped && ReferenceEquals(state, _state);

    private void StopAway(int seat)
    {
        if (_away.Remove(seat, out var cts)) cts.Cancel();
    }

    private Task Pause(int milliseconds) =>
        _pace <= 0 ? Task.CompletedTask : Task.Delay(TimeSpan.FromMilliseconds(milliseconds * _pace), _time);

    // ---------- timers ----------

    /// <summary>
    /// Sets the clock running for whoever has to act now: all real players still choosing face-up cards (one shared
    /// deadline), or the real player whose turn it is. A new turn starts a fresh 30 seconds.
    /// </summary>
    private void Timers()
    {
        _timer?.Cancel();
        _timer = null;
        _deadline = null;
        if (_stopped) return;

        DateTimeOffset? until = _state.Phase switch
        {
            Phase.ChoosingFaceUp when Enumerable.Range(0, _seats.Count).Any(s => !BotPlays(s) && !_state.Players[s].IsReady) => _chooseBy,
            Phase.Playing when !BotPlays(_state.Current) => _time.GetUtcNow() + TurnTime,
            _ => null,
        };
        if (until is not { } deadline) return;
        _deadline = deadline;
        var cts = _timer = new CancellationTokenSource();
        TimeOut(_state, deadline - _time.GetUtcNow(), cts.Token);
    }

    private async void TimeOut(GameState state, TimeSpan after, CancellationToken cancelled)
    {
        try { await Task.Delay(after < TimeSpan.Zero ? TimeSpan.Zero : after, _time, cancelled).ConfigureAwait(ConfigureAwaitOptions.ForceYielding); }
        catch (OperationCanceledException) { return; }

        lock (_gate)
        {
            if (cancelled.IsCancellationRequested || _stopped) return;
            if (_state.Phase == Phase.ChoosingFaceUp)
            {
                // Out of time choosing: the cards are put face up for anyone who hasn't finished, and they're ready.
                foreach (var seat in Enumerable.Range(0, _seats.Count).Where(s => !BotPlays(s) && !_state.Players[s].IsReady).ToList())
                {
                    for (var tries = 0; tries < 8 && !_state.Players[seat].IsReady; tries++)
                    {
                        if (_timeout.ChooseMove(_state, seat) is not { } move || Rules.Apply(_state, seat, move) is not { Ok: true } placed) break;
                        Commit(placed, seat);
                    }
                }
                return;
            }
            if (!Live(state) || _state.Phase != Phase.Playing) return;
            var current = _state.Current;
            if (_timeout.ChooseMove(_state, current) is { } play) Commit(WithDraw(Rules.Apply(_state, current, play), current), current);
        }
    }

    /// <summary>A player who lost their connection hasn't come back in time: a bot stands in for them.</summary>
    private async void WaitForReturn(int seat, CancellationToken cancelled)
    {
        try { await Task.Delay(AwayGrace, _time, cancelled).ConfigureAwait(ConfigureAwaitOptions.ForceYielding); }
        catch (OperationCanceledException) { return; }

        lock (_gate)
        {
            if (cancelled.IsCancellationRequested || _stopped || !_away.Remove(seat)) return;
            if (_state.Phase == Phase.Over) return;
            _standIn.Add(seat);
            Changed();
        }
    }

    // ---------- bots ----------

    /// <summary>
    /// The bots put their face-up cards down one at a time, a random bot each time, as in a solo game, while the real
    /// players choose at their own pace. Each bot is ready once its third card is down. One loop at a time.
    /// </summary>
    private async void PlaceBotCards()
    {
        if (_placing || _state.Phase != Phase.ChoosingFaceUp) return;
        _placing = true;
        try
        {
            while (true)
            {
                int wait;
                lock (_gate) wait = 450 + _rng.Next(350);   // Random isn't safe across threads, so only touched under the lock
                await Pause(wait).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
                lock (_gate)
                {
                    if (_stopped || _state.Phase != Phase.ChoosingFaceUp) return;
                    var waiting = Enumerable.Range(0, _seats.Count).Where(s => BotPlays(s) && !_state.Players[s].IsReady).ToList();
                    if (waiting.Count == 0) return;

                    var seat = waiting[_rng.Next(waiting.Count)];
                    if (_bot.ChooseMove(_state, seat) is not { } move) continue;
                    var result = Rules.Apply(_state, seat, move);
                    if (result.Ok && _bot.ChooseMove(result.State, seat) is Ready ready && Rules.Apply(result.State, seat, ready) is { Ok: true } readied)
                        result = readied with { Events = [.. result.Events, .. readied.Events] };
                    if (result.Ok) Commit(result, seat);
                }
            }
        }
        finally
        {
            lock (_gate) _placing = false;
        }
    }

    /// <summary>
    /// If a bot is to play now: show it thinking, work out its move on a background thread (a Hard bot imagines
    /// hundreds of games) while it pauses for 1.1–1.7 s, then play it. Called under the lock; the waiting happens
    /// outside it.
    /// </summary>
    private async void RunBots()
    {
        var state = _state;
        if (_stopped || state.Phase != Phase.Playing || !BotPlays(state.Current) || Thinking == state.Current) return;
        var seat = state.Current;
        Thinking = seat;
        SendAll([], null);

        var bot = _bot;
        var thinking = Task.Run(() => bot.ChooseMove(state, seat));
        // Always carries on later, off the lock and on a background thread, even if both are already done.
        await Task.WhenAll(thinking, Pause(1100 + _rng.Next(600) + (state.PlayPile.Count >= 6 ? 400 : 0))).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        lock (_gate)
        {
            if (!Live(state)) return;   // the game moved on (someone played) or ended meanwhile
            if (!BotPlays(seat) || thinking.Result is not { } move)
            {
                // The player took their seat back while the bot was thinking.
                Thinking = null;
                SendAll([], null);
                return;
            }
            Commit(WithDraw(Rules.Apply(state, seat, move), seat), seat);
        }
    }

    /// <summary>Bots (and timed-out turns) draw back up straight after playing, every card at once, with no second pause.</summary>
    private static MoveResult WithDraw(MoveResult result, int seat)
    {
        while (result is { Ok: true, State: { MustDraw: true } drawing } && drawing.Current == seat)
        {
            var drawn = Rules.Apply(drawing, seat, new Draw());
            result = drawn with { Events = [.. result.Events, .. drawn.Events] };
        }
        return result;
    }
}
