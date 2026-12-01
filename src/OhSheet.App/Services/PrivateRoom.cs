using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using OhSheet.Engine.Bots;

namespace OhSheet.App.Services;

/// <summary>
/// A private room, from this phone's side: either hosting it or a guest in it. The relay only joins phones by room
/// code and passes messages; the host's phone keeps the list of players and sends the lobby to everyone.
/// The host can add bots to fill seats. Dealing a game in the room comes next.
/// </summary>
public sealed class PrivateRoom(Profile profile, RelayAddress relay, SoloGame solo)
{
    public const int MaxPlayers = 5;
    private const string DifficultyKey = "room.difficulty";

    public enum Role { None, Host, Guest }

    private HubConnection? _connection;
    private string? _hostKey;
    private Hello? _myHello;
    // Host only: the guests by their current connection, in the order they joined.
    private readonly List<(string Connection, Hello Hello)> _guests = [];
    // Host only: the bots the host added. They sit after the real players and run on the host's phone.
    private readonly List<Seat> _bots = [];

    public Role Me { get; private set; }
    public string? Code { get; private set; }
    public IReadOnlyList<LobbySeat> Seats { get; private set; } = [];
    /// <summary>How hard the room's bots play: chosen by the host, shown to guests.</summary>
    public Difficulty BotDifficulty { get; private set; } = Difficulty.Easy;
    public bool CanAddBot => Me == Role.Host && Seats.Count < MaxPlayers;
    /// <summary>A line for the top of the lobby when something is wrong ("Reconnecting…"); null when all is well.</summary>
    public string? Status { get; private set; }
    /// <summary>Set when the room has ended for this phone (closed by the host, timed out, or full).</summary>
    public string? ClosedReason { get; private set; }

    public event Action? Changed;

    public bool InRoom => Me != Role.None && ClosedReason is null;

    private static int AppVersion => int.TryParse(AppInfo.Current.BuildString, out var v) ? v : 1;

    // ---------- hosting ----------

    /// <summary>Opens a room and becomes its host. Returns an error to show, or null.</summary>
    public async Task<string?> HostAsync()
    {
        await LeaveAsync();
        try
        {
            var connection = await ConnectAsync();
            var result = await connection.InvokeAsync<CreateResult>("CreateRoom", AppVersion);
            if (result.Error is not null) { await DropAsync(); return result.Error; }

            Me = Role.Host;
            Code = result.Code;
            _hostKey = result.HostKey;
            BotDifficulty = Enum.TryParse<Difficulty>(Preferences.Default.Get(DifficultyKey, ""), out var level) ? level : Difficulty.Easy;
            ClosedReason = null;
            Status = null;
            PublishLobby();
            return null;
        }
        catch (Exception e)
        {
            await DropAsync();
            return CantReach(e);
        }
    }

    private void OnPlayerJoined(string connection, string helloJson)
    {
        if (Me != Role.Host) return;
        Hello? hello;
        try { hello = JsonSerializer.Deserialize(helloJson, RoomJson.Default.Hello); }
        catch (JsonException) { hello = null; }
        if (hello is null || string.IsNullOrWhiteSpace(hello.Token)) return;

        // A guest who lost their connection comes back with the same token: same seat, new connection.
        var existing = _guests.FindIndex(g => g.Hello.Token == hello.Token);
        if (existing >= 0) _guests[existing] = (connection, hello);
        else if (_guests.Count + 1 >= MaxPlayers)
        {
            _ = _connection?.InvokeAsync("Remove", connection, "That room is full (5 players).");
            return;
        }
        else
        {
            // A real player always gets a seat over a bot: with the table full, the last bot added makes way.
            if (1 + _guests.Count + _bots.Count >= MaxPlayers) _bots.RemoveAt(_bots.Count - 1);
            _guests.Add((connection, hello));
        }
        PublishLobby();
    }

    // ---------- bots (host only) ----------

    public void AddBot()
    {
        if (!CanAddBot) return;
        _bots.Add(solo.NewBot(TakenNames()));
        PublishLobby();
    }

    /// <summary>Removes the bot at <paramref name="index"/> among the room's bots (not among all seats).</summary>
    public void RemoveBot(int index)
    {
        if (Me != Role.Host || index < 0 || index >= _bots.Count) return;
        _bots.RemoveAt(index);
        PublishLobby();
    }

    /// <summary>Gives a bot a new name and look.</summary>
    public void RefreshBot(int index)
    {
        if (Me != Role.Host || index < 0 || index >= _bots.Count) return;
        _bots[index] = solo.NewBot(TakenNames());   // its old name counts as taken, so it changes
        PublishLobby();
    }

    public void SetBotDifficulty(Difficulty level)
    {
        if (Me != Role.Host) return;
        BotDifficulty = level;
        Preferences.Default.Set(DifficultyKey, level.ToString());
        PublishLobby();
    }

    private IEnumerable<string> TakenNames() => _guests.Select(g => g.Hello.Name).Concat(_bots.Select(b => b.Name));

    private void OnPlayerLeft(string connection)
    {
        if (Me != Role.Host) return;
        if (_guests.RemoveAll(g => g.Connection == connection) > 0) PublishLobby();
    }

    /// <summary>The host's lobby: the host first, then guests in the order they joined, then bots. Sent to every guest.</summary>
    private void PublishLobby()
    {
        Seats =
        [
            new LobbySeat(profile.Name ?? "Host", profile.Look.Encode(), IsHost: true),
            .. _guests.Select(g => new LobbySeat(g.Hello.Name, g.Hello.Look, IsHost: false)),
            .. _bots.Select(b => new LobbySeat(b.Name, b.Look.Encode(), IsHost: false, IsBot: true)),
        ];
        Changed?.Invoke();
        if (_connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToEveryone", RoomMessage.ForLobby(new LobbyView([.. Seats], BotDifficulty)).ToJson());
    }

    // ---------- joining ----------

    /// <summary>Joins a room by its code. Returns an error to show, or null.</summary>
    public async Task<string?> JoinAsync(string code)
    {
        await LeaveAsync();
        try
        {
            var connection = await ConnectAsync();
            _myHello = new Hello(profile.Name ?? "Player", profile.Look.Encode(), Guid.NewGuid().ToString("N"));
            var error = await connection.InvokeAsync<string?>("JoinRoom", code, AppVersion,
                JsonSerializer.Serialize(_myHello, RoomJson.Default.Hello));
            if (error is not null) { await DropAsync(); return error; }

            Me = Role.Guest;
            Code = code.Trim().ToUpperInvariant();
            ClosedReason = null;
            Status = "Waiting for the host…";
            Seats = [];
            Changed?.Invoke();
            return null;
        }
        catch (Exception e)
        {
            await DropAsync();
            return CantReach(e);
        }
    }

    private void OnFromHost(string json)
    {
        if (Me != Role.Guest || RoomMessage.FromJson(json) is not { } message) return;
        if (message is { Type: RoomMessage.LobbyType, Lobby: { } lobby })
        {
            Seats = lobby.Seats;
            BotDifficulty = lobby.Difficulty;
            Status = null;
            Changed?.Invoke();
        }
    }

    // ---------- leaving and connection trouble ----------

    /// <summary>Leaves the room. A host leaving closes it for everyone.</summary>
    public async Task LeaveAsync()
    {
        if (_connection is { State: HubConnectionState.Connected } c)
        {
            try { await c.InvokeAsync("LeaveRoom"); } catch { /* we're going anyway */ }
        }
        await DropAsync();
    }

    private void Closed(string reason)
    {
        ClosedReason = reason;
        Status = null;
        Changed?.Invoke();
        _ = DropAsync(keepState: true);
    }

    private async Task<HubConnection> ConnectAsync()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(relay.Url)
            // The relay's replies are read with JSON code built at compile time, as release builds are trimmed.
            .AddJsonProtocol(o => o.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, RoomJson.Default))
            // Phones lose signal: keep trying for about a minute, which matches how long a room waits for its host.
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(20)])
            .Build();

        // Relay events arrive on background threads; handling them all on the main thread keeps the player list safe.
        connection.On<string, string>("PlayerJoined", (p, hello) => OnMain(() => OnPlayerJoined(p, hello)));
        connection.On<string>("PlayerLeft", p => OnMain(() => OnPlayerLeft(p)));
        connection.On<string>("FromHost", json => OnMain(() => OnFromHost(json)));
        connection.On("HostAway", () => OnMain(() => SetStatus("The host lost their connection. Waiting for them…")));
        connection.On("HostBack", () => OnMain(() => SetStatus(null)));
        connection.On<string>("RoomClosed", reason => OnMain(() => Closed(reason)));

        connection.Reconnecting += _ => { SetStatus("Reconnecting…"); return Task.CompletedTask; };
        connection.Reconnected += async _ => await RejoinAsync();
        connection.Closed += _ =>
        {
            if (InRoom) Closed("Lost the connection to the room.");
            return Task.CompletedTask;
        };

        await connection.StartAsync();
        _connection = connection;
        return connection;
    }

    /// <summary>After a dropped connection: the host takes its room back; a guest asks to join again with its token.</summary>
    private async Task RejoinAsync()
    {
        if (_connection is not { } c || Code is null) return;
        try
        {
            var error = Me switch
            {
                Role.Host => await c.InvokeAsync<string?>("ResumeHost", Code, _hostKey),
                Role.Guest => await c.InvokeAsync<string?>("JoinRoom", Code, AppVersion,
                    JsonSerializer.Serialize(_myHello!, RoomJson.Default.Hello)),
                _ => null,
            };
            if (error is not null) { Closed(error); return; }
            SetStatus(Me == Role.Guest ? "Waiting for the host…" : null);
            if (Me == Role.Host) PublishLobby();
        }
        catch (Exception e)
        {
            Closed(CantReach(e));
        }
    }

    private static Task OnMain(Action action) => MainThread.InvokeOnMainThreadAsync(action);

    private void SetStatus(string? status)
    {
        Status = status;
        Changed?.Invoke();
    }

    private async Task DropAsync(bool keepState = false)
    {
        var connection = _connection;
        _connection = null;
        if (!keepState)
        {
            Me = Role.None;
            Code = null;
            _hostKey = null;
            _myHello = null;
            _guests.Clear();
            _bots.Clear();
            Seats = [];
            Status = null;
            ClosedReason = null;
        }
        if (connection is not null)
        {
            try { await connection.DisposeAsync(); } catch { /* already gone */ }
        }
        Changed?.Invoke();
    }

    private static string CantReach(Exception e)
    {
        Console.WriteLine($"OhSheet: relay error: {e}");
        return "Couldn't reach the game server. Check your connection and try again.";
    }

    /// <summary>The relay's reply to CreateRoom.</summary>
    public sealed record CreateResult(string? Code, string? HostKey, string? Error);
}
