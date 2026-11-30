using System.Collections.Immutable;

namespace OhSheet.Engine.Tests;

/// <summary>Shorthand for setting up positions: cards are written "7H", "10S", "KC" (S, H, D, C).</summary>
internal static class Table
{
    public static Card C(string s)
    {
        var suit = s[^1] switch
        {
            'S' => Suit.Spades, 'H' => Suit.Hearts, 'D' => Suit.Diamonds, 'C' => Suit.Clubs,
            _ => throw new ArgumentException($"Bad suit in {s}"),
        };
        var rank = s[..^1] switch
        {
            "J" => Rank.Jack, "Q" => Rank.Queen, "K" => Rank.King, "A" => Rank.Ace,
            var n => (Rank)int.Parse(n),
        };
        return new Card(rank, suit);
    }

    public static Card[] Cs(string cards) =>
        cards.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(C).ToArray();

    private static ImmutableArray<Card?> Slots(string cards) =>
        [.. Cs(cards).Select(c => (Card?)c).Concat(Enumerable.Repeat<Card?>(null, 3)).Take(3)];

    /// <summary>
    /// A game in the Playing phase. Each player gets the hand given; unless set, they also hold 3 face-up and
    /// 3 face-down filler cards so they aren't close to going out. The draw pile is empty unless given.
    /// </summary>
    public static GameState Playing(
        string[] hands,
        string pile = "",
        string draw = "",
        int current = 0,
        string[]? faceUp = null,
        string[]? faceDown = null,
        int dealer = 0)
    {
        var players = hands.Select((h, i) => new PlayerState(
            Cs(h).ToImmutableList(),
            Slots(faceUp?[i] ?? "QS QH QD"),
            Slots(faceDown?[i] ?? "JS JH JD"),
            IsReady: true)).ToImmutableArray();

        return new GameState(
            Ruleset.Classic, Phase.Playing, players,
            DrawPile: Cs(draw).ToImmutableList(),
            PlayPile: Cs(pile).ToImmutableList(),
            BurnPile: [],
            Dealer: dealer, Current: current, OpeningRank: null,
            FinishOrder: [], ForfeitedBy: null, MoveNumber: 0);
    }

    /// <summary>A game still choosing face-up cards, each player holding the 6 cards given and 3 face-down fillers.</summary>
    public static GameState Choosing(string[] hands, int dealer = 0)
    {
        var players = hands.Select(h => new PlayerState(
            Cs(h).ToImmutableList(),
            [null, null, null],
            Slots("JS JH JD"))).ToImmutableArray();

        return new GameState(
            Ruleset.Classic, Phase.ChoosingFaceUp, players,
            DrawPile: [], PlayPile: [], BurnPile: [],
            Dealer: dealer, Current: (dealer + 1) % hands.Length, OpeningRank: null,
            FinishOrder: [], ForfeitedBy: null, MoveNumber: 0);
    }

    /// <summary>Applies a move that must be accepted.</summary>
    public static GameState Do(this GameState state, int player, Move move)
    {
        var result = Rules.Apply(state, player, move);
        Assert.True(result.Ok, $"Move was refused: {result.Error}");
        return result.State;
    }

    /// <summary>Applies a move that must be refused, and returns the reason.</summary>
    public static string Refused(this GameState state, int player, Move move)
    {
        var result = Rules.Apply(state, player, move);
        Assert.False(result.Ok, "Move should have been refused.");
        Assert.Same(state, result.State);
        return result.Error!;
    }

    public static Play P(string cards) => new(Cs(cards));
}
