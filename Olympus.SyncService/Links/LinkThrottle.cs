namespace Olympus.SyncService.Links;

/// <summary>
/// The rate limit of the expiring links (Q87, Q91), in memory: each client address and each link may make a number of requests in
/// <see cref="Window"/>; the next is refused until an older one leaves the window. An address that gives secrets no link has is refused
/// much sooner. Only a secret that some link has is counted as a link, so guesses fill no keys of links. At most <c>maxKeys</c> keys are kept:
/// when all are in use, keys that are still under their limit are dropped first (fewest requests, then oldest), as
/// <see cref="Accounts.LoginThrottle"/> does; a key that has reached its limit is never forgotten.
/// </summary>
public sealed class LinkThrottle(TimeProvider time, int maxKeys = LinkThrottle.MaxKeys)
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

    /// <summary>Counts a request for the known link with this hash; false when it has to wait.</summary>
    public bool AdmitLink(string tokenHash)
    {
        lock (_gate) return Add("link:" + tokenHash, PerLink);
    }

    /// <summary>
    /// Counts a request for a patient dose page (B3.09) from <paramref name="address"/>, in buckets of their own: a waiting room's traffic or a
    /// guessed code never holds up the address's expiring links. False when it has to wait.
    /// </summary>
    public bool AdmitDosePage(string address)
    {
        lock (_gate) return Count(DoseWrong + address) < WrongPerAddress && Add(DoseFrom + address, PerAddress);
    }

    /// <summary>The address asked for a dose page with a code that is not one as made.</summary>
    public void WrongDoseCode(string address)
    {
        lock (_gate) Add(DoseWrong + address, WrongPerAddress);
    }

    private const string DoseFrom = "dose-from:", DoseWrong = "dose-wrong:";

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
            if (_requests.Count >= maxKeys && !MakeRoom()) return false;
            _requests[key] = times = new Queue<DateTimeOffset>();
        }

        times.Enqueue(time.GetUtcNow());
        return true;
    }

    /// <summary>Drops a tenth of the keys among those under their limit; false when every key has reached its limit.</summary>
    private bool MakeRoom()
    {
        var free = _requests.Where(r => r.Value.Count < LimitOf(r.Key)).OrderBy(r => r.Value.Count).ThenBy(r => r.Value.Peek())
            .Take(Math.Max(1, maxKeys / 10)).Select(r => r.Key).ToList();
        foreach (var key in free) _requests.Remove(key);
        return free.Count > 0;
    }

    private static int LimitOf(string key) =>
        key.StartsWith("link:", StringComparison.Ordinal) ? PerLink : key.StartsWith("wrong:", StringComparison.Ordinal) || key.StartsWith(DoseWrong, StringComparison.Ordinal) ? WrongPerAddress : PerAddress;

    private void Sweep()
    {
        var now = time.GetUtcNow();
        if (now - _swept < TimeSpan.FromMinutes(1)) return;
        _swept = now;
        foreach (var key in _requests.Keys.ToList()) Count(key);
    }
}
