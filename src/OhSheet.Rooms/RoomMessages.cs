using System.Text.Json;
using System.Text.Json.Serialization;
using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.Rooms;

/// <summary>
/// What a guest's phone sends the host when it joins: its name and avatar, and a token it keeps for the whole visit
/// so the host recognises it when it rejoins after losing its connection.
/// </summary>
public sealed record Hello(string Name, string Look, string Token);

/// <summary>
/// One seat in the lobby or at the table, as the host sends it. Bots are added by the host and run on their phone.
/// At the table, <see cref="Away"/> means the player has lost their connection and has a minute to come back, and
/// <see cref="StandIn"/> that a bot is playing their cards (they left, or didn't come back in time).
/// </summary>
public sealed record LobbySeat(string Name, string Look, bool IsHost, bool IsBot = false, bool Away = false, bool StandIn = false);

/// <summary>
/// The lobby as the host sees it, sent to every guest whenever it changes, with how hard the bots play and whether a
/// game is being played (someone joining then is dealt in at the next one).
/// </summary>
public sealed record LobbyView(List<LobbySeat> Seats, Difficulty Difficulty = Difficulty.Easy, bool Playing = false);

/// <summary>
/// Everything a new host needs to carry the room on: kept by the backup host's phone (the guest who has been in the
/// room longest), sent to it by the host after every change, and never shown. <see cref="HostToken"/> is the sending
/// host's own token, so the new host can hand that seat to a bot.
/// </summary>
public sealed record HostBackup(string HostToken, List<LobbySeat> Bots, Difficulty Difficulty, GameBackup? Game);

/// <summary>
/// A game in progress, hidden cards and all, with who sits in each seat: a player's token, or null for a bot.
/// </summary>
public sealed record GameBackup(int Number, int Step, GameState State, List<LobbySeat> Seats, List<string?> Tokens, List<int> StandIns);

/// <summary>
/// The game as one player may see it, sent by the host to that player after every change. <see cref="Events"/> is
/// what just happened (empty when nothing did, such as a bot starting to think, or a resend after a reconnect), and
/// <see cref="Actor"/> who did it. <see cref="Number"/> counts the games dealt in this room, so a phone can tell a
/// new deal from the next move of the old one. <see cref="Step"/> counts the updates within a game, so one that
/// arrives late, overtaken by a newer one, is ignored.
/// </summary>
public sealed record GameUpdate(
    int Number,
    int Step,
    PlayerView View,
    List<GameEvent> Events,
    int? Actor,
    int? Thinking,
    List<LobbySeat> Seats,
    double? SecondsLeft = null);   // on the turn timer (or the face-up timer), as the host sent it

/// <summary>
/// Messages between phones in a room. The relay passes them through as strings and never reads them; the host's phone
/// is the only one that decides anything. Guests send their moves and emotes, and say hello again when a new host takes over.
/// </summary>
public sealed record RoomMessage(
    string Type,
    LobbyView? Lobby = null,
    GameUpdate? Game = null,
    Move? Move = null,
    string? Error = null,
    Hello? Hello = null,
    HostBackup? Backup = null,
    string? Emote = null,
    int? Seat = null)
{
    /// <summary>Host to everyone: the lobby.</summary>
    public const string LobbyType = "lobby";
    /// <summary>Host to one player: their view of the game.</summary>
    public const string GameType = "game";
    /// <summary>Guest to host: a move to make.</summary>
    public const string MoveType = "move";
    /// <summary>Host to one player: their move was refused, and why.</summary>
    public const string RefusedType = "refused";
    /// <summary>Guest to a new host: who they are, as they said when they joined.</summary>
    public const string HelloType = "hello";
    /// <summary>Host to the backup host: everything needed to take over.</summary>
    public const string BackupType = "backup";
    /// <summary>Guest to host: an emote to send (<see cref="Emote"/> only). Host to everyone: show it over <see cref="Seat"/>.</summary>
    public const string EmoteType = "emote";

    public static RoomMessage ForLobby(LobbyView lobby) => new(LobbyType, Lobby: lobby);
    public static RoomMessage ForGame(GameUpdate update) => new(GameType, Game: update);
    public static RoomMessage ForMove(Move move) => new(MoveType, Move: move);
    public static RoomMessage Refused(string error) => new(RefusedType, Error: error);
    public static RoomMessage ForHello(Hello hello) => new(HelloType, Hello: hello);
    public static RoomMessage ForBackup(HostBackup backup) => new(BackupType, Backup: backup);
    public static RoomMessage ForEmote(string id, int? seat = null) => new(EmoteType, Emote: id, Seat: seat);

    public string ToJson() => JsonSerializer.Serialize(this, RoomJson.Default.RoomMessage);

    public static RoomMessage? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize(json, RoomJson.Default.RoomMessage); }
        catch (JsonException) { return null; }   // a garbled or newer message is ignored, not fatal
        catch (NotSupportedException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
}

/// <summary>
/// Built at compile time: the app's release builds are trimmed and have no reflection-based JSON. Web defaults
/// (camelCase, case-insensitive) match how the relay writes its replies.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RoomMessage))]
[JsonSerializable(typeof(Hello))]
public partial class RoomJson : JsonSerializerContext;

/// <summary>
/// The version of what phones and the relay say to each other. It goes up whenever a message changes in a way older
/// apps can't follow; the relay turns away apps below its minimum ("Relay:MinAppVersion"), and they're asked to update.
/// </summary>
public static class RoomProtocol
{
    /// <summary>2: hand-over to a backup host, stand-in bots and turn timers (private rooms step 4).</summary>
    public const int Version = 2;
}

/// <summary>The relay's reply to CreateRoom: the room's code and the host's key, or why it couldn't open one.</summary>
public sealed record RoomOpened(string? Code, string? HostKey, string? Error);

/// <summary>
/// The JSON a phone needs for its calls to the relay: every argument and reply type (room codes, versions, flags).
/// Release builds of the app are trimmed and can only read and write the types listed here, so a missing one makes
/// a call fail on the phone before it's even sent ("Couldn't reach the game server").
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RoomOpened))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(object))]
public partial class RelayJson : JsonSerializerContext
{
    /// <summary>
    /// Makes a SignalR connection use only this list, with no fallback, exactly as a release build does: the app calls
    /// it, and so do the relay tests, so a call with an unlisted type fails in the tests too.
    /// </summary>
    public static void Use(JsonSerializerOptions options) => options.TypeInfoResolver = Default;
}
