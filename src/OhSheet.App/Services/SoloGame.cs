using System.Text.Json;
using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.App.Services;

/// <summary>Who sits in a seat. Seat 0 is always the player; the rest are bots.</summary>
public sealed record Seat(string Name, AvatarLook Look, bool IsBot);

/// <summary>
/// Runs a solo game: you in seat 0 against 1–4 Easy bots. It applies your moves, drives the bots with a short
/// "thinking" pause, writes the banner text, and saves after every move so a killed app resumes where it left off.
/// </summary>
public sealed class SoloGame(Profile profile, Unlock unlock)
{
    private static readonly string[] BotNames =
        ["Ash", "Bea", "Cal", "Dee", "Eli", "Fin", "Gus", "Ivy", "Jo", "Kit", "Max", "Ned", "Pip", "Rae", "Sam", "Tia"];

    private readonly Random _rng = new();
    private readonly EasyBot _bot = new(new Random());
    private int _generation;   // bumped on every new game, so a bot move queued for an old game is dropped
    private CancellationTokenSource? _toastTimer;

    public GameState? State { get; private set; }
    public IReadOnlyList<Seat> Seats { get; private set; } = [];
    public string Banner { get; private set; } = "";
    public string? Toast { get; private set; }
    public int? Thinking { get; private set; }

    public event Action? Changed;

    public bool InProgress => State is { Phase: not Phase.Over };

    // ---------- starting, resuming, leaving ----------

    /// <summary>Deals a new game against <paramref name="botCount"/> new bots. Counts towards the free games.</summary>
    public void Deal(int botCount)
    {
        var names = BotNames.Where(n => !string.Equals(n, profile.Name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(_ => _rng.Next()).Take(botCount);
        Seats = [new Seat(profile.Name ?? "You", profile.Look, false),
                 .. names.Select(n => new Seat(n, AvatarLook.Random(_rng), true))];
        StartGame(dealer: _rng.Next(Seats.Count));
    }

    /// <summary>Same bots, new game. The loser deals.</summary>
    public void Rematch()
    {
        var dealer = State?.Loser ?? 0;
        // Bots get a fresh random avatar each game.
        Seats = [Seats[0] with { Name = profile.Name ?? "You", Look = profile.Look },
                 .. Seats.Skip(1).Select(s => s with { Look = AvatarLook.Random(_rng) })];
        StartGame(dealer);
    }

    private void StartGame(int dealer)
    {
        _generation++;
        unlock.RecordGameDealt();
        Thinking = null;
        var state = Rules.NewGame(Seats.Count, dealer, _rng);

        // Bots choose their face-up cards straight away; the player chooses at their own pace.
        for (var seat = 1; seat < Seats.Count; seat++)
            while (_bot.ChooseMove(state, seat) is { } move)
                state = Rules.Apply(state, seat, move).State;

        State = state;
        Banner = ChoosingBanner();
        Save();
        Changed?.Invoke();
    }

#if DEBUG
    /// <summary>
    /// Debug builds only: drops you into the position where "pick up, then play" loops forever. You have no hand and
    /// face-up 4, 5, 6; the bot has three aces and face-up 3, 4, 5. It plays the aces, you can't beat them, so you
    /// pick them up and must play them back, and the bot does the same. Doesn't count towards the free games.
    /// </summary>
    public void StartPickUpLoopPractice()
    {
        static Card C(Rank r, Suit s) => new(r, s);
        static PlayerState Player(Card[] hand, Card[] up, Card[] down) => new(
            [.. hand], [.. up.Select(c => (Card?)c)], [.. down.Select(c => (Card?)c)], IsReady: true);

        _generation++;
        Thinking = null;
        Seats = [new Seat(profile.Name ?? "You", profile.Look, false), new Seat("Ace", AvatarLook.Random(_rng), true)];
        State = new GameState(
            Ruleset.Classic, Phase.Playing,
            [
                Player([], [C(Rank.Four, Suit.Diamonds), C(Rank.Five, Suit.Diamonds), C(Rank.Six, Suit.Diamonds)],
                       [C(Rank.Jack, Suit.Clubs), C(Rank.Queen, Suit.Clubs), C(Rank.King, Suit.Clubs)]),
                Player([C(Rank.Ace, Suit.Clubs), C(Rank.Ace, Suit.Spades), C(Rank.Ace, Suit.Hearts)],
                       [C(Rank.Three, Suit.Spades), C(Rank.Four, Suit.Spades), C(Rank.Five, Suit.Spades)],
                       [C(Rank.Jack, Suit.Spades), C(Rank.Queen, Suit.Spades), C(Rank.King, Suit.Spades)]),
            ],
            DrawPile: [], PlayPile: [], BurnPile: [],
            Dealer: 0, Current: 1, OpeningRank: null, FinishOrder: [], ForfeitedBy: null, MoveNumber: 0);
        Banner = TurnBanner("Practice: the pick-up loop");
        Save();
        Changed?.Invoke();
        RunBots();
    }
#endif

    public bool HasSavedGame => File.Exists(SavePath);

    /// <summary>Loads the game saved on the phone, if any. Returns false when there is nothing to resume.</summary>
    public bool TryResume()
    {
        if (InProgress) return true;
        try
        {
            if (!File.Exists(SavePath)) return false;
            var saved = JsonSerializer.Deserialize<SavedGame>(File.ReadAllText(SavePath));
            if (saved is null || saved.State.Phase == Phase.Over) { DeleteSave(); return false; }
            _generation++;
            State = saved.State;
            Seats = saved.Seats;
            Banner = State.Phase == Phase.ChoosingFaceUp ? ChoosingBanner() : TurnBanner(null);
            Changed?.Invoke();
            RunBots();
            return true;
        }
        catch (Exception)
        {
            DeleteSave();   // an unreadable save is dropped, not retried on every launch
            return false;
        }
    }

    public void Leave()
    {
        _generation++;
        State = null;
        Thinking = null;
        DeleteSave();
    }

    // ---------- the player's moves ----------

    /// <summary>Applies the player's move. Returns false, and shows the reason, if the rules refuse it.</summary>
    public bool Try(Move move)
    {
        if (State is null) return false;
        var result = Rules.Apply(State, 0, move);
        if (!result.Ok)
        {
            ShowToast(result.Error!);
            return false;
        }
        Commit(result, 0);
        return true;
    }

    private void Commit(MoveResult result, int actor)
    {
        State = result.State;
        Banner = State.Phase == Phase.ChoosingFaceUp ? ChoosingBanner() : TurnBanner(Describe(result.Events, actor));
        if (result.Events.Any(e => e is PileBurned)) Buzz();
        if (State.Phase == Phase.Over) DeleteSave(); else Save();
        Changed?.Invoke();
        RunBots();
    }

    // ---------- bots ----------

    private async void RunBots()
    {
        var state = State;
        if (state is not { Phase: Phase.Playing } || !Seats[state.Current].IsBot) return;

        var generation = _generation;
        var seat = state.Current;
        Thinking = seat;
        Changed?.Invoke();

        // Bots wait 1.1–1.7 s, plus 0.4 s when the pile holds 6 or more cards.
        await Task.Delay(1100 + _rng.Next(600) + (state.PlayPile.Count >= 6 ? 400 : 0));
        if (generation != _generation || !ReferenceEquals(state, State)) return;

        Thinking = null;
        var move = _bot.ChooseMove(state, seat);
        if (move is null) return;
        Commit(Rules.Apply(state, seat, move), seat);
    }

    // ---------- banner text ----------

    private string ChoosingBanner()
    {
        var placed = State!.Players[0].FaceUpPlaced;
        if (State.Players[0].IsReady) return "Waiting for the others…";
        return placed == 3 ? "Tap Ready to start"
            : $"Tap {3 - placed} more card{(3 - placed == 1 ? "" : "s")} to put face up ({placed} of 3)";
    }

    private string TurnBanner(string? happened)
    {
        var s = State!;
        if (s.Phase == Phase.Over) return happened ?? "";
        string turn;
        if (s.Current == 0)
        {
            var top = s.PlayPile.Count > 0 ? s.PlayPile[^1] : (Card?)null;
            turn = s.OpeningRank is { } open ? $"You start: play your {Card.RankLabel(open)}"
                : top?.Rank == Rank.Eight && s.EffectiveTop is { } beneath ? $"Your turn: play on the {Card.RankLabel(beneath.Rank)} beneath"
                : s.Players[0].Source == Source.FaceDown ? "Your turn: flip a face-down card"
                : s.PlayPile.IsEmpty ? "Your turn: play any card"
                : "Your turn";
        }
        else
        {
            turn = $"{Seats[s.Current].Name}'s turn";
        }
        return happened is null ? turn : $"{happened} · {turn}";
    }

    private string? Describe(IEnumerable<GameEvent> events, int actor)
    {
        string Who(int seat) => seat == 0 ? "You" : Seats[seat].Name;
        string? line = null;
        foreach (var e in events)
        {
            line = e switch
            {
                PlayStarted p => p.Starter == 0 ? null : $"{Who(p.Starter)} starts",
                PileBurned => actor == 0 ? "Burnt!" : $"{Who(actor)} burnt the pile",
                PlayerSkipped p => p.Player == 0 ? $"{Who(actor)} played a 7: you miss a go" : $"{Who(actor)} played a 7: {Who(p.Player)} misses a go",
                BlindCardFlipped { Played: false } b => $"{Who(b.Player)} flipped a {b.Card} and picked up the pile",
                PilePickedUp p when line is null => $"{Who(p.Player)} picked up {p.Count} card{(p.Count == 1 ? "" : "s")}",
                PlayerWentOut p => p.Player == 0 ? "You're out!" : $"{Who(p.Player)} is out",
                _ => line,
            };
        }
        return line;
    }

    // ---------- feedback ----------

    private async void ShowToast(string message)
    {
        _toastTimer?.Cancel();
        var cts = _toastTimer = new CancellationTokenSource();
        Toast = message;
        Changed?.Invoke();
        try { await Task.Delay(1800, cts.Token); } catch (TaskCanceledException) { return; }
        Toast = null;
        Changed?.Invoke();
    }

    private static void Buzz()
    {
        try { HapticFeedback.Default.Perform(HapticFeedbackType.LongPress); } catch { /* not every device has haptics */ }
    }

    // ---------- saving ----------

    private sealed record SavedGame(GameState State, List<Seat> Seats);

    private static string SavePath => Path.Combine(FileSystem.AppDataDirectory, "solo-game.json");

    private void Save()
    {
        try { File.WriteAllText(SavePath, JsonSerializer.Serialize(new SavedGame(State!, [.. Seats]))); }
        catch (IOException) { /* a failed save only loses resume-on-relaunch */ }
    }

    private static void DeleteSave()
    {
        try { File.Delete(SavePath); } catch (IOException) { }
    }
}
