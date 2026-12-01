using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.Rooms;

/// <summary>
/// One game in a private room, as the host's phone runs it. It holds the whole game, every hidden card included,
/// checks each player's moves with the rules engine, plays the bots, and after every change hands each real player
/// their own <see cref="GameUpdate"/> through <c>send</c>: the only way anything about the game leaves this class.
/// Who is connected where is the caller's business; here players are just seat numbers.
/// </summary>
/// <remarks>
/// Moves can arrive from the relay on any thread while a bot is thinking, so every change happens under one lock.
/// <c>send</c> is called under that lock, in order, and must not block.
/// </remarks>
public sealed class RoomGame
{
    private readonly object _gate = new();
    private readonly Action<int, GameUpdate> _send;
    private readonly IBot _bot;
    private readonly Random _rng;
    private readonly double _pace;
    private readonly List<LobbySeat> _seats;
    private GameState _state;
    private bool _stopped;
    private int _step;   // bumped for every change sent out

    /// <param name="seats">Who sits where, in turn order. Seats that aren't bots are sent updates.</param>
    /// <param name="number">Which game this is in the room (1 for the first), sent with every update.</param>
    /// <param name="pace">Scales the bots' pauses: 1 plays at human speed, 0 as fast as possible (for tests).</param>
    public RoomGame(IReadOnlyList<LobbySeat> seats, Difficulty difficulty, int dealer, int number,
        Action<int, GameUpdate> send, Random? rng = null, double pace = 1)
    {
        if (seats.Count is < Rules.MinPlayers or > Rules.MaxPlayers)
            throw new ArgumentOutOfRangeException(nameof(seats), $"A game needs {Rules.MinPlayers}–{Rules.MaxPlayers} players.");
        _seats = [.. seats];
        _send = send;
        _rng = rng ?? new Random();
        _bot = BotFactory.Create(difficulty, new Random(_rng.Next()));
        _pace = pace;
        Number = number;
        _state = Rules.NewGame(seats.Count, dealer, _rng);
    }

    public int Number { get; }
    public IReadOnlyList<LobbySeat> Seats => _seats;

    /// <summary>The whole game, hidden cards and all. Never sent anywhere as it is.</summary>
    public GameState State { get { lock (_gate) return _state; } }

    /// <summary>The bot whose move is being worked out, if any; its seat shows "Thinking…".</summary>
    public int? Thinking { get; private set; }

    public bool IsOver => State.Phase == Phase.Over;

    /// <summary>Sends everyone the new deal and sets the bots choosing their face-up cards.</summary>
    public void Start()
    {
        lock (_gate) SendAll([], null);
        PlaceBotCards();
    }

    /// <summary>A real player's move. Returns why it was refused, or null once it's made.</summary>
    public string? Apply(int seat, Move move)
    {
        lock (_gate)
        {
            if (seat < 0 || seat >= _seats.Count) return "You're not in this game.";
            if (_seats[seat].IsBot) return "That seat is a bot's.";
            if (_stopped) return "This game has ended.";
            var result = Rules.Apply(_state, seat, move);
            if (!result.Ok) return result.Error;
            Commit(result, seat);
            return null;
        }
    }

    /// <summary>A real player has left the room mid-game: they forfeit, which ends the game with them as the loser.</summary>
    public void Leave(int seat)
    {
        lock (_gate)
        {
            if (seat < 0 || seat >= _seats.Count || _state.Phase == Phase.Over || _seats[seat].IsBot) return;
            var result = Rules.Apply(_state, seat, new Forfeit());
            if (result.Ok) Commit(result, seat);
        }
    }

    /// <summary>Sends one player their view again, with nothing new to report (after they reconnect).</summary>
    public void Resend(int seat)
    {
        lock (_gate)
            if (seat >= 0 && seat < _seats.Count && !_seats[seat].IsBot) _send(seat, Update(seat, [], null));
    }

    public void ResendAll()
    {
        lock (_gate) SendAll([], null);
    }

    /// <summary>Stops the bots for good, such as when the room closes. Further moves are refused.</summary>
    public void Stop()
    {
        lock (_gate) _stopped = true;
    }

    // ---------- inside the lock ----------

    private void Commit(MoveResult result, int actor)
    {
        _state = result.State;
        Thinking = null;
        SendAll([.. result.Events], actor);
        RunBots();
    }

    private void SendAll(List<GameEvent> events, int? actor)
    {
        _step++;
        for (var seat = 0; seat < _seats.Count; seat++)
            if (!_seats[seat].IsBot) _send(seat, Update(seat, events, actor));
    }

    private GameUpdate Update(int seat, List<GameEvent> events, int? actor) =>
        new(Number, _step, PlayerView.For(_state, seat), events, actor, Thinking, _seats);

    private bool Live(GameState state) => !_stopped && ReferenceEquals(state, _state);

    private Task Pause(int milliseconds) =>
        _pace <= 0 ? Task.CompletedTask : Task.Delay(TimeSpan.FromMilliseconds(milliseconds * _pace));

    // ---------- bots ----------

    /// <summary>
    /// The bots put their face-up cards down one at a time, a random bot each time, as in a solo game, while the real
    /// players choose at their own pace. Each bot is ready once its third card is down.
    /// </summary>
    private async void PlaceBotCards()
    {
        while (true)
        {
            int wait;
            lock (_gate) wait = 450 + _rng.Next(350);   // Random isn't safe across threads, so only touched under the lock
            await Pause(wait);
            lock (_gate)
            {
                if (_stopped || _state.Phase != Phase.ChoosingFaceUp) return;
                var waiting = Enumerable.Range(0, _seats.Count).Where(s => _seats[s].IsBot && !_state.Players[s].IsReady).ToList();
                if (waiting.Count == 0) return;

                var seat = waiting[_rng.Next(waiting.Count)];
                if (_bot.ChooseMove(_state, seat) is not { } move) continue;
                var result = Rules.Apply(_state, seat, move);
                if (result.Ok && _bot.ChooseMove(result.State, seat) is Ready ready && Rules.Apply(result.State, seat, ready) is { Ok: true } readied)
                    result = readied with { Events = [.. result.Events, .. readied.Events] };
                if (result.Ok) Commit(result, seat);
            }
            if (_pace <= 0) await Task.Yield();   // at full speed, still let real players' moves in between
        }
    }

    /// <summary>
    /// If it's a bot's turn: show it thinking, work out its move on a background thread (a Hard bot imagines hundreds
    /// of games) while it pauses for 1.1–1.7 s, then play it. Called under the lock; the waiting happens outside it.
    /// </summary>
    private async void RunBots()
    {
        var state = _state;
        if (_stopped || state.Phase != Phase.Playing || !_seats[state.Current].IsBot) return;
        var seat = state.Current;
        Thinking = seat;
        SendAll([], null);

        var bot = _bot;
        var thinking = Task.Run(() => bot.ChooseMove(state, seat));
        // Always carries on later, off the lock and on a background thread, even if both are already done.
        await Task.WhenAll(thinking, Pause(1100 + _rng.Next(600) + (state.PlayPile.Count >= 6 ? 400 : 0))).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        lock (_gate)
        {
            if (!Live(state)) return;   // the game moved on (someone left) or ended meanwhile
            if (thinking.Result is not { } move) { Thinking = null; return; }
            var result = Rules.Apply(state, seat, move);
            // Bots draw back up straight after playing, with no second pause.
            if (result.State is { MustDraw: true } drawing && drawing.Current == seat)
            {
                var drawn = Rules.Apply(drawing, seat, new Draw());
                result = drawn with { Events = [.. result.Events, .. drawn.Events] };
            }
            Commit(result, seat);
        }
    }
}
