using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;

namespace Olympus_2.Services.Reporting;

/// <summary>One saved report file that waits for its trusted timestamp: where it is and the SHA-256 of the bytes that were written.</summary>
public sealed record PendingTimestamp(string Path, string Sha256, DateTime Queued);

/// <summary>
/// B4.14: reports are made again each time they are wanted, so "stamp later" can only mean the files that were saved while the authority
/// could not be reached. Each PDF written by Save as or by the filing patterns (<see cref="NoteSaved"/>) whose certificate signature has
/// no token goes here (a list in AppSettings, this computer only); <see cref="StampPendingAsync"/> writes the token into each file that is
/// still as it was saved (same SHA-256) and drops the rest. Runs after a report was stamped (the authority is reachable) and from the
/// button in Administration.
/// </summary>
public static class TimestampQueue
{
    public const string Key = "TimestampPending";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static IReadOnlyList<PendingTimestamp> Read()
    {
        try { return JsonSerializer.Deserialize<List<PendingTimestamp>>(AppSettings.Get(Key) ?? "[]") ?? []; }
        catch (JsonException) { return []; }
    }

    private static void Write(IReadOnlyList<PendingTimestamp> list)
    {
        using var c = Db.Open();
        if (list.Count == 0) AppSettings.Remove(c, Key);
        else AppSettings.Set(c, Key, JsonSerializer.Serialize(list));
    }

    /// <summary>Called after a PDF was written to <paramref name="path"/>: queues it when it carries a certificate signature without a token and an authority is set.</summary>
    public static void NoteSaved(string? path, byte[] bytes)
    {
        if (path is null || !path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !Rooted(path) || TimestampSettings.Url is null) return;
        if (PdfTimestamp.StateOf(bytes).State != TimestampState.Pending) return;
        lock (Gate)
        {
            var list = Read().Where(p => !string.Equals(p.Path, path, StringComparison.Ordinal)).ToList();
            list.Add(new PendingTimestamp(path, Hash(bytes), DateTime.UtcNow));
            Write(list);
        }
    }

    private static bool Rooted(string path) => System.IO.Path.IsPathRooted(path);

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>Stamps the queued files that are unchanged; returns how many were stamped and how many still wait.</summary>
    public static async Task<(int Stamped, int Waiting)> StampPendingAsync(ITimestampAuthority? authority = null, CancellationToken ct = default)
    {
        authority ??= TimestampSettings.Current();
        if (authority is null) return (0, Read().Count);
        if (!await Gate.WaitAsync(0, ct).ConfigureAwait(false)) return (0, Read().Count);
        try
        {
            var keep = new List<PendingTimestamp>();
            var stamped = 0;
            foreach (var item in Read())
            {
                if (!File.Exists(item.Path)) continue;   // moved or deleted: nothing to stamp
                byte[] bytes;
                try { bytes = await File.ReadAllBytesAsync(item.Path, ct).ConfigureAwait(false); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { keep.Add(item); continue; }
                if (Hash(bytes) != item.Sha256) continue;   // changed since it was saved: leave it alone
                try
                {
                    var (pdf, outcome) = await StampLaterAsync(bytes, authority, ct).ConfigureAwait(false);
                    if (outcome.State != TimestampState.Stamped) { keep.Add(item); continue; }
                    await File.WriteAllBytesAsync(item.Path, pdf, ct).ConfigureAwait(false);
                    stamped++;
                }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException or System.Security.Cryptography.CryptographicException or IOException or UnauthorizedAccessException)
                {
                    LogService.Warn("A saved report could not be stamped yet: " + e.GetType().Name);
                    keep.Add(item);
                    if (e is OperationCanceledException && ct.IsCancellationRequested) break;
                }
            }
            Write(keep);
            return (stamped, keep.Count);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<(byte[] Pdf, TimestampOutcome Outcome)> StampLaterAsync(byte[] bytes, ITimestampAuthority authority, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        return await PdfTimestamp.StampLaterAsync(bytes, authority, timeout.Token).ConfigureAwait(false);
    }
}
