using System.Collections.Concurrent;
using System.Security.Cryptography;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Accounts;

/// <summary>
/// One-time nonces for <c>/auth/resume</c> (D299, hardened 2.56.2). A computer asks for one, signs it with its resume key
/// together with the service identity and the restore marker (<see cref="ResumeKeys.Message"/>), and the nonce is spent on
/// the first resume that names it, whether that succeeds or not. Kept in memory only: a restart forgets the open ones,
/// which costs a computer one more challenge. The number of open nonces is capped, so unauthenticated requests can't grow
/// it without bound.
/// </summary>
public sealed class ResumeChallenges(TimeProvider time)
{
    /// <summary>The most nonces open at once; past it the oldest are dropped.</summary>
    public const int MaxOpen = 10_000;

    private readonly ConcurrentDictionary<string, DateTimeOffset> _open = new(StringComparer.Ordinal);

    /// <summary>A new nonce, usable once for <see cref="ResumeKeys.ChallengeSeconds"/>.</summary>
    public string Issue()
    {
        var now = time.GetUtcNow();
        if (_open.Count >= MaxOpen) Trim(now);
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        _open[nonce] = now;
        return nonce;
    }

    /// <summary>Spends <paramref name="nonce"/>: true when it was issued here, not spent yet and not expired.</summary>
    public bool Take(string? nonce) =>
        nonce is not null && _open.TryRemove(nonce, out var issued)
        && time.GetUtcNow() - issued <= TimeSpan.FromSeconds(ResumeKeys.ChallengeSeconds);

    private void Trim(DateTimeOffset now)
    {
        var limit = TimeSpan.FromSeconds(ResumeKeys.ChallengeSeconds);
        foreach (var (nonce, issued) in _open)
            if (now - issued > limit) _open.TryRemove(nonce, out _);
        if (_open.Count < MaxOpen) return;
        foreach (var (nonce, _) in _open.OrderBy(p => p.Value).Take(_open.Count - MaxOpen + 1))
            _open.TryRemove(nonce, out _);
    }
}
