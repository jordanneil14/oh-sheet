namespace OhSheet.Rooms;

/// <summary>One quick emote: what's sent (<see cref="Id"/>), and what's shown.</summary>
public sealed record Emote(string Id, string Emoji, string Label);

/// <summary>
/// The 6 quick emotes players can send during an online game (spec: Social). They're the only way players talk to
/// each other: there is no text chat. Phones send only an <see cref="Emote.Id"/> from this list, and the host passes
/// on nothing else, so no free text ever reaches another phone.
/// </summary>
public static class Emotes
{
    public static readonly IReadOnlyList<Emote> All =
    [
        new("nice", "👏", "Nice one!"),
        new("ha", "😂", "Ha!"),
        new("ohno", "😱", "Oh no!"),
        new("comeon", "🤞", "Come on…"),
        new("easy", "😎", "Easy"),
        new("argh", "😠", "Argh!"),
    ];

    /// <summary>How long an emote shows over the sender's seat.</summary>
    public static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(2);

    /// <summary>How long a player must wait between emotes, so nobody can fill the table with them.</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    public static Emote? Find(string? id) => All.FirstOrDefault(e => e.Id == id);
}

/// <summary>
/// The host's check on emotes: only ones from the list, and at most one per player every <see cref="Emotes.Cooldown"/>.
/// </summary>
public sealed class EmoteGate(TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<int, DateTimeOffset> _last = [];

    /// <summary>The emote to show for <paramref name="seat"/>, or null to ignore it (not on the list, or too soon).</summary>
    public Emote? Allow(int seat, string? id)
    {
        if (Emotes.Find(id) is not { } emote) return null;
        var now = _time.GetUtcNow();
        if (_last.TryGetValue(seat, out var last) && now - last < Emotes.Cooldown) return null;
        _last[seat] = now;
        return emote;
    }
}
