using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace OhSheet.Engine;

/// <summary>Something a player asks to do. <see cref="Rules.Apply"/> checks it and applies it.</summary>
// Tagged with their kind in JSON, so a guest's phone can send its moves to the host's.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "move")]
[JsonDerivedType(typeof(PlaceFaceUp), "placeFaceUp")]
[JsonDerivedType(typeof(TakeBack), "takeBack")]
[JsonDerivedType(typeof(Ready), "ready")]
[JsonDerivedType(typeof(Play), "play")]
[JsonDerivedType(typeof(Draw), "draw")]
[JsonDerivedType(typeof(PickUp), "pickUp")]
[JsonDerivedType(typeof(TakeFaceUp), "takeFaceUp")]
[JsonDerivedType(typeof(FlipBlind), "flip")]
[JsonDerivedType(typeof(Forfeit), "forfeit")]
public abstract record Move;

/// <summary>While choosing: put a hand card face up on the next empty face-down card.</summary>
public sealed record PlaceFaceUp(Card Card) : Move;

/// <summary>While choosing: take a placed face-up card back into the hand.</summary>
public sealed record TakeBack(Card Card) : Move;

/// <summary>While choosing: confirm exactly 3 face-up cards.</summary>
public sealed record Ready : Move;

/// <summary>Play one card, or several of the same rank, from the hand or (once the hand is gone) from the face-up cards.</summary>
public sealed record Play : Move
{
    [JsonConstructor]   // how a move sent from a guest's phone is read back
    public Play(ImmutableArray<Card> cards) => Cards = cards;
    public Play(params Card[] cards) : this(cards.ToImmutableArray()) { }
    public ImmutableArray<Card> Cards { get; init; }
}

/// <summary>
/// After playing from the hand: draw one card from the draw pile. You draw again (each a tap on the pile) until your
/// hand is back up to 3 or the pile is empty; until then it stays your turn (<see cref="GameState.MustDraw"/>), and
/// afterwards the turn moves on, or you go again after a burn.
/// </summary>
public sealed record Draw : Move;

/// <summary>Pick up the whole play pile. It stays your turn: you then play a card from your hand.</summary>
public sealed record PickUp : Move;

/// <summary>
/// With an empty hand: take one face-up card, or several of the same rank, back into the hand. It stays your turn:
/// you then play from your hand onto the pile, or pick the pile up if what you took can't go. Taking a card that
/// can't go before picking up gives a stuck player something else to play afterwards, so they don't have to hand
/// the same cards straight back (the pick-up loop).
/// </summary>
public sealed record TakeFaceUp : Move
{
    [JsonConstructor]   // how a move sent from a guest's phone is read back
    public TakeFaceUp(ImmutableArray<Card> cards) => Cards = cards;
    public TakeFaceUp(params Card[] cards) : this(cards.ToImmutableArray()) { }
    public ImmutableArray<Card> Cards { get; init; }
}

/// <summary>
/// Turn over one face-down card (slot 0–2). It plays if legal; otherwise it lands on the pile and the player must
/// then pick the pile up (<see cref="GameState.MustPickUp"/>).
/// </summary>
public sealed record FlipBlind(int Slot) : Move;

/// <summary>Give up. Allowed at any point, on your turn or not; the game ends and you are the loser.</summary>
public sealed record Forfeit : Move;

/// <summary>
/// What happened as a result of a move, in order, for the UI to animate and announce. Every event is public, so the
/// host can send them to all players as they are: cards only appear in them as they're played, flipped or taken from
/// face-up, which everyone sees, and drawing reports only how many cards were drawn.
/// </summary>
// Tagged with their kind in JSON, so a list of events can be sent from the host's phone and read back.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "event")]
[JsonDerivedType(typeof(PlayStarted), "started")]
[JsonDerivedType(typeof(CardsPlayed), "played")]
[JsonDerivedType(typeof(CardsDrawn), "drew")]
[JsonDerivedType(typeof(PileBurned), "burned")]
[JsonDerivedType(typeof(PlayerSkipped), "skipped")]
[JsonDerivedType(typeof(PilePickedUp), "pickedUp")]
[JsonDerivedType(typeof(FaceUpTaken), "tookFaceUp")]
[JsonDerivedType(typeof(BlindCardFlipped), "flipped")]
[JsonDerivedType(typeof(PlayerWentOut), "out")]
[JsonDerivedType(typeof(PlayerForfeited), "forfeited")]
[JsonDerivedType(typeof(GameOver), "over")]
public abstract record GameEvent;

public sealed record PlayStarted(int Starter, Rank? OpeningRank) : GameEvent;
public sealed record CardsPlayed(int Player, ImmutableArray<Card> Cards, Source From) : GameEvent;
public sealed record CardsDrawn(int Player, int Count) : GameEvent;
public sealed record PileBurned(int Player, int Count) : GameEvent;
public sealed record PlayerSkipped(int Player) : GameEvent;
public sealed record PilePickedUp(int Player, int Count) : GameEvent;
public sealed record FaceUpTaken(int Player, ImmutableArray<Card> Cards) : GameEvent;
public sealed record BlindCardFlipped(int Player, Card Card, bool Played) : GameEvent;
/// <summary>Position is 1-based: 1 means first out.</summary>
public sealed record PlayerWentOut(int Player, int Position) : GameEvent;
public sealed record PlayerForfeited(int Player) : GameEvent;
public sealed record GameOver(int Loser) : GameEvent;

/// <summary>The result of <see cref="Rules.Apply"/>. On a refused move, <see cref="State"/> is unchanged and <see cref="Error"/> says why.</summary>
public sealed record MoveResult(GameState State, ImmutableArray<GameEvent> Events, string? Error)
{
    public bool Ok => Error is null;
}
