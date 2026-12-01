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

/// <summary>One seat in the lobby or at the table, as the host sends it. Bots are added by the host and run on their phone.</summary>
public sealed record LobbySeat(string Name, string Look, bool IsHost, bool IsBot = false);

/// <summary>The lobby as the host sees it, sent to every guest whenever it changes, with how hard the bots play.</summary>
public sealed record LobbyView(List<LobbySeat> Seats, Difficulty Difficulty = Difficulty.Easy);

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
    List<LobbySeat> Seats);

/// <summary>
/// Messages between phones in a room. The relay passes them through as strings and never reads them; the host's phone
/// is the only one that decides anything. Guests only ever send their moves.
/// </summary>
public sealed record RoomMessage(
    string Type,
    LobbyView? Lobby = null,
    GameUpdate? Game = null,
    Move? Move = null,
    string? Error = null)
{
    /// <summary>Host to everyone: the lobby.</summary>
    public const string LobbyType = "lobby";
    /// <summary>Host to one player: their view of the game.</summary>
    public const string GameType = "game";
    /// <summary>Guest to host: a move to make.</summary>
    public const string MoveType = "move";
    /// <summary>Host to one player: their move was refused, and why.</summary>
    public const string RefusedType = "refused";

    public static RoomMessage ForLobby(LobbyView lobby) => new(LobbyType, Lobby: lobby);
    public static RoomMessage ForGame(GameUpdate update) => new(GameType, Game: update);
    public static RoomMessage ForMove(Move move) => new(MoveType, Move: move);
    public static RoomMessage Refused(string error) => new(RefusedType, Error: error);

    public string ToJson() => JsonSerializer.Serialize(this, RoomJson.Default.RoomMessage);

    public static RoomMessage? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize(json, RoomJson.Default.RoomMessage); }
        catch (JsonException) { return null; }   // a garbled or newer message is ignored, not fatal
        catch (NotSupportedException) { return null; }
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
