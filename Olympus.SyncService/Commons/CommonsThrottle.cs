using System.Collections.Concurrent;

namespace Olympus.SyncService.Commons;

/// <summary>
/// A fixed window per key (an address, or an account for the Room View): at most <c>limit</c> requests in <c>window</c>. In memory; a restart
/// forgets it, which only resets the windows. Past <c>capacity</c> keys it forgets the expired windows, then the least recently used ones,
/// so a flood of new addresses can neither grow memory without end nor reset a busy key's window.
/// </summary>
public sealed class RequestWindow(TimeProvider time, int limit, TimeSpan window, int capacity = 50_000)
{
    private readonly ConcurrentDictionary<string, (DateTimeOffset Start, int Count, DateTimeOffset Seen)> _windows = new(StringComparer.Ordinal);
    private readonly object _sweep = new();

    public bool Admit(string key)
    {
        var now = time.GetUtcNow();
        if (_windows.Count >= capacity && !_windows.ContainsKey(key)) Evict(now);
        var next = _windows.AddOrUpdate(key, _ => (now, 1, now), (_, w) => now - w.Start >= window ? (now, 1, now) : (w.Start, w.Count + 1, now));
        return next.Count <= limit;
    }

    /// <summary>Forgets the expired windows, then the least recently used, until a tenth of the room is free.</summary>
    private void Evict(DateTimeOffset now)
    {
        lock (_sweep)
        {
            if (_windows.Count < capacity) return;
            foreach (var (key, w) in _windows)
                if (now - w.Start >= window) _windows.TryRemove(key, out _);
            var keep = capacity - Math.Max(1, capacity / 10);
            if (_windows.Count <= keep) return;
            foreach (var (key, _) in _windows.OrderBy(w => w.Value.Seen).Take(_windows.Count - keep).ToList())
                _windows.TryRemove(key, out _);
        }
    }
}

/// <summary>The commons endpoints' throttle: 30 requests per address in 10 minutes.</summary>
public sealed class CommonsThrottle(TimeProvider time)
{
    public RequestWindow Addresses { get; } = new(time, 30, TimeSpan.FromMinutes(10));
}

/// <summary>The Room View's throttle: 30 reads per account a minute (each one reads the account's whole pull).</summary>
public sealed class RoomThrottle(TimeProvider time)
{
    public RequestWindow Accounts { get; } = new(time, 30, TimeSpan.FromMinutes(1));
}
