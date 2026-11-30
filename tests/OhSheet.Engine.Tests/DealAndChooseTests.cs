using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class DealTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Deals_three_face_down_and_six_to_hand_from_one_deck(int players)
    {
        var game = Rules.NewGame(players, dealer: 0, Deck.Standard());

        Assert.Equal(Phase.ChoosingFaceUp, game.Phase);
        Assert.All(game.Players, p =>
        {
            Assert.Equal(6, p.Hand.Count);
            Assert.Equal(3, p.FaceDown.Count(c => c is not null));
            Assert.Equal(0, p.FaceUpPlaced);
        });
        Assert.Equal(52 - 9 * players, game.DrawPile.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public void Tables_seat_two_to_five(int players)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Rules.NewGame(players, 0, Deck.Standard()));
    }

    [Fact]
    public void Dealing_starts_left_of_the_dealer()
    {
        var deck = Deck.Standard();
        var game = Rules.NewGame(3, dealer: 1, deck);

        Assert.Equal(deck[0], game.Players[2].FaceDown[0]);
        Assert.Equal(deck[1], game.Players[0].FaceDown[0]);
        Assert.Equal(deck[2], game.Players[1].FaceDown[0]);
    }
}

public class ChooseFaceUpTests
{
    private static GameState Place(GameState g, int p, string cards) =>
        Cs(cards).Aggregate(g, (s, c) => s.Do(p, new PlaceFaceUp(c)));

    [Fact]
    public void Placing_moves_a_card_from_hand_to_the_next_face_up_slot()
    {
        var g = Choosing(["3S 4S 5S 6S 9S KS", "3H 4H 5H 6H 9H KH"]);

        g = g.Do(0, new PlaceFaceUp(C("KS")));

        Assert.Equal(C("KS"), g.Players[0].FaceUp[0]);
        Assert.DoesNotContain(C("KS"), g.Players[0].Hand);
    }

    [Fact]
    public void A_fourth_face_up_card_is_refused()
    {
        var g = Place(Choosing(["3S 4S 5S 6S 9S KS", "3H 4H 5H 6H 9H KH"]), 0, "9S KS 6S");

        g.Refused(0, new PlaceFaceUp(C("5S")));
    }

    [Fact]
    public void Ready_needs_exactly_three_face_up()
    {
        var g = Place(Choosing(["3S 4S 5S 6S 9S KS", "3H 4H 5H 6H 9H KH"]), 0, "9S KS");

        g.Refused(0, new Ready());
    }

    [Fact]
    public void A_placed_card_can_be_taken_back_until_ready()
    {
        var g = Place(Choosing(["3S 4S 5S 6S 9S KS", "3H 4H 5H 6H 9H KH"]), 0, "9S KS 6S");

        g = g.Do(0, new TakeBack(C("KS")));
        Assert.Contains(C("KS"), g.Players[0].Hand);
        Assert.Equal(2, g.Players[0].FaceUpPlaced);

        g = Place(g, 0, "5S").Do(0, new Ready());
        g.Refused(0, new TakeBack(C("5S")));
    }

    [Fact]
    public void Play_starts_once_everyone_is_ready_with_the_lowest_card_in_hand()
    {
        var g = Choosing(["5S 9S QS KS KH KD", "2C 8C 4C AC AH AD"]);
        g = Place(g, 0, "KS KH KD").Do(0, new Ready());
        Assert.Equal(Phase.ChoosingFaceUp, g.Phase);

        g = Place(g, 1, "AC AH AD").Do(1, new Ready());

        Assert.Equal(Phase.Playing, g.Phase);
        Assert.Equal(1, g.Current);              // the 4 beats the 5; the 2 and 8 don't count
        Assert.Equal(Rank.Four, g.OpeningRank);
    }

    [Fact]
    public void A_seven_does_not_count_as_a_lowest_card()
    {
        // Like 2s, 8s and 10s, a 7 goes on anything, so it's left out when finding who starts.
        var g = Choosing(["7S 9S QS KS KH KD", "2C 8C 10C AC AH QH"]);
        g = Place(g, 0, "KS KH KD").Do(0, new Ready());
        g = Place(g, 1, "AC AH QH").Do(1, new Ready());

        Assert.Equal(0, g.Current);
        Assert.Equal(Rank.Nine, g.OpeningRank);
    }

    [Fact]
    public void A_tie_goes_to_the_first_player_clockwise_from_the_dealer()
    {
        var g = Choosing(["3S 9S QS KS KH KD", "3H 9H QH AS AH AD", "3D 9D QD AC 6C 6D"], dealer: 1);
        g = Place(g, 0, "KS KH KD").Do(0, new Ready());
        g = Place(g, 1, "AS AH AD").Do(1, new Ready());
        g = Place(g, 2, "AC 6C 6D").Do(2, new Ready());

        Assert.Equal(2, g.Current);   // seat 2 is first clockwise from dealer 1
    }

    [Fact]
    public void The_first_play_must_be_the_lowest_card()
    {
        var g = Choosing(["5S 9S QS KS KH KD", "4C 6C 7C AC AH AD"]);
        g = Place(g, 0, "KS KH KD").Do(0, new Ready());
        g = Place(g, 1, "AC AH AD").Do(1, new Ready());

        g.Refused(1, P("6C"));
        g = g.Do(1, P("4C"));
        Assert.Null(g.OpeningRank);
    }

    [Fact]
    public void Playing_cards_is_refused_while_choosing()
    {
        var g = Choosing(["5S 9S QS KS KH KD", "4C 6C 7C AC AH AD"]);

        g.Refused(1, P("4C"));
    }
}
