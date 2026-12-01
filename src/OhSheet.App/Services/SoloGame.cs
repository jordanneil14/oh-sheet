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

    /// <summary>
    /// A new bot with a random name and look. The name is never the player's or one in <paramref name="taken"/>.
    /// </summary>
    public Seat NewBot(IEnumerable<string> taken)
    {
        var used = taken.Append(profile.Name ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = BotNames.Where(n => !used.Contains(n)).ToArray();
        var name = free.Length > 0 ? free[_rng.Next(free.Length)] : BotNames[_rng.Next(BotNames.Length)];
        return new Seat(name, AvatarLook.Random(_rng), true);
    }

    /// <summary>Deals a new game against the bots chosen on the New Game screen (1–4). Counts towards the free games.</summary>
    public void Deal(IReadOnlyList<Seat> bots)
    {
        Seats = [new Seat(profile.Name ?? "You", profile.Look, false), .. bots.Take(Rules.MaxPlayers - 1)];
        StartGame(dealer: _rng.Next(Seats.Count));
    }

    /// <summary>Same bots, new game. The loser deals.</summary>
    public void Rematch()
    {
        var dealer = State?.Loser ?? 0;
        // The bots keep the names and looks chosen for them; the player's own may have changed.
        Seats = [Seats[0] with { Name = profile.Name ?? "You", Look = profile.Look }, .. Seats.Skip(1)];
        StartGame(dealer);
    }

    private void StartGame(int dealer)
    {
        _generation++;
        unlock.RecordGameDealt();
        Thinking = null;
        State = Rules.NewGame(Seats.Count, dealer, _rng);
        Banner = ChoosingBanner();
        Save();
        Changed?.Invoke();
        PlaceBotCards();
    }

    /// <summary>
    /// The bots put their face-up cards down where the player can watch: one card at a time, a random bot each time,
    /// with a short pause between cards. The player chooses alongside at their own pace. Each bot is ready once its
    /// third card is down; play starts when everyone is.
    /// </summary>
    private async void PlaceBotCards()
    {
        var generation = _generation;
        while (true)
        {
            await Task.Delay(450 + _rng.Next(350));
            if (generation != _generation || State is not { Phase: Phase.ChoosingFaceUp } state) return;

            var waiting = Enumerable.Range(1, Seats.Count - 1).Where(s => !state.Players[s].IsReady).ToList();
            if (waiting.Count == 0) return;

            var seat = waiting[_rng.Next(waiting.Count)];
            if (_bot.ChooseMove(state, seat) is not { } move) continue;
            var result = Rules.Apply(state, seat, move);
            // The third card down: the bot is ready straight away, without a pause of its own.
            if (result.Ok && _bot.ChooseMove(result.State, seat) is Ready ready)
                result = Rules.Apply(result.State, seat, ready) is { Ok: true } readied
                    ? readied with { Events = [.. result.Events, .. readied.Events] }
                    : result;
            if (result.Ok) Commit(result, seat);
        }
    }

#if DEBUG
    /// <summary>
    /// Debug builds only: drops you into the position where "pick up, then play" loops forever. You have no hand and
    /// face-up 4, 4, 6; the bot has three aces and face-up 3, 4, 5. It plays the aces and you can't beat them.
    /// Picking them up means playing them straight back; taking one or both 4s into your hand breaks the loop.
    /// Doesn't count towards the free games.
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
                Player([], [C(Rank.Four, Suit.Diamonds), C(Rank.Four, Suit.Hearts), C(Rank.Six, Suit.Diamonds)],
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
            var saved = JsonSerializer.Deserialize(File.ReadAllText(SavePath), SaveJson.Default.SavedGame);
            if (saved is null || saved.State.Phase == Phase.Over) { DeleteSave(); return false; }
            _generation++;
            State = saved.State;
            Seats = saved.Seats;
            Banner = State.Phase == Phase.ChoosingFaceUp ? ChoosingBanner() : TurnBanner(null);
            Changed?.Invoke();
            if (State.Phase == Phase.ChoosingFaceUp) PlaceBotCards();   // bots still putting cards down carry on
            RunBots();
            return true;
        }
        catch (Exception e)
        {
            Console.WriteLine($"OhSheet: the saved game couldn't be resumed: {e}");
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
        var result = Rules.Apply(state, seat, move);
        // Bots draw back up straight after playing, with no second pause; the banner reports the play, not the draw.
        if (result.State is { MustDraw: true } drawing && drawing.Current == seat)
        {
            var drawn = Rules.Apply(drawing, seat, new Draw());
            result = drawn with { Events = [.. result.Events, .. drawn.Events] };
        }
        Commit(result, seat);
    }

    // ---------- banner text ----------

    private string ChoosingBanner()
    {
        var placed = State!.Players[0].FaceUpPlaced;
        if (State.Players[0].IsReady) return "Waiting for the others…";
        // Kept short so it fits in two lines between the side seats; the Ready button shows the count.
        return placed == 3 ? "Tap Ready to start"
            : placed == 0 ? "Choose 3 cards to put face up"
            : $"Choose {3 - placed} more to put face up";
    }

    private string TurnBanner(string? happened)
    {
        var s = State!;
        if (s.Phase == Phase.Over) return happened ?? "";
        string turn;
        if (s.Current == 0)
        {
            var top = s.PlayPile.Count > 0 ? s.PlayPile[^1] : (Card?)null;
            turn = s.MustPickUp ? "Double-tap the pile to pick it up"
                : s.MustDraw ? "Tap the draw pile to pick up your cards"
                : s.OpeningRank is { } open ? $"You start: play your {Card.RankLabel(open)}"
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
                BlindCardFlipped { Played: false } b => $"{Who(b.Player)} flipped a {b.Card}: it can't go",
                PilePickedUp p when line is null => $"{Who(p.Player)} picked up {p.Count} card{(p.Count == 1 ? "" : "s")}",
                FaceUpTaken t => $"{Who(t.Player)} took {(t.Cards.Length == 1 ? "a " + Card.RankLabel(t.Cards[0].Rank) : t.Cards.Length + " × " + Card.RankLabel(t.Cards[0].Rank))} into {(t.Player == 0 ? "your" : "their")} hand",
                PlayerWentOut p =>p.Player == 0 ? "You're out!" : $"{Who(p.Player)} is out",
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

    private static string SavePath => Path.Combine(FileSystem.AppDataDirectory, "solo-game.json");

    private void Save()
    {
        try { File.WriteAllText(SavePath, JsonSerializer.Serialize(new SavedGame(State!, [.. Seats]), SaveJson.Default.SavedGame)); }
        catch (Exception e) { Console.WriteLine($"OhSheet: the game couldn't be saved: {e}"); }   // a failed save only loses resume-on-relaunch
    }

    private static void DeleteSave()
    {
        try { File.Delete(SavePath); } catch (IOException) { }
    }
}
