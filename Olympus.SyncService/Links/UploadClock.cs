using System.Diagnostics;

namespace Olympus.SyncService.Links;

/// <summary>
/// The time an answer through a link may take (Q91): <see cref="Grace"/>, and more only as its bytes arrive at <see cref="MinBytesPerSecond"/>
/// or faster. A file of 10 MB gets about 5 minutes; a sender that gives a byte now and then loses its place after half a minute.
/// </summary>
public sealed class UploadClock
{
    public const int MinBytesPerSecond = 32 * 1024;
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _cancel;
    private readonly long _started = Stopwatch.GetTimestamp();
    private long _bytes;

    public UploadClock(CancellationTokenSource cancel)
    {
        _cancel = cancel;
        cancel.CancelAfter(Grace);
    }

    /// <summary>The time from the start that <paramref name="bytes"/> received bytes allow.</summary>
    public static TimeSpan Allowed(long bytes) => Grace + TimeSpan.FromSeconds((double)bytes / MinBytesPerSecond);

    public void Received(int bytes)
    {
        _bytes += bytes;
        var left = Allowed(_bytes) - Stopwatch.GetElapsedTime(_started);
        if (left <= TimeSpan.Zero) _cancel.Cancel();
        else _cancel.CancelAfter(left);
    }
}
