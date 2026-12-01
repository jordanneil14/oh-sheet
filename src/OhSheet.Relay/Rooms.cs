using System.Security.Cryptography;

namespace OhSheet.Relay;

/// <summary>
/// The relay's only state: which connections are in which room, held in memory. No names, avatars or games are kept
/// here; they pass through as opaque messages between the host's phone and the other phones (see docs/spec.md,
/// "Multiplayer and backend"). A restart loses the rooms, and phones reconnect and set them up again.
/// </summary>
public sealed class Rooms(TimeProvider clock)
{
    /// <summary>
    /// How long a room waits for a host who lost their connection before handing it to the backup host (or closing it,
    /// with no guests left).
    /// </summary>
    public static readonly TimeSpan HostGrace = TimeSpan.FromSeconds(60);

    // No vowels, so a code can never spell a word; no letters that look like numbers.
    private const string CodeLetters = "BCDFGHJKLMNPQRSTVWXZ";
    private const int CodeLength = 4;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Room> _rooms = [];
    private readonly Dictionary<string, Room> _byConnection = [];

    public sealed class Room(string code, string hostKey, string hostConnection)
    {
        public string Code { get; } = code;
        /// <summary>A secret only the host's phone holds, so it can reclaim the room after reconnecting.</summary>
        public string HostKey { get; set; } = hostKey;
        public string? HostConnection { get; set; } = hostConnection;
        public DateTimeOffset? HostLostAt { get; set; }
        /// <summary>Guests in the order they joined.</summary>
        public List<string> Guests { get; } = [];
        /// <summary>The guest the host chose to take over if they go: the one holding a copy of the game.</summary>
        public string? Backup { get; set; }
        public bool HostAway => HostConnection is null;
    }

    public int Count { get { lock (_lock) return _rooms.Count; } }

    /// <summary>Opens a room with <paramref name="hostConnection"/> as its host. Leaves any room it was in first.</summary>
    public Room Create(string hostConnection)
    {
        lock (_lock)
        {
            LeaveLocked(hostConnection);
            string code;
            do code = NewCode(); while (_rooms.ContainsKey(code));
            var room = new Room(code, NewKey(), hostConnection);
            _rooms[code] = room;
            _byConnection[hostConnection] = room;
            return room;
        }
    }

    /// <summary>The host's phone takes its room back on a new connection. Returns null if the code or key is wrong.</summary>
    public Room? ResumeHost(string code, string hostKey, string connection)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(Normalise(code), out var room) || !FixedTimeEquals(room.HostKey, hostKey)) return null;
            if (room.HostConnection is { } old) _byConnection.Remove(old);
            LeaveLocked(connection);
            room.HostConnection = connection;
            room.HostLostAt = null;
            _byConnection[connection] = room;
            return room;
        }
    }

    public enum JoinOutcome { Joined, NoSuchRoom, HostAway }

    /// <summary>Adds <paramref name="connection"/> to the room as a guest. Leaves any room it was in first.</summary>
    public (JoinOutcome Outcome, Room? Room) Join(string code, string connection)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(Normalise(code), out var room)) return (JoinOutcome.NoSuchRoom, null);
            if (room.HostAway) return (JoinOutcome.HostAway, room);
            if (_byConnection.TryGetValue(connection, out var current) && current == room) return (JoinOutcome.Joined, room);
            LeaveLocked(connection);
            room.Guests.Add(connection);
            _byConnection[connection] = room;
            return (JoinOutcome.Joined, room);
        }
    }

    public Room? RoomOf(string connection)
    {
        lock (_lock) return _byConnection.GetValueOrDefault(connection);
    }

    /// <summary>The guests of a room, or nobody if it has gone. A copy, safe to use outside the lock.</summary>
    public string[] GuestsOf(Room room)
    {
        lock (_lock) return [.. room.Guests];
    }

    public bool IsGuestIn(Room room, string connection)
    {
        lock (_lock) return room.Guests.Contains(connection);
    }

    public enum LeaveKind { NotInARoom, Guest, Host }

    /// <summary>
    /// <paramref name="connection"/> leaves or drops. A guest is simply removed. A host leaves the room waiting: it
    /// is handed over if they don't come back within <see cref="HostGrace"/> (see <see cref="HandOverIfHostStillAway"/>).
    /// </summary>
    public (LeaveKind Kind, Room? Room) Leave(string connection)
    {
        lock (_lock) return LeaveLocked(connection);
    }

    /// <summary>Whether a room with this code is open.</summary>
    public bool IsOpen(string code)
    {
        lock (_lock) return _rooms.ContainsKey(Normalise(code));
    }

    /// <summary>The host names the guest who takes over if they go. Ignored unless that guest is in the room.</summary>
    public void SetBackup(Room room, string guest)
    {
        lock (_lock)
            if (room.Guests.Contains(guest)) room.Backup = guest;
    }

    /// <summary>What became of a room whose host went: handed to <see cref="NewHost"/>, or closed with nobody left.</summary>
    public sealed record HandOver(string? NewHost, string? HostKey, string[] Guests);

    /// <summary>
    /// The host has gone for good: the backup host (or, failing that, the guest who joined first) becomes the host with
    /// a new key, so the old host's phone can't take the room back. With no guests, the room closes.
    /// </summary>
    public HandOver HandOverRoom(Room room)
    {
        lock (_lock)
        {
            if (room.HostConnection is { } old)
            {
                _byConnection.Remove(old);
                room.HostConnection = null;
            }
            if (room.Guests.Count == 0)
            {
                _rooms.Remove(room.Code);
                return new HandOver(null, null, []);
            }
            var next = room.Backup is { } backup && room.Guests.Contains(backup) ? backup : room.Guests[0];
            room.Guests.Remove(next);
            room.Backup = null;
            room.HostConnection = next;
            room.HostLostAt = null;
            room.HostKey = NewKey();
            return new HandOver(next, room.HostKey, [.. room.Guests]);
        }
    }

    /// <summary>
    /// Hands the room over if its host is still away after the grace period; null if they came back (or it's gone).
    /// </summary>
    public HandOver? HandOverIfHostStillAway(Room room)
    {
        lock (_lock)
        {
            if (!room.HostAway || room.HostLostAt is not { } lost || clock.GetUtcNow() - lost < HostGrace) return null;
            if (!_rooms.ContainsKey(room.Code)) return null;
            return HandOverRoom(room);
        }
    }

    private (LeaveKind, Room?) LeaveLocked(string connection)
    {
        if (!_byConnection.Remove(connection, out var room)) return (LeaveKind.NotInARoom, null);
        if (room.HostConnection == connection)
        {
            room.HostConnection = null;
            room.HostLostAt = clock.GetUtcNow();
            return (LeaveKind.Host, room);
        }
        room.Guests.Remove(connection);
        if (room.Backup == connection) room.Backup = null;
        return (LeaveKind.Guest, room);
    }

    private static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    private static string NewCode() =>
        string.Create(CodeLength, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = CodeLetters[RandomNumberGenerator.GetInt32(CodeLetters.Length)];
        });

    public static string Normalise(string code) => code.Trim().ToUpperInvariant();

    private static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a), System.Text.Encoding.UTF8.GetBytes(b));
}
