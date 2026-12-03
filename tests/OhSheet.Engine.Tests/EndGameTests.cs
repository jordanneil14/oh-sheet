using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class TableCardTests
{
    [Fact]
    public void Face_up_cards_play_once_the_hand_is_gone()
    {
        var g = Playing(["", "3H"], pile: "5H", faceUp: ["9S 9H KD", "QS"]).Do(0, P("9S 9H"));

        Assert.Equal(new Card?[] { null, null, C("KD") }, g.Players[0].FaceUp.ToArray());
    }

    [Fact]
    public void Hand_and_table_cards_are_played_separately()
    {
        var g = Playing(["9S", "3H"], faceUp: ["9H QS QH", "QS"]);

        var reason = g.Refused(0, P("9S 9H"));
        Assert.Contains("separately", reason);
        g.Refused(0, P("9H"));
    }

    [Fact]
    public void A_legal_blind_card_plays()
    {
        var g = Playing(["", "3H"], pile: "5H", faceUp: ["", "QS"], faceDown: ["9S JH", "JS"]).Do(0, new FlipBlind(0));

        Assert.Equal(C("9S"), g.PlayPile[^1]);
        Assert.Null(g.Players[0].FaceDown[0]);
        Assert.Equal(1, g.Current);
    }

    [Fact]
    public void An_illegal_blind_card_lands_on_the_pile_and_must_be_picked_up()
    {
        var g = Playing(["", "3H"], pile: "5H KH", faceUp: ["", "QS"], faceDown: ["4S JH", "JS"]).Do(0, new FlipBlind(0));

        Assert.Equal(C("4S"), g.PlayPile[^1]);       // shown on the pile first
        Assert.Null(g.Players[0].FaceDown[0]);
        Assert.Equal(0, g.Current);
        Assert.True(g.MustPickUp);
        Assert.Equal([new PickUp(), new Forfeit()], Rules.LegalMoves(g, 0));
        Assert.Contains("pick it up", g.Refused(0, new FlipBlind(1)));

        g = g.Do(0, new PickUp());
        Assert.False(g.MustPickUp);
        Assert.Empty(g.PlayPile);
        Assert.Equal(3, g.Players[0].Hand.Count);   // 5H, KH and the 4S
        Assert.Contains(C("4S"), g.Players[0].Hand);
        Assert.Equal(0, g.Current);                 // then they must play a card from that hand
        g.Do(0, P("4S"));
    }

    [Fact]
    public void Blind_cards_wait_until_hand_and_face_up_are_gone()
    {
        Playing(["3S", "3H"], faceDown: ["9S", "JS"]).Refused(0, new FlipBlind(0));
        Playing(["", "3H"], faceUp: ["4S", "QS"]).Refused(0, new FlipBlind(0));
    }
}

public class GoingOutTests
{
    [Fact]
    public void A_player_is_out_when_their_last_card_is_played()
    {
        var g = Playing(["", "3H", "3D"], faceUp: ["", "QS", "QS"], faceDown: ["9S", "JS", "JS"]).Do(0, new FlipBlind(0));

        Assert.True(g.IsOut(0));
        Assert.Equal([0], g.FinishOrder);
        Assert.Equal(1, g.Current);
        Assert.Equal(Phase.Playing, g.Phase);
    }

    [Fact]
    public void Play_skips_players_who_are_out()
    {
        var g = Playing(["", "3H", "3D"], faceUp: ["", "QS", "QS"], faceDown: ["9S", "JS", "JS"])
            .Do(0, new FlipBlind(0));   // seat 0 goes out
        g = g.Do(1, new PickUp()).Do(1, P("3H")).Do(2, P("3D"));

        Assert.Equal(1, g.Current);   // seat 0 is out, so play goes from 2 straight back to 1
    }

    [Fact]
    public void Burning_with_the_last_card_means_out_with_no_extra_go()
    {
        var g = Playing(["", "3H", "3D"], pile: "KH", faceUp: ["", "QS", "QS"], faceDown: ["10S", "JS", "JS"])
            .Do(0, new FlipBlind(0));

        Assert.True(g.IsOut(0));
        Assert.Empty(g.PlayPile);
        Assert.Equal(1, g.Current);
    }

    [Fact]
    public void The_game_ends_when_one_player_is_left_and_they_are_the_loser()
    {
        var g = Playing(["", "3H"], faceUp: ["", "QS"], faceDown: ["9S", "JS"]).Do(0, new FlipBlind(0));

        Assert.Equal(Phase.Over, g.Phase);
        Assert.Equal([0, 1], g.FinishOrder);
        Assert.Equal(1, g.Loser);
    }

    [Fact]
    public void Nothing_can_be_played_after_the_game_is_over()
    {
        var g = Playing(["", "3H"], faceUp: ["", "QS"], faceDown: ["9S", "JS"]).Do(0, new FlipBlind(0));

        g.Refused(1, P("3H"));
    }
}

public class ForfeitTests
{
    [Fact]
    public void A_forfeit_ends_the_game_and_the_forfeiter_is_the_loser()
    {
        // Seat 1 holds 5 + 6 table cards = 11; seat 2 holds 2 + 6 = 8, so seat 2 places higher.
        var g = Playing(["3S", "3H 4H 5H 6H 7H", "3D 4D"]).Do(0, new Forfeit());

        Assert.Equal(Phase.Over, g.Phase);
        Assert.Equal([2, 1, 0], g.FinishOrder);
        Assert.Equal(0, g.Loser);
        Assert.Equal(0, g.ForfeitedBy);
    }

    [Fact]
    public void Players_already_out_keep_their_places()
    {
        var g = Playing(["", "3H", "3D 4D 5D", "3C"], faceUp: ["", "QS", "QS", "QS"], faceDown: ["9S", "JS", "JS", "JS"])
            .Do(0, new FlipBlind(0))   // seat 0 out first
            .Do(1, new Forfeit());

        Assert.Equal([0, 3, 2, 1], g.FinishOrder);
    }

    [Fact]
    public void A_player_can_forfeit_when_it_isnt_their_turn()
    {
        var g = Playing(["3S", "3H"], current: 0).Do(1, new Forfeit());

        Assert.Equal(1, g.Loser);
    }

    [Fact]
    public void A_player_can_forfeit_while_choosing_face_up_cards()
    {
        var g = Choosing(["5S 9S QS KS KH KD", "4C 6C 7C AC AH AD"]).Do(0, new Forfeit());

        Assert.Equal(Phase.Over, g.Phase);
        Assert.Equal(0, g.Loser);
    }
}

public class LegalMovesTests
{
    [Fact]
    public void Only_playable_ranks_are_offered_with_every_count()
    {
        var g = Playing(["4S 9S 9H AC", "3H"], pile: "6H");

        var moves = Rules.LegalMoves(g, 0);

        Assert.Equal(
            ["9S", "9S 9H", "AC", "pick up", "forfeit"],
            moves.Select(m => m switch
            {
                Play p => string.Join(' ', p.Cards.Select(c => c.Rank == Rank.Ace ? "AC" : $"{(int)c.Rank}{c.Suit.ToString()[0]}")),
                PickUp => "pick up",
                Forfeit => "forfeit",
                _ => m.ToString()!,
            }));
    }

    [Fact]
    public void Every_legal_move_is_accepted()
    {
        var g = Playing(["4S 9S 9H AC 2D 8C", "3H"], pile: "6H");

        foreach (var move in Rules.LegalMoves(g, 0))
            Assert.True(Rules.Apply(g, 0, move).Ok, $"{move} was listed as legal but refused");
    }

    /// <summary>
    /// Everything about a position that decides what happens next. "Pick up, then play" means a game can return to
    /// exactly the same position and loop forever (e.g. two players passing three aces back and forth). That is
    /// allowed by the rules, so whole-game tests stop at a repeat and count it as a finished stalemate.
    /// </summary>
    internal static string Position(GameState g) =>
        $"{g.Current}|{g.MustDraw}|{g.MustPickUp}|{string.Join(",", g.PlayPile)}|{g.DrawPile.Count}|" +
        string.Join(";", g.Players.Select(p =>
            string.Join(",", p.Hand.OrderBy(c => c.Rank).ThenBy(c => c.Suit)) + "/" +
            string.Join(",", p.FaceUp) + "/" + string.Join(",", p.FaceDown)));

    [Fact]
    public void A_whole_random_game_plays_to_the_end_using_only_legal_moves()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var rng = new Random(seed);
            var g = Rules.NewGame(2 + seed % 4, dealer: 0, rng);
            var seen = new HashSet<string>();
            var stalemate = false;
            for (var turn = 0; turn < 20_000 && g.Phase != Phase.Over && !stalemate; turn++)
            {
                var player = g.Phase == Phase.ChoosingFaceUp
                    ? Enumerable.Range(0, g.PlayerCount).First(p => !g.Players[p].IsReady)
                    : g.Current;
                // Never forfeit or pick up by choice, so games actually finish.
                var moves = Rules.LegalMoves(g, player).Where(m => m is not Forfeit).ToList();
                var plays = moves.Where(m => m is not PickUp).ToList();
                var move = plays.Count > 0 ? plays[rng.Next(plays.Count)] : moves[rng.Next(moves.Count)];
                var result = Rules.Apply(g, player, move);
                Assert.True(result.Ok, $"seed {seed}: {move} refused: {result.Error}");
                g = result.State;

                var total = g.DrawPile.Count + g.PlayPile.Count + g.BurnPile.Count + g.Players.Sum(p => p.CardsHeld);
                Assert.Equal(52, total);   // no card is ever lost or duplicated
                if (g.Phase == Phase.Playing) stalemate = !seen.Add(Position(g));
            }
            Assert.True(g.Phase == Phase.Over || stalemate, $"seed {seed}: the game neither finished nor settled into a loop");
            if (g.Phase == Phase.Over) Assert.Equal(g.PlayerCount, g.FinishOrder.Distinct().Count());
        }
    }
}

public class TakeFaceUpTests
{
    [Fact]
    public void An_empty_hand_can_take_one_face_up_card_and_it_stays_their_turn()
    {
        var g = Playing(["", "3H"], pile: "AH", faceUp: ["4S 5S 6S", "QS"]).Do(0, new TakeFaceUp(C("4S")));

        Assert.Equal([C("4S")], g.Players[0].Hand);
        Assert.Equal(new Card?[] { null, C("5S"), C("6S") }, g.Players[0].FaceUp.ToArray());
        Assert.Equal([C("AH")], g.PlayPile);   // the pile stays put
        Assert.Equal(0, g.Current);            // still their go: the card has to go down, or the pile comes up
    }

    [Fact]
    public void A_taken_card_that_can_go_must_be_played_before_the_turn_moves_on()
    {
        var g = Playing(["", "3H"], pile: "4D", faceUp: ["9S 5S 6S", "QS"]).Do(0, new TakeFaceUp(C("9S")));

        var legal = Rules.LegalMoves(g, 0);
        Assert.Contains(legal, m => m is Play p && p.Cards.SequenceEqual([C("9S")]));
        Assert.DoesNotContain(legal, m => m is TakeFaceUp);
        Assert.NotNull(g.Refused(0, new TakeFaceUp(C("5S"))));   // the hand isn't empty any more

        g = g.Do(0, P("9S"));
        Assert.Equal(C("9S"), g.PlayPile[^1]);
        Assert.Equal(1, g.Current);
    }

    [Fact]
    public void A_taken_card_that_can_t_go_means_picking_up_the_pile_and_playing_on()
    {
        var g = Playing(["", "3H"], pile: "AH", faceUp: ["4S 5S 6S", "QS"]).Do(0, new TakeFaceUp(C("4S")));

        Assert.Equal(["PickUp", "Forfeit"], Rules.LegalMoves(g, 0).Select(m => m.GetType().Name));
        g = g.Do(0, new PickUp());
        Assert.Equal(0, g.Current);
        Assert.Equal(2, g.Players[0].Hand.Count);   // the 4 they took, and the ace from the pile
    }

    [Fact]
    public void Face_up_cards_of_one_rank_can_be_taken_together()
    {
        var g = Playing(["", "3H"], pile: "AH", faceUp: ["8S 8H 6S", "QS"]).Do(0, new TakeFaceUp(C("8S"), C("8H")));

        Assert.Equal(2, g.Players[0].Hand.Count);
        Assert.Equal(new Card?[] { null, null, C("6S") }, g.Players[0].FaceUp.ToArray());
    }

    [Fact]
    public void Taking_is_refused_with_cards_in_hand_mixed_ranks_or_someone_elses_cards()
    {
        Assert.Contains("hand is empty", Playing(["3S", "3H"], faceUp: ["4S", "QS"]).Refused(0, new TakeFaceUp(C("4S"))));
        Playing(["", "3H"], faceUp: ["4S 5S", "QS"]).Refused(0, new TakeFaceUp(C("4S"), C("5S")));
        Playing(["", "3H"], faceUp: ["4S", "QS"]).Refused(0, new TakeFaceUp(C("QS")));
        Playing(["", "3H"], faceUp: ["", "QS"], faceDown: ["4S", "JS"]).Refused(0, new TakeFaceUp(C("4S")));
    }

    [Fact]
    public void Taking_is_a_legal_move_only_with_an_empty_hand()
    {
        Assert.Contains(Rules.LegalMoves(Playing(["", "3H"], pile: "AH", faceUp: ["4S 4H", "QS"]), 0),
            m => m is TakeFaceUp t && t.Cards.Length == 2);
        Assert.DoesNotContain(Rules.LegalMoves(Playing(["3S", "3H"], faceUp: ["4S", "QS"]), 0), m => m is TakeFaceUp);
    }

    [Fact]
    public void The_pick_up_loop_ends_when_bots_take_face_up_cards()
    {
        // Both players have empty hands and face-up cards that can't beat the aces: before this rule, each picked
        // up the aces and had to play them straight back, forever.
        var g = Playing(["", "AC AS AH"], current: 1, faceUp: ["4D 5D 6D", "3S 4S 5S"]);
        var bot = new Bots.EasyBot(new Random(1));

        for (var move = 0; move < 500 && g.Phase != Phase.Over; move++)
        {
            var seat = g.Current;
            g = g.Do(seat, bot.ChooseMove(g, seat)!);
        }

        Assert.Equal(Phase.Over, g.Phase);
    }
}
