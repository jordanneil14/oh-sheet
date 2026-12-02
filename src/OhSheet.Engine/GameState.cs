using System.Collections.Immutable;

namespace OhSheet.Engine;

public enum Phase { ChoosingFaceUp, Playing, Over }

/// <summary>Where a player's next play must come from. Hand and table cards are never played together.</summary>
public enum Source { Hand, FaceUp, FaceDown, None }

/// <summary>
/// The rules a game is played with. Rules are data, not code branches: house-rule toggles (v1.1) are added here.
/// MVP ships the Classic set only.
/// </summary>
public sealed record Ruleset(int HandSize)
{
    public static Ruleset Classic { get; } = new(HandSize: 3);
}

public sealed record PlayerState(
    ImmutableList<Card> Hand,
    ImmutableArray<Card?> FaceUp,
    ImmutableArray<Card?> FaceDown,
    bool IsReady = false)
{
    public const int TableSlots = 3;

    public int FaceUpPlaced => FaceUp.Count(c => c is not null);
    public int CardsHeld => Hand.Count + FaceUp.Count(c => c is not null) + FaceDown.Count(c => c is not null);
    public bool HasNoCards => CardsHeld == 0;

    public Source Source =>
        !Hand.IsEmpty ? Source.Hand
        : FaceUp.Any(c => c is not null) ? Source.FaceUp
        : FaceDown.Any(c => c is not null) ? Source.FaceDown
        : Source.None;
}

/// <summary>A whole game at one moment. Immutable: <see cref="Rules.Apply"/> returns a new state for each move.</summary>
public sealed record GameState(
    Ruleset Ruleset,
    Phase Phase,
    ImmutableArray<PlayerState> Players,
    ImmutableList<Card> DrawPile,   // index 0 is the top
    ImmutableList<Card> PlayPile,   // last item is the top
    ImmutableList<Card> BurnPile,
    int Dealer,
    int Current,
    Rank? OpeningRank,              // the first play of the game must be this rank
    ImmutableList<int> FinishOrder, // seats in finishing order; the last seat is the loser once the game is over
    int? ForfeitedBy,
    int MoveNumber,
    bool MustPickUp = false,        // the current player flipped a face-down card that couldn't go: it sits on
                                    // the pile, and their only move is to pick the pile up
    bool MustDraw = false)          // the current player played from their hand and must now draw back up to 3,
                                    // one card per tap on the draw pile, before the play resolves and the turn
                                    // moves on
{
    public int PlayerCount => Players.Length;

    public bool IsOut(int seat) => FinishOrder.Contains(seat);

    public int ActiveCount => Enumerable.Range(0, PlayerCount).Count(p => !IsOut(p));

    public int? Loser => Phase == Phase.Over ? FinishOrder[^1] : null;

    /// <summary>
    /// The card the next play has to beat. 8s are invisible, so they are skipped; a 2 resets the pile, so
    /// anything may follow it. Null means anything can be played.
    /// </summary>
    public Card? EffectiveTop => CardRules.EffectiveTop(PlayPile);

    public bool CanPlayOnPile(Rank rank) => CardRules.CanPlayOn(PlayPile, rank);
}

public static class CardRules
{
    /// <summary>
    /// The card the next play on <paramref name="pile"/> has to beat. 8s are invisible, so they are skipped; a 2
    /// resets the pile, so anything may follow it. Null means anything can be played.
    /// </summary>
    public static Card? EffectiveTop(IReadOnlyList<Card> pile)
    {
        for (var i = pile.Count - 1; i >= 0; i--)
        {
            var c = pile[i];
            if (c.Rank == Rank.Eight) continue;
            return c.Rank == Rank.Two ? null : c;
        }
        return null;
    }

    public static bool CanPlayOn(IReadOnlyList<Card> pile, Rank rank)
    {
        if (PlaysOnAnything(rank)) return true;
        var top = EffectiveTop(pile);
        return top is null || rank >= top.Value.Rank;
    }

    /// <summary>The power cards, 2s, 7s, 8s and 10s, can go on anything.</summary>
    public static bool PlaysOnAnything(Rank rank) => rank is Rank.Two or Rank.Seven or Rank.Eight or Rank.Ten;

    public const int BurnRunLength = 4;
}
