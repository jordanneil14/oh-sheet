using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace OhSheet.Relay;

public sealed class RelayOptions
{
    /// <summary>Phones on an older app version can't create or join rooms (online play needs the latest version).</summary>
    public int MinAppVersion { get; set; } = 1;
}

/// <summary>What phones are told. Messages are opaque strings the relay never reads.</summary>
public interface IRelayClient
{
    /// <summary>To the host: a phone asked to join, with its hello (name, avatar, rejoin token).</summary>
    Task PlayerJoined(string player, string hello);
    /// <summary>To the host: a guest left or lost their connection.</summary>
    Task PlayerLeft(string player);
    /// <summary>To the host: a message from a guest.</summary>
    Task FromPlayer(string player, string message);
    /// <summary>To a guest: a message from the host.</summary>
    Task FromHost(string message);
    /// <summary>To guests: the host lost their connection; the room waits up to 60 seconds for them.</summary>
    Task HostAway();
    /// <summary>To guests: the host is back.</summary>
    Task HostBack();
    /// <summary>To guests: the room has closed.</summary>
    Task RoomClosed(string reason);
}

public sealed record CreateResult(string? Code, string? HostKey, string? Error);

/// <summary>
/// The relay: matches room codes to phones and forwards messages between the host's phone and the guests. It has no
/// game logic; the game runs on the host's phone.
/// </summary>
public sealed class RelayHub(Rooms rooms, IOptions<RelayOptions> options, IHubContext<RelayHub, IRelayClient> hub,
    TimeProvider clock, ILogger<RelayHub> log) : Hub<IRelayClient>
{
    public const string UpdateNeeded = "Update Oh Sheet! to play online.";
    public const string NoSuchRoom = "There's no room with that code.";
    public const string HostIsAway = "The host has lost their connection. Try again in a minute.";

    public CreateResult CreateRoom(int appVersion)
    {
        if (appVersion < options.Value.MinAppVersion) return new(null, null, UpdateNeeded);
        var room = rooms.Create(Context.ConnectionId);
        log.LogInformation("Room opened ({Rooms} open)", rooms.Count);   // a count only: no codes or players
        return new(room.Code, room.HostKey, null);
    }

    /// <summary>The host's phone reconnected and takes its room back. Returns an error, or null.</summary>
    public async Task<string?> ResumeHost(string code, string hostKey)
    {
        if (rooms.ResumeHost(code, hostKey, Context.ConnectionId) is not { } room) return "That room has closed.";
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

    /// <summary>The host removes a guest from the room.</summary>
    public async Task Remove(string player, string reason)
    {
        if (HostedRoom() is not { } room || !rooms.IsGuestIn(room, player)) return;
        rooms.Leave(player);
        await hub.Clients.Client(player).RoomClosed(reason);
    }

    /// <summary>Leaves the room on purpose. When the host leaves, the room closes at once.</summary>
    public async Task LeaveRoom()
    {
        if (HostedRoom() is { } hosted)
        {
            await hub.Clients.Clients(rooms.Close(hosted)).RoomClosed("The host closed the room.");
            return;
        }
        await Left(Context.ConnectionId);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await Left(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    private Rooms.Room? HostedRoom() =>
        rooms.RoomOf(Context.ConnectionId) is { } room && room.HostConnection == Context.ConnectionId ? room : null;

    private async Task Left(string connection)
    {
        var (kind, room) = rooms.Leave(connection);
        switch (kind)
        {
            case Rooms.LeaveKind.Guest when room!.HostConnection is { } host:
                await hub.Clients.Client(host).PlayerLeft(connection);
                break;
            case Rooms.LeaveKind.Host:
                _ = CloseLater(room!);   // the clock starts as the host drops, before anyone is told
                await hub.Clients.Clients(rooms.GuestsOf(room!)).HostAway();
                break;
        }
    }

    // The hub instance is gone by the time this runs, so it only uses the singletons it captured.
    private async Task CloseLater(Rooms.Room room)
    {
        await Task.Delay(Rooms.HostGrace, clock);
        if (rooms.CloseIfHostStillAway(room) is { } guests)
            await hub.Clients.Clients(guests).RoomClosed("The host didn't come back, so the room has closed.");
    }
}
