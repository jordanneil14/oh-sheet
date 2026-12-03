namespace OhSheet.Engine.Bots;

/// <summary>A computer player. Bots run on the phone for solo play and on the server to fill online seats.</summary>
public interface IBot
{
    /// <summary>
    /// The bot's next move for <paramref name="seat"/>, or null when it has nothing to do (not its turn, already
    /// ready, out, or the game is over). The move is always one <see cref="Rules.Apply"/> accepts.
    /// </summary>
    Move? ChooseMove(GameState state, int seat);
}

/// <summary>
/// Easy (MVP): plays every card it holds of the lowest legal rank in one go, from its hand or its face-up cards.
/// It never saves power cards, so a 2, 7, 8 or 10 goes as soon as it is the lowest card it can play. It picks its
/// 3 face-up cards at random. When nothing is legal it takes its lowest face-up card(s) into its hand if its hand
/// is empty, then picks up the pile (taking doesn't end the turn). It flips a random face-down card in blind play.
/// It never forfeits.
/// </summary>
public sealed class EasyBot(Random rng) : IBot
{
    public Move? ChooseMove(GameState state, int seat)
    {
        if (state.Phase == Phase.Over || state.IsOut(seat)) return null;
        var me = state.Players[seat];

        if (state.Phase == Phase.ChoosingFaceUp)
        {
            if (me.IsReady) return null;
            if (me.FaceUpPlaced == PlayerState.TableSlots) return new Ready();
            return new PlaceFaceUp(me.Hand[rng.Next(me.Hand.Count)]);
        }

        if (state.Current != seat) return null;
        if (state.MustDraw) return new Draw();

        var legal = Rules.LegalMoves(state, seat);

        var blind = legal.OfType<FlipBlind>().ToList();
        if (blind.Count > 0) return blind[rng.Next(blind.Count)];

        // Plays are listed per rank with every count; the last one of the lowest rank plays all of them.
        var plays = legal.OfType<Play>().ToList();
        if (plays.Count > 0)
        {
            var lowest = plays.Min(p => p.Cards[0].Rank);
            return plays.Where(p => p.Cards[0].Rank == lowest).MaxBy(p => p.Cards.Length);
        }

        // Stuck on its face-up cards: take the lowest of them into the hand first (it then has to pick up the pile), so
        // the pick-up isn't followed by playing the same cards straight back. Each take uses up face-up cards for good,
        // so this can only happen a few times a game.
        var takes = legal.OfType<TakeFaceUp>().ToList();
        if (takes.Count > 0)
        {
            var lowest = takes.Min(t => t.Cards[0].Rank);
            return takes.Where(t => t.Cards[0].Rank == lowest).MaxBy(t => t.Cards.Length);
        }

        return legal.OfType<PickUp>().FirstOrDefault();
    }
}
