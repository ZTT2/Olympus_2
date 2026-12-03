using Microsoft.Extensions.Options;

namespace Olympus.SyncService.Files;

/// <summary>
/// Once a day, removes stored files no live record has named for <see cref="SyncOptions.UnreferencedFileDays"/> days
/// (design §9 item 5, D200). A pass that fails is logged and tried again the next day.
/// </summary>
public sealed class BlobCleanupJob(BlobStore blobs, IOptions<SyncOptions> options, TimeProvider time, ILogger<BlobCleanupJob> log)
    : BackgroundService
{
    private readonly SyncOptions _options = options.Value;

    /// <summary>One pass now. Null when the clean-up is off or failed.</summary>
    public int? TryRunOnce()
    {
        if (_options.UnreferencedFileDays <= 0) return null;
        try
        {
            var removed = blobs.RemoveUnreferenced(TimeSpan.FromDays(_options.UnreferencedFileDays));
            if (removed > 0) log.LogInformation("Removed {Count} stored files no record has named for {Days} days.", removed, _options.UnreferencedFileDays);
            return removed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            log.LogError(ex, "Clean-up of unreferenced files failed; trying again tomorrow.");
            return null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.UnreferencedFileDays <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), time);
        try
        {
            TryRunOnce();
            while (await timer.WaitForNextTickAsync(stoppingToken)) TryRunOnce();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
