using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace OhSheet.Relay;

public sealed class RelayOptions
{
    /// <summary>
    /// Phones below this room protocol version (OhSheet.Rooms.RoomProtocol) can't create or join rooms: online play
    /// needs an app that speaks the current messages.
    /// </summary>
    public int MinAppVersion { get; set; } = 2;
}

/// <summary>What phones are told. Messages are opaque strings the relay never reads.</summary>
public interface IRelayClient
{
    /// <summary>To the host: a phone asked to join, with its hello (name, avatar, rejoin token).</summary>
    Task PlayerJoined(string player, string hello);
    /// <summary>To the host: a guest left on purpose (<paramref name="onPurpose"/>) or lost their connection.</summary>
    Task PlayerLeft(string player, bool onPurpose);
    /// <summary>To the host: a message from a guest.</summary>
    Task FromPlayer(string player, string message);
    /// <summary>To a guest: a message from the host.</summary>
    Task FromHost(string message);
    /// <summary>To guests: the host lost their connection; the room waits up to 60 seconds before handing it over.</summary>
    Task HostAway();
    /// <summary>To guests: the host is back.</summary>
    Task HostBack();
    /// <summary>To the backup host: the host has gone, and this phone hosts the room now, with a new host key.</summary>
    Task BecomeHost(string hostKey);
    /// <summary>To the other guests: someone else hosts the room now. They say hello to the new host.</summary>
    Task HostChanged();
    /// <summary>To guests: the room has closed.</summary>
    Task RoomClosed(string reason);
}

public sealed record CreateResult(string? Code, string? HostKey, string? Error);

/// <summary>
/// The relay: matches room codes to phones and forwards messages between the host's phone and the guests. It has no
/// game logic; the game runs on the host's phone.
/// </summary>
public sealed class RelayHub(Rooms rooms, RelayStats stats, IOptions<RelayOptions> options, IHubContext<RelayHub, IRelayClient> hub,
    TimeProvider clock, ILogger<RelayHub> log) : Hub<IRelayClient>
{
    // The app matches these texts exactly (StorePage.UpdateNeeded, PrivateRoom), so change them together.
    public const string UpdateNeeded = "Update Oh Sheet! to play online.";
    public const string NoSuchRoom = "There's no room with that code.";
    public const string HostIsAway = "The host has lost their connection. Try again in a minute.";
    /// <summary>From ResumeHost: the room was handed to another phone while this one was away.</summary>
    public const string NotHost = "Someone else is hosting this room now.";

    public CreateResult CreateRoom(int appVersion)
    {
        if (appVersion < options.Value.MinAppVersion) return new(null, null, UpdateNeeded);
        var room = rooms.Create(Context.ConnectionId);
        stats.RoomOpened();
        log.LogInformation("Room opened ({Rooms} open)", rooms.Count);   // a count only: no codes or players
        return new(room.Code, room.HostKey, null);
    }

    /// <summary>The host's phone reconnected and takes its room back. Returns an error, or null.</summary>
    public async Task<string?> ResumeHost(string code, string hostKey)
    {
        if (rooms.ResumeHost(code, hostKey, Context.ConnectionId) is not { } room)
            return rooms.IsOpen(code) ? NotHost : "That room has closed.";
        await hub.Clients.Clients(rooms.GuestsOf(room)).HostBack();
        return null;
    }

    /// <summary>Joins a room by code. Returns an error, or null once the host has been told.</summary>
    public async Task<string?> JoinRoom(string code, int appVersion, string hello)
    {
        if (appVersion < options.Value.MinAppVersion) return UpdateNeeded;
        var (outcome, room) = rooms.Join(code, Context.ConnectionId);
        switch (outcome)
        {
            case Rooms.JoinOutcome.NoSuchRoom: return NoSuchRoom;
            case Rooms.JoinOutcome.HostAway: return HostIsAway;
        }
        if (room!.HostConnection is { } host) await hub.Clients.Client(host).PlayerJoined(Context.ConnectionId, hello);
        return null;
    }

    /// <summary>A guest sends a message to the host.</summary>
    public async Task ToHost(string message)
    {
        if (rooms.RoomOf(Context.ConnectionId) is { HostConnection: { } host } room && rooms.IsGuestIn(room, Context.ConnectionId))
            await hub.Clients.Client(host).FromPlayer(Context.ConnectionId, message);
    }

    /// <summary>The host sends a message to one guest.</summary>
    public async Task ToPlayer(string player, string message)
    {
        if (HostedRoom() is { } room && rooms.IsGuestIn(room, player))
            await hub.Clients.Client(player).FromHost(message);
    }

    /// <summary>The host sends a message to every guest.</summary>
    public async Task ToEveryone(string message)
    {
        if (HostedRoom() is { } room) await hub.Clients.Clients(rooms.GuestsOf(room)).FromHost(message);
    }

    /// <summary>The host says a game has finished, for the daily total. Nothing about the game is sent.</summary>
    public void GameFinished()
    {
        if (HostedRoom() is not null) stats.GameFinished();
    }

    /// <summary>The host names the guest who takes over the room if the host goes (the one holding the backup).</summary>
    public void SetBackup(string player)
    {
        if (HostedRoom() is { } room) rooms.SetBackup(room, player);
    }

    /// <summary>The host removes a guest from the room.</summary>
    public async Task Remove(string player, string reason)
    {
        if (HostedRoom() is not { } room || !rooms.IsGuestIn(room, player)) return;
        rooms.Leave(player);
        await hub.Clients.Client(player).RoomClosed(reason);
    }

    /// <summary>
    /// Leaves the room on purpose. When the host leaves, the backup host takes over at once; with no guests the room
    /// closes.
    /// </summary>
    public async Task LeaveRoom()
    {
        if (HostedRoom() is { } hosted)
        {
            await Announce(rooms.HandOverRoom(hosted));
            return;
        }
        await Left(Context.ConnectionId, onPurpose: true);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await Left(Context.ConnectionId, onPurpose: false);
        await base.OnDisconnectedAsync(exception);
    }

    private Rooms.Room? HostedRoom() =>
        rooms.RoomOf(Context.ConnectionId) is { } room && room.HostConnection == Context.ConnectionId ? room : null;

    private async Task Left(string connection, bool onPurpose)
    {
        var (kind, room) = rooms.Leave(connection);
        switch (kind)
        {
            case Rooms.LeaveKind.Guest when room!.HostConnection is { } host:
                await hub.Clients.Client(host).PlayerLeft(connection, onPurpose);
                break;
            case Rooms.LeaveKind.Host:
                _ = HandOverLater(room!);   // the clock starts as the host drops, before anyone is told
                await hub.Clients.Clients(rooms.GuestsOf(room!)).HostAway();
                break;
        }
    }

    // The hub instance is gone by the time this runs, so it only uses the singletons it captured.
    private async Task HandOverLater(Rooms.Room room)
    {
        await Task.Delay(Rooms.HostGrace, clock);
        if (rooms.HandOverIfHostStillAway(room) is { } handOver) await Announce(handOver);
    }

    /// <summary>Tells the new host it hosts the room now, and everyone else that the host changed.</summary>
    private async Task Announce(Rooms.HandOver handOver)
    {
        if (handOver.NewHost is not { } host) return;   // nobody left: the room just closed
        await hub.Clients.Client(host).BecomeHost(handOver.HostKey!);
        await hub.Clients.Clients(handOver.Guests).HostChanged();
    }
}
