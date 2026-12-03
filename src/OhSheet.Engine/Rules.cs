using System.Collections.Immutable;

namespace OhSheet.Engine;

/// <summary>
/// The rules engine: pure functions over <see cref="GameState"/>. Shared by the app (solo, bots, hints) and the
/// server (online authority). See docs/spec.md, "Core rules".
/// </summary>
public static class Rules
{
    public const int MinPlayers = 2;
    public const int MaxPlayers = 5;
    public const int FaceDownCount = 3;
    public const int DealtHandSize = 6;

    // ---------- new game ----------

    /// <summary>
    /// Deals a new game from <paramref name="deck"/> (index 0 is the top): 3 face-down cards each, then 6 to hand,
    /// one at a time starting left of the dealer. The rest becomes the draw pile.
    /// </summary>
    public static GameState NewGame(int playerCount, int dealer, IReadOnlyList<Card> deck, Ruleset? ruleset = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(playerCount, MinPlayers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(playerCount, MaxPlayers);
        ArgumentOutOfRangeException.ThrowIfNegative(dealer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(dealer, playerCount);
        if (deck.Count < playerCount * (FaceDownCount + DealtHandSize))
            throw new ArgumentException("Not enough cards to deal.", nameof(deck));

        var down = Enumerable.Range(0, playerCount).Select(_ => new List<Card>()).ToArray();
        var hand = Enumerable.Range(0, playerCount).Select(_ => new List<Card>()).ToArray();
        var next = 0;
        for (var round = 0; round < FaceDownCount; round++)
            for (var i = 0; i < playerCount; i++)
                down[(dealer + 1 + i) % playerCount].Add(deck[next++]);
        for (var round = 0; round < DealtHandSize; round++)
            for (var i = 0; i < playerCount; i++)
                hand[(dealer + 1 + i) % playerCount].Add(deck[next++]);

        var players = Enumerable.Range(0, playerCount).Select(p => new PlayerState(
            hand[p].ToImmutableList(),
            Enumerable.Repeat<Card?>(null, PlayerState.TableSlots).ToImmutableArray(),
            down[p].Select(c => (Card?)c).ToImmutableArray())).ToImmutableArray();

        return new GameState(
            ruleset ?? Ruleset.Classic,
            Phase.ChoosingFaceUp,
            players,
            DrawPile: deck.Skip(next).ToImmutableList(),
            PlayPile: [],
            BurnPile: [],
            dealer,
            Current: (dealer + 1) % playerCount,
            OpeningRank: null,
            FinishOrder: [],
            ForfeitedBy: null,
            MoveNumber: 0);
    }

    /// <summary>Deals a new game from a freshly shuffled deck.</summary>
    public static GameState NewGame(int playerCount, int dealer, Random rng, Ruleset? ruleset = null) =>
        NewGame(playerCount, dealer, Deck.Shuffled(rng), ruleset);

    // ---------- applying moves ----------

    public static MoveResult Apply(GameState state, int player, Move move)
    {
        if (player < 0 || player >= state.PlayerCount) return Refuse(state, "No such player.");
        if (state.Phase == Phase.Over) return Refuse(state, "The game is over.");
        if (move is Forfeit) return ApplyForfeit(state, player);

        return state.Phase switch
        {
            Phase.ChoosingFaceUp => move switch
            {
                PlaceFaceUp m => ApplyPlaceFaceUp(state, player, m.Card),
                TakeBack m => ApplyTakeBack(state, player, m.Card),
                Ready => ApplyReady(state, player),
                _ => Refuse(state, "Choose your 3 face-up cards first."),
            },
            _ => move switch
            {
                _ when player != state.Current => Refuse(state, "It isn't your turn."),
                not PickUp when state.MustPickUp => Refuse(state, "That card can't go: double-tap the pile to pick it up."),
                not Draw when state.MustDraw => Refuse(state, "Tap the draw pile to pick up your cards first."),
                Draw when !state.MustDraw => Refuse(state, "You don't need to draw now."),
                Draw => ApplyDraw(state, player),
                Play m => ApplyPlay(state, player, m.Cards),
                PickUp => ApplyPickUp(state, player),
                TakeFaceUp m => ApplyTakeFaceUp(state, player, m.Cards),
                FlipBlind m => ApplyFlipBlind(state, player, m.Slot),
                _ => Refuse(state, "Face-up cards are already chosen."),
            },
        };
    }

    // ---------- choosing face-up cards ----------

    private static MoveResult ApplyPlaceFaceUp(GameState state, int player, Card card)
    {
        var ps = state.Players[player];
        if (ps.IsReady) return Refuse(state, "You're already ready.");
        if (!ps.Hand.Contains(card)) return Refuse(state, "That card isn't in your hand.");
        var slot = ps.FaceUp.IndexOf(null);
        if (slot < 0) return Refuse(state, "All 3 face-up cards are placed.");

        var updated = ps with { Hand = ps.Hand.Remove(card), FaceUp = ps.FaceUp.SetItem(slot, card) };
        return Accept(state with { Players = state.Players.SetItem(player, updated) }, []);
    }

    private static MoveResult ApplyTakeBack(GameState state, int player, Card card)
    {
        var ps = state.Players[player];
        if (ps.IsReady) return Refuse(state, "You're already ready.");
        var slot = ps.FaceUp.IndexOf(card);
        if (slot < 0) return Refuse(state, "That card isn't face up.");

        var updated = ps with { Hand = ps.Hand.Add(card), FaceUp = ps.FaceUp.SetItem(slot, null) };
        return Accept(state with { Players = state.Players.SetItem(player, updated) }, []);
    }

    private static MoveResult ApplyReady(GameState state, int player)
    {
        var ps = state.Players[player];
        if (ps.IsReady) return Refuse(state, "You're already ready.");
        if (ps.FaceUpPlaced != PlayerState.TableSlots) return Refuse(state, "Put exactly 3 cards face up first.");

        state = state with { Players = state.Players.SetItem(player, ps with { IsReady = true }) };
        if (!state.Players.All(p => p.IsReady)) return Accept(state, []);

        // Everyone is ready: the player holding the lowest card in hand starts and must play it. 2s, 7s, 8s and 10s
        // don't count (they go on anything). Ties go to the first of them clockwise from the dealer.
        Rank? lowest = null;
        var starter = (state.Dealer + 1) % state.PlayerCount;
        for (var i = 0; i < state.PlayerCount; i++)
        {
            var p = (state.Dealer + 1 + i) % state.PlayerCount;
            var low = state.Players[p].Hand.Where(c => !CardRules.PlaysOnAnything(c.Rank)).Select(c => (Rank?)c.Rank).Min();
            if (low is not null && (lowest is null || low < lowest)) { lowest = low; starter = p; }
        }

        state = state with { Phase = Phase.Playing, Current = starter, OpeningRank = lowest };
        return Accept(state, [new PlayStarted(starter, lowest)]);
    }

    // ---------- playing ----------

    private static MoveResult ApplyPlay(GameState state, int player, ImmutableArray<Card> cards)
    {
        var ps = state.Players[player];
        if (cards.IsDefaultOrEmpty) return Refuse(state, "Choose a card to play.");
        if (cards.Distinct().Count() != cards.Length) return Refuse(state, "The same card was chosen twice.");
        var rank = cards[0].Rank;
        if (cards.Any(c => c.Rank != rank)) return Refuse(state, "Cards played together must be the same rank.");

        var source = ps.Source;
        switch (source)
        {
            case Source.FaceDown:
                return Refuse(state, "Flip one of your face-down cards.");
            case Source.Hand when !cards.All(ps.Hand.Contains):
                return Refuse(state, cards.Any(c => ps.FaceUp.Contains(c))
                    ? "Play your hand first: hand and table cards are played separately."
                    : "That card isn't in your hand.");
            case Source.FaceUp when !cards.All(c => ps.FaceUp.Contains(c)):
                return Refuse(state, "That card isn't one of your face-up cards.");
        }

        if (state.OpeningRank is { } opening && rank != opening)
            return Refuse(state, $"The first play must be your lowest card, the {Card.RankLabel(opening)}.");
        if (!state.CanPlayOnPile(rank))
            return Refuse(state, $"A {Card.RankLabel(rank)} can't go on a {Card.RankLabel(state.EffectiveTop!.Value.Rank)}.");

        ps = source == Source.Hand
            ? ps with { Hand = ps.Hand.RemoveRange(cards) }
            : ps with { FaceUp = ps.FaceUp.Select(c => c is { } x && cards.Contains(x) ? null : c).ToImmutableArray() };
        state = state with
        {
            Players = state.Players.SetItem(player, ps),
            PlayPile = state.PlayPile.AddRange(cards),
            OpeningRank = null,
        };
        var events = new List<GameEvent> { new CardsPlayed(player, cards, source) };
        // Playing from the hand with cards left to draw: the player draws back up to 3 one card at a time, each a move of
        // its own (a tap on the draw pile), and only then does the play resolve, so a burn still means drawing up before
        // the extra go.
        if (source == Source.Hand && NeedToDraw(state, player) > 0)
            return Accept(state with { MustDraw = true }, events);

        return Resolve(state, player, rank, events);
    }

    /// <summary>One card from the draw pile. Until the hand is back up to 3 (or the pile is empty) it's still a draw.</summary>
    private static MoveResult ApplyDraw(GameState state, int player)
    {
        var events = new List<GameEvent>();
        state = DrawUp(state, player, events, most: 1);
        if (NeedToDraw(state, player) > 0) return Accept(state, events);

        state = state with { MustDraw = false };
        // The cards just played are still on top of the pile, so the play resolves now as it would have without
        // the pause: burns, 7s and whose turn is next.
        return Resolve(state, player, state.PlayPile[^1].Rank, events);
    }

    private static MoveResult ApplyFlipBlind(GameState state, int player, int slot)
    {
        var ps = state.Players[player];
        if (ps.Source != Source.FaceDown) return Refuse(state, "Play your hand and face-up cards before your face-down cards.");
        if (slot < 0 || slot >= ps.FaceDown.Length || ps.FaceDown[slot] is not { } card)
            return Refuse(state, "There's no face-down card there.");

        ps = ps with { FaceDown = ps.FaceDown.SetItem(slot, null) };
        var events = new List<GameEvent>();

        if (state.CanPlayOnPile(card.Rank))
        {
            events.Add(new BlindCardFlipped(player, card, Played: true));
            state = state with { Players = state.Players.SetItem(player, ps), PlayPile = state.PlayPile.Add(card) };
            return Resolve(state, player, card.Rank, events);
        }

        // Not legal: the card goes on the pile for everyone to see, and the player's only move is to pick the
        // pile up (with that card in it). They then carry on and must play a card from their hand onto the
        // now-empty pile, like any other pick-up.
        events.Add(new BlindCardFlipped(player, card, Played: false));
        state = state with { Players = state.Players.SetItem(player, ps), PlayPile = state.PlayPile.Add(card) };
        return Accept(state with { Current = player, MustPickUp = true }, events);
    }

    private static MoveResult ApplyPickUp(GameState state, int player)
    {
        var ps = state.Players[player];
        if (ps.Source == Source.FaceDown && !state.MustPickUp)
            return Refuse(state, "You can't pick up by choice during blind play: flip a card.");
        if (state.PlayPile.IsEmpty) return Refuse(state, "Nothing to pick up.");

        // The turn carries on: having picked up, the player must play a card onto the now-empty pile (anything goes,
        // and with the pile empty there is nothing left to pick up).
        var events = new List<GameEvent> { new PilePickedUp(player, state.PlayPile.Count) };
        ps = ps with { Hand = ps.Hand.AddRange(state.PlayPile) };
        state = state with { Players = state.Players.SetItem(player, ps), PlayPile = [] };
        return Accept(state with { Current = player, MustPickUp = false }, events);
    }

    private static MoveResult ApplyTakeFaceUp(GameState state, int player, ImmutableArray<Card> cards)
    {
        var ps = state.Players[player];
        if (ps.Source != Source.FaceUp)
            return Refuse(state, ps.Source == Source.Hand
                ? "You can only take a face-up card when your hand is empty."
                : "You have no face-up cards to take.");
        if (cards.IsDefaultOrEmpty) return Refuse(state, "Choose a face-up card to take.");
        if (cards.Distinct().Count() != cards.Length) return Refuse(state, "The same card was chosen twice.");
        if (cards.Any(c => c.Rank != cards[0].Rank)) return Refuse(state, "Cards taken together must be the same rank.");
        if (!cards.All(c => ps.FaceUp.Contains(c))) return Refuse(state, "That card isn't one of your face-up cards.");

        // The cards go into the hand and it stays this player's turn: they now play from the hand onto the pile, as
        // after any pick-up, or pick the pile up if what they took can't go.
        ps = ps with
        {
            Hand = ps.Hand.AddRange(cards),
            FaceUp = ps.FaceUp.Select(c => c is { } x && cards.Contains(x) ? null : c).ToImmutableArray(),
        };
        state = state with { Players = state.Players.SetItem(player, ps), OpeningRank = null };
        return Accept(state, [new FaceUpTaken(player, cards)]);
    }

    /// <summary>After cards land on the pile: going out, game over, burns, 7s, and whose turn is next.</summary>
    private static MoveResult Resolve(GameState state, int player, Rank rank, List<GameEvent> events)
    {
        if (state.Players[player].HasNoCards && !state.IsOut(player))
        {
            state = state with { FinishOrder = state.FinishOrder.Add(player) };
            events.Add(new PlayerWentOut(player, state.FinishOrder.Count));
        }

        if (state.ActiveCount <= 1)
        {
            var loser = Enumerable.Range(0, state.PlayerCount).First(p => !state.IsOut(p));
            events.Add(new GameOver(loser));
            return Accept(state with { Phase = Phase.Over, FinishOrder = state.FinishOrder.Add(loser) }, events);
        }

        int next;
        if (IsBurn(state.PlayPile))
        {
            events.Add(new PileBurned(player, state.PlayPile.Count));
            state = state with { BurnPile = state.BurnPile.AddRange(state.PlayPile), PlayPile = [] };
            // A burn means going again, unless it used up the player's last card.
            next = state.IsOut(player) ? NextActive(state, player) : player;
        }
        else if (rank == Rank.Seven)
        {
            // One player is skipped however many 7s were played. With two players left, you go again.
            var skipped = NextActive(state, player);
            events.Add(new PlayerSkipped(skipped));
            next = NextActive(state, skipped);
        }
        else
        {
            next = NextActive(state, player);
        }

        return Accept(state with { Current = next }, events);
    }

    /// <summary>A 10 on top burns, as do four cards of one rank on top, even across several turns. An 8 breaks a run.</summary>
    public static bool IsBurn(ImmutableList<Card> pile)
    {
        if (pile.IsEmpty) return false;
        var top = pile[^1].Rank;
        if (top == Rank.Ten) return true;
        return pile.Count >= CardRules.BurnRunLength
            && pile.Skip(pile.Count - CardRules.BurnRunLength).All(c => c.Rank == top);
    }

    /// <summary>How many cards <paramref name="player"/> must draw to get back up to 3, as far as the draw pile allows.</summary>
    internal static int NeedToDraw(GameState state, int player) =>
        Math.Min(state.Ruleset.HandSize - state.Players[player].Hand.Count, state.DrawPile.Count);

    private static GameState DrawUp(GameState state, int player, List<GameEvent> events, int most = int.MaxValue)
    {
        var ps = state.Players[player];
        var need = Math.Min(NeedToDraw(state, player), most);
        if (need <= 0) return state;

        events.Add(new CardsDrawn(player, need));
        ps = ps with { Hand = ps.Hand.AddRange(state.DrawPile.Take(need)) };
        return state with { Players = state.Players.SetItem(player, ps), DrawPile = state.DrawPile.RemoveRange(0, need) };
    }

    // ---------- forfeit ----------

    private static MoveResult ApplyForfeit(GameState state, int player)
    {
        if (state.IsOut(player)) return Refuse(state, "You're already out.");

        // The game ends at once. Players already out keep their places; everyone else still in is placed by how
        // many cards they hold, fewest first; the forfeiting player is the loser.
        var others = Enumerable.Range(0, state.PlayerCount)
            .Where(p => p != player && !state.IsOut(p))
            .OrderBy(p => state.Players[p].CardsHeld)
            .ThenBy(p => p);
        state = state with
        {
            Phase = Phase.Over,
            ForfeitedBy = player,
            FinishOrder = state.FinishOrder.AddRange(others).Add(player),
        };
        return Accept(state, [new PlayerForfeited(player), new GameOver(player)]);
    }

    // ---------- legal moves ----------

    /// <summary>
    /// Every move <paramref name="player"/> may make now. Plays are listed once per rank and count (suits never
    /// change the outcome), using the player's cards of that rank in order.
    /// </summary>
    public static IReadOnlyList<Move> LegalMoves(GameState state, int player)
    {
        var moves = new List<Move>();
        if (state.Phase == Phase.Over || state.IsOut(player)) return moves;

        var ps = state.Players[player];
        if (state.Phase == Phase.ChoosingFaceUp)
        {
            if (!ps.IsReady)
            {
                if (ps.FaceUpPlaced < PlayerState.TableSlots) moves.AddRange(ps.Hand.Select(c => new PlaceFaceUp(c)));
                moves.AddRange(ps.FaceUp.OfType<Card>().Select(c => new TakeBack(c)));
                if (ps.FaceUpPlaced == PlayerState.TableSlots) moves.Add(new Ready());
            }
        }
        else if (player == state.Current)
        {
            var source = ps.Source;
            if (state.MustPickUp)
            {
                moves.Add(new PickUp());
            }
            else if (state.MustDraw)
            {
                moves.Add(new Draw());
            }
            else if (source == Source.FaceDown)
            {
                for (var s = 0; s < ps.FaceDown.Length; s++)
                    if (ps.FaceDown[s] is not null) moves.Add(new FlipBlind(s));
            }
            else
            {
                var cards = source == Source.Hand ? ps.Hand : ps.FaceUp.OfType<Card>();
                foreach (var group in cards.GroupBy(c => c.Rank).OrderBy(g => g.Key))
                {
                    if (state.OpeningRank is { } opening && group.Key != opening) continue;
                    if (!state.CanPlayOnPile(group.Key)) continue;
                    var ofRank = group.ToArray();
                    for (var k = 1; k <= ofRank.Length; k++) moves.Add(new Play(ofRank[..k]));
                }
                if (!state.PlayPile.IsEmpty) moves.Add(new PickUp());
                if (source == Source.FaceUp)
                    foreach (var group in ps.FaceUp.OfType<Card>().GroupBy(c => c.Rank).OrderBy(g => g.Key))
                    {
                        var ofRank = group.ToArray();
                        for (var k = 1; k <= ofRank.Length; k++) moves.Add(new TakeFaceUp(ofRank[..k]));
                    }
            }
        }

        moves.Add(new Forfeit());
        return moves;
    }

    // ---------- helpers ----------

    /// <summary>The next seat clockwise from <paramref name="from"/> that is still in the game.</summary>
    public static int NextActive(GameState state, int from)
    {
        for (var i = 1; i <= state.PlayerCount; i++)
        {
            var p = (from + i) % state.PlayerCount;
            if (!state.IsOut(p)) return p;
        }
        return from;
    }

    private static MoveResult Accept(GameState state, IEnumerable<GameEvent> events) =>
        new(state with { MoveNumber = state.MoveNumber + 1 }, [.. events], null);

    private static MoveResult Refuse(GameState state, string reason) => new(state, [], reason);
}
