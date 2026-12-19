using System.Collections.Concurrent;

namespace Olympus.SyncService.Commons;

/// <summary>
/// A fixed window per key (an address, or an account for the Room View): at most <c>limit</c> requests in <c>window</c>. In memory; a restart
/// forgets it, which only resets the windows.
/// </summary>
public sealed class RequestWindow(TimeProvider time, int limit, TimeSpan window)
{
    private readonly ConcurrentDictionary<string, (DateTimeOffset Start, int Count)> _windows = new(StringComparer.Ordinal);

    public bool Admit(string key)
    {
        var now = time.GetUtcNow();
        if (_windows.Count > 50_000) _windows.Clear();   // a flood of addresses cannot grow memory without end
        var next = _windows.AddOrUpdate(key, _ => (now, 1), (_, w) => now - w.Start >= window ? (now, 1) : (w.Start, w.Count + 1));
        return next.Count <= limit;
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
