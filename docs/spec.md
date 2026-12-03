# Oh Sheet! — Product Spec

Nov 29, 2026 · @Jordan

## Overview

Oh Sheet! is a portrait-first, one-handed mobile take on the classic card game Shithead (also played as Palace or Karma): fast 3–5 minute rounds against bots, family or friends, with the house rules people actually argue about made into settings.

**Why it can win:** the game is passed down at kitchen tables and on holidays, and every family plays slightly different rules. Existing apps lock one ruleset, look dated, or bury play under ads and chat. Oh Sheet! is a game the whole family already knows, safe for any age: no ads, no chat, one small purchase. The tagline is "Last one holding cards loses".

**Target players**

- Families who play cards together at home or on holiday and want to keep playing when apart: grandparents, parents and children in one private room.
- Parents looking for a game they're happy to hand to a child: rated 3+, no ads, no chat, nothing to buy beyond a single £0.99 unlock.
- Casual solo players of any age looking for a quick card game with more bite than Solitaire.

**Platforms:** iOS 16+ and Android 9+, phone first, tablet layout as a stretch. Portrait only at launch.

**Age rating:** suitable for everyone: PEGI 3 on Google Play, 4+ on the App Store (Apple's lowest rating). Nothing in the game may push it higher: no gambling with real money, no text chat (emotes only), no mature themes in emotes or bot lines.

**Language:** English only at launch.

**Success metrics (first 90 days after launch)**

The app has no analytics, so every metric comes from the store consoles or from plain counts on the relay server that hold no player data.

| Metric | Target | Measured by |
| --- | --- | --- |
| Day-1 retention | 40% | App Store Connect and Play Console retention reports (approximate: Apple's only covers players who share data with developers) |
| Day-7 retention | 18% | As above |
| Online games played per day | Rising week on week | Relay count of games finished |
| Private rooms created per day | Rising week on week | Relay count of rooms opened |
| Crash-free sessions | 99.5% | Xcode Organizer and Play Console Android vitals |
| Store rating | 4.5+ | Store listings |
| Players who unlock online play | 10%+ | App Store Connect and Play Console sales reports, against installs |

## Core rules (default ruleset)

The goal is to get rid of every card; the last player still holding cards is the loser. The engine implements this default set, and every deviation is a toggle in House rules.

**Setup**

1. One 52-card deck, always, for 2–5 players. Five is the most a table seats.
2. Each player is dealt 3 face-down cards (blind), then 6 to hand.
3. Choosing face-up cards: each player must put 3 of their 6 face up on their face-down cards, keeping 3 in hand. Placed cards can be taken back and changed until the player taps Ready, which only works with exactly 3 placed. A 30-second timer applies online.
4. The player holding the lowest card in hand starts and must play it. 2s, 7s, 8s and 10s don't count, since they can be played on anything. If two or more players share the lowest card, the first of them clockwise from the dealer starts.

**A turn**

1. Play one card, or several of the same rank, that is equal to or higher than the top of the pile (aces high).
2. If the hand drops below 3 cards and the draw pile has cards, the player draws back up to 3 one card at a time, a tap on the draw pile for each card ("Tap the draw pile to pick up 2 cards" counts down). Until they have, it stays their turn and the draw pile flashes; nothing else can be played. Bots draw all their cards straight after playing.
3. If you cannot or choose not to play, pick up the entire pile. Your turn carries on: you must then play a card onto the now-empty pile, where anything goes.
4. With the draw pile and hand empty, play from face-up cards. A player with an empty hand may instead take one of their face-up cards, or several of the same rank (both 8s, say), back into their hand. It stays their turn: they must then play from their hand onto the pile, or, if what they took can't go, pick the pile up (and play on, as after any pick-up). With those gone, flip one blind card: if it is legal it plays, otherwise it goes on the pile and you must pick up the pile (that card included) and, as with any pick-up, then play a card from your hand.
5. You are out when your blind cards are gone. Play continues until one player remains.

> Diagram: turn flow · 2 decisions, 3 outcomes. See it in the [live spec](https://claude.ai/artifact/AD6wrEiaGwBwFdTRMhBPgd).

"Legal card" is checked against hand first, then face-up cards, then a blind flip; a blind card that fails lands on the pile and is picked up with it.

**Power cards**

| Card | Effect | Can be played on |
| --- | --- | --- |
| 2 | Reset: pile restarts as if empty; play moves to the next player, who may play anything | Anything |
| 7 | Skip: the next player misses a go | Anything |
| 8 | Invisible: next player plays on the card beneath | Anything |
| 10 | Burn: pile is removed from play; same player goes again | Anything |
| Four of a kind | Burns the pile, even across several players' turns; the player who completed it goes again | — |

**Edge cases the engine must handle**

- Several cards of one rank played together count as one play: four 8s is a burn, not four invisible cards.
- An 8 breaks a run for four of a kind: 7, 7, 8, 7 is not a burn, even though the 8 is invisible for what can be played next.
- After a burn, the player draws back up to 3 first, then takes their extra go with the full hand.
- Hand and table cards are never played together: your last hand card goes down on its own, even if a face-up card matches it, and that face-up card waits for a later turn.
- 8s make a run of their own: two 8s played straight onto two 8s burns the pile, like any other four of a kind.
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

The game has two modes and no others, both at MVP. There are no public rooms, now or later: you only ever play with bots or with people you invited, never with strangers. That keeps the game safe to hand to a child and means there is no matchmaking, room list or moderation to build.

| Mode | Players | Network | Release |
| --- | --- | --- | --- |
| Solo vs AI | 1 human + 1–4 bots | Offline | MVP |
| Private room | 1–5 people plus bots (2–5 at the table), invite by link or 4-letter code; the host adds bots to fill seats | Online | MVP |

**Session rules**

- A private room persists after a game ends so the group can rematch in one tap; the loser deals next.
- A disconnected player gets 60 seconds to return, then a bot plays for them; they can rejoin and take the seat back.
- A player who runs out of turn time has that turn played for them by a bot, however many times it happens; they are never kicked for it and take back control by acting on their next turn.
- A player can join a room while a game is in progress. They watch from a waiting seat and are dealt in at the next game, taking a bot's seat if the table is full, the same as joining a full lobby.
- Hosts can kick players. From v1.1 they can also change rules between games, never mid-game.
- The player who creates the room is the host, and the game runs on their phone (see Multiplayer). The lobby tells them to keep the app open while they host.
- If the host's app goes to the background (a call, a locked screen), the game pauses for everyone with a banner such as "Waiting for Sam, the host…" and carries on when they return. The host's phone saves the game after every move, so even a killed app picks up where it left off when the host reopens it.
- The host leaving doesn't end the game: if they leave, or are away for 60 seconds, the game moves to the backup host's phone (the player who has been in the room longest), a bot takes the old host's cards like any other player who leaves, and a banner says "Sam is now the host". If the old host comes back they take their seat back as an ordinary player. The room closes once no real players are left.

**Resuming solo games:** a solo game is saved on the device after every move. If the app is closed or killed mid-game, it reopens on Home with a Resume Current Game button, which returns to that game where it left off, including whose turn it is. Starting a new solo game, or forfeiting, discards the save.

## Screens and UX

Everything the player touches sits in the bottom half of a portrait screen; opponents and the pile sit above, so a full game is playable with one thumb.

**Screen list**

1. Home: Play vs bots, Private room, Join with code, profile and settings. Until online play is unlocked, Private room and Join with code show a lock, and tapping either opens the unlock popup.
2. Room lobby: seats, room code and share button, ruleset summary, host controls, Ready. The host can add bots (Add a bot, with refresh and remove on each, like New Game) and pick one difficulty for all of them, remembered for the next room; bots show a Bot badge and guests see the difficulty. A friend who joins a full room takes the last bot's seat. The host also sees "Keep Oh Sheet! open while you host: the game runs on your phone".
3. Choosing face-up cards: you hold 6 and your 3 face-down cards sit on the table. Tap a hand card, or pull it up, to place it face up on the next empty face-down card; tap a placed card to take it back into your hand. The message says how many are left ("Choose 1 more to put face up", short enough for two lines between the side seats), and the Ready button stays greyed out, reading "Ready (2 of 3)", until exactly 3 are placed. A fourth card is refused. A timer applies online. Opponents show "6 in hand" while they choose. Bots put their face-up cards down where you can watch: one card at a time, a random bot each time, about half a second apart.
4. Table: the main game screen (below).
5. Results: finishing order with the loser last, headed "Oh Sheet! You're the loser" when it's you (or "Oh Sheet! Cal's the loser" for someone else); Rematch and Leave.
6. Rules: the active ruleset with a 20-second animated explainer per power card. At MVP this is how new players learn; a guided tutorial follows in v1.1.
7. Settings: sound, haptics, colour-blind deck, reduce motion, buttons instead of gestures, show hints, Restore purchases, Reset profile, Privacy policy.

**Table layout (top to bottom)**

- Opponents round the table: seated in turn order, clockwise from your left (up the left side, across the top, down the right). Each seat shows name, hand count, and their 3 face-up cards over 3 face-down backs, as large as the seat allows. The current player is outlined in gold. Every seat shows an avatar (a picture, not an initial). Real players show the one they chose. In solo play you choose your bots on the New Game screen: a list of 1–4, each with a name and avatar, where you can add or remove a bot, or refresh one for a new name and look; they keep these for rematches. Online, each bot gets a random avatar from the same options, picked fresh each game. Online, a small bot badge on a bot's avatar tells it apart from a real player, and the current player's avatar is ringed by the turn timer.
- Centre: draw pile with count (it flashes gold when you need to tap it to draw back up to 3), play pile with the top 3 cards fanned (an 8 on top is drawn see-through and nudged up and to the side, so the card it hides stays readable; when the top 2 or 3 cards share a rank, they fan wider so every corner reads, with a gold chip such as "3×7" so the player can see one more burns it, and an 8 ends that run; stacked 8s keep their see-through look and show the same chip), burn pile; a banner for the current constraint ("Sam skipped by a 7", "Play on the 9 beneath"), kept to two short lines so it fits between the side seats.
- Your table cards: 3 face-up over 3 face-down, shown large (50 × 70 pt) so they read at a glance, with each face-down card peeking out below-left of its face-up card.
- Your hand: a fan along a shallow arc, auto-sorted by rank, power cards (2, 7, 8, 10) marked with a small gold bolt in the top right (a gold rim would look like a selected card). The centred card is enlarged; swipe to bring others to the centre.
- No Play or Pick up buttons by default: cards are pulled up to play and the pile is double-tapped to pick up. On your turn a gold hint bar at the bottom says so ("Hint: Pull a card up to play · double-tap the pile to pick up"); its ✕ closes it for good, and Settings → Show hints brings it back. Play and Pick up buttons (56 pt tall, within thumb reach) appear when VoiceOver or TalkBack is on, or with the "Buttons instead of gestures" setting.

**Card sizes** (on a 375 pt wide phone, as tuned in the prototype)

| Cards | Size (pt) |
| --- | --- |
| Your hand | 74 × 106; the centred card is enlarged about 16% |
| Play pile | 56 × 80 |
| Your face-up and face-down cards | 50 × 70 |
| Opponents' face-up and face-down cards | 27 × 39 |

**Seating by table size**

| Opponents | Where they sit |
| --- | --- |
| 1 | Top centre |
| 2 | Two across the top |
| 3 | Upper left, top centre, upper right |
| 4 | Lower left, two across the top, lower right |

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

- Once the draw pile is empty and your hand is played out, your face-up table cards become playable: unplayable ones dim, a tap selects (same rank only), and a short pull up (about 45 px) plays them. If none can be played, double-tap the pile; picked-up cards go to your hand and the face-up cards stay on the table. Or tap face-up cards of one rank and tap "Take into hand" in the empty hand area: they move to your hand, the pile stays, and play passes on.
- With face-up cards gone, your face-down cards outline in gold and bob gently. Tap one to flip it: it plays if it beats the pile. If it doesn't, it lands on top of the pile, the banner says it can't go, and you double-tap the pile to pick everything up, that card included; nothing else can be played until you do. Picking up by choice is otherwise blocked during blind play.
- A player is out when their hand, face-up and face-down cards are all gone. Their seat greys and shows their place ("Out · 2nd"), and play skips them. Going out on a 10 or four of a kind burns the pile but does not give another go.
- When one player is left, a results panel lists the finishing order with the loser highlighted last under the "Oh Sheet! You're the loser" heading, and offers Rematch and Leave, solo or online. Rematch deals a new game at the same table (same bots, or the same room); Leave goes back to Home.
- There is no turn limit: a game runs until one player is left. Because a pick-up is followed by a play, a game can occasionally loop forever: a player whose only hand cards are the ones they just picked up (say three aces) must play them straight back, and the next player may be in the same position. Taking a face-up card into an empty hand before picking up breaks this: after the pick-up the player has another card to play instead of handing the same ones back. Each take uses up face-up cards for good, and Easy bots take their lowest face-up card(s) before picking up whenever they are stuck with an empty hand, so a bot never loops. Two people can still choose to keep looping, and Leave is the way out. Any player can forfeit at any point, on their turn or not, by tapping Leave in the top-right corner of the table. Online, leaving doesn't end the game for everyone: a bot plays the leaver's cards for the rest of it, and they stay in the room for the next game. A confirm popup ("Leave the game? Leaving forfeits the game, so you'll be the loser.", with Leave and Keep playing) means it is never hit by accident. Leaving takes the player back to Home.
- A forfeit ends the game at once, solo or online, and the forfeiting player is the loser. Players already out keep their places; everyone else still in is placed by how many cards they hold, fewest first. The results panel shows the forfeiter last, marked "Forfeited".

**Accessibility**

- Card faces readable at 200% system text size; four-colour deck option.
- VoiceOver and TalkBack announce each card, the pile top and the current constraint.
- No information carried by colour alone: dimmed cards also lose their shadow.

## AI opponents

All three levels ship at MVP. The New Game screen has a difficulty picker (Easy, Medium, Hard; Medium is the Normal bot), which sets every bot at the table and is remembered for next time; a rematch keeps it, and it is saved with the game. All three run on-device from the shared rules engine, so solo play works offline and the host's phone fills empty online seats with the same bots.

| Level | Behaviour | Target win rate vs average human |
| --- | --- | --- |
| Easy | Plays every card it holds of the lowest legal rank in one go, from its hand or its face-up cards; never saves power cards: a 2, 7, 8 or 10 goes as soon as it is the lowest card it can play; with an empty hand and no legal face-up card, takes its lowest face-up card(s) into its hand rather than picking up; picks its 3 face-up cards at random | 25% |
| Normal | Plays its lowest ordinary rank, every card of it together, and saves 2s, 7s, 8s and 10s for when it would otherwise pick up, then spends them in that order of least use: 8, 7, 2, and a 10 last; puts its 2s, 7s, 8s, 10s and highest cards face up and keeps its low cards in hand; when stuck with an empty hand, takes its lowest face-up card(s) into hand like Easy | 45% |
| Hard | Chooses face-up cards like Normal. Whenever it has a real choice (which rank, or playing versus picking up), it imagines 24 ways the hidden cards could lie, plays each option out to the end of the game with Normal bots, and goes with Normal's choice unless another option clearly loses less often. No card counting: it only uses what is on the table right now (its hand, every face-up card and the play pile) and never remembers burnt or played cards | 60% |

**How the levels were checked:** bots are played against each other in the engine tests. Normal beats Easy in about 68% of two-player games, and Hard beats Normal in about 60%. Hard's thinking runs on a background thread while its seat shows "Thinking…", so the table never freezes.

Hand-tuned tactics were tried for Hard first and all made it weaker than Normal in head-to-head games, so they were dropped: skipping a player close to going out with a 7, spending a 10 to burn a big pile, playing high cards when the next player is close to going out, putting high ordinary cards face up and keeping power cards in hand, and favouring plays of more cards at once.

**Feel:** bots wait 1.1–1.7 s before moving, varied each turn, plus 0.4 s when the pile holds 6 or more cards; meanwhile their seat shows an animated "Thinking…" in place of their hand count, and each has a name and a light personality line on burns (toggleable).
## Multiplayer and backend

Online games run on the host's phone: it holds the deck and every hidden card and runs the same rules engine and bots as a solo game. The server is only a relay. It matches a room code to the phones in that room and passes messages between them, with no game logic and nothing stored. If the host leaves, or is away for 60 seconds, the relay makes the backup host (named by the host's phone) the host, with a new host key, and tells the other phones, which say hello to the new host. Two phones on mobile data or home Wi-Fi can't reliably reach each other directly, which is why the relay is still needed.

**How a move flows**

1. A player's phone sends an intent (`play [7♠, 7♥]` or `pick_up`) through the relay to the host's phone. The host's own moves skip this step.
2. The host's phone validates it with the shared rules engine against the room's ruleset.
3. It applies it and sends each player their own view through the relay, with what just happened (for the banner) and an update number: their hand in full, everyone else's as counts, face-up cards to all, blind cards to nobody until flipped. Each phone writes its own banner from these, so it says "You" for that player. A phone drops an update that a newer one has overtaken.
4. A rejected intent gets the reason back, shown to that player only as a toast. Phones don't move cards until the host's view arrives, so there is nothing to roll back.

**Reliability**

- One WebSocket per phone to the relay; a player who reconnects asks the host for the current view and carries on, with no full reload.
- The host's phone saves the game after every move, as in solo play.
- After every move the host also sends the full game to the backup host's phone (the player who has been in the room longest), which keeps it in memory, never shows it, and takes over if the host leaves or is away for 60 seconds (see Session rules).
- If the host's app is paused, the game waits for it; the relay tells the other phones so they can show the waiting banner.
- Turn timers run on the host's phone. On expiry an Easy bot plays that turn only, with no limit on how often.
- Online play needs the latest app version. Each app sends the version of the room messages it speaks (a number that goes up only when they change), and the relay rejects older apps before they create or join a room, and the app shows an Update button that opens the store; solo play still works offline on any version. A game in progress when a new version ships finishes on the old version.

**Fairness and anti-cheat**

- The host's phone shuffles with a cryptographic RNG.
- Other players' phones never receive hidden cards, so a modified app on a guest's phone learns nothing.
- The host's and backup host's phones do hold every card, so a modified app there could cheat. That is accepted: rooms are private, and everyone in them was invited by the host.
- The host's phone ignores more than 5 intents a second from one player; the relay drops messages from phones that aren't in the room.

**Social plumbing:** the lobby has Share and Copy invite link. The link (`https://jordanneil14.github.io/oh-sheet/join/?code=ABCD`) works in any chat app: it opens a small page on the developer's website showing the code, whose Open in Oh Sheet! button opens the app straight into joining that room on Android (through `ohsheet://join/ABCD`), or the Play Store if the app isn't installed. The player still goes through making a profile and the unlock first if they need to. Verified App Links (opening the app without the page) can come later; they need the release signing key's fingerprint published on the website. No push notifications.

**Identity:** no online accounts. On first launch the player creates a profile on the phone: a display name (2–16 characters, profanity-filtered, not unique; the host's phone checks every guest's name again and shows a rude one as "Player") and an avatar they build from hair style, hair colour, skin colour, facial hair and T-shirt colour, drawn like Pocket Gaffer's player avatars (no photos). The profile is saved on the device only and can be changed in Settings; a new phone or a reinstall starts fresh. Online, the name and avatar pass through the relay to the other phones in the room for each game, and the host's phone gives each player a temporary token that lets them rejoin after a disconnect. The relay stores nothing about a player.

## Social and monetisation

From launch, the game is free to try and then costs £0.99 once to keep playing. There are no ads, cosmetics or other purchases; nothing bought changes the cards you are dealt or how strong you are.

**Social**

- Quick emotes during play (MVP): 6 presets, each an emoji with a short label: 👏 Nice one!, 😂 Ha!, 😱 Oh no!, 🤞 Come on…, 😎 Easy, 😠 Argh! The one sent shows as a bubble over the sender's seat for about 2 seconds. There is no text chat of any kind.
- No stats, achievements, XP, levels, friends list or room history: each game stands on its own.

**Monetisation**

- Solo play against bots is free and unlimited, with every difficulty. Private rooms are locked until the unlock is bought: there are no free online games, and a player needs the unlock both to host a room and to join one.
- A one-off £0.99 in-app purchase unlocks unlimited online play for good, including every later update (house rules in v1.1 included). It is the only purchase in the game.
- Tapping the locked Private room or Join with code opens a popup saying plainly what the unlock gets you, as a list of ticks (private rooms on your own phones, only people with your code can join, 2 to 5 players with bots to fill seats, quick emotes and no chat with strangers, one payment for good including updates, no ads and bot games stay free), with the store's price on the Unlock button, Restore purchase and Not now. Once it's bought there, the player carries straight on to the room they asked for. Solo play is never blocked.
- The unlock comes from the store, so Restore purchases on a new phone or after a reinstall brings it back.
- Purchases go through the App Store and Google Play only, which handle parental approval (Ask to Buy, Family Link) for children. On Google Play the unlock is the one-time product `unlock_online` (Play Billing Library 8). The app checks the store quietly at launch, so an unlock redeemed with a Play promo code (how friends and family get it free) or paid for later shows up without pressing Restore. Purchases are checked on the phone only.
- No ads, loot boxes or paid currency, ever: the 3+ age rating and store review stay simple.

## Privacy

The game collects as little as it can: nothing about a player is stored anywhere but their own phone, and children are expected to play.

**What is handled, and where**

| Data | Where it lives | How long |
| --- | --- | --- |
| Display name and avatar | On the phone; passed through the relay to the other phones in the room for each online game | On the phone until changed or the app is deleted; on the other phones only while the room exists; never stored by the relay |
| Unlock flag, solo save, settings | On the phone only | Until the app is deleted or the profile is reset |
| Online game in progress | The host's phone (saved), the backup host's phone (in memory) | Until the game ends |
| Rejoin token | The host's phone, in memory | Until the room closes |
| IP address | Seen by the relay while connected, as any online service is | Not written to logs or storage |
| Daily totals (rooms opened, games finished) | Relay, in memory | 30 days; hold no player data |
| Purchase | App Store or Google Play; the app only checks the unlock | Managed by the store |

**What is never collected:** accounts, emails, real names, photos, contacts, location, advertising IDs, analytics or tracking of any kind. The name prompt suggests a nickname ("Use a nickname, not your real name"), and the name filter blocks anything that looks like an email address or phone number.

**Children's Code:** a 3+ game is likely to be played by children, so it follows the UK Age Appropriate Design Code:

- Private by default: nothing to switch off, because nothing is collected.
- No profiling, location, nudges or pressure tactics. The unlock screen shows the price plainly, with no countdowns, offers or pop-ups mid-game.
- A short data protection impact assessment (DPIA) is written before launch, recording the points above.

**Player rights:** deleting the app removes everything; Settings also has Reset profile, which clears the name, avatar and solo save from the phone (not the unlock). The relay holds nothing to hand over or delete, so a data request can be answered by explaining that, within a month, by email.

**Before launch**

- Privacy policy hosted alongside the existing one on jordanneil14.github.io, linked from both store listings and from Settings, with a contact email.
- Apple privacy label and Google Play Data safety form filled in to match. Data that is only processed briefly to run a game and never stored is likely to count as "not collected" on both, but confirm against each store's definitions when filling them in.
- Run the ICO's "Do I need to pay a data protection fee?" self-assessment. If it says yes, the fee is about £50 a year.
- No App Tracking Transparency prompt is needed, since nothing tracks players across apps.

## Tech stack and data model

Recommended: an all-C# stack. One rules-engine library runs on every phone, for solo games, bots, move hints and, on the host's phone, online games. The relay has no game logic, so there is no second copy of the rules to drift.

| Layer | Choice | Why |
| --- | --- | --- |
| Rules engine | .NET class library, pure functions, no UI | Runs solo and hosted games alike; fully unit-testable |
| Rooms | .NET class library on top of the engine: the room messages and the host's game (bots, moves, sending each player their view), no UI | The relay tests play whole online games through it, host, guests and bots |
| Client | .NET MAUI (Blazor Hybrid or native views) with SkiaSharp for the table | Existing MAUI experience and store pipeline; SkiaSharp handles card animation at 60 fps |
| Relay | ASP.NET Core + SignalR hub that maps room codes to connections and forwards messages, nothing more | WebSockets with reconnect built in; same language as the app |
| Storage | On the phone: profile, unlock flag, solo save, and the host's online game. On the relay: only which connections are in which room, in memory; no database and no Redis | Nothing personal is kept, which keeps privacy duties small |
| Hosting | One small container on Fly.io (oh-sheet-relay.fly.dev, London), stopped while nobody is connected | Scales to zero while small; a restart only drops connections, which reconnect, and loses no games |
| Analytics | None. Crash reports come from the platforms' own reporting (Xcode Organizer, Play Console Android vitals), with no SDK in the app | No device identifiers leave the phone; no consent prompts, even for under-13s |

Alternative if the table animation proves too heavy for MAUI: Unity for the client, still calling the same .NET rules library. Decide after a 1-week table-screen prototype.

**Core data model**

- `Card { Rank, Suit }` and `Ruleset { PowerCards, Toggles, HandSize, Timer }`.
- `GameState { Ruleset, DrawPile, PlayPile, BurnPile, Players[], CurrentPlayer, Direction, Constraint, MoveNumber, Seed }`.
- `PlayerState { Id, Hand, FaceUp[3], FaceDown[3], IsOut, FinishPosition, IsBot }`.
- `Move = Play(cards) | Draw | PickUp | TakeFaceUp(cards) | FlipBlind | PlaceFaceUp(card) | TakeBack(card) | Ready | Forfeit`.
- Engine API: `LegalMoves(state, player)`, `Apply(state, move) → state + events`, `PlayerView.For(state, player)`, which gives one player only what they may see: their own hand, everyone's face-up cards and the pile, and counts for everything else (the table screen draws only from this).

**Relay counts:** the relay keeps daily totals only: rooms opened, games finished (the host's phone sends a bare "game finished" note), and how often each house rule is switched on (from v1.1). It keeps the last 30 days, in memory, and shows them at `/stats`. Totals carry no names, tokens or IP addresses, so they can't be traced back to a player.

## Roadmap, risks and open questions

A solo developer can reach a soft launch in about 12 weeks by shipping offline play and private rooms first; each later phase starts only when the gate before it is met.

> Diagram: roadmap · 4 phases, 3 gates. See it in the [live spec](https://claude.ai/artifact/AD6wrEiaGwBwFdTRMhBPgd).

Gates are go/no-go checks: if the soft launch misses 15% day-7 retention, the next six weeks go on the core loop, not new features.

**Risks**

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Stores flag "Oh Sheet!" as a near-miss swear word | High: blocks launch or hides the app | Check the name with both stores' review guidelines before soft launch; all in-game text is clean for every player, with no swearing or near-swearing in bot lines, emotes or messages |
| Solo players run out of reasons to come back, with no public rooms to fall back on when family are offline | Medium | Medium and Hard bots from launch, and house rules in v1.1 to vary solo games |
| Most players only play solo, which is free, so few ever pay | Medium: low revenue | Keep the £0.99 unlock for online play, which needs the relay and costs money to run; watch the unlock rate and revisit if it stays well under 10% |
| House-rule combinations create broken states | Medium | Property-based tests over random rulesets and seeds; disallow known-bad combos |
| MAUI animation performance on low-end Android | Medium | 1-week table prototype on a budget device before committing |
| The host's phone pauses the app (calls, locked screen) and stalls the game | High: online games freeze for everyone | Clear "keep the app open" note in the lobby; the game pauses with a waiting banner and resumes; after 60 seconds away it moves to the backup host |
| A modified app on the host's phone cheats | Low: rooms are invite-only | Accepted; guests' phones still never see hidden cards |
| Server cost spikes | Low | The relay only forwards small messages and runs no games; scale-to-zero hosting |

**Open questions**

- [ ] MAUI or Unity for the client, decided after the prototype.
- [ ] UK-only soft launch first, or UK, Ireland, Australia and New Zealand together?
