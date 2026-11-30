using OhSheet.Engine;

namespace OhSheet.Engine.Tests;

public class DeckTests
{
    [Fact]
    public void Standard_deck_has_52_unique_cards()
    {
        var deck = Deck.Standard();

        Assert.Equal(52, deck.Count);
        Assert.Equal(52, deck.Distinct().Count());
    }

    [Fact]
    public void Standard_deck_has_four_of_each_rank()
    {
        Assert.All(Deck.Standard().GroupBy(c => c.Rank), g => Assert.Equal(4, g.Count()));
    }

    [Fact]
    public void Shuffle_keeps_every_card()
    {
        var shuffled = Deck.Shuffled(new Random(42));

        Assert.Equal(Deck.Standard().OrderBy(c => c.Suit).ThenBy(c => c.Rank),
                     shuffled.OrderBy(c => c.Suit).ThenBy(c => c.Rank));
    }

    [Fact]
    public void Same_seed_gives_same_shuffle()
    {
        Assert.Equal(Deck.Shuffled(new Random(7)), Deck.Shuffled(new Random(7)));
    }

    [Fact]
    public void Aces_are_high()
    {
        Assert.True(Rank.Ace > Rank.King);
        Assert.True(Rank.Two < Rank.Three);
    }

    [Theory]
    [InlineData(Rank.Ten, Suit.Hearts, "10♥")]
    [InlineData(Rank.King, Suit.Spades, "K♠")]
    [InlineData(Rank.Two, Suit.Clubs, "2♣")]
    public void Cards_print_like_the_table_shows_them(Rank rank, Suit suit, string expected)
    {
        Assert.Equal(expected, new Card(rank, suit).ToString());
    }
}
