namespace OhSheet.Engine;

public static class Deck
{
    /// <summary>The one 52-card deck every game uses (tables seat 2–5 players, so a second deck is never needed).</summary>
    public static IReadOnlyList<Card> Standard() =>
        [.. from suit in Enum.GetValues<Suit>()
            from rank in Enum.GetValues<Rank>()
            select new Card(rank, suit)];

    /// <summary>A shuffled copy of the standard deck. Pass a seeded <see cref="Random"/> for repeatable games and tests.</summary>
    public static List<Card> Shuffled(Random rng)
    {
        var cards = Standard().ToList();
        // Fisher–Yates.
        for (var i = cards.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
        return cards;
    }
}
