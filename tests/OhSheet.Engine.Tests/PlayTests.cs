using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class PlayTests
{
    [Fact]
    public void An_equal_or_higher_card_can_be_played()
    {
        Playing(["9S", "3H"], pile: "9H").Do(0, P("9S"));
        Playing(["KS", "3H"], pile: "9H").Do(0, P("KS"));
    }

    [Fact]
    public void A_lower_card_is_refused()
    {
        var reason = Playing(["4S", "3H"], pile: "6H").Refused(0, P("4S"));

        Assert.Equal("A 4 can't go on a 6.", reason);
    }

    [Fact]
    public void Aces_are_high()
    {
        Playing(["AS", "3H"], pile: "KH").Do(0, P("AS"));
        Playing(["KS", "3H"], pile: "AH").Refused(0, P("KS"));
    }

    [Fact]
    public void Several_cards_of_one_rank_play_together()
    {
        var g = Playing(["9S 9H 9D 4C", "3H"], pile: "5H").Do(0, P("9S 9H 9D"));

        Assert.Equal(4, g.PlayPile.Count);
        Assert.Equal([C("4C")], g.Players[0].Hand);
    }

    [Fact]
    public void Mixed_ranks_are_refused()
    {
        Playing(["9S 10H", "3H"]).Refused(0, P("9S 10H"));
    }

    [Fact]
    public void Playing_out_of_turn_is_refused()
    {
        Playing(["9S", "9H"], current: 0).Refused(1, P("9H"));
    }

    [Fact]
    public void Play_passes_clockwise()
    {
        var g = Playing(["9S", "9H", "9D"], current: 2).Do(2, P("9D"));

        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void The_hand_is_drawn_back_up_to_three()
    {
        var g = Playing(["9S 9H 4C", "3H"], draw: "5D 6D 7D").Do(0, P("9S 9H")).Do(0, new Draw()).Do(0, new Draw());

        Assert.Equal(3, g.Players[0].Hand.Count);
        Assert.Equal([C("7D")], g.DrawPile);
        Assert.Equal(1, g.Current);
    }

    [Fact]
    public void Each_tap_on_the_draw_pile_draws_one_card()
    {
        var g = Playing(["9S 9H 4C", "3H"], draw: "5D 6D 7D").Do(0, P("9S 9H"));
        Assert.Equal(2, PlayerView.For(g, 0).CardsToDraw);

        g = g.Do(0, new Draw());
        Assert.Equal(2, g.Players[0].Hand.Count);
        Assert.True(g.MustDraw);   // still your turn: one more to draw
        Assert.Equal(0, g.Current);
        Assert.Equal(1, PlayerView.For(g, 0).CardsToDraw);
        Assert.Equal(1, PlayerView.For(g, 1).CardsToDraw);   // everyone can see how many are left

        g = g.Do(0, new Draw());
        Assert.False(g.MustDraw);
        Assert.Equal(1, g.Current);
        Assert.Equal(0, PlayerView.For(g, 0).CardsToDraw);
    }

    [Fact]
    public void After_playing_from_the_hand_you_must_tap_the_draw_pile_before_the_turn_moves_on()
    {
        var g = Playing(["9S 9H 4C", "3H"], draw: "5D 6D 7D").Do(0, P("9S 9H"));

        Assert.True(g.MustDraw);
        Assert.Equal(0, g.Current);
        Assert.Single(g.Players[0].Hand);
        Assert.Equal([new Draw(), new Forfeit()], Rules.LegalMoves(g, 0));
        Assert.Equal("Tap the draw pile to pick up your cards first.", g.Refused(0, P("4C")));
        Assert.Equal("It isn't your turn.", g.Refused(1, P("3H")));
    }

    [Fact]
    public void There_is_nothing_to_draw_when_the_hand_is_still_full_or_the_draw_pile_is_empty()
    {
        var empty = Playing(["9S 9H 4C", "3H"]).Do(0, P("9S"));
        Assert.False(empty.MustDraw);
        Assert.Equal(1, empty.Current);

        Assert.Equal("You don't need to draw now.", Playing(["9S", "3H"], draw: "5D").Refused(0, new Draw()));
    }

    [Fact]
    public void Drawing_stops_when_the_draw_pile_runs_out()
    {
        var g = Playing(["9S 9H 4C", "3H"], draw: "5D").Do(0, P("9S 9H")).Do(0, new Draw());

        Assert.Equal(2, g.Players[0].Hand.Count);
        Assert.Empty(g.DrawPile);
    }
}

public class PowerCardTests
{
    [Fact]
    public void A_two_resets_the_pile_and_play_moves_on()
    {
        var g = Playing(["2S", "3H"], pile: "KH").Do(0, P("2S"));

        Assert.Equal(1, g.Current);
        g.Do(1, P("3H"));
    }

    [Fact]
    public void An_eight_is_invisible()
    {
        var g = Playing(["8S", "5H 9H"], pile: "9D").Do(0, P("8S"));

        g.Refused(1, P("5H"));
        g.Do(1, P("9H"));
    }

    [Fact]
    public void An_eight_on_an_empty_pile_allows_anything()
    {
        var g = Playing(["8S", "3H"]).Do(0, P("8S"));

        g.Do(1, P("3H"));
    }

    [Fact]
    public void A_ten_burns_the_pile_and_the_same_player_goes_again()
    {
        var g = Playing(["10S 4C", "3H"], pile: "KH AH").Do(0, P("10S"));

        Assert.Empty(g.PlayPile);
        Assert.Equal(3, g.BurnPile.Count);
        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void Four_of_a_kind_burns_even_across_turns_and_the_completer_goes_again()
    {
        var g = Playing(["7C 4C", "3H", "3D"], pile: "7S 7H 7D", current: 0).Do(0, P("7C"));

        Assert.Empty(g.PlayPile);
        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void An_eight_breaks_a_run()
    {
        var g = Playing(["7C 4C", "3H", "3D"], pile: "7S 7H 8D").Do(0, P("7C"));

        Assert.Equal(4, g.PlayPile.Count);
    }

    [Fact]
    public void Two_eights_on_two_eights_burns()
    {
        var g = Playing(["8C 8D 4C", "3H"], pile: "8S 8H").Do(0, P("8C 8D"));

        Assert.Empty(g.PlayPile);
        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void Four_eights_in_one_play_burns()
    {
        var g = Playing(["8S 8H 8D 8C 4C", "3H"]).Do(0, P("8S 8H 8D 8C"));

        Assert.Empty(g.PlayPile);
    }

    [Fact]
    public void A_seven_skips_one_player_however_many_sevens()
    {
        var g = Playing(["7S 7H 4C", "9H", "9D"]).Do(0, P("7S 7H"));

        Assert.Equal(2, g.Current);
    }

    [Fact]
    public void A_seven_goes_on_anything_and_the_next_player_must_beat_it()
    {
        var g = Playing(["7S 4C", "9H", "6D 8D"], pile: "KH").Do(0, P("7S"));

        Assert.Equal(C("7S"), g.PlayPile[^1]);
        Assert.Equal(2, g.Current);                 // the 9H player is skipped
        g.Refused(2, P("6D"));                      // a 6 can't go on the 7
    }

    [Fact]
    public void A_seven_in_a_two_player_game_means_going_again()
    {
        var g = Playing(["7S 4C", "9H"]).Do(0, P("7S"));

        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void After_a_burn_the_hand_is_drawn_up_before_the_extra_go()
    {
        var g = Playing(["10S 3H", "9H"], draw: "4C 5C 6C").Do(0, P("10S"));
        Assert.Single(g.PlayPile);   // the burn waits for the draw

        g = g.Do(0, new Draw());
        Assert.Single(g.PlayPile);   // one card still to draw, so the burn still waits

        g = g.Do(0, new Draw());
        Assert.Empty(g.PlayPile);

        Assert.Equal(0, g.Current);
        Assert.Equal(3, g.Players[0].Hand.Count);
    }
}

public class PickUpTests
{
    [Fact]
    public void Picking_up_takes_the_whole_pile_and_the_same_player_carries_on()
    {
        var g = Playing(["3S", "3H"], pile: "9H KH AS").Do(0, new PickUp());

        Assert.Empty(g.PlayPile);
        Assert.Equal(4, g.Players[0].Hand.Count);
        Assert.Equal(0, g.Current);
    }

    [Fact]
    public void After_picking_up_any_card_can_be_played_and_play_then_moves_on()
    {
        var g = Playing(["3S", "3H"], pile: "9H KH AS").Do(0, new PickUp());

        g.Refused(0, new PickUp());   // nothing left to pick up: a card must be played
        g = g.Do(0, P("3S"));         // a 3 goes on the empty pile

        Assert.Equal(1, g.Current);
    }

    [Fact]
    public void Picking_up_an_empty_pile_is_refused()
    {
        Playing(["3S", "3H"]).Refused(0, new PickUp());
    }

    [Fact]
    public void Picking_up_by_choice_is_refused_during_blind_play()
    {
        var g = Playing([" ", "3H"], pile: "9H", faceUp: ["", "QS"]);

        g.Refused(0, new PickUp());
    }
}
