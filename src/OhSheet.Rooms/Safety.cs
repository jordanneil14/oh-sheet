using System.Security.Cryptography;

namespace OhSheet.Rooms;

/// <summary>
/// The host's phone ignores more than <c>perSecond</c> messages a second from one player, so a broken or modified
/// app can't flood the game (spec: Fairness and anti-cheat).
/// </summary>
public sealed class FloodGate(int perSecond = 5, TimeProvider? time = null)
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _recent = [];

    /// <summary>Whether a message from <paramref name="who"/> may be handled now; counts it if so.</summary>
    public bool Allow(string who)
    {
        var now = _time.GetUtcNow();
        if (!_recent.TryGetValue(who, out var times)) _recent[who] = times = new Queue<DateTimeOffset>();
        while (times.Count > 0 && now - times.Peek() >= Window) times.Dequeue();
        if (times.Count >= perSecond) return false;
        times.Enqueue(now);
        return true;
    }

    /// <summary>Drops what's kept about a player who has gone.</summary>
    public void Forget(string who) => _recent.Remove(who);
}

/// <summary>
/// A <see cref="Random"/> drawing from the operating system's cryptographic generator, so an online deal can't be
/// predicted from earlier ones (spec: the host's phone shuffles with a cryptographic RNG). Not seedable.
/// </summary>
public sealed class CryptoRandom : Random
{
    public override int Next() => RandomNumberGenerator.GetInt32(int.MaxValue);

    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return maxValue == 0 ? 0 : RandomNumberGenerator.GetInt32(maxValue);
    }

    public override int Next(int minValue, int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        return minValue == maxValue ? minValue : RandomNumberGenerator.GetInt32(minValue, maxValue);
    }

    public override double NextDouble()
    {
        Span<byte> bytes = stackalloc byte[8];
        RandomNumberGenerator.Fill(bytes);
        return (BitConverter.ToUInt64(bytes) >> 11) * (1.0 / (1UL << 53));   // 53 random bits: every double in [0, 1)
    }

    protected override double Sample() => NextDouble();
    public override void NextBytes(byte[] buffer) => RandomNumberGenerator.Fill(buffer);
    public override void NextBytes(Span<byte> buffer) => RandomNumberGenerator.Fill(buffer);
}
