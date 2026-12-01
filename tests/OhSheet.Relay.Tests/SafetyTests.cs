using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Time.Testing;
using OhSheet.Engine;
using OhSheet.Rooms;

namespace OhSheet.Relay.Tests;

/// <summary>The flood limit, the online shuffle, the relay's daily counts and its version check.</summary>
public sealed class SafetyTests : IClassFixture<RelayFixture>
{
    private readonly RelayFixture _relay;

    public SafetyTests(RelayFixture relay) => _relay = relay;

    [Fact]
    public void More_than_five_messages_a_second_from_one_player_are_ignored()
    {
        var clock = new FakeTimeProvider();
        var gate = new FloodGate(5, clock);

        Assert.All(Enumerable.Range(0, 5), _ => Assert.True(gate.Allow("nana")));
        Assert.False(gate.Allow("nana"));
        Assert.True(gate.Allow("sam"));   // one player's flood doesn't hold up anyone else

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(gate.Allow("nana"));
    }

    [Fact]
    public void The_online_shuffle_deals_proper_games()
    {
        var rng = new CryptoRandom();
        var deals = Enumerable.Range(0, 20).Select(_ => Deck.Shuffled(rng)).ToList();

        Assert.All(deals, d => Assert.Equal(52, d.Distinct().Count()));
        Assert.Equal(20, deals.Select(d => string.Join(",", d)).Distinct().Count());
        Assert.All(Enumerable.Range(0, 1000).Select(_ => rng.NextDouble()), x => Assert.InRange(x, 0, 0.9999999999));
        Assert.Equal(Phase.ChoosingFaceUp, Rules.NewGame(4, 0, rng).Phase);
    }

    [Fact]
    public async Task The_relay_counts_rooms_and_finished_games_and_nothing_else()
    {
        var before = await Today();
        await using var host = await _relay.Phone();
        await using var guest = await _relay.Phone();
        var room = await host.Create();
        await guest.Join(room.Code!);

        await host.Connection.InvokeAsync("GameFinished");
        await guest.Connection.InvokeAsync("GameFinished");   // only the host's report counts

        var after = await Today();
        Assert.Equal(before.RoomsOpened + 1, after.RoomsOpened);
        Assert.Equal(before.GamesFinished + 1, after.GamesFinished);

        var raw = await _relay.CreateClient().GetStringAsync("/stats");
        Assert.DoesNotContain(room.Code!, raw);
    }

    [Fact]
    public async Task The_relay_is_healthy()
    {
        Assert.Equal("\"ok\"", await _relay.CreateClient().GetStringAsync("/health"));
    }

    [Fact]
    public async Task The_relay_lets_in_this_protocol_version_and_turns_away_older_ones()
    {
        await using var phone = await _relay.Phone();

        Assert.Null((await phone.Create(RoomProtocol.Version)).Error);
        Assert.Equal(RelayHub.UpdateNeeded, (await phone.Create(RoomProtocol.Version - 1)).Error);
    }

    private async Task<RelayStats.DayTotals> Today()
    {
        var days = await _relay.CreateClient().GetFromJsonAsync<List<RelayStats.DayTotals>>("/stats");
        var today = DateOnly.FromDateTime(_relay.Clock.GetUtcNow().UtcDateTime);
        return days!.FirstOrDefault(d => d.Date == today) ?? new RelayStats.DayTotals(today, 0, 0);
    }
}
