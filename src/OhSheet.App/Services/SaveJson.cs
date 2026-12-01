using System.Text.Json.Serialization;
using OhSheet.Engine;
using OhSheet.Engine.Bots;

namespace OhSheet.App.Services;

/// <summary>What's written to the phone after every move of a solo game, so it can be resumed.</summary>
internal sealed record SavedGame(GameState State, List<Seat> Seats, Difficulty Difficulty = Difficulty.Easy);

/// <summary>
/// The save's JSON code, generated at build time. Release builds trim the app and switch off reflection-based JSON,
/// so without this, saving (and so Deal) fails in a release APK.
/// </summary>
[JsonSerializable(typeof(SavedGame))]
internal partial class SaveJson : JsonSerializerContext;
