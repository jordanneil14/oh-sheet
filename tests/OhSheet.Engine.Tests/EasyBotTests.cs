using OhSheet.Engine.Bots;
using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class EasyBotTests
{
    private static readonly EasyBot Bot = new(new Random(1));

    private static string Cards(Move? move) =>
        move is Play p ? string.Join(' ', p.Cards.Select(c => c.ToString())) : move?.GetType().Name ?? "nothing";

    [Fact]
    public void Plays_every_card_of_the_lowest_legal_rank()
    {
        var g = Playing(["4S 9S 9H 9D KC", "3H"], pile: "6H");

        Assert.Equal("9♠ 9♥ 9♦", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Never_saves_power_cards()
    {
        var g = Playing(["2S 9S KC", "3H"], pile: "6H");

        Assert.Equal("2♠", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Spends_a_ten_when_it_is_the_lowest_playable_card()
    {
        var g = Playing(["10S QC 4C", "3H"], pile: "JH");

        Assert.Equal("10♠", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Picks_up_when_nothing_is_legal()
    {
        var g = Playing(["4S 5S", "3H"], pile: "KH");

        Assert.IsType<PickUp>(Bot.ChooseMove(g, 0));
    }

    [Fact]
    public void Plays_face_up_cards_once_the_hand_is_gone()
    {
        var g = Playing(["", "3H"], pile: "5H", faceUp: ["4S 9S 9H", "QS"]);

        Assert.Equal("9♠ 9♥", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Flips_a_face_down_card_in_blind_play()
    {
        var g = Playing(["", "3H"], pile: "5H", faceUp: ["", "QS"], faceDown: ["9S JH", "JS"]);

        Assert.IsType<FlipBlind>(Bot.ChooseMove(g, 0));
    }

    [Fact]
    public void Picks_up_after_flipping_a_face_down_card_that_cant_go()
    {
        var g = Playing(["", "3H"], pile: "KH", faceUp: ["", "QS"], faceDown: ["4S", "JS"]).Do(0, new FlipBlind(0));

        Assert.IsType<PickUp>(Bot.ChooseMove(g, 0));
    }

    [Fact]
    public void Waits_when_it_is_not_its_turn()
    {
        Assert.Null(Bot.ChooseMove(Playing(["9S", "9H"], current: 1), 0));
    }

    [Fact]
    public void Chooses_three_face_up_cards_then_gets_ready()
    {
        var g = Choosing(["5S 9S QS KS KH KD", "4C 6C 7C AC AH AD"]);

        for (var i = 0; i < 3; i++) g = g.Do(0, Bot.ChooseMove(g, 0)!);
        Assert.Equal(3, g.Players[0].FaceUpPlaced);
        Assert.IsType<Ready>(Bot.ChooseMove(g, 0));

        g = g.Do(0, new Ready());
        Assert.Null(Bot.ChooseMove(g, 0));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void A_table_of_easy_bots_always_finishes_a_game_or_settles_into_a_loop(int players)
    {
        var finished = 0;
        for (var seed = 0; seed < 100; seed++)
        {
            var rng = new Random(seed);
            var bot = new EasyBot(rng);
            var g = Rules.NewGame(players, dealer: seed % players, rng);
            var seen = new HashSet<string>();
            var stalemate = false;

            for (var step = 0; step < 10_000 && g.Phase != Phase.Over && !stalemate; step++)
            {
                var seat = g.Phase == Phase.ChoosingFaceUp
                    ? Enumerable.Range(0, players).First(p => !g.Players[p].IsReady)
                    : g.Current;
                var move = bot.ChooseMove(g, seat);
                Assert.NotNull(move);
                g = g.Do(seat, move);
                // "Pick up, then play" can loop forever (see LegalMovesTests.Position); that's a stalemate, not a bug.
                if (g.Phase == Phase.Playing) stalemate = !seen.Add(LegalMovesTests.Position(g));
            }

            Assert.True(g.Phase == Phase.Over || stalemate, $"seed {seed}: neither finished nor looped");
            Assert.Null(g.ForfeitedBy);
            if (g.Phase == Phase.Over) finished++;
        }
        Assert.True(finished >= 80, $"only {finished} of 100 games finished");   // loops stay the exception
    }

    [Fact]
    public void Picking_up_three_aces_with_nothing_else_in_hand_loops_forever()
    {
        // You have no hand; your face-up cards can't beat aces. The bot plays three aces, you pick them up and must
        // play them straight back; the bot can't beat them either, picks them up and plays them back, and so on.
        var g = Playing(["", "AC AS AH"], current: 1, faceUp: ["4D 5D 6D", "3S 4S 5S"], faceDown: ["JC QC KC", "JS QS KS"]);
        var start = LegalMovesTests.Position(g);

        g = g.Do(1, P("AC AS AH"))   // bot plays the aces
             .Do(0, new PickUp())    // you can't beat them, so you pick them up
             .Do(0, P("AC AS AH"))   // and must play them straight back
             .Do(1, new PickUp())    // the bot can't beat them, picks them up
             ;                       // and it's the bot's go with three aces again

        Assert.Equal(start, LegalMovesTests.Position(g));
    }
}

public class EasyBotTakeFaceUpTests
{
    [Fact]
    public void Stuck_on_face_up_cards_it_takes_its_lowest_instead_of_picking_up()
    {
        var g = Table.Playing(["", "3H"], pile: "AH", faceUp: ["9S 4S 4H", "QS"]);

        var move = Assert.IsType<TakeFaceUp>(new Bots.EasyBot(new Random(1)).ChooseMove(g, 0));
        Assert.Equal([Table.C("4S"), Table.C("4H")], move.Cards.OrderBy(c => c.Suit));
    }

    [Fact]
    public void It_still_plays_a_face_up_card_when_one_is_legal()
    {
        var g = Table.Playing(["", "3H"], pile: "5H", faceUp: ["9S 4S", "QS"]);

        Assert.IsType<Play>(new Bots.EasyBot(new Random(1)).ChooseMove(g, 0));
    }
}
