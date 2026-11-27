using System.Net;

namespace Olympus.SyncService.Accounts;

/// <summary>Result of <see cref="LoginThrottle.Admit"/>: either a wait (refused) or a ticket for the attempt (admitted).</summary>
public sealed record ThrottleDecision(int? RetryAfterSeconds, ThrottleTicket? Ticket);

/// <summary>Identifies one admitted attempt so a correct password can take its provisional failure back.</summary>
public sealed record ThrottleTicket(string AccountKey, string Address, DateTimeOffset At);

/// <summary>
/// Back-off for password guessing on the unauthenticated endpoints (finding A09-02). State is in memory only.
/// <para>
/// <b>Counting.</b> Each key (one account, one client address) keeps the times of its recent attempts in a sliding window
/// of <see cref="Window"/> (15 minutes). An account may have <see cref="AccountLimit"/> (5) attempts in the window, an
/// address <see cref="AddressLimit"/> (20). The attempt after that is refused with HTTP 429 until a wait has passed.
/// </para>
/// <para>
/// <b>Back-off level.</b> Each key also has a level, separate from the sliding count. Every admitted attempt made beyond
/// the limit (or while the level is above 0) raises it by one. After an attempt the key must wait 2^(level + 1) seconds,
/// at most <see cref="MaxDelay"/> (5 minutes): the 6th attempt waits 2 s, the 7th 4 s, then 8, 16 ... 300. The level only
/// falls back to 0 after <see cref="Window"/> without any admitted attempt, so a patient attacker who keeps to the allowed
/// pace stays at 300 s while a person who stops for 15 minutes starts fresh. Refused attempts are not recorded, so
/// hammering does not lengthen the wait, and nothing is locked permanently. A correct password removes the account's whole
/// record (count and level).
/// </para>
/// <para>
/// <b>Attempts are recorded when admitted</b>, before the password is checked, so parallel guesses cannot slip past a
/// check-then-record gap, and a refused attempt never runs the password hash, even if its password was correct. Unknown user
/// names are tracked exactly like real accounts, so the 429 does not reveal whether an account exists.
/// </para>
/// <para>
/// <b>Memory.</b> Each key holds at most limit + 9 timestamps; a sweep at most once a minute drops keys with no attempt in
/// the window; each map holds at most the configured number of keys (default <see cref="DefaultMaxTrackedKeys"/>). When
/// it is full, keys that are under their limit and have no level are dropped first (fewest attempts first); a key that has
/// reached its limit or has a level is never forgotten, and if only such keys remain, a new key is refused with 429
/// instead. All access is under one lock. IPv6 addresses count per /64 prefix (<see cref="AddressKey"/>).
/// </para>
/// </summary>
public sealed class LoginThrottle
{
    public const int AccountLimit = 5;
    public const int AddressLimit = 20;
    public const int DefaultMaxTrackedKeys = 50_000;
    public const int BusyRetryAfterSeconds = 60;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);

    private const int ExtraEntries = 9;
    private const int MaxLevel = 9; // 2^(9+1) s is already past MaxDelay
    private const int MaxKeyLength = 256;

    private sealed class Entry
    {
        public readonly List<DateTimeOffset> Stamps = new();
        public int Level;
        public DateTimeOffset Last;
    }

    private readonly TimeProvider _time;
    private readonly int _maxKeys;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _accounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Entry> _addresses = new(StringComparer.Ordinal);
    private DateTimeOffset _lastSweep;

    public LoginThrottle(TimeProvider time, int maxTrackedKeys = DefaultMaxTrackedKeys)
    {
        _time = time;
        _maxKeys = Math.Max(1, maxTrackedKeys);
        _lastSweep = time.GetUtcNow();
    }

    public int TrackedAccounts
    {
        get { lock (_gate) return _accounts.Count; }
    }

    public int TrackedAddresses
    {
        get { lock (_gate) return _addresses.Count; }
    }

    /// <summary>Same key rule as <c>AccountStore</c> (trimmed, lower case), cut to a sane length.</summary>
    public static string AccountKey(string username)
    {
        var key = username.Trim().ToLowerInvariant();
        return key.Length > MaxKeyLength ? key[..MaxKeyLength] : key;
    }

    /// <summary>
    /// The key one client address counts under: IPv4-mapped IPv6 becomes the IPv4 address, other IPv6 addresses collapse to
    /// their /64 prefix (one customer's whole prefix is free to rotate addresses), IPv4 stays as is.
    /// </summary>
    public static string AddressKey(IPAddress? address)
    {
        if (address is null) return "unknown";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6) return address.ToString();
        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    /// <summary>Decides whether an attempt may go on to the password check, and records it as a failure for now.</summary>
    public ThrottleDecision Admit(string username, string address)
    {
        var accountKey = AccountKey(username);
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            Sweep(now);
            var wait = Max(Remaining(_accounts, accountKey, AccountLimit, now), Remaining(_addresses, address, AddressLimit, now));
            if (wait > TimeSpan.Zero) return new ThrottleDecision((int)Math.Ceiling(wait.TotalSeconds), null);

            if (!MakeRoom(_accounts, accountKey, AccountLimit) || !MakeRoom(_addresses, address, AddressLimit))
                return new ThrottleDecision(BusyRetryAfterSeconds, null);

            Add(_accounts, accountKey, AccountLimit, now);
            Add(_addresses, address, AddressLimit, now);
            return new ThrottleDecision(null, new ThrottleTicket(accountKey, address, now));
        }
    }

    /// <summary>The password was right: clear the account's record and take this attempt back from the address.</summary>
    public void Succeeded(ThrottleTicket ticket)
    {
        lock (_gate)
        {
            _accounts.Remove(ticket.AccountKey);
            if (!_addresses.TryGetValue(ticket.Address, out var entry)) return;
            var index = entry.Stamps.LastIndexOf(ticket.At);
            if (index >= 0) entry.Stamps.RemoveAt(index);
            if (entry.Stamps.Count == 0 && entry.Level == 0) _addresses.Remove(ticket.Address);
        }
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private static bool IsHeld(Entry entry, int limit) => entry.Level > 0 || entry.Stamps.Count >= limit;

    private static TimeSpan Remaining(Dictionary<string, Entry> map, string key, int limit, DateTimeOffset now)
    {
        if (!map.TryGetValue(key, out var entry)) return TimeSpan.Zero;
        if (now - entry.Last >= Window)
        {
            map.Remove(key); // no attempt for a whole window: count and level are forgotten
            return TimeSpan.Zero;
        }

        entry.Stamps.RemoveAll(t => t <= now - Window);
        if (!IsHeld(entry, limit)) return TimeSpan.Zero;
        var delay = TimeSpan.FromSeconds(Math.Min(Math.Pow(2, Math.Min(entry.Level, MaxLevel) + 1), MaxDelay.TotalSeconds));
        var remaining = entry.Last + delay - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>True when the key is known or fits; otherwise drops free keys to make room, or reports that nothing can go.</summary>
    private bool MakeRoom(Dictionary<string, Entry> map, string key, int limit)
    {
        if (map.ContainsKey(key) || map.Count < _maxKeys) return true;
        var free = map.Where(pair => !IsHeld(pair.Value, limit))
            .OrderBy(pair => pair.Value.Stamps.Count).ThenBy(pair => pair.Value.Last)
            .Take(Math.Max(1, _maxKeys / 10)).Select(pair => pair.Key).ToList();
        foreach (var k in free) map.Remove(k);
        return free.Count > 0;
    }

    private static void Add(Dictionary<string, Entry> map, string key, int limit, DateTimeOffset now)
    {
        if (!map.TryGetValue(key, out var entry))
        {
            entry = new Entry();
            map[key] = entry;
        }

        var beyond = IsHeld(entry, limit);
        entry.Stamps.Add(now);
        if (entry.Stamps.Count > limit + ExtraEntries) entry.Stamps.RemoveAt(0);
        if (beyond) entry.Level = Math.Min(entry.Level + 1, MaxLevel);
        entry.Last = now;
    }

    private void Sweep(DateTimeOffset now)
    {
        if (now - _lastSweep < TimeSpan.FromMinutes(1)) return;
        _lastSweep = now;
        foreach (var map in new[] { _accounts, _addresses })
            foreach (var key in map.Where(pair => now - pair.Value.Last >= Window).Select(pair => pair.Key).ToList())
                map.Remove(key);
    }
}
