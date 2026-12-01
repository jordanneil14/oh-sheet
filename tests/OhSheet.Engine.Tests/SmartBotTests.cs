using OhSheet.Engine.Bots;
using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class NormalBotTests
{
    private static readonly NormalBot Bot = new(new Random(1));

    private static string Cards(Move? move) =>
        move is Play p ? string.Join(' ', p.Cards.Select(c => c.ToString())) : move?.GetType().Name ?? "nothing";

    [Fact]
    public void Puts_power_cards_and_high_cards_face_up()
    {
        var g = Choosing(["3S 10S KS 4H 2D 5C", "4C 6C 7C AC AH AD"]);

        for (var i = 0; i < 3; i++) g = g.Do(0, Bot.ChooseMove(g, 0)!);

        Assert.Equal(["10♠", "2♦", "K♠"], g.Players[0].FaceUp.OfType<Card>().Select(c => c.ToString()).Order());
        Assert.IsType<Ready>(Bot.ChooseMove(g, 0));
    }

    [Fact]
    public void Plays_its_lowest_ordinary_rank_and_saves_power_cards()
    {
        var g = Playing(["2S 9S 9H KC", "3H"], pile: "6H");

        Assert.Equal("9♠ 9♥", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Spends_a_power_card_rather_than_pick_up_and_keeps_the_ten_for_last()
    {
        var g = Playing(["10S 2S 4C", "3H"], pile: "KH");

        Assert.Equal("2♠", Cards(Bot.ChooseMove(g, 0)));
    }

    [Fact]
    public void Draws_when_it_must()
    {
        var g = Playing(["9S 4C", "3H"], draw: "5D 6D").Do(0, P("4C"));

        Assert.IsType<Draw>(Bot.ChooseMove(g, 0));
    }
}

public class HardBotTests
{
    [Fact]
    public void Imagines_only_what_it_cannot_see()
    {
        var g = Playing(["5S 9S 7C", "3H 4H 6H", "2D 8D"], pile: "4D KC", draw: "2C 3C 4C 5C",
                        faceUp: ["QS QH QD", "AS AH", "6D"], faceDown: ["JS JH JD", "10S 10H 10D", "9C 9H"]);
        g = g with { BurnPile = [.. Cs("AC AD")] };

        var guess = HardBot.Reshuffle(g, 0, new Random(7));

        // What seat 0 can see stays exactly where it is.
        Assert.Equal(g.Players[0].Hand, guess.Players[0].Hand);
        Assert.Equal(g.PlayPile, guess.PlayPile);
        for (var p = 0; p < 3; p++) Assert.Equal(g.Players[p].FaceUp, guess.Players[p].FaceUp);
        // Everything else is dealt back in at random, keeping how many cards each place holds.
        for (var p = 1; p < 3; p++) Assert.Equal(g.Players[p].Hand.Count, guess.Players[p].Hand.Count);
        for (var p = 0; p < 3; p++)
            Assert.Equal(g.Players[p].FaceDown.Select(c => c is null), guess.Players[p].FaceDown.Select(c => c is null));
        Assert.Equal(g.DrawPile.Count, guess.DrawPile.Count);
        Assert.Equal(g.BurnPile.Count, guess.BurnPile.Count);
        Assert.Equal(AllCards(g), AllCards(guess));
    }

    private static IEnumerable<string> AllCards(GameState g) =>
        g.Players.SelectMany(p => p.Hand.Concat(p.FaceUp.OfType<Card>()).Concat(p.FaceDown.OfType<Card>()))
            .Concat(g.DrawPile).Concat(g.PlayPile).Concat(g.BurnPile)
            .Select(c => c.ToString()).Order();

    [Fact]
    public void Only_ever_chooses_moves_the_rules_allow()
    {
        var bot = new HardBot(new Random(3), tries: 6);
        var rng = new Random(3);
        var g = Rules.NewGame(3, dealer: 0, rng);
        for (var step = 0; step < 2_000 && g.Phase != Phase.Over; step++)
        {
            var seat = g.Phase == Phase.ChoosingFaceUp ? Enumerable.Range(0, 3).First(p => !g.Players[p].IsReady) : g.Current;
            g = g.Do(seat, bot.ChooseMove(g, seat)!);   // Do fails the test if the move is refused
        }
        Assert.Equal(Phase.Over, g.Phase);
    }
}

public class BotStrengthTests
{
    /// <summary>Plays two levels head to head; returns how often <paramref name="a"/> wins.</summary>
    private static double WinRate(Difficulty a, Difficulty b, int games)
    {
        var wins = 0;
        var played = 0;
        for (var seed = 0; seed < games; seed++)
        {
            var rng = new Random(seed);
            // Swap seats every other game so neither level always sits first.
            var aSeat = seed % 2;
            IBot[] bots = aSeat == 0
                ? [BotFactory.Create(a, rng), BotFactory.Create(b, rng)]
                : [BotFactory.Create(b, rng), BotFactory.Create(a, rng)];

            var g = Rules.NewGame(2, dealer: seed / 2 % 2, rng);
            for (var step = 0; step < 5_000 && g.Phase != Phase.Over; step++)
            {
                var seat = g.Phase == Phase.ChoosingFaceUp ? Enumerable.Range(0, 2).First(p => !g.Players[p].IsReady) : g.Current;
                g = g.Do(seat, bots[seat].ChooseMove(g, seat)!);
            }
            if (g.Phase != Phase.Over) continue;
            played++;
            if (g.Loser != aSeat) wins++;
        }
        return (double)wins / played;
    }

    [Fact]
    public void Normal_beats_easy_most_of_the_time() =>
        Assert.InRange(WinRate(Difficulty.Normal, Difficulty.Easy, 400), 0.6, 1);

    // Slow (about half a minute): Hard imagines thousands of games to choose its moves.
    [Fact]
    public void Hard_beats_normal_more_often_than_not() =>
        Assert.InRange(WinRate(Difficulty.Hard, Difficulty.Normal, 100), 0.53, 1);

    [Theory]
    [InlineData(Difficulty.Normal, 2, 100)]
    [InlineData(Difficulty.Normal, 5, 100)]
    [InlineData(Difficulty.Hard, 2, 10)]
    [InlineData(Difficulty.Hard, 5, 5)]
    public void A_table_of_bots_always_finishes_its_games(Difficulty difficulty, int players, int games)
    {
        for (var seed = 0; seed < games; seed++)
        {
            var rng = new Random(seed);
            var bot = BotFactory.Create(difficulty, rng);
            var g = Rules.NewGame(players, dealer: seed % players, rng);
            for (var step = 0; step < 10_000 && g.Phase != Phase.Over; step++)
            {
                var seat = g.Phase == Phase.ChoosingFaceUp ? Enumerable.Range(0, players).First(p => !g.Players[p].IsReady) : g.Current;
                var move = bot.ChooseMove(g, seat);
                Assert.NotNull(move);
                g = g.Do(seat, move);
            }
            Assert.True(g.Phase == Phase.Over, $"seed {seed} didn't finish");
        }
    }
}
