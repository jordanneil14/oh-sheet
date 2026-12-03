using OhSheet.Engine;
using OhSheet.Rooms;

namespace OhSheet.App.Services;

/// <summary>
/// What the table screen needs from a game, solo or online: this player's view, who sits where, the banner, and a way
/// to make a move. The screen never sees more than this player is allowed to.
/// </summary>
public interface ITable
{
    PlayerView? View { get; }
    IReadOnlyList<Seat> Seats { get; }
    string Banner { get; }
    string? Toast { get; }
    /// <summary>The bot whose move is being worked out, if any.</summary>
    int? Thinking { get; }
    /// <summary>The online turn timer (or face-up timer) for whoever must act now; null when there is none.</summary>
    TurnTimer? Timer { get; }
    /// <summary>The emotes showing now, over the seats that sent them (online only).</summary>
    IReadOnlyDictionary<int, Emote> Emotes { get; }
    /// <summary>Whether this table has emotes: online games do, solo games against bots don't.</summary>
    bool CanEmote { get; }
    /// <summary>Sends one of the quick emotes (<see cref="Rooms.Emotes.All"/>) to everyone at the table.</summary>
    void SendEmote(string id);
    event Action? Changed;

    /// <summary>
    /// Makes a move. Returns false if it was refused here and then (the reason shows as a toast). Online, a guest's
    /// move goes to the host and returns true; if the host refuses it the toast shows when the answer arrives.
    /// </summary>
    bool Try(Move move);
}

/// <summary>A countdown: when it runs out (on this phone's clock) and how long it was in all.</summary>
public sealed record TurnTimer(DateTime EndsAt, double TotalSeconds);

/// <summary>
/// An online game as this phone shows it, built only from the <see cref="GameUpdate"/>s the host sends it. The host's
/// own phone fills it the same way, from the updates its game hands to its own seat.
/// </summary>
public sealed class RoomTable : ITable
{
    private readonly Func<Move, string?> _send;
    private readonly Action? _dealt;
    private readonly Action<string>? _emote;
    private readonly Dictionary<int, Emote> _emotes = [];
    private readonly Dictionary<int, CancellationTokenSource> _emoteTimers = [];
    private CancellationTokenSource? _toastTimer;

    /// <param name="send">Makes or sends a move; returns a reason if it was refused straight away.</param>
    /// <param name="dealt">Called once when this phone is dealt into a new game (it counts towards the free games).</param>
    /// <param name="emote">Sends an emote (to the host, or from the host to everyone).</param>
    public RoomTable(Func<Move, string?> send, Action? dealt = null, Action<string>? emote = null)
    {
        _send = send;
        _dealt = dealt;
        _emote = emote;
    }

    public PlayerView? View { get; private set; }
    public IReadOnlyList<Seat> Seats { get; private set; } = [];
    public string Banner { get; private set; } = "";
    public string? Toast { get; private set; }
    public int? Thinking { get; private set; }
    public TurnTimer? Timer { get; private set; }
    public IReadOnlyDictionary<int, Emote> Emotes => _emotes;
    public bool CanEmote => _emote is not null && View is not null;
    /// <summary>Which game in the room this is (see <see cref="GameUpdate.Number"/>); 0 before the first deal.</summary>
    public int Number { get; private set; }
    private int Step { get; set; }
    public bool InProgress => View is { Phase: not Phase.Over };

    public event Action? Changed;

    public void Apply(GameUpdate update)
    {
        // A late message from the game before, or overtaken by a newer one from this game.
        if (update.Number < Number || (update.Number == Number && update.Step < Step)) return;
        var fresh = update.Number != Number || View is null;
        if (update.Number > Number && update.View.Phase != Phase.Over) _dealt?.Invoke();
        Number = update.Number;
        Step = update.Step;
        View = update.View;
        Thinking = update.Thinking;
        Seats = [.. update.Seats.Select(s => new Seat(s.Name, AvatarLook.Decode(s.Look), s.IsBot, s.Away, s.StandIn))];
        Timer = Countdown(update, Timer);
        // An update with nothing new (a bot starting to think) keeps the banner as it was.
        if (fresh || update.Events.Count > 0)
            Banner = TableText.Banner(View, [.. Seats.Select(s => s.Name)], update.Events, update.Actor);
        if (update.Events.Any(e => e is PileBurned)) SoloGame.Buzz();
        Changed?.Invoke();
    }

    /// <summary>
    /// The timer from an update, on this phone's clock. Updates that only show a bot thinking keep the same deadline, so
    /// the ring isn't restarted unless the deadline really moved.
    /// </summary>
    private static TurnTimer? Countdown(GameUpdate update, TurnTimer? current)
    {
        if (update.SecondsLeft is not { } left) return null;
        var ends = DateTime.UtcNow.AddSeconds(left);
        if (current is not null && Math.Abs((current.EndsAt - ends).TotalSeconds) < 1) return current;
        var total = update.View.Phase == Phase.ChoosingFaceUp ? RoomGame.ChooseTime : RoomGame.TurnTime;
        return new TurnTimer(ends, total.TotalSeconds);
    }

    public bool Try(Move move)
    {
        if (View is null) return false;
        if (_send(move) is not { } error) return true;
        Refused(error);
        return false;
    }

    public void SendEmote(string id)
    {
        if (View is not null) _emote?.Invoke(id);
    }

    /// <summary>Shows <paramref name="emote"/> over <paramref name="seat"/> for a couple of seconds; a newer one replaces it.</summary>
    public async void ShowEmote(int seat, Emote emote)
    {
        if (View is null || seat < 0 || seat >= View.PlayerCount) return;
        if (_emoteTimers.Remove(seat, out var old)) old.Cancel();
        var cts = _emoteTimers[seat] = new CancellationTokenSource();
        _emotes[seat] = emote;
        Changed?.Invoke();
        try { await Task.Delay(Rooms.Emotes.ShowFor, cts.Token); } catch (TaskCanceledException) { return; }
        _emoteTimers.Remove(seat);
        _emotes.Remove(seat);
        Changed?.Invoke();
    }

    /// <summary>The host turned down one of this phone's moves.</summary>
    public async void Refused(string error)
    {
        _toastTimer?.Cancel();
        var cts = _toastTimer = new CancellationTokenSource();
        Toast = error;
        Changed?.Invoke();
        try { await Task.Delay(1800, cts.Token); } catch (TaskCanceledException) { return; }
        Toast = null;
        Changed?.Invoke();
    }

    /// <summary>Forgets the game, when leaving the room.</summary>
    public void Clear()
    {
        View = null;
        Seats = [];
        Number = 0;
        Step = 0;
        Thinking = null;
        Timer = null;
        foreach (var cts in _emoteTimers.Values) cts.Cancel();
        _emoteTimers.Clear();
        _emotes.Clear();
        Banner = "";
        Toast = null;
        Changed?.Invoke();
    }
}
