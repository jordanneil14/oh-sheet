using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR.Client;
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
        var game = new RoomGame(Seats("me", "me"), Difficulty.Easy, 0, 1, (_, _) => sent++, new Random(1), pace: 0);
        game.Start();
        sent = 0;
        var before = game.State;

        Assert.NotNull(game.Apply(1, new PickUp()));       // still choosing face-up cards
        Assert.NotNull(game.Apply(7, new Ready()));        // no such seat
        Assert.Same(before, game.State);
        Assert.Equal(0, sent);
    }

    [Fact]
    public void Nobody_can_move_for_a_bot()
    {
        var game = new RoomGame(Seats("me", "bot"), Difficulty.Easy, 0, 1, (_, _) => { }, new Random(1), pace: 0);
        var card = game.State.Players[1].Hand[0];

        Assert.Equal("That seat is a bot's.", game.Apply(1, new PlaceFaceUp(card)));
    }

    [Fact]
    public void A_player_leaving_forfeits_and_everyone_hears_it()
    {
        var heard = new ConcurrentDictionary<int, GameUpdate>();
        var game = new RoomGame(Seats("me", "me", "bot"), Difficulty.Easy, 0, 1, (seat, u) => heard[seat] = u, new Random(2), pace: 0);
        game.Start();

        game.Leave(1);

        Assert.True(game.IsOver);
        Assert.Equal(1, game.State.Loser);
        Assert.Contains(heard[0].Events, e => e is PlayerForfeited { Player: 1 });
        Assert.Equal(Phase.Over, heard[1].View.Phase);
        Assert.False(heard.ContainsKey(2));   // bots are never sent anything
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

            game = new RoomGame(seats, Difficulty.Normal, dealer: 0, number: 1, Send, new Random(7), pace: 0);
            game.Start();

            var chooser = new EasyBot(new Random(3));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!game.IsOver)
            {
                Assert.True(clock.Elapsed < Patience, "the game didn't finish");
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
