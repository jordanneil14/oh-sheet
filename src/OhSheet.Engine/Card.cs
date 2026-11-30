namespace OhSheet.Engine;

/// <summary>Card ranks, valued so that comparisons follow the game: aces high.</summary>
public enum Rank
{
    Two = 2, Three, Four, Five, Six, Seven, Eight, Nine, Ten, Jack, Queen, King, Ace,
}

public enum Suit { Spades, Hearts, Diamonds, Clubs }

/// <summary>One playing card. The game uses a single 52-card deck, so rank and suit identify a card.</summary>
public readonly record struct Card(Rank Rank, Suit Suit)
{
    public bool IsRed => Suit is Suit.Hearts or Suit.Diamonds;

    public override string ToString() => RankLabel(Rank) + SuitSymbol(Suit);

    public static string RankLabel(Rank rank) => rank switch
    {
        Rank.Jack => "J",
        Rank.Queen => "Q",
        Rank.King => "K",
        Rank.Ace => "A",
        _ => ((int)rank).ToString(),
    };

    public static string SuitSymbol(Suit suit) => suit switch
    {
        Suit.Spades => "♠",
        Suit.Hearts => "♥",
        Suit.Diamonds => "♦",
        _ => "♣",
    };
}
