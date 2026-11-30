using System.Text.Json;

namespace OhSheet.Engine.Tests;

public class SaveTests
{
    [Fact]
    public void A_game_survives_a_save_and_load_round_trip()
    {
        var rng = new Random(3);
        var g = Rules.NewGame(3, 0, rng);
        var bot = new Bots.EasyBot(rng);
        for (var i = 0; i < 40 && g.Phase != Phase.Over; i++)
        {
            var seat = g.Phase == Phase.ChoosingFaceUp ? Enumerable.Range(0, 3).First(p => !g.Players[p].IsReady) : g.Current;
            g = Rules.Apply(g, seat, bot.ChooseMove(g, seat)!).State;
        }

        var loaded = JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(g))!;

        Assert.Equal(JsonSerializer.Serialize(g), JsonSerializer.Serialize(loaded));
        Assert.Equal(g.Current, loaded.Current);
        Assert.Equal(g.PlayPile, loaded.PlayPile);
        Assert.Equal(g.Players[1].FaceUp.ToArray(), loaded.Players[1].FaceUp.ToArray());
        Assert.Equal(Rules.LegalMoves(g, g.Current).Count, Rules.LegalMoves(loaded, loaded.Current).Count);
    }
}
