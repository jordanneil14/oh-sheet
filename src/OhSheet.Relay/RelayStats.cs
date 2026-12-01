using System.Collections.Concurrent;

namespace OhSheet.Relay;

/// <summary>
/// The relay's only record of use: daily totals of rooms opened and games finished, for the last 30 days, in memory.
/// Totals carry no codes, names, tokens or addresses, so they can't be traced back to anyone (spec: Relay counts).
/// </summary>
public sealed class RelayStats(TimeProvider clock)
{
    public const int DaysKept = 30;

    private readonly ConcurrentDictionary<DateOnly, Day> _days = new();

    public sealed class Day
    {
        private int _roomsOpened, _gamesFinished;
        public int RoomsOpened => _roomsOpened;
        public int GamesFinished => _gamesFinished;
        internal void RoomOpened() => Interlocked.Increment(ref _roomsOpened);
        internal void GameFinished() => Interlocked.Increment(ref _gamesFinished);
    }

    public sealed record DayTotals(DateOnly Date, int RoomsOpened, int GamesFinished);

    public void RoomOpened() => Today().RoomOpened();
    public void GameFinished() => Today().GameFinished();

    /// <summary>The kept days, newest first.</summary>
    public IReadOnlyList<DayTotals> Recent() =>
        [.. _days.OrderByDescending(d => d.Key).Select(d => new DayTotals(d.Key, d.Value.RoomsOpened, d.Value.GamesFinished))];

    private Day Today()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        foreach (var old in _days.Keys.Where(d => d < today.AddDays(-(DaysKept - 1))).ToList()) _days.TryRemove(old, out _);
        return _days.GetOrAdd(today, _ => new Day());
    }
}
