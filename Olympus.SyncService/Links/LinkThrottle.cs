namespace Olympus.SyncService.Links;

/// <summary>
/// The rate limit of the expiring links (Q87, Q91), in memory: each client address and each link may make a number of requests in
/// <see cref="Window"/>; the next is refused until an older one leaves the window. An address that gives secrets no link has is refused
/// much sooner. It is asked before the link is looked up, so a refusal says nothing about the link. At most <see cref="MaxKeys"/> keys
/// are kept; when all are in use a new one is refused.
/// </summary>
public sealed class LinkThrottle(TimeProvider time)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public const int PerAddress = 120, PerLink = 60, WrongPerAddress = 10, MaxKeys = 50_000;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Queue<DateTimeOffset>> _requests = new(StringComparer.Ordinal);
    private DateTimeOffset _swept = time.GetUtcNow();

    /// <summary>Counts a request from <paramref name="address"/>; false when it has to wait.</summary>
    public bool AdmitAddress(string address)
    {
        lock (_gate) return Count("wrong:" + address) < WrongPerAddress && Add("from:" + address, PerAddress);
    }

    /// <summary>Counts a request for the link with this hash, whether it exists or not; false when it has to wait.</summary>
    public bool AdmitLink(string tokenHash)
    {
        lock (_gate) return Add("link:" + tokenHash, PerLink);
    }

    /// <summary>The address gave a secret that no link has.</summary>
    public void Wrong(string address)
    {
        lock (_gate) Add("wrong:" + address, WrongPerAddress);
    }

    private int Count(string key)
    {
        if (!_requests.TryGetValue(key, out var times)) return 0;
        var since = time.GetUtcNow() - Window;
        while (times.TryPeek(out var first) && first <= since) times.Dequeue();
        if (times.Count == 0) _requests.Remove(key);
        return times.Count;
    }

    private bool Add(string key, int most)
    {
        Sweep();
        if (Count(key) >= most) return false;
        if (!_requests.TryGetValue(key, out var times))
        {
            if (_requests.Count >= MaxKeys) return false;
            _requests[key] = times = new Queue<DateTimeOffset>();
        }

        times.Enqueue(time.GetUtcNow());
        return true;
    }

    private void Sweep()
    {
        var now = time.GetUtcNow();
        if (now - _swept < TimeSpan.FromMinutes(1)) return;
        _swept = now;
        foreach (var key in _requests.Keys.ToList()) Count(key);
    }
}
