using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Time.Testing;
using OhSheet.Engine;
using OhSheet.Engine.Bots;
using OhSheet.Rooms;

namespace OhSheet.Relay.Tests;

/// <summary>
/// Games in a private room, as the host's phone runs them (<see cref="RoomGame"/>), with messages written and read
/// exactly as the app does (<see cref="RoomMessage"/>).
/// </summary>
public sealed class RoomGameTests : IClassFixture<RelayFixture>
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);
    private readonly RelayFixture _relay;

    public RoomGameTests(RelayFixture relay) => _relay = relay;

    private static List<LobbySeat> Seats(params string[] kinds) =>
        [.. kinds.Select((k, i) => new LobbySeat($"P{i}", "", IsHost: i == 0, IsBot: k == "bot"))];

    private static List<string?> Tokens(List<LobbySeat> seats) => [.. seats.Select((s, i) => s.IsBot ? null : $"token{i}")];

    private static RoomGame Game(List<LobbySeat> seats, Action<int, GameUpdate> send, int seed = 1, TimeProvider? time = null) =>
        new(seats, Tokens(seats), Difficulty.Easy, 0, 1, send, rng: new Random(seed), pace: 0, time: time);

    [Fact]
    public void Every_kind_of_move_survives_a_room_message()
    {
        var nine = new Card(Rank.Nine, Suit.Spades);
        var nineH = new Card(Rank.Nine, Suit.Hearts);
        Move[] moves =
        [
            new PlaceFaceUp(nine), new TakeBack(nine), new Ready(), new Play(nine, nineH), new Draw(), new PickUp(),
            new TakeFaceUp(nine), new FlipBlind(2), new Forfeit(),
        ];

        foreach (var move in moves)
        {
            var back = RoomMessage.FromJson(RoomMessage.ForMove(move).ToJson());
            Assert.Equal(RoomMessage.MoveType, back?.Type);
            Assert.Equal(move.GetType(), back!.Move!.GetType());
            if (move is Play p) Assert.Equal(p.Cards.ToArray(), ((Play)back.Move).Cards.ToArray());
            if (move is FlipBlind f) Assert.Equal(f, back.Move);
        }
    }

    [Fact]
    public void A_garbled_message_is_ignored() => Assert.Null(RoomMessage.FromJson("{\"type\":\"move\",\"move\":{\"move\":\"teleport\"}}"));

    [Fact]
    public void A_refused_move_changes_nothing_and_sends_nothing()
    {
        var sent = 0;
        var game = Game(Seats("me", "me"), (_, _) => sent++);
        game.Start();
        sent = 0;
        var before = game.State;

        Assert.NotNull(game.Apply(1, new PickUp()));       // still choosing face-up cards
        Assert.NotNull(game.Apply(7, new Ready()));        // no such seat
        Assert.Same(before, game.State);
        Assert.Equal(0, sent);
        game.Stop();   // ends the face-up timer, which runs on the real clock here
    }

    [Fact]
    public void Nobody_can_move_for_a_bot()
    {
        var game = Game(Seats("me", "bot"), (_, _) => { });
        var card = game.State.Players[1].Hand[0];

        Assert.Equal("That seat is a bot's.", game.Apply(1, new PlaceFaceUp(card)));
    }

    /// <summary>The newest update each seat has been sent (they can be handed over from more than one thread).</summary>
    private sealed class Heard
    {
        private readonly ConcurrentDictionary<int, GameUpdate> _latest = new();
        public void Add(int seat, GameUpdate u) => _latest.AddOrUpdate(seat, u, (_, old) => u.Step >= old.Step ? u : old);
        public GameUpdate this[int seat] => _latest[seat];
        public bool Has(int seat) => _latest.ContainsKey(seat);
    }

    /// <summary>Lets the background bots and timers catch up, until <paramref name="done"/> or a few seconds pass.</summary>
    private static async Task Until(Func<bool> done, FakeTimeProvider? clock = null, TimeSpan? tick = null)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && waited.Elapsed < Patience)
        {
            if (clock is not null && tick is { } t) clock.Advance(t);
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Leaving_hands_your_seat_to_a_bot_and_the_game_carries_on()
    {
        var heard = new Heard();
        var game = Game(Seats("me", "me", "bot"), heard.Add, seed: 2);
        game.Start();

        game.Leave(1);
        Assert.True(heard[0].Seats[1].StandIn);
        Assert.False(game.IsOver);

        game.Leave(0);   // with every real player gone, the bots play it out
        await Until(() => game.IsOver);

        Assert.True(game.IsOver);
        Assert.Null(game.State.ForfeitedBy);
        Assert.False(heard.Has(2));   // bots are never sent anything
    }

    [Fact]
    public async Task Forfeiting_online_leaves_the_game_to_a_bot_rather_than_ending_it()
    {
        var game = Game(Seats("me", "me"), (_, _) => { });
        game.Start();

        Assert.Null(game.Apply(1, new Forfeit()));

        Assert.True(game.PlaysItself(1));
        await Until(() => game.State.Players[1].IsReady);
        Assert.Equal(Phase.ChoosingFaceUp, game.State.Phase);   // still waiting for seat 0 to choose
        game.Stop();
    }

    [Fact]
    public async Task A_turn_left_too_long_is_played_for_you_but_you_keep_your_seat()
    {
        var clock = new FakeTimeProvider();
        var heard = new Heard();
        var game = Game(Seats("me", "bot"), heard.Add, time: clock);
        game.Start();
        Assert.InRange(heard[0].SecondsLeft ?? 0, 29, 30);

        // Nobody chooses: when the face-up timer runs out, the cards are put up and the game starts.
        await Until(() => game.State.Players[1].IsReady);
        clock.Advance(RoomGame.ChooseTime);
        await Until(() => game.State.Phase == Phase.Playing);
        Assert.Equal(Phase.Playing, game.State.Phase);

        // Every turn of seat 0's is left to run out, and the game still finishes.
        var timedOut = 0;
        await Until(() =>
        {
            if (game.State is { Phase: Phase.Playing, Current: 0 }) timedOut++;
            return game.IsOver;
        }, clock, RoomGame.TurnTime);

        Assert.True(game.IsOver);
        Assert.True(timedOut > 0);
        Assert.False(game.PlaysItself(0));   // never kicked: the seat stays theirs
    }

    [Fact]
    public async Task A_dropped_player_gets_a_minute_then_a_bot_until_they_come_back()
    {
        var clock = new FakeTimeProvider();
        var heard = new Heard();
        var game = Game(Seats("me", "me", "bot"), heard.Add, time: clock);
        game.Start();

        game.Disconnected(1);
        Assert.True(heard[0].Seats[1].Away);
        Assert.False(game.PlaysItself(1));

        clock.Advance(RoomGame.AwayGrace);
        await Until(() => game.PlaysItself(1));
        Assert.True(game.PlaysItself(1));
        Assert.True(heard[0].Seats[1].StandIn);

        game.Reconnected(1);
        Assert.False(game.PlaysItself(1));
        Assert.False(heard[0].Seats[1].Away);
        Assert.False(heard[1].Seats[1].StandIn);
    }

    [Fact]
    public async Task A_new_host_carries_on_from_the_backup_with_a_bot_in_the_old_hosts_seat()
    {
        var clock = new FakeTimeProvider();
        var seats = Seats("me", "me", "bot");
        var first = Game(seats, (_, _) => { }, time: clock);
        first.Start();
        clock.Advance(RoomGame.ChooseTime);
        await Until(() => first.State.Phase == Phase.Playing);
        var backup = first.Backup();
        first.Stop();

        // Seat 1's phone takes over; the old host (token0) has gone.
        var heard = new Heard();
        var second = RoomGame.Resume(backup, Difficulty.Easy, ["token0"], heard.Add, rng: new Random(3), pace: 0, time: clock);
        second.Start();

        Assert.True(second.PlaysItself(0));
        Assert.True(heard[1].Step > backup.Step);   // newer than anything the old host sent, so phones accept it
        Assert.True(second.State.MoveNumber >= backup.State.MoveNumber);   // carries on, not a new deal
        await Until(() => second.IsOver, clock, RoomGame.TurnTime);
        Assert.True(second.IsOver);

        // The old host coming back takes their seat back as an ordinary player.
        second.Reconnected(second.SeatOf("token0"));
        Assert.False(second.PlaysItself(0));
    }

    [Fact]
    public async Task A_backup_sent_as_a_message_carries_the_game_on()
    {
        var clock = new FakeTimeProvider();
        var seats = Seats("me", "me", "bot");
        var first = Game(seats, (_, _) => { }, time: clock);
        first.Start();
        clock.Advance(RoomGame.ChooseTime);
        await Until(() => first.State.Phase == Phase.Playing);
        first.Leave(1);   // a bot is standing in for seat 1 when the host goes

        var sent = new HostBackup("token0", [new LobbySeat("Ash", "", false, IsBot: true)], Difficulty.Hard, first.Backup());
        first.Stop();
        var received = RoomMessage.FromJson(RoomMessage.ForBackup(sent).ToJson())!.Backup!;

        // Every card, hidden ones included, arrives as it was.
        var before = sent.Game!.State;
        var after = received.Game!.State;
        Assert.Equal(before.DrawPile, after.DrawPile);
        Assert.Equal(before.Players.Select(p => string.Join(",", p.FaceDown)), after.Players.Select(p => string.Join(",", p.FaceDown)));
        Assert.Equal(before.Players.Select(p => string.Join(",", p.Hand)), after.Players.Select(p => string.Join(",", p.Hand)));
        Assert.Equal(before.Current, after.Current);
        Assert.Equal([1], received.Game.StandIns);
        Assert.Equal(Difficulty.Hard, received.Difficulty);

        var next = RoomGame.Resume(received.Game, received.Difficulty, [received.HostToken], (_, _) => { }, rng: new Random(4), pace: 0, time: clock);
        next.Start();
        await Until(() => next.IsOver, clock, RoomGame.TurnTime);
        Assert.True(next.IsOver);
    }

    [Fact]
    public Task A_whole_game_plays_out_through_the_relay_with_bots() =>
        // Host, a guest and a bot. The guest's phone only ever sees the updates the relay brings it.
        PlayOut("me", "me", "bot");

    [Fact]
    public Task A_game_with_two_guests_and_two_bots_plays_out() => PlayOut("me", "me", "bot", "me", "bot");

    /// <summary>
    /// Plays a game in a room: seat 0 is the host, other "me" seats are guests on their own phones. Real players' moves
    /// are chosen by an Easy bot in the test and sent the way the app sends them; the room's own bots play themselves.
    /// Checks every update each guest receives, and that everyone sees the same ending.
    /// </summary>
    private async Task PlayOut(params string[] kinds)
    {
        var seats = Seats(kinds);
        await using var host = await _relay.Phone();
        var code = (await host.Create()).Code!;

        // Each guest joins and the host learns its connection.
        var guests = new Dictionary<int, (Phone Phone, string Connection, ConcurrentQueue<RoomMessage> Heard)>();
        for (var seat = 1; seat < seats.Count; seat++)
        {
            if (seats[seat].IsBot) continue;
            var phone = await _relay.Phone();
            var heard = new ConcurrentQueue<RoomMessage>();
            phone.Connection.On<string>("FromHost", json => { if (RoomMessage.FromJson(json) is { } m) heard.Enqueue(m); });
            Assert.Null(await phone.Join(code, $"guest {seat}"));
            Assert.StartsWith("joined", host.Next());
            guests[seat] = (phone, host.LastJoined!, heard);
        }

        try
        {
            RoomGame? game = null;
            var hostHeard = new ConcurrentQueue<GameUpdate>();
            var botsSent = 0;
            void Send(int seat, GameUpdate update)
            {
                if (seat == 0) hostHeard.Enqueue(update);
                else if (guests.TryGetValue(seat, out var g))
                    _ = host.Connection.InvokeAsync("ToPlayer", g.Connection, RoomMessage.ForGame(update).ToJson());
                else Interlocked.Increment(ref botsSent);
            }

            // The host's side of the relay: guests' moves go into the game; refusals go back to that guest only.
            host.Connection.On<string, string>("FromPlayer", (connection, json) =>
            {
                var seat = guests.Single(g => g.Value.Connection == connection).Key;
                if (RoomMessage.FromJson(json) is { Type: RoomMessage.MoveType, Move: { } move } && game!.Apply(seat, move) is { } error)
                    _ = host.Connection.InvokeAsync("ToPlayer", connection, RoomMessage.Refused(error).ToJson());
            });

            game = new RoomGame(seats, Tokens(seats), Difficulty.Normal, dealer: 0, number: 1, Send, rng: new Random(7), pace: 0);
            game.Start();

            var chooser = new EasyBot(new Random(3));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!game.IsOver)
            {
                Assert.True(clock.Elapsed < Patience, $"the game didn't finish: {game.State.Phase}, current {game.State.Current}, thinking {game.Thinking}, must draw {game.State.MustDraw}, ready [{string.Join(",", game.State.Players.Select(p => p.IsReady))}], move {game.State.MoveNumber}");
                var state = game.State;
                int? actor = state.Phase switch
                {
                    Phase.ChoosingFaceUp => Enumerable.Range(0, seats.Count).Cast<int?>()
                        .FirstOrDefault(s => !seats[s!.Value].IsBot && !state.Players[s.Value].IsReady),
                    Phase.Playing when !seats[state.Current].IsBot => state.Current,
                    _ => null,
                };
                if (actor is not { } seat || chooser.ChooseMove(state, seat) is not { } move)
                {
                    await Task.Delay(2);   // the bots are playing
                    continue;
                }
                if (seat == 0) { game.Apply(0, move); continue; }

                // A guest's move goes through the relay; wait until the host has made it (or refused it).
                var refusals = guests[seat].Heard.Count(m => m.Type == RoomMessage.RefusedType);
                await guests[seat].Phone.Connection.InvokeAsync("ToHost", RoomMessage.ForMove(move).ToJson());
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (ReferenceEquals(game.State, state)
                       && guests[seat].Heard.Count(m => m.Type == RoomMessage.RefusedType) == refusals
                       && waited.Elapsed < TimeSpan.FromSeconds(5))
                    await Task.Delay(2);
            }

            var loser = game.State.Loser;
            Assert.Equal(0, botsSent);
            Assert.Equal(loser, hostHeard.Last().View.Loser);

            foreach (var (seat, guest) in guests)
            {
                // The relay delivers in order, so the last update arrives last; give it a moment to get there.
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (guest.Heard.LastOrDefault(m => m.Type == RoomMessage.GameType)?.Game!.View.Phase != Phase.Over
                       && waited.Elapsed < TimeSpan.FromSeconds(5))
                    await Task.Delay(5);

                var updates = guest.Heard.Where(m => m.Type == RoomMessage.GameType).Select(m => m.Game!).ToList();
                Assert.NotEmpty(updates);
                Assert.Equal(loser, updates[^1].View.Loser);
                foreach (var u in updates)
                {
                    // Only ever this guest's own view: their own hand in full, nobody else's at all.
                    Assert.Equal(seat, u.View.Seat);
                    Assert.Equal(1, u.Number);
                    Assert.Equal(u.View.Me.HandCount, u.View.Me.Hand.Count);
                    Assert.All(u.View.Players.Where((_, i) => i != seat), p => Assert.Empty(p.Hand));
                }
            }
        }
        finally
        {
            foreach (var g in guests.Values) await g.Phone.DisposeAsync();
        }
    }
}
