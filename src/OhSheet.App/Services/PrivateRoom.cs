using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using OhSheet.Engine;
using OhSheet.Engine.Bots;
using OhSheet.Rooms;

namespace OhSheet.App.Services;

/// <summary>
/// A private room, from this phone's side: either hosting it or a guest in it. The relay only joins phones by room
/// code and passes messages. The host's phone keeps the list of players, sends the lobby to everyone, and runs each
/// game (<see cref="RoomGame"/>), sending every player only their own view. A guest's phone only sends its moves and
/// shows what the host sends back (<see cref="Table"/>).
/// </summary>
/// <remarks>
/// The guest who has been in the room longest is the backup host: the host sends their phone everything needed to
/// carry on (<see cref="HostBackup"/>) after every change. If the host leaves, or is away for a minute, the relay
/// makes the backup the host; the other guests say hello to them again, and a bot plays the old host's cards until
/// the old host comes back as an ordinary player.
/// </remarks>
public sealed class PrivateRoom
{
    public const int MaxPlayers = 5;
    private const string DifficultyKey = "room.difficulty";
    // From the relay (RelayHub): the room was handed to another phone while this one was away.
    private const string NotHost = "Someone else is hosting this room now.";
    private const string HostIsAway = "The host has lost their connection. Try again in a minute.";

    public enum Role { None, Host, Guest }

    private readonly Profile profile;
    private readonly RelayAddress relay;
    private readonly SoloGame solo;
    private readonly Unlock unlock;
    private HubConnection? _connection;
    private string? _hostKey;
    // Who this phone is in the room, host or guest: its token is how the host finds its seat after a reconnect.
    private Hello? _myHello;
    // Host only: the guests by their current connection, in the order they joined (the first is the backup host).
    private readonly List<(string Connection, Hello Hello)> _guests = [];
    // Host only: the bots the host added. They sit after the real players and run on the host's phone.
    private readonly List<Seat> _bots = [];
    // Host only: the game being played, and the guest who is sent the backup.
    private RoomGame? _game;
    private string? _backupConnection;
    // Host only: more than 5 messages a second from one guest are ignored; the last game reported as finished.
    private readonly FloodGate _flood = new();
    private EmoteGate _emoteGate = new();
    private int _reportedGame;
    // Guest only: the backup, if this phone is the backup host, and whether to say who the new host is.
    private HostBackup? _backup;
    private bool _announceHost;
    private CancellationTokenSource? _statusTimer;

    public PrivateRoom(Profile profile, RelayAddress relay, SoloGame solo, Unlock unlock)
    {
        this.profile = profile;
        this.relay = relay;
        this.solo = solo;
        this.unlock = unlock;
        Table = new RoomTable(SendMove, dealt: unlock.RecordGameDealt, emote: SendEmote);
    }

    /// <summary>The game in this room as this phone shows it; empty until the host deals.</summary>
    public RoomTable Table { get; }

    public Role Me { get; private set; }
    public string? Code { get; private set; }
    public IReadOnlyList<LobbySeat> Seats { get; private set; } = [];
    /// <summary>How hard the room's bots play: chosen by the host, shown to guests.</summary>
    public Difficulty BotDifficulty { get; private set; } = Difficulty.Easy;
    /// <summary>Whether a game is being played in the room (someone joining now is dealt in at the next one).</summary>
    public bool Playing { get; private set; }
    public bool CanAddBot => Me == Role.Host && Seats.Count < MaxPlayers;
    /// <summary>A line for the lobby and table when something is up ("Reconnecting…"); null when all is well.</summary>
    public string? Status { get; private set; }
    /// <summary>Set when the room has ended for this phone (closed, timed out, or full).</summary>
    public string? ClosedReason { get; private set; }
    /// <summary>This phone played its last free online game and left the room when it ended; the table offers the unlock.</summary>
    public bool OutOfFreeGames { get; private set; }

    public event Action? Changed;

    public bool InRoom => Me != Role.None && ClosedReason is null;

    private static int AppVersion => RoomProtocol.Version;

    /// <summary>This phone's name as others see it: a profile saved before the name filter can't slip a rude one through.</summary>
    private string MyName => Profile.CheckName(profile.Name) is null ? profile.Name!.Trim() : NameFilter.Replacement;

    private Hello NewHello() => new(MyName, profile.Look.Encode(), Guid.NewGuid().ToString("N"));

    // ---------- hosting ----------

    /// <summary>Opens a room and becomes its host. Returns an error to show, or null.</summary>
    public async Task<string?> HostAsync()
    {
        await LeaveAsync();
        try
        {
            var connection = await ConnectAsync();
            var result = await connection.InvokeAsync<RoomOpened>("CreateRoom", AppVersion);
            if (result.Error is not null) { await DropAsync(); return result.Error; }

            Me = Role.Host;
            Code = result.Code;
            _hostKey = result.HostKey;
            _myHello = NewHello();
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
        Hello? hello;
        try { hello = JsonSerializer.Deserialize(helloJson, RoomJson.Default.Hello); }
        catch (JsonException) { hello = null; }
        if (hello is not null) Welcome(connection, hello);
    }

    /// <summary>
    /// A guest arrives: joining, rejoining after a dropped connection, or saying hello to this phone as the new host.
    /// Anyone with a seat in the game being played gets it back.
    /// </summary>
    private void Welcome(string connection, Hello hello)
    {
        if (Me != Role.Host || string.IsNullOrWhiteSpace(hello.Token) || hello.Token == _myHello?.Token) return;
        // Checked here too, so an old or modified app can't show a rude name (or an email or phone number) to others.
        if (Profile.CheckName(hello.Name) is not null) hello = hello with { Name = NameFilter.Replacement };
        var seat = _game?.SeatOf(hello.Token) ?? -1;

        var existing = _guests.FindIndex(g => g.Hello.Token == hello.Token);
        if (existing >= 0) _guests[existing] = (connection, hello);   // same seat, new connection
        else if (_guests.Count + 1 >= MaxPlayers)
        {
            _ = _connection?.InvokeAsync("Remove", connection, "That room is full (5 players).");
            return;
        }
        else
        {
            // A real player always gets a seat over a bot: with the table full, the last bot added makes way.
            if (1 + _guests.Count + _bots.Count >= MaxPlayers && _bots.Count > 0) _bots.RemoveAt(_bots.Count - 1);
            _guests.Add((connection, hello));
        }

        if (seat >= 0) _game!.Reconnected(seat);   // their cards back, and the table as it is now
        ChooseBackup();
        PublishLobby();
    }

    private void OnPlayerLeft(string connection, bool onPurpose)
    {
        if (Me != Role.Host) return;
        var index = _guests.FindIndex(g => g.Connection == connection);
        if (index < 0) return;
        var token = _guests[index].Hello.Token;
        _guests.RemoveAt(index);
        _flood.Forget(connection);
        // Leaving hands their cards to a bot; losing the connection gives them a minute to come back first.
        if (_game?.SeatOf(token) is >= 0 and var seat)
        {
            if (onPurpose) _game.Leave(seat);
            else _game.Disconnected(seat);
        }
        ChooseBackup();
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

    // ---------- the game (host) ----------

    /// <summary>The host can deal once at least two are seated, bots included, and no game is being played.</summary>
    public bool CanDeal => Me == Role.Host && Seats.Count >= Rules.MinPlayers && !(_game is { IsOver: false });

    /// <summary>Deals a game to everyone in the lobby, in lobby order. In a rematch the loser deals, if still here.</summary>
    public void Deal()
    {
        if (!CanDeal || _myHello is null) return;
        var tokens = new List<string?> { _myHello.Token };
        tokens.AddRange(_guests.Select(g => (string?)g.Hello.Token));
        tokens.AddRange(_bots.Select(_ => (string?)null));

        var rng = new CryptoRandom();   // an online deal can't be predicted from earlier ones
        var lastLoser = _game?.State.Loser is { } loser ? _game.Tokens[loser] : null;
        var dealer = lastLoser is not null && tokens.IndexOf(lastLoser) is >= 0 and var seat ? seat : rng.Next(tokens.Count);

        _game?.Stop();
        _game = new RoomGame([.. Seats], tokens, BotDifficulty, dealer, (_game?.Number ?? Table.Number) + 1,
            SendUpdate, changed: () => OnMain(SendBackup), rng: rng);
        _game.Start();
    }

    /// <summary>
    /// Where the host's game sends each player's update: the host's own straight to its table, a guest's through the
    /// relay to their current connection. May be called from a background thread while a bot plays.
    /// </summary>
    private void SendUpdate(int seat, GameUpdate update) => OnMain(() =>
    {
        // On the main thread, like every change to the guest list. Updates may get there out of order (a bot's from
        // a background thread, a player's straight away); each phone drops any that a newer one has overtaken.
        var game = _game;
        if (game is null || seat >= game.Tokens.Count) return;
        var token = game.Tokens[seat];
        if (token == _myHello?.Token)
        {
            Table.Apply(update);
            if (Playing != Table.InProgress) PublishLobby();   // the lobby says whether a game is on
            ReportFinished();
            CheckFreeGames();
            return;
        }
        var connection = _guests.FirstOrDefault(g => g.Hello.Token == token).Connection;
        if (connection is not null && _connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToPlayer", connection, RoomMessage.ForGame(update).ToJson());
    });

    /// <summary>Tells the relay a game has finished, once per game, for its daily total. Nothing else is sent.</summary>
    private void ReportFinished()
    {
        if (Table.View is not { Phase: Phase.Over } || Table.Number == _reportedGame) return;
        _reportedGame = Table.Number;
        if (_connection is { State: HubConnectionState.Connected } c) _ = c.InvokeAsync("GameFinished");
    }

    /// <summary>A guest's message reaching the host: a move, an emote, or a hello to this phone as the new host.</summary>
    private void OnFromPlayer(string connection, string json)
    {
        if (Me != Role.Host || !_flood.Allow(connection) || RoomMessage.FromJson(json) is not { } message) return;
        if (message is { Type: RoomMessage.HelloType, Hello: { } hello })
        {
            Welcome(connection, hello);
            return;
        }
        var token = _guests.FirstOrDefault(g => g.Connection == connection).Hello?.Token;
        if (message is { Type: RoomMessage.EmoteType, Emote: { } emoteId })
        {
            if (_game?.SeatOf(token) is >= 0 and var from) HostEmote(from, emoteId);
            return;
        }
        if (message is not { Type: RoomMessage.MoveType, Move: { } move }) return;
        if (_game?.SeatOf(token) is not (>= 0 and var seat)) return;
        if (_game.Apply(seat, move) is { } error && _connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToPlayer", connection, RoomMessage.Refused(error).ToJson());
    }

    /// <summary>This phone's move: the host makes it in its own game; a guest sends it to the host.</summary>
    private string? SendMove(Move move)
    {
        if (Me == Role.Host)
            return _game?.SeatOf(_myHello?.Token) is >= 0 and var seat ? _game.Apply(seat, move) : "You're not in this game.";
        if (_connection is not { State: HubConnectionState.Connected } c) return "Reconnecting… try again in a moment.";
        _ = c.InvokeAsync("ToHost", RoomMessage.ForMove(move).ToJson());
        return null;
    }

    /// <summary>This phone's emote: the host shows and passes on its own; a guest sends it to the host.</summary>
    private void SendEmote(string id)
    {
        if (Me == Role.Host)
        {
            if (_game?.SeatOf(_myHello?.Token) is >= 0 and var seat) HostEmote(seat, id);
        }
        else if (_connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToHost", RoomMessage.ForEmote(id).ToJson());
    }

    /// <summary>
    /// An emote from a seat at the table: only one from the list, and not too often (<see cref="EmoteGate"/>). It shows
    /// here and goes to everyone, the sender included, over the sender's seat.
    /// </summary>
    private void HostEmote(int seat, string id)
    {
        if (_emoteGate.Allow(seat, id) is not { } emote) return;
        Table.ShowEmote(seat, emote);
        if (_connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToEveryone", RoomMessage.ForEmote(emote.Id, seat).ToJson());
    }

    /// <summary>The host's lobby: the host first, then guests in the order they joined, then bots. Sent to every guest.</summary>
    private void PublishLobby()
    {
        if (Me != Role.Host) return;
        Playing = Table.InProgress;
        Seats =
        [
            new LobbySeat(MyName, profile.Look.Encode(), IsHost: true),
            .. _guests.Select(g => new LobbySeat(g.Hello.Name, g.Hello.Look, IsHost: false)),
            .. _bots.Select(b => new LobbySeat(b.Name, b.Look.Encode(), IsHost: false, IsBot: true)),
        ];
        Changed?.Invoke();
        if (_connection is { State: HubConnectionState.Connected } c)
            _ = c.InvokeAsync("ToEveryone", RoomMessage.ForLobby(new LobbyView([.. Seats], BotDifficulty, Playing)).ToJson());
        SendBackup();
    }

    // ---------- the backup host ----------

    /// <summary>The guest who has been here longest holds the backup; the relay is told, so it knows who takes over.</summary>
    private void ChooseBackup()
    {
        var next = _guests.Count > 0 ? _guests[0].Connection : null;
        if (next == _backupConnection) return;
        _backupConnection = next;
        if (next is not null && _connection is { State: HubConnectionState.Connected } c) _ = c.InvokeAsync("SetBackup", next);
    }

    /// <summary>Sends the backup host everything needed to carry on: the lobby's bots, and the game if one is on.</summary>
    private void SendBackup()
    {
        if (Me != Role.Host || _backupConnection is null || _myHello is null) return;
        if (_connection is not { State: HubConnectionState.Connected } c) return;
        var backup = new HostBackup(_myHello.Token,
            [.. _bots.Select(b => new LobbySeat(b.Name, b.Look.Encode(), IsHost: false, IsBot: true))],
            BotDifficulty,
            _game is { IsOver: false } game ? game.Backup() : null);
        _ = c.InvokeAsync("ToPlayer", _backupConnection, RoomMessage.ForBackup(backup).ToJson());
    }

    /// <summary>
    /// The relay made this phone the host: the old host left or didn't come back. It carries on from the backup, with a
    /// bot in the old host's seat. The other guests say hello again, which gives them their seats back.
    /// </summary>
    private void OnBecomeHost(string hostKey)
    {
        if (Me != Role.Guest || _myHello is null) return;
        var backup = _backup;
        Me = Role.Host;
        _hostKey = hostKey;
        _backup = null;
        _guests.Clear();
        _bots.Clear();
        if (backup is not null)
        {
            BotDifficulty = backup.Difficulty;
            _bots.AddRange(backup.Bots.Select(b => new Seat(b.Name, AvatarLook.Decode(b.Look), true)));
            if (backup.Game is { } g && g.State.Phase != Phase.Over)
            {
                _game = RoomGame.Resume(g, BotDifficulty, [backup.HostToken], SendUpdate, changed: () => OnMain(SendBackup));
                _game.Start();
            }
        }
        ShowStatus("You're the host now. Keep Oh Sheet! open: the game runs on your phone.");
        PublishLobby();
    }

    /// <summary>Someone else hosts the room now: say hello to them, which keeps this phone's seat.</summary>
    private void OnHostChanged()
    {
        if (Me != Role.Guest || _myHello is null || _connection is not { State: HubConnectionState.Connected } c) return;
        _announceHost = true;
        SetStatus("The host has gone. Someone else is taking over…");
        _ = c.InvokeAsync("ToHost", RoomMessage.ForHello(_myHello).ToJson());
    }

    // ---------- joining ----------

    /// <summary>Joins a room by its code. Returns an error to show, or null.</summary>
    public async Task<string?> JoinAsync(string code)
    {
        await LeaveAsync();
        try
        {
            var connection = await ConnectAsync();
            _myHello = NewHello();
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
        switch (message)
        {
            case { Type: RoomMessage.LobbyType, Lobby: { } lobby }:
                Seats = lobby.Seats;
                BotDifficulty = lobby.Difficulty;
                Playing = lobby.Playing;
                if (_announceHost && lobby.Seats.FirstOrDefault(s => s.IsHost) is { } host)
                {
                    _announceHost = false;
                    ShowStatus($"{host.Name} is now the host");
                }
                else if (!_announceHost && _statusTimer is null) Status = null;
                Changed?.Invoke();
                break;
            case { Type: RoomMessage.GameType, Game: { } update }:
                Table.Apply(update);
                CheckFreeGames();
                Changed?.Invoke();
                break;
            case { Type: RoomMessage.RefusedType, Error: { } error }:
                Table.Refused(error);
                break;
            case { Type: RoomMessage.EmoteType, Emote: { } emoteId, Seat: { } seat }:
                if (Emotes.Find(emoteId) is { } shown) Table.ShowEmote(seat, shown);
                break;
            case { Type: RoomMessage.BackupType, Backup: { } backup }:
                _backup = backup;   // kept in memory only, never shown
                break;
        }
    }

    // ---------- leaving and connection trouble ----------

    /// <summary>
    /// Once this phone's last free online game ends, it leaves the room: nobody plays online without free games left
    /// or the unlock. The table stays on screen, with the results and an Unlock button.
    /// </summary>
    private void CheckFreeGames()
    {
        if (Table.View is not { Phase: Phase.Over } || unlock.CanPlayOnline || OutOfFreeGames || !InRoom) return;
        OutOfFreeGames = true;
        _ = LeaveKeepingTableAsync("That was your last free online game.");
    }

    private async Task LeaveKeepingTableAsync(string reason)
    {
        if (_connection is { State: HubConnectionState.Connected } c)
        {
            if (Me == Role.Host) SendBackup();
            try { await c.InvokeAsync("LeaveRoom"); } catch { /* we're going anyway */ }
        }
        Closed(reason);
    }

    /// <summary>
    /// Leaves the room. A guest's cards go to a bot. When the host leaves, the backup host takes over and a bot plays
    /// the host's cards; with nobody else here the room closes.
    /// </summary>
    public async Task LeaveAsync()
    {
        if (_connection is { State: HubConnectionState.Connected } c)
        {
            // The backup must be up to date before the room is handed over.
            if (Me == Role.Host) SendBackup();
            try { await c.InvokeAsync("LeaveRoom"); } catch { /* we're going anyway */ }
        }
        await DropAsync();
    }

    private void Closed(string reason)
    {
        _game?.Stop();
        ClosedReason = reason;
        Status = null;
        Changed?.Invoke();
        _ = DropAsync(keepState: true);
    }

    private async Task<HubConnection> ConnectAsync()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(relay.Url)
            // Calls to the relay use JSON code built at compile time, as release builds are trimmed (see RelayJson).
            .AddJsonProtocol(o => RelayJson.Use(o.PayloadSerializerOptions))
            // Phones lose signal: keep trying for about a minute, which matches how long a room waits for its host.
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(20)])
            .Build();

        // Relay events arrive on background threads; handling them all on the main thread keeps the player list safe.
        connection.On<string, string>("PlayerJoined", (p, hello) => OnMain(() => OnPlayerJoined(p, hello)));
        connection.On<string, bool>("PlayerLeft", (p, onPurpose) => OnMain(() => OnPlayerLeft(p, onPurpose)));
        connection.On<string, string>("FromPlayer", (p, json) => OnMain(() => OnFromPlayer(p, json)));
        connection.On<string>("FromHost", json => OnMain(() => OnFromHost(json)));
        connection.On("HostAway", () => OnMain(() => SetStatus("The host lost their connection. Waiting for them…")));
        connection.On("HostBack", () => OnMain(() => SetStatus(null)));
        connection.On<string>("BecomeHost", key => OnMain(() => OnBecomeHost(key)));
        connection.On("HostChanged", () => OnMain(OnHostChanged));
        connection.On<string>("RoomClosed", reason => OnMain(() => Closed(reason)));

        connection.Reconnecting += _ => OnMain(() => SetStatus("Reconnecting…"));
        connection.Reconnected += id => OnMain(() => { _ = RejoinAsync(); });
        connection.Closed += _ => OnMain(() =>
        {
            if (InRoom) Closed("Lost the connection to the room.");
        });

        await connection.StartAsync();
        _connection = connection;
        return connection;
    }

    /// <summary>
    /// After a dropped connection: the host takes its room back, or, if the room was handed over meanwhile, joins it as
    /// an ordinary player and gets its seat back. A guest joins again with its token, waiting while the host is away.
    /// </summary>
    private async Task RejoinAsync()
    {
        if (_connection is not { } c || Code is null || _myHello is null) return;
        try
        {
            if (Me == Role.Host)
            {
                var error = await c.InvokeAsync<string?>("ResumeHost", Code, _hostKey);
                if (error == NotHost)
                {
                    // Someone else hosts the room now: this phone's game stops, and it rejoins as a guest.
                    _game?.Stop();
                    _game = null;
                    _guests.Clear();
                    _bots.Clear();
                    Me = Role.Guest;
                    _announceHost = true;
                }
                else if (error is not null) { Closed(error); return; }
                else
                {
                    SetStatus(null);
                    PublishLobby();
                    _game?.ResendAll();   // guests may have missed moves while the host was away
                    return;
                }
            }

            // A guest: the room may be waiting for its host, which can take up to a minute to sort out.
            for (var tries = 0; ; tries++)
            {
                var error = await c.InvokeAsync<string?>("JoinRoom", Code, AppVersion,
                    JsonSerializer.Serialize(_myHello, RoomJson.Default.Hello));
                if (error is null) break;
                if (error != HostIsAway || tries >= 8) { Closed(error); return; }
                SetStatus("The host lost their connection. Waiting for them…");
                await Task.Delay(TimeSpan.FromSeconds(10));
            }
            SetStatus(_announceHost ? "Someone else hosts the room now" : null);
        }
        catch (Exception e)
        {
            Closed(CantReach(e));
        }
    }

    private static Task OnMain(Action action) => MainThread.InvokeOnMainThreadAsync(action);

    private void SetStatus(string? status)
    {
        _statusTimer?.Cancel();
        _statusTimer = null;
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>A status line that clears itself after a few seconds ("Sam is now the host").</summary>
    private async void ShowStatus(string status)
    {
        SetStatus(status);
        var cts = _statusTimer = new CancellationTokenSource();
        try { await Task.Delay(TimeSpan.FromSeconds(5), cts.Token); } catch (TaskCanceledException) { return; }
        if (_statusTimer != cts) return;
        _statusTimer = null;
        Status = null;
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
            _game?.Stop();
            _game = null;
            _backupConnection = null;
            _backup = null;
            _announceHost = false;
            Table.Clear();
            Seats = [];
            Playing = false;
            Status = null;
            ClosedReason = null;
            OutOfFreeGames = false;
            _reportedGame = 0;
            _emoteGate = new EmoteGate();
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
}
