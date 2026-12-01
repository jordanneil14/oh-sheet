using System.Text.Json;
using System.Text.Json.Serialization;
using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.App.Services;

/// <summary>
/// What a guest's phone sends the host when it joins: its name and avatar, and a token it keeps for the whole visit
/// so the host recognises it when it rejoins after losing its connection.
/// </summary>
public sealed record Hello(string Name, string Look, string Token);

/// <summary>One seat in the lobby, as the host sends it to everyone. Bots are added by the host and run on their phone.</summary>
public sealed record LobbySeat(string Name, string Look, bool IsHost, bool IsBot = false);

/// <summary>The lobby as the host sees it, sent to every guest whenever it changes, with how hard the bots play.</summary>
public sealed record LobbyView(List<LobbySeat> Seats, Difficulty Difficulty = Difficulty.Easy);

/// <summary>
/// Messages between phones in a room. The relay passes them through as strings and never reads them; the host's phone
/// is the only one that decides anything.
/// </summary>
public sealed record RoomMessage(string Type, LobbyView? Lobby = null)
{
    public const string LobbyType = "lobby";

    public static RoomMessage ForLobby(LobbyView lobby) => new(LobbyType, lobby);

    public string ToJson() => JsonSerializer.Serialize(this, RoomJson.Default.RoomMessage);

    public static RoomMessage? FromJson(string json)
    {
        try { return JsonSerializer.Deserialize(json, RoomJson.Default.RoomMessage); }
        catch (JsonException) { return null; }   // a garbled or newer message is ignored, not fatal
    }
}

/// <summary>
/// Built at compile time: release builds are trimmed and have no reflection-based JSON. Web defaults (camelCase,
/// case-insensitive) match how the relay writes its replies.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RoomMessage))]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(PrivateRoom.CreateResult))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(PlayerView))]
[JsonSerializable(typeof(List<GameEvent>))]
internal partial class RoomJson : JsonSerializerContext;
