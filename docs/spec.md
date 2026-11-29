# Pocket Sheethead — Product Spec

Nov 29, 2026 · @Jordan

## Overview

Pocket Sheethead is a portrait-first, one-handed mobile take on the pub/hostel card game Shithead (also played as Palace or Karma): fast 3–5 minute rounds against AI or friends, with the house rules people actually argue about made into settings.

**Why it can win:** almost everyone who knows the game learned it with friends, and each group plays slightly different rules. Existing apps lock one ruleset, look dated, or bury play under ads. The pitch is "your rules, your mates, no faff".

**Target players**

- 18–35s who learned the game travelling, at uni or in the pub, and want to play friends remotely.
- Casual solo players looking for a quick card game with more bite than Solitaire.
- Players who want a quick game with strangers in a public room when friends are offline.

**Platforms:** iOS 16+ and Android 9+, phone first, tablet layout as a stretch. Portrait only at launch.

**Success metrics (first 90 days after launch)**

| Metric | Target |
| --- | --- |
| Day-1 retention | 40% |
| Day-7 retention | 18% |
| Median games per active day | 4 |
| Private rooms created per 100 DAU | 15 |
| Crash-free sessions | 99.5% |
| Store rating | 4.5+ |

## Core rules (default ruleset)

The goal is to get rid of every card; the last player still holding cards is the Sheethead. The engine implements this default set, and every deviation is a toggle in House rules.

**Setup**

1. One 52-card deck for 2–5 players; a second deck is shuffled in for 6.
2. Each player is dealt 3 face-down cards (blind), then 6 to hand.
3. Choosing face-up cards: each player must put 3 of their 6 face up on their face-down cards, keeping 3 in hand. Placed cards can be taken back and changed until the player taps Ready, which only works with exactly 3 placed. A 30-second timer applies online.
4. The player holding the lowest card in hand starts and must play it. 2s, 8s and 10s don't count, since they can be played on anything; a 7 does. If two or more players share the lowest card, the first of them clockwise from the dealer starts.

**A turn**

1. Play one card, or several of the same rank, that is equal to or higher than the top of the pile (aces high).
2. If the hand drops below 3 cards and the draw pile has cards, draw back up to 3 automatically.
3. If you cannot or choose not to play, pick up the entire pile; your turn ends.
4. With the draw pile and hand empty, play from face-up cards. With those gone, flip one blind card: if it is legal it plays, otherwise you pick up the pile plus that card.
5. You are out when your blind cards are gone. Play continues until one player remains.

> Diagram: turn flow · 2 decisions, 3 outcomes. See it in the [live spec](https://claude.ai/artifact/AD6wrEiaGwBwFdTRMhBPgd).

"Legal card" is checked against hand first, then face-up cards, then a blind flip; a blind card that fails is picked up with the pile.

**Power cards**

| Card | Effect | Can be played on |
| --- | --- | --- |
| 2 | Reset: pile restarts as if empty | Anything |
| 7 | Skip: the next player misses a go | 6 or lower, or another 7 |
| 8 | Invisible: next player plays on the card beneath | Anything |
| 10 | Burn: pile is removed from play; same player goes again | Anything |
| Four of a kind | Burns the pile, even across several players' turns | — |

**Edge cases the engine must handle**

- Several cards of one rank played together count as one play: four 8s is a burn, not four invisible cards.
- A play of 7s skips one player only, however many 7s it holds. In a 2-player game a 7 means you go again.
- An 8 on an empty pile: the next player may play anything.
- A burn with nothing left in hand, face-up or blind still means you are out, not that you play again.
- Picking up never happens from the burn pile.
- Ties at the start (two players hold the lowest 3) go to the first of those players clockwise from the dealer.

## House rules and options

Options are disabled at MVP launch: every game uses the Classic defaults below and the rules screen is read-only. From v1.1, house rules become the product's hook: a room host picks a preset or toggles individual rules, and everyone sees the active rules in a one-tap summary before the deal.

**Presets:** Classic (the default above), Pub (more power cards, faster), Strict (no extras, no 8s), Custom. A custom set can be saved, named and shared as a short code such as `PUB-7K2Q`.

| Rule | Options | Default |
| --- | --- | --- |
| 7 behaviour | Skip next player · play lower · off | Skip next player |
| 8 behaviour | Invisible · skip next player · off | Invisible |
| 9 behaviour | Off · reverse direction | Off |
| Jack behaviour | Off · reverse direction | Off |
| 3 behaviour | Off · invisible | Off |
| Jokers | Off · 2 jokers that copy the card beneath | Off |
| Burn on four of a kind | On · off | On |
| Burn on four across players | On · off | On |
| Play blind card on a matching face-up | On · off | Off |
| Pick up pile vs top card only | Whole pile · top card | Whole pile |
| Face-up cards | Choose 3 of 6 · dealt face up | Choose 3 of 6 |
| Must play if able | On · off | Off |
| Out-of-turn interrupt (slap a matching rank) | On · off | Off |
| Hand size | 3 · 4 · 5 | 3 |
| Turn timer (online) | 15 s · 30 s · 60 s · none | 30 s |
| Scoring | Single game · first to 5 losses ends the session | Single game |

Rules are data, not code branches: one ruleset object drives move validation, AI and the rules summary, so new variants ship as config.

## Game modes

The game has three modes and no others. Solo and private rooms ship at MVP; public rooms follow once there are enough players to fill a table in under 20 seconds.

| Mode | Players | Network | Release |
| --- | --- | --- | --- |
| Solo vs AI | 1 human + 1–4 bots | Offline | MVP |
| Private room | 2–6, invite by link or 4-letter code; empty seats filled by bots | Online | MVP |
| Public room | 2–6 strangers; pick from a list of open rooms or tap Quick join; Classic rules; a bot takes any seat still empty after 20 s | Online | v1.1 |

**Session rules**

- A private room persists after a game ends so the group can rematch in one tap; the loser deals next.
- A disconnected player gets 60 seconds to return, then a bot plays for them; they can rejoin and take the seat back.
- Hosts can kick players. From v1.1 they can also change rules between games, never mid-game.

## Screens and UX

Everything the player touches sits in the bottom half of a portrait screen; opponents and the pile sit above, so a full game is playable with one thumb.

**Screen list**

1. Home: Play vs bots, Private room, Join with code, profile and settings. A Public rooms button appears from v1.1; it is hidden at MVP, not shown greyed out.
2. Room lobby: seats, room code and share button, ruleset summary, host controls, Ready.
3. Choosing face-up cards: you hold 6 and your 3 face-down cards sit on the table. Tap a hand card, or pull it up, to place it face up on the next empty face-down card; tap a placed card to take it back into your hand. The message counts progress ("Tap 1 more card to put face up (2 of 3)"), and the Ready button stays greyed out, reading "Ready (2 of 3)", until exactly 3 are placed. A fourth card is refused. A timer applies online. Opponents show "6 in hand" while they choose.
4. Table: the main game screen (below).
5. Results: finishing order, the Sheethead crowned with a cosmetic hat, Rematch and Leave.
6. Rules: the active ruleset with a 20-second animated explainer per power card.
7. Settings: sound, haptics, card size, colour-blind deck, left-handed layout, reduce motion, buttons instead of gestures.

**Table layout (top to bottom)**

- Opponents round the table: seated in turn order, clockwise from your left (up the left side, across the top, down the right). Each seat shows name, hand count, and their 3 face-up cards over 3 face-down backs, as large as the seat allows. The current player is outlined in gold. Online, real players also show their chosen avatar (a picture, not an initial), ringed by the turn timer; bots show no avatar.
- Centre: draw pile with count, play pile with the top 3 cards fanned (an 8 on top is drawn see-through and nudged up and to the side, so the card it hides stays readable), burn pile; a banner for the current constraint ("Sam skipped by a 7", "Play on the 9 beneath"), kept to two short lines so it fits between the side seats.
- Your table cards: 3 face-up over 3 face-down, shown large (50 × 70 pt) so they read at a glance, with each face-down card peeking out below-left of its face-up card.
- Your hand: a fan along a shallow arc, auto-sorted by rank, power cards rimmed in gold. The centred card is enlarged; swipe to bring others to the centre.
- No Play or Pick up buttons by default: cards are pulled up to play and the pile is double-tapped to pick up. Play and Pick up buttons (56 pt tall, within thumb reach) appear when VoiceOver or TalkBack is on, or with the "Buttons instead of gestures" setting.

**Card sizes** (on a 375 pt wide phone, as tuned in the prototype)

| Cards | Size (pt) |
| --- | --- |
| Your hand | 74 × 106; the centred card is enlarged about 16% |
| Play pile | 62 × 88 |
| Your face-up and face-down cards | 50 × 70 |
| Opponents' face-up and face-down cards | 27 × 39 |

**Seating by table size**

| Opponents | Where they sit |
| --- | --- |
| 1 | Top centre |
| 2 | Two across the top |
| 3 | Upper left, top centre, upper right |
| 4 | Lower left, two across the top, lower right |
| 5 | Lower left, upper left, top centre, upper right, lower right |

Lower side seats sit below the piles, beside the turn banner; upper side seats sit above the piles. Every size fits a 375 pt wide phone with no overlaps, as checked in the [Sheethead Gesture Lab](https://claude.ai/artifact/8Hg5G1kDjt8LSMAsxugvph) prototype.

**Interaction**

- Swipe the hand left or right to browse. It carries on with momentum after release, then snaps so one card sits in the centre, and stretches slightly past either end. Tapping a side card slides it to the centre.
- Pull a card up to play it: the card follows your finger, and releasing it after about 110 px, or flicking it upwards, sends it to the pile. A shorter pull springs back. The first 8 px of a drag decide whether it is a swipe or a pull, so the two never fight.
- Unplayable cards dim on your turn. Pulling one up makes it shake and return, with a message such as "A 4 can't go on a 6". A setting turns the dimming off for purists.
- To play several cards of one rank, tap each to select it: selected cards rise with a gold outline, and the banner shows the count ("3 × 7 selected"). Tapping a selected card deselects it; tapping a different rank starts a new selection. Pulling any selected card up plays the whole set; pulling an unselected card plays just that card. An unplayable set shakes together and stays selected.
- Double-tap the play pile (two taps within 320 ms) to pick it all up. A single tap does nothing, so a 20-card pile is never grabbed by accident.
- Burns get a flame animation and a heavy haptic; a four-of-a-kind gets a bigger one. Blind flips play a short suspense flip.
- Every animation is skippable with a tap and capped at 600 ms so online turns stay snappy.

**End game**

- Once the draw pile is empty and your hand is played out, your face-up table cards become playable: unplayable ones dim, a tap selects (same rank only), and a short pull up (about 45 px) plays them. If none can be played, double-tap the pile; picked-up cards go to your hand and the face-up cards stay on the table.
- With face-up cards gone, your face-down cards outline in gold and bob gently. Tap one to flip it: it shows for a moment, then plays if it beats the pile, or you pick up the pile plus that card. Picking up by choice is blocked during blind play.
- A player is out when their hand, face-up and face-down cards are all gone. Their seat greys and shows their place ("Out · 2nd"), and play skips them. Going out on a 10 or four of a kind burns the pile but does not give another go.
- When one player is left, a results panel lists the finishing order with the Sheethead highlighted last, and offers Deal again.

**Accessibility**

- Card faces readable at 200% system text size; four-colour deck option.
- VoiceOver and TalkBack announce each card, the pile top and the current constraint.
- No information carried by colour alone: dimmed cards also lose their shadow.

## AI opponents

MVP ships Easy bots only; Normal and Hard follow in v1.1. All three levels run on-device from one heuristic engine, so solo play works offline and bots can fill online seats with the same code on the server.

| Level | Behaviour | Target win rate vs average human |
| --- | --- | --- |
| Easy | Plays every card it holds of the lowest legal rank in one go, from its hand or its face-up cards; never saves power cards: a 2, 8 or 10 goes as soon as it is the lowest card it can play; picks its 3 face-up cards at random | 25% |
| Normal | Saves 2s, 8s and 10s for when it would otherwise pick up; plays every card of a rank together to thin its hand; puts its 2s, 8s, 10s and highest cards face up and keeps its low cards in hand | 45% |
| Hard | Chooses face-up cards like Normal, then weighs each playable rank instead of taking the lowest. When the next player is close to going out (3 or fewer cards, or already on their table cards) it skips them with a 7, plays a rank their face-up cards can't beat, and spends a 10 to burn; it completes four of a kind whenever it can. No card counting | 60% |

**Heuristics, scored per legal move**

- Prefer the lowest card that keeps the pile playable for you next turn.
- Penalise spending a power card when a normal card works.
- Reward plays that leave the next player with few legal replies (known face-up cards make this measurable).
- Pick up deliberately early in the game when the pile is small and holds power cards.

**Feel:** bots wait 1.1–1.7 s before moving, varied each turn, plus 0.4 s when the pile holds 6 or more cards; meanwhile their seat shows an animated "Thinking…" in place of their hand count, and each has a name and a light personality line on burns (toggleable). A post-launch option is to tune Hard with self-play simulations rather than hand-tuned weights.

## Multiplayer and backend

Online games are server-authoritative: the server holds the deck and every hidden card, and each client only ever receives what that player is allowed to see.

**How a move flows**

1. Client sends an intent (`play [7♠, 7♥]` or `pick_up`) with the game's move number.
2. Server validates it with the shared rules engine against the room's ruleset.
3. Server applies it, increments the move number and broadcasts a per-player view: your hand in full, everyone else's as counts, face-up cards to all, blind cards to nobody until flipped.
4. A rejected or stale intent gets the current state back; the client rolls back its optimistic animation.

**Reliability**

- WebSocket per room; reconnect resumes from the last move number seen, no full reload.
- Game state is snapshotted after every move, so a server restart loses at most the move in flight.
- Turn timers run on the server. On expiry an Easy bot plays that turn only.

**Fairness and anti-cheat**

- Shuffle uses a cryptographic RNG on the server; the seed is stored for disputes.
- Clients never receive hidden cards, so a modified app learns nothing.
- Rate limit of 5 intents a second per player; repeated invalid intents flag the account.

**Social plumbing:** room invites are deep links (`/join/ABCD`) that open the app or the store; push notifications for invites only.

**Identity:** no accounts. On first launch the app creates an anonymous device ID and asks the player for a display name (2–16 characters, profanity-filtered, not unique). The name shows at the table and can be changed in Settings. Stats, friends and room history are tied to the device ID, so a new phone or a reinstall starts fresh.

## Progression, social and monetisation

MVP launches completely free: no ads, no purchases and no cosmetics. From v1.1 the game adds cosmetics, ads and an ad-free unlock; nothing bought changes the cards you are dealt or how strong you are.

**Progression**

- XP per game (more for finishing first, a little for finishing at all); from v1.1, levels unlock card backs, table felts and Sheethead hats.
- Stats: games, win rate, times crowned Sheethead, biggest pile picked up, longest burn streak.
- Achievements with a bit of humour: "Picked up 30+ cards", "Went out on a blind 10", "Sheethead five games running".

**Social**

- Friends list built from in-app friend codes, linked to each player's device ID.
- Group history per room: running loss count for each mate, the bragging-rights board people will screenshot.
- Quick emotes during play (6 presets, no free text chat with strangers).

**Monetisation**

| Item | Price (GBP) | Notes |
| --- | --- | --- |
| Remove ads | £2.99 one-off | v1.1. Also unlocks all presets and saved custom rulesets |
| Cosmetic packs | £0.99–£2.99 | v1.1. Card backs, felts, hats, burn effects |
| Season pass | £3.99 per 8 weeks | v2, cosmetic reward track |
| Ads | — | v1.1. Interstitial between games only, at most one every 3 games; never mid-game; optional rewarded ad for a cosmetic |

No loot boxes and no paid currency at launch: age ratings and store review stay simple.

## Tech stack, data model and analytics

Recommended: an all-C# stack, so one rules-engine library runs on the phone (solo, bots, move hints) and on the server (online authority) with no second implementation to drift.

| Layer | Choice | Why |
| --- | --- | --- |
| Rules engine | .NET class library, pure functions, no UI | Shared by client and server; fully unit-testable |
| Client | .NET MAUI (Blazor Hybrid or native views) with SkiaSharp for the table | Existing MAUI experience and store pipeline; SkiaSharp handles card animation at 60 fps |
| Realtime server | ASP.NET Core + SignalR | WebSockets with reconnect built in; same language as the engine |
| Storage | PostgreSQL (device IDs and names, stats, rooms); Redis (live game state, presence) | Cheap, well understood |
| Hosting | One container service, e.g. Azure Container Apps or Fly.io | Scales to zero while small |
| Analytics and crashes | Firebase Analytics + Crashlytics, or Sentry | Free tier covers launch |

Alternative if the table animation proves too heavy for MAUI: Unity for the client, still calling the same .NET rules library. Decide after a 1-week table-screen prototype.

**Core data model**

- `Card { Rank, Suit }` and `Ruleset { PowerCards, Toggles, HandSize, Timer }`.
- `GameState { Ruleset, DrawPile, PlayPile, BurnPile, Players[], CurrentPlayer, Direction, Constraint, MoveNumber, Seed }`.
- `PlayerState { Id, Hand, FaceUp[3], FaceDown[3], IsOut, FinishPosition, IsBot }`.
- `Move = Play(cards) | PickUp | FlipBlind | PlaceFaceUp(card) | TakeBack(card) | Ready`.
- Engine API: `LegalMoves(state, player)`, `Apply(state, move) → state + events`, `ViewFor(state, player)`.

**Analytics events:** `game_start` (mode, ruleset, players), `game_end` (position, duration, moves), `pile_pickup` (size), `rule_toggled`, `room_created`, `invite_sent`, `invite_opened`, `purchase`, `ad_shown`. These cover the success metrics and show which house rules people actually use.

## Roadmap, risks and open questions

A solo developer can reach a soft launch in about 12 weeks by shipping offline play and private rooms first; each later phase starts only when the gate before it is met.

> Diagram: roadmap · 4 phases, 3 gates. See it in the [live spec](https://claude.ai/artifact/AD6wrEiaGwBwFdTRMhBPgd).

Gates are go/no-go checks: if the soft launch misses 15% day-7 retention, the next six weeks go on the core loop, not new features.

**Risks**

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Stores flag "Sheethead" as a near-miss swear word | High: blocks launch or hides the app | Check the name with both stores' review guidelines before soft launch; keep a clean-language toggle for in-game text |
| Empty public lobbies at launch | High: public rooms feel dead | Launch with private rooms and bots only; add public rooms after the gate |
| House-rule combinations create broken states | Medium | Property-based tests over random rulesets and seeds; disallow known-bad combos |
| MAUI animation performance on low-end Android | Medium | 1-week table prototype on a budget device before committing |
| Server cost spikes | Low | Rooms are light; scale-to-zero hosting; bots run client-side offline |

**Open questions**

- [ ] MAUI or Unity for the client, decided after the prototype.
- [ ] UK-only soft launch first, or UK, Ireland, Australia and New Zealand together?
