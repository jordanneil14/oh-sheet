namespace OhSheet.App.Services;

/// <summary>One release's notes, written for players rather than developers. Leave a list empty to hide its heading.</summary>
public sealed record ReleaseNote(string Version, DateOnly Date, string[] New, string[] Changes, string[] Fixes);

/// <summary>
/// Shown in the "What's new" popup on the start screen. Newest first: add each release to the top, e.g.
///   new("1.1", new DateOnly(2026, 12, 10), New: [...], Changes: [...], Fixes: [...]),
/// </summary>
public static class ReleaseNotes
{
    public static readonly ReleaseNote[] All =
    [
        new("1.0", new DateOnly(2026, 11, 30),
            New:
            [
                "Play Oh Sheet! against 1 to 4 bots.",
                "Choose your 3 face-up cards, then swipe your hand and pull a card up to play it.",
                "Double-tap the pile to pick it up.",
                "Runs of matching cards fan out on the pile with a count, so you can see when one more burns it.",
                "Forfeit at any time, then rematch or leave from the results.",
                "Your game is saved after every move and picks up where you left off.",
                "Your first 10 games are free.",
            ],
            Changes: [],
            Fixes: []),
    ];
}
