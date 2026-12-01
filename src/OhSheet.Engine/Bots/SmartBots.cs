using System.Collections.Immutable;

namespace OhSheet.Engine.Bots;

/// <summary>How strong the bots are. Shown as Easy, Medium and Hard; Medium is <see cref="Normal"/>.</summary>
public enum Difficulty { Easy, Normal, Hard }

public static class BotFactory
{
    public static IBot Create(Difficulty difficulty, Random rng) => difficulty switch
    {
        Difficulty.Normal => new NormalBot(rng),
        Difficulty.Hard => new HardBot(rng),
        _ => new EasyBot(rng),
    };
}

/// <summary>
/// What Normal and Hard bots share: they put their power cards and highest cards face up and keep the low ones in
/// hand, always play every card they hold of the chosen rank, draw and pick up when they must, flip a random card in
/// blind play, and, stuck with an empty hand, take their lowest face-up card(s) into hand rather than pick up (so
/// they never loop). Which rank to play is up to each level.
/// </summary>
public abstract class PlanningBot(Random rng) : IBot
{
    public Move? ChooseMove(GameState state, int seat)
    {
        if (state.Phase == Phase.Over || state.IsOut(seat)) return null;
        var me = state.Players[seat];

        if (state.Phase == Phase.ChoosingFaceUp)
        {
            if (me.IsReady) return null;
            if (me.FaceUpPlaced == PlayerState.TableSlots) return new Ready();
            return new PlaceFaceUp(ChooseFaceUp(me));
        }

        if (state.Current != seat) return null;
        if (state.MustDraw) return new Draw();
        if (state.MustPickUp) return new PickUp();

        var legal = Rules.LegalMoves(state, seat);
        var blind = legal.OfType<FlipBlind>().ToList();
        if (blind.Count > 0) return blind[rng.Next(blind.Count)];

        // Plays are listed per rank with every count; keep the one that plays all of that rank.
        var plays = legal.OfType<Play>().GroupBy(p => p.Cards[0].Rank).Select(g => g.MaxBy(p => p.Cards.Length)!).ToList();
        var canPickUp = legal.OfType<PickUp>().Any();
        if (plays.Count > 0)
        {
            var chosen = ChoosePlay(state, seat, plays, canPickUp);
            if (chosen is not null || !canPickUp) return chosen ?? plays.MinBy(p => p.Cards[0].Rank);
        }

        var takes = legal.OfType<TakeFaceUp>().ToList();
        if (takes.Count > 0 && plays.Count == 0)
        {
            var lowest = takes.Min(t => t.Cards[0].Rank);
            return takes.Where(t => t.Cards[0].Rank == lowest).MaxBy(t => t.Cards.Length);
        }

        return canPickUp ? new PickUp() : null;
    }

    /// <summary>
    /// The play to make, from one play per legal rank (each playing every card of that rank). Returning null picks
    /// up the pile instead, which is only offered when <paramref name="canPickUp"/> is true.
    /// </summary>
    protected abstract Play? ChoosePlay(GameState state, int seat, IReadOnlyList<Play> plays, bool canPickUp);

    /// <summary>The next card to put face up while choosing.</summary>
    protected virtual Card ChooseFaceUp(PlayerState me) => me.Hand.MaxBy(FaceUpWorth);

    /// <summary>How much a card is worth face up: power cards most (a 10 above all), then the highest cards.</summary>
    internal static int FaceUpWorth(Card c) => c.Rank switch
    {
        Rank.Ten => 104,
        Rank.Two => 103,
        Rank.Seven => 102,
        Rank.Eight => 101,
        _ => (int)c.Rank,
    };

    protected static bool IsPower(Rank r) => CardRules.PlaysOnAnything(r);
}

/// <summary>
/// Normal (Medium): plays its lowest ordinary rank, all of it at once, and saves its 2s, 7s, 8s and 10s for when it
/// would otherwise pick up. Then it spends the least useful first: 8, 7, 2, and a 10 last.
/// </summary>
public sealed class NormalBot(Random rng) : PlanningBot(rng)
{
    private static readonly Rank[] PowerOrder = [Rank.Eight, Rank.Seven, Rank.Two, Rank.Ten];

    protected override Play? ChoosePlay(GameState state, int seat, IReadOnlyList<Play> plays, bool canPickUp) => Pick(plays);

    internal static Play Pick(IReadOnlyList<Play> plays)
    {
        var ordinary = plays.Where(p => !IsPower(p.Cards[0].Rank)).MinBy(p => p.Cards[0].Rank);
        if (ordinary is not null) return ordinary;
        return plays.OrderBy(p => Array.IndexOf(PowerOrder, p.Cards[0].Rank)).First();
    }
}

/// <summary>
/// Hard: chooses face-up cards like Normal. Whenever it has a real choice of rank (or between playing and picking
/// up), it plays each option forward to the end of the game 24 times and goes with Normal's choice unless another
/// option clearly loses less often.
/// It only knows what is on the table now: its own hand, every face-up card and the play pile. Everything else
/// (other hands, all face-down cards, the draw pile and the burnt cards) is reshuffled at random for each try, so it
/// never counts cards. The games it imagines are played out by Normal bots.
/// </summary>
public sealed class HardBot(Random rng, int tries = 24) : PlanningBot(rng)
{
    // Tuned against Normal over 300 two-player games: these settings won about 60%. Trusting the imagined games more
    // (a smaller margin) or leaving out picking up both did worse, and more tries didn't help.
    private const double Margin = 0.15;
    private const int MaxImaginedMoves = 400;
    private readonly Random _rng = rng;
    private readonly NormalBot _imagined = new(new Random(rng.Next()));

    protected override Play? ChoosePlay(GameState state, int seat, IReadOnlyList<Play> plays, bool canPickUp)
    {
        var options = plays.Select(p => (Move)p).ToList();
        if (canPickUp) options.Add(new PickUp());
        if (options.Count == 1) return options[0] as Play;

        var losses = new double[options.Count];
        for (var t = 0; t < tries; t++)
        {
            var guess = Reshuffle(state, seat, _rng);
            for (var i = 0; i < options.Count; i++)
            {
                var result = Rules.Apply(guess, seat, options[i]);
                var loser = result.Ok ? PlayOut(result.State) : seat;
                losses[i] += loser == seat ? 1 : loser < 0 ? 0.5 : 0;
            }
        }

        // Normal's choice stands unless another option loses clearly less often.
        var normal = NormalBot.Pick(plays);
        var best = options.IndexOf(normal);
        for (var i = 0; i < options.Count; i++)
            if (losses[i] < losses[best] - Margin * tries) best = i;
        return options[best] as Play;
    }

    /// <summary>Plays a game out with Normal bots in every seat; returns the loser, or -1 if it runs too long.</summary>
    private int PlayOut(GameState g)
    {
        for (var step = 0; step < MaxImaginedMoves && g.Phase == Phase.Playing; step++)
        {
            var move = _imagined.ChooseMove(g, g.Current);
            if (move is null) return -1;
            g = Rules.Apply(g, g.Current, move).State;
        }
        return g.Loser ?? -1;
    }

    /// <summary>
    /// A copy of the game as <paramref name="seat"/> might imagine it: what they can see stays put, and every card
    /// they can't see is dealt at random into the places they can't see into, keeping how many cards each place holds.
    /// </summary>
    internal static GameState Reshuffle(GameState state, int seat, Random rng)
    {
        var hidden = new List<Card>();
        for (var p = 0; p < state.PlayerCount; p++)
        {
            if (p != seat) hidden.AddRange(state.Players[p].Hand);
            hidden.AddRange(state.Players[p].FaceDown.OfType<Card>());
        }
        hidden.AddRange(state.DrawPile);
        hidden.AddRange(state.BurnPile);

        for (var i = hidden.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (hidden[i], hidden[j]) = (hidden[j], hidden[i]);
        }

        var next = 0;
        List<Card> Take(int count)
        {
            var cards = hidden.GetRange(next, count);
            next += count;
            return cards;
        }

        var players = state.Players.Select((ps, p) =>
        {
            var hand = p == seat ? ps.Hand : [.. Take(ps.Hand.Count)];
            var down = ps.FaceDown.Select(c => c is null ? null : (Card?)Take(1)[0]).ToImmutableArray();
            return ps with { Hand = hand, FaceDown = down };
        }).ToImmutableArray();

        return state with
        {
            Players = players,
            DrawPile = [.. Take(state.DrawPile.Count)],
            BurnPile = [.. Take(state.BurnPile.Count)],
        };
    }
}
