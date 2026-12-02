using System.Collections.Immutable;

namespace OhSheet.Engine;

/// <summary>
/// One player at the table as someone else may see them. Only the viewer's own <see cref="Hand"/> is filled in; for
/// everyone else it's empty and <see cref="HandCount"/> says how many they hold. Face-up cards are public. Face-down
/// cards are never shown, the viewer's own included: <see cref="FaceDown"/> only says which slots still hold one.
/// </summary>
public sealed record SeatView(
    int HandCount,
    ImmutableList<Card> Hand,
    ImmutableArray<Card?> FaceUp,
    ImmutableArray<bool> FaceDown,
    bool IsReady)
{
    public int FaceUpPlaced => FaceUp.Count(c => c is not null);
    public int CardsHeld => HandCount + FaceUpPlaced + FaceDown.Count(d => d);

    /// <summary>Where this player's next play must come from, as in <see cref="PlayerState.Source"/>.</summary>
    public Source Source =>
        HandCount > 0 ? Source.Hand
        : FaceUp.Any(c => c is not null) ? Source.FaceUp
        : FaceDown.Any(d => d) ? Source.FaceDown
        : Source.None;
}

/// <summary>
/// The game as one player (<see cref="Seat"/>) is allowed to see it: what's drawn on their screen and all their phone
/// is ever sent in an online game. Built by <see cref="PlayerView.For"/>; it never holds another player's hand, any
/// face-down card, or the order of the draw and burnt piles.
/// </summary>
public sealed record PlayerView(
    int Seat,
    Phase Phase,
    ImmutableArray<SeatView> Players,
    int DrawCount,
    ImmutableList<Card> PlayPile,   // public: everyone can see the pile, and it is fanned on screen
    int BurnCount,
    int Dealer,
    int Current,
    Rank? OpeningRank,
    ImmutableList<int> FinishOrder,
    int? ForfeitedBy,
    int MoveNumber,
    bool MustPickUp,
    bool MustDraw,
    int CardsToDraw = 0)   // while the current player must draw: how many more taps on the draw pile
{
    public static PlayerView For(GameState state, int seat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seat);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(seat, state.PlayerCount);

        var players = state.Players.Select((p, i) => new SeatView(
            p.Hand.Count,
            i == seat ? p.Hand : [],
            p.FaceUp,
            [.. p.FaceDown.Select(c => c is not null)],
            p.IsReady)).ToImmutableArray();

        return new PlayerView(
            seat, state.Phase, players, state.DrawPile.Count, state.PlayPile, state.BurnPile.Count,
            state.Dealer, state.Current, state.OpeningRank, state.FinishOrder, state.ForfeitedBy, state.MoveNumber,
            state.MustPickUp, state.MustDraw, state.MustDraw ? Rules.NeedToDraw(state, state.Current) : 0);
    }

    public SeatView Me => Players[Seat];
    public int PlayerCount => Players.Length;
    public bool IsOut(int seat) => FinishOrder.Contains(seat);
    public int? Loser => Phase == Phase.Over ? FinishOrder[^1] : null;
    public bool MyTurn => Phase == Phase.Playing && Current == Seat;

    /// <summary>The card the next play has to beat (see <see cref="CardRules.EffectiveTop"/>).</summary>
    public Card? EffectiveTop => CardRules.EffectiveTop(PlayPile);
    public bool CanPlayOnPile(Rank rank) => CardRules.CanPlayOn(PlayPile, rank);

    /// <summary>The seat <paramref name="offset"/> places clockwise from the viewer (0 is the viewer).</summary>
    public int SeatAt(int offset) => (Seat + offset) % PlayerCount;
}
