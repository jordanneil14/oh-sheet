using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace OhSheet.Relay.Tests;

/// <summary>Starts the relay in memory with a fake clock, and connects "phones" to it.</summary>
public sealed class RelayFixture : WebApplicationFactory<Program>
{
    public FakeTimeProvider Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(Clock));

    /// <param name="asTheApp">
    /// Use only the JSON the app has (OhSheet.Rooms.RelayJson), with no fallback, as a trimmed release build does: any
    /// call with a type missing from that list then fails here as it would on a phone.
    /// </param>
    public async Task<Phone> Phone(bool asTheApp = false)
    {
        var server = Server;
        var builder = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "relay"), o =>
            {
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            });
        if (asTheApp) builder.AddJsonProtocol(o => OhSheet.Rooms.RelayJson.Use(o.PayloadSerializerOptions));
        var connection = builder.Build();
        var phone = new Phone(connection);
        await connection.StartAsync();
        return phone;
    }
}

/// <summary>One phone's connection to the relay, recording everything it is told.</summary>
public sealed class Phone : IAsyncDisposable
{
    private readonly BlockingCollection<string> _heard = [];

    public Phone(HubConnection connection)
    {
        Connection = connection;
        // The host learns guests' connection ids from PlayerJoined; tests address them through LastJoined. It's set
        // before the line is heard, so a test that has heard "joined" always sees the right id.
        connection.On<string, string>("PlayerJoined", (p, hello) => { LastJoined = p; _heard.Add($"joined {hello}"); });
        connection.On<string, bool>("PlayerLeft", (p, onPurpose) => _heard.Add(onPurpose ? "left on purpose" : "left"));
        connection.On<string, string>("FromPlayer", (p, m) => _heard.Add($"from player {m}"));
        connection.On<string>("FromHost", m => _heard.Add($"from host {m}"));
        connection.On("HostAway", () => _heard.Add("host away"));
        connection.On("HostBack", () => _heard.Add("host back"));
        connection.On<string>("RoomClosed", r => _heard.Add($"closed: {r}"));
        connection.On<string>("BecomeHost", key => { HostKey = key; _heard.Add("become host"); });
        connection.On("HostChanged", () => _heard.Add("host changed"));
    }

    public HubConnection Connection { get; }
    public string? LastJoined { get; private set; }
    /// <summary>The host key this phone was given when it took over a room.</summary>
    public string? HostKey { get; private set; }

    /// <summary>The next thing this phone is told, waiting up to 5 seconds.</summary>
    public string Next() => _heard.TryTake(out var item, TimeSpan.FromSeconds(5)) ? item : "nothing";

    /// <summary>Whether this phone is told anything within a short wait.</summary>
    public bool HeardNothing() => !_heard.TryTake(out _, TimeSpan.FromMilliseconds(300));

    public Task<CreateResult> Create(int version = OhSheet.Rooms.RoomProtocol.Version) => Connection.InvokeAsync<CreateResult>("CreateRoom", version);
    public Task<string?> Join(string code, string hello = "hi", int version = OhSheet.Rooms.RoomProtocol.Version) =>
        Connection.InvokeAsync<string?>("JoinRoom", code, version, hello);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}

public sealed class RelayTests : IClassFixture<RelayFixture>
{
    private readonly RelayFixture _relay;

    public RelayTests(RelayFixture relay) => _relay = relay;

    [Fact]
    public async Task A_room_gets_a_four_letter_code_with_no_vowels()
    {
        await using var host = await _relay.Phone();

        var room = await host.Create();

        Assert.Null(room.Error);
        Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{4}$", room.Code);
        Assert.False(string.IsNullOrEmpty(room.HostKey));
    }

    [Fact]
    public async Task Joining_by_code_tells_the_host_and_ignores_case_and_spaces()
    {
        await using var host = await _relay.Phone();
        await using var guest = await _relay.Phone();
        var room = await host.Create();

        Assert.Null(await guest.Join($" {room.Code!.ToLowerInvariant()} ", hello: "Nana"));

        Assert.Equal("joined Nana", host.Next());
    }

    [Fact]
    public async Task A_wrong_code_or_an_old_app_is_turned_away()
    {
        await using var host = await _relay.Phone();
        await using var guest = await _relay.Phone();
        var room = await host.Create();

        Assert.Equal(RelayHub.NoSuchRoom, await guest.Join("AAAA"));
        Assert.Equal(RelayHub.UpdateNeeded, await guest.Join(room.Code!, version: OhSheet.Rooms.RoomProtocol.Version - 1));
        Assert.Equal(RelayHub.UpdateNeeded, (await host.Create(version: OhSheet.Rooms.RoomProtocol.Version - 1)).Error);
    }

    [Fact]
    public async Task Messages_pass_between_host_and_guests_and_nobody_else()
    {
        await using var host = await _relay.Phone();
        await using var nana = await _relay.Phone();
        await using var sam = await _relay.Phone();
        await using var stranger = await _relay.Phone();
        var room = await host.Create();
        await nana.Join(room.Code!, "Nana");
        Assert.Equal("joined Nana", host.Next());
        var nanaId = host.LastJoined!;
        await sam.Join(room.Code!, "Sam");
        Assert.Equal("joined Sam", host.Next());

        await nana.Connection.InvokeAsync("ToHost", "play 7s");
        Assert.Equal("from player play 7s", host.Next());

        await host.Connection.InvokeAsync("ToPlayer", nanaId, "your hand");
        Assert.Equal("from host your hand", nana.Next());
        Assert.True(sam.HeardNothing());

        await host.Connection.InvokeAsync("ToEveryone", "lobby");
        Assert.Equal("from host lobby", nana.Next());
        Assert.Equal("from host lobby", sam.Next());

        // Someone outside the room can't reach it, and a guest can't pretend to be the host.
        await stranger.Connection.InvokeAsync("ToHost", "hello?");
        await nana.Connection.InvokeAsync("ToEveryone", "I'm the host now");
        Assert.True(host.HeardNothing());
        Assert.True(sam.HeardNothing());
    }

    [Fact]
    public async Task A_guest_leaving_tells_the_host()
    {
        await using var host = await _relay.Phone();
        var guest = await _relay.Phone();
        var room = await host.Create();
        await guest.Join(room.Code!);
        Assert.Equal("joined hi", host.Next());

        await guest.DisposeAsync();   // the phone drops off

        Assert.Equal("left", host.Next());
    }

    [Fact]
    public async Task A_host_who_drops_can_come_back_within_a_minute()
    {
        var host = await _relay.Phone();
        await using var guest = await _relay.Phone();
        var room = await host.Create();
        await guest.Join(room.Code!);

        await host.DisposeAsync();
        Assert.Equal("host away", guest.Next());
        await using var newGuest = await _relay.Phone();
        Assert.Equal(RelayHub.HostIsAway, await newGuest.Join(room.Code!));

        _relay.Clock.Advance(TimeSpan.FromSeconds(30));
        await using var back = await _relay.Phone();
        Assert.Null(await back.Connection.InvokeAsync<string?>("ResumeHost", room.Code, room.HostKey));
        Assert.Equal("host back", guest.Next());

        // Long after the first minute the room is still open, because the host came back.
        _relay.Clock.Advance(TimeSpan.FromMinutes(2));
        await guest.Connection.InvokeAsync("ToHost", "still here");
        Assert.Equal("from player still here", back.Next());
    }

    [Fact]
    public async Task The_backup_takes_over_when_the_host_is_gone_for_a_minute()
    {
        var host = await _relay.Phone();
        await using var nana = await _relay.Phone();
        await using var sam = await _relay.Phone();
        var room = await host.Create();
        await nana.Join(room.Code!, "Nana");
        Assert.Equal("joined Nana", host.Next());
        await sam.Join(room.Code!, "Sam");
        Assert.Equal("joined Sam", host.Next());
        var samId = host.LastJoined!;
        await host.Connection.InvokeAsync("SetBackup", samId);   // Sam holds the copy of the game, not Nana

        await host.DisposeAsync();
        Assert.Equal("host away", nana.Next());
        Assert.Equal("host away", sam.Next());
        _relay.Clock.Advance(Rooms.HostGrace);

        Assert.Equal("become host", sam.Next());
        Assert.Equal("host changed", nana.Next());
        await nana.Connection.InvokeAsync("ToHost", "hello again");
        Assert.Equal("from player hello again", sam.Next());

        // The old host's phone can't take the room back; it's told someone else hosts it now.
        await using var oldHost = await _relay.Phone();
        Assert.Equal(RelayHub.NotHost, await oldHost.Connection.InvokeAsync<string?>("ResumeHost", room.Code, room.HostKey));
        Assert.Null(await oldHost.Connection.InvokeAsync<string?>("ResumeHost", room.Code, sam.HostKey));
    }

    [Fact]
    public async Task Without_a_backup_the_guest_who_joined_first_takes_over()
    {
        await using var host = await _relay.Phone();
        await using var nana = await _relay.Phone();
        await using var sam = await _relay.Phone();
        var room = await host.Create();
        await nana.Join(room.Code!, "Nana");
        await sam.Join(room.Code!, "Sam");

        await host.Connection.InvokeAsync("LeaveRoom");   // leaving on purpose hands over at once

        Assert.Equal("become host", nana.Next());
        Assert.Equal("host changed", sam.Next());
    }

    [Fact]
    public async Task A_room_with_nobody_left_closes()
    {
        var host = await _relay.Phone();
        var room = await host.Create();

        await host.DisposeAsync();
        _relay.Clock.Advance(Rooms.HostGrace);

        await using var late = await _relay.Phone();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (await late.Join(room.Code!) == RelayHub.HostIsAway && waited.Elapsed < TimeSpan.FromSeconds(5))
            await Task.Delay(10);   // the hand-over runs just after the clock moves on
        Assert.Equal(RelayHub.NoSuchRoom, await late.Join(room.Code!));
    }

    [Fact]
    public async Task A_guest_leaving_on_purpose_is_told_apart_from_one_who_drops()
    {
        await using var host = await _relay.Phone();
        await using var guest = await _relay.Phone();
        var room = await host.Create();
        await guest.Join(room.Code!);
        Assert.Equal("joined hi", host.Next());

        await guest.Connection.InvokeAsync("LeaveRoom");

        Assert.Equal("left on purpose", host.Next());
    }

    [Fact]
    public async Task Only_the_right_key_takes_a_room_back()
    {
        var host = await _relay.Phone();
        var room = await host.Create();
        await host.DisposeAsync();

        await using var thief = await _relay.Phone();
        Assert.NotNull(await thief.Connection.InvokeAsync<string?>("ResumeHost", room.Code, "00"));
    }

}

/// <summary>Phones set up exactly as the app's release build is, making every kind of call the app makes.</summary>
public sealed class AppJsonTests : IClassFixture<RelayFixture>
{
    private readonly RelayFixture _relay;

    public AppJsonTests(RelayFixture relay) => _relay = relay;

    [Fact]
    public async Task Every_call_the_app_makes_works_with_only_the_apps_json()
    {
        await using var host = await _relay.Phone(asTheApp: true);
        await using var guest = await _relay.Phone(asTheApp: true);

        // A version number goes out, a room comes back.
        var opened = await host.Connection.InvokeAsync<OhSheet.Rooms.RoomOpened>("CreateRoom", OhSheet.Rooms.RoomProtocol.Version);
        Assert.Null(opened.Error);
        Assert.Null(await guest.Connection.InvokeAsync<string?>("JoinRoom", opened.Code, OhSheet.Rooms.RoomProtocol.Version, "Nana"));
        Assert.Equal("joined Nana", host.Next());
        var nana = host.LastJoined!;

        // Messages, the backup, a finished game and a rejoin attempt with the wrong key.
        await guest.Connection.InvokeAsync("ToHost", "play");
        Assert.Equal("from player play", host.Next());
        await host.Connection.InvokeAsync("ToPlayer", nana, "view");
        Assert.Equal("from host view", guest.Next());
        await host.Connection.InvokeAsync("ToEveryone", "lobby");
        Assert.Equal("from host lobby", guest.Next());
        await host.Connection.InvokeAsync("SetBackup", nana);
        await host.Connection.InvokeAsync("GameFinished");
        await using var other = await _relay.Phone(asTheApp: true);
        Assert.Equal(RelayHub.NotHost, await other.Connection.InvokeAsync<string?>("ResumeHost", opened.Code, "00"));

        // Leaving tells the host with a true/false flag.
        await guest.Connection.InvokeAsync("LeaveRoom");
        Assert.Equal("left on purpose", host.Next());
    }
}
