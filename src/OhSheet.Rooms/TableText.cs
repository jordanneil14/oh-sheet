using OhSheet.Engine;

namespace OhSheet.Rooms;

/// <summary>
/// The banner over the pile: what just happened and whose turn it is, worded for the player looking at it ("You" for
/// them, names for everyone else). Built only from that player's view, so solo games, the host and guests all word
/// it the same way.
/// </summary>
public static class TableText
{
    /// <summary>The banner after <paramref name="events"/> by <paramref name="actor"/> (none: just whose turn it is).</summary>
    public static string Banner(PlayerView v, IReadOnlyList<string> names, IEnumerable<GameEvent>? events = null, int? actor = null) =>
        v.Phase == Phase.ChoosingFaceUp ? Choosing(v)
        : Turn(v, names, events is null || actor is null ? null : Describe(events, actor.Value, v.Seat, names));

    public static string Choosing(PlayerView v)
    {
        var placed = v.Me.FaceUpPlaced;
        if (v.Me.IsReady) return "Waiting for the others…";
        // Kept short so it fits in two lines between the side seats; the Ready button shows the count.
        return placed == 3 ? "Tap Ready to start"
            : placed == 0 ? "Choose 3 cards to put face up"
            : $"Choose {3 - placed} more to put face up";
    }

    public static string Turn(PlayerView v, IReadOnlyList<string> names, string? happened)
    {
        if (v.Phase == Phase.Over) return happened ?? "";
        string turn;
        if (v.MyTurn)
        {
            var top = v.PlayPile.Count > 0 ? v.PlayPile[^1] : (Card?)null;
            turn = v.MustPickUp ? "Double-tap the pile to pick it up"
                : v.MustDraw ? DrawPrompt(v)
                : v.OpeningRank is { } open ? $"You start: play your {Card.RankLabel(open)}"
                : top?.Rank == Rank.Eight && v.EffectiveTop is { } beneath ? $"Your turn: play on the {Card.RankLabel(beneath.Rank)} beneath"
                : v.Me.Source == Source.FaceDown ? "Your turn: flip a face-down card"
                : v.PlayPile.IsEmpty ? "Your turn: play any card"
                : "Your turn";
        }
        else
        {
            turn = $"{names[v.Current]}'s turn";
        }
        return happened is null ? turn : $"{happened} · {turn}";
    }

    /// <summary>"Tap the draw pile to pick up 2 cards": one tap a card, so it counts down as they tap.</summary>
    public static string DrawPrompt(PlayerView v) =>
        v.CardsToDraw == 1 ? "Tap the draw pile to pick up 1 card" : $"Tap the draw pile to pick up {v.CardsToDraw} cards";

    /// <summary>One line for the most telling thing in <paramref name="events"/>, or null if none is worth saying.</summary>
    public static string? Describe(IEnumerable<GameEvent> events, int actor, int viewer, IReadOnlyList<string> names)
    {
        string Who(int seat) => seat == viewer ? "You" : names[seat];
        string? line = null;
        foreach (var e in events)
        {
            line = e switch
            {
                PlayStarted p => p.Starter == viewer ? null : $"{Who(p.Starter)} starts",
                PileBurned => actor == viewer ? "Burnt!" : $"{Who(actor)} burnt the pile",
                PlayerSkipped p => p.Player == viewer ? $"{Who(actor)} played a 7: you miss a go" : $"{Who(actor)} played a 7: {Who(p.Player)} misses a go",
                BlindCardFlipped { Played: false } b => $"{Who(b.Player)} flipped a {b.Card}: it can't go",
                PilePickedUp p when line is null => $"{Who(p.Player)} picked up {p.Count} card{(p.Count == 1 ? "" : "s")}",
                FaceUpTaken t => $"{Who(t.Player)} took {(t.Cards.Length == 1 ? "a " + Card.RankLabel(t.Cards[0].Rank) : t.Cards.Length + " × " + Card.RankLabel(t.Cards[0].Rank))} into {(t.Player == viewer ? "your" : "their")} hand",
                PlayerWentOut p => p.Player == viewer ? "You're out!" : $"{Who(p.Player)} is out",
                PlayerForfeited p => p.Player == viewer ? "You left the game" : $"{Who(p.Player)} left the game",
                _ => line,
            };
        }
        return line;
    }
}
