using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Olympus.SyncService.PracticeApi;

/// <summary>
/// The per-token limit of the practice API (B3.30): at most <see cref="SyncOptions.ApiRequestsPerMinute"/> requests in a fixed
/// minute per token, and <see cref="SyncOptions.ApiRequestsPerMinuteTotal"/> across all tokens together; past either the request is
/// answered 429 with the seconds to wait. Kept in memory: a restart starts every count again.
/// </summary>
public sealed class ApiRateLimit(TimeProvider time, IOptions<SyncOptions> options)
{
    private const string AllTokens = "*";
    private readonly ConcurrentDictionary<string, Window> _windows = new(StringComparer.Ordinal);

    /// <summary>Null when the request may go on; else the seconds until the next minute starts.</summary>
    public int? Admit(string tokenId)
    {
        var now = time.GetUtcNow();
        var minute = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero);
        var wait = Math.Max(1, (int)Math.Ceiling((minute.AddMinutes(1) - now).TotalSeconds));
        if (Count(AllTokens, minute) > Math.Max(1, options.Value.ApiRequestsPerMinuteTotal)) return wait;
        if (Count(tokenId, minute) > Math.Max(1, options.Value.ApiRequestsPerMinute)) return wait;
        if (_windows.Count > 1000) Prune(minute);
        return null;
    }

    private int Count(string key, DateTimeOffset minute) =>
        _windows.AddOrUpdate(key, _ => new Window(minute, 1), (_, old) => old.Start == minute ? old with { Count = old.Count + 1 } : new Window(minute, 1)).Count;

    private void Prune(DateTimeOffset minute)
    {
        foreach (var (key, window) in _windows)
            if (window.Start < minute) _windows.TryRemove(key, out _);
    }

    private sealed record Window(DateTimeOffset Start, int Count);
}
