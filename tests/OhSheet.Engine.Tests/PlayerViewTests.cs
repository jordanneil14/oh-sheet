using System.Text.Json;
using OhSheet.Engine.Bots;
using static OhSheet.Engine.Tests.Table;

namespace OhSheet.Engine.Tests;

public class PlayerViewTests
{
    /// <summary>Every card a view mentions, wherever it appears.</summary>
    private static IEnumerable<Card> CardsIn(PlayerView v) =>
        v.Players.SelectMany(p => p.Hand.Concat(p.FaceUp.OfType<Card>())).Concat(v.PlayPile);

    /// <summary>The cards <paramref name="seat"/> is allowed to know: their own hand, every face-up card and the pile.</summary>
    private static HashSet<Card> Visible(GameState g, int seat) =>
        [.. g.Players[seat].Hand, .. g.Players.SelectMany(p => p.FaceUp.OfType<Card>()), .. g.PlayPile];

    [Fact]
    public void A_view_shows_your_hand_but_only_counts_everyone_elses()
    {
        var g = Playing(["5S 9S", "3H 4H 6H"], pile: "4D", draw: "2C 3C");

        var v = PlayerView.For(g, 0);

        Assert.Equal(Cs("5S 9S"), v.Me.Hand);
        Assert.Empty(v.Players[1].Hand);
        Assert.Equal(3, v.Players[1].HandCount);
        Assert.Equal(Source.Hand, v.Players[1].Source);
        Assert.Equal(2, v.DrawCount);
    }

    [Fact]
    public void Face_down_cards_stay_hidden_even_from_their_owner()
    {
        var g = Playing(["", "3H"], faceUp: ["", "QS"], faceDown: ["9S JH", "JS"]);

        var v = PlayerView.For(g, 0);

        Assert.Equal([true, true, false], v.Me.FaceDown.ToArray());
        Assert.Equal(Source.FaceDown, v.Me.Source);
        Assert.DoesNotContain(C("9S"), CardsIn(v));
        Assert.DoesNotContain(C("JH"), CardsIn(v));
    }

    [Fact]
    public void Face_up_cards_and_the_pile_are_public()
    {
        var g = Playing(["5S", "3H"], pile: "4D 6C", faceUp: ["QS QH QD", "AS AH AD"]);

        var v = PlayerView.For(g, 1);

        Assert.Equal(g.Players[0].FaceUp, v.Players[0].FaceUp);
        Assert.Equal(g.PlayPile, v.PlayPile);
        Assert.Equal(Rank.Six, v.EffectiveTop?.Rank);
        Assert.True(v.CanPlayOnPile(Rank.Seven));
        Assert.False(v.CanPlayOnPile(Rank.Five));
    }

    [Fact]
    public void The_turn_flags_carry_over()
    {
        var g = Playing(["9S 9H 4C", "3H"], draw: "5D 6D 7D").Do(0, P("9S 9H"));

        var v = PlayerView.For(g, 0);

        Assert.True(v.MustDraw);
        Assert.True(v.MyTurn);
        Assert.False(PlayerView.For(g, 1).MyTurn);
    }

    [Fact]
    public void Seats_are_counted_clockwise_from_the_viewer()
    {
        var v = PlayerView.For(Playing(["5S", "3H", "4H", "6H"]), 2);

        Assert.Equal([2, 3, 0, 1], Enumerable.Range(0, 4).Select(v.SeatAt));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void No_view_ever_shows_a_card_its_player_is_not_allowed_to_see(int players)
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var rng = new Random(seed);
            var bot = new EasyBot(rng);
            var g = Rules.NewGame(players, dealer: seed % players, rng);

            for (var step = 0; step < 1_500 && g.Phase != Phase.Over; step++)
            {
                for (var seat = 0; seat < players; seat++)
                {
                    var v = PlayerView.For(g, seat);
                    var allowed = Visible(g, seat);
                    foreach (var card in CardsIn(v))
                        Assert.True(allowed.Contains(card), $"seed {seed}, move {step}: seat {seat} could see {card}");

                    // Counts still add up to the whole deck, so the table can draw every stack.
                    var total = v.DrawCount + v.PlayPile.Count + v.BurnCount + v.Players.Sum(p => p.CardsHeld);
                    Assert.Equal(52, total);
                }

                var actor = g.Phase == Phase.ChoosingFaceUp ? Enumerable.Range(0, players).First(p => !g.Players[p].IsReady) : g.Current;
                g = g.Do(actor, bot.ChooseMove(g, actor)!);
            }
        }
    }

    [Fact]
    public void Every_kind_of_event_survives_a_json_round_trip()
    {
        List<GameEvent> events =
        [
            new PlayStarted(1, Rank.Three), new CardsPlayed(0, [.. Cs("9S 9H")], Source.Hand), new CardsDrawn(0, 2),
            new PileBurned(0, 5), new PlayerSkipped(2), new PilePickedUp(1, 4), new FaceUpTaken(1, [.. Cs("QS")]),
            new BlindCardFlipped(2, C("JH"), false), new PlayerWentOut(0, 1), new PlayerForfeited(1), new GameOver(1),
        ];

        var json = JsonSerializer.Serialize(events);
        var back = JsonSerializer.Deserialize<List<GameEvent>>(json)!;

        Assert.Equal(events.Select(e => e.GetType()), back.Select(e => e.GetType()));
        Assert.Equal(Cs("9S 9H"), ((CardsPlayed)back[1]).Cards);
        Assert.Equal(C("JH"), ((BlindCardFlipped)back[7]).Card);
        Assert.Equal(new PlayerWentOut(0, 1), back[8]);
    }

    [Fact]
    public void A_view_survives_a_json_round_trip()
    {
        var g = Playing(["5S 9S", "3H 4H"], pile: "4D 8C", draw: "2C", faceDown: ["JS", "JH JD"]);
        var v = PlayerView.For(g, 1);

        var back = JsonSerializer.Deserialize<PlayerView>(JsonSerializer.Serialize(v))!;

        Assert.Equal(v.Me.Hand, back.Me.Hand);
        Assert.Equal(v.Players[0].FaceDown.ToArray(), back.Players[0].FaceDown.ToArray());
        Assert.Equal(v.Players[0].FaceUp.ToArray(), back.Players[0].FaceUp.ToArray());
        Assert.Equal(v.PlayPile, back.PlayPile);
        Assert.Equal(v.Players[0].HandCount, back.Players[0].HandCount);
        Assert.Equal(v.Current, back.Current);
    }
}
