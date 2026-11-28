using Microsoft.Extensions.Options;
using Olympus.SyncService.Data;

namespace Olympus.SyncService;

/// <summary>
/// Backs up the row store on a timer (design §10.5): a <c>VACUUM INTO</c> copy in <c>backups/</c>, newest N kept.
/// Blobs are never modified once stored, so a plain copy of the <c>blobs</c> folder (outside this job) is a valid backup.
/// </summary>
public sealed class BackupJob : BackgroundService
{
    private readonly IRowStore _store;
    private readonly SyncOptions _options;
    private readonly TimeProvider _time;
    private readonly string _folder;
    private readonly ILogger<BackupJob> _log;
    private readonly Action<string> _delete;

    /// <param name="deleteFile">How old backups are deleted; the tests pass one that fails. Default: <see cref="File.Delete(string)"/>.</param>
    public BackupJob(IRowStore store, IOptions<SyncOptions> options, TimeProvider time, DataPaths paths, ILogger<BackupJob> log,
        Action<string>? deleteFile = null)
    {
        _delete = deleteFile ?? File.Delete;
        _store = store;
        _options = options.Value;
        _time = time;
        _folder = paths.Backups;
        _log = log;
    }

    /// <summary>
    /// Makes one backup now and removes the oldest ones. Returns the new file. The copy is written to a <c>.tmp</c> file and
    /// renamed when complete, so a failed or interrupted backup never leaves a half-written <c>rows-*.db</c>; temp files
    /// do not count toward <see cref="SyncOptions.BackupsToKeep"/> and leftovers are removed at the next run.
    /// </summary>
    public string RunOnce()
    {
        Directory.CreateDirectory(_folder);
        foreach (var leftover in Directory.GetFiles(_folder, "rows-*.db.tmp")) TryDelete(leftover);

        var file = Path.Combine(_folder, $"rows-{_time.GetUtcNow():yyyyMMdd-HHmmssfff}.db");
        var temp = file + ".tmp";
        try
        {
            _store.BackupTo(temp);
            File.Move(temp, file, overwrite: true);   // two runs in the same millisecond share a name; the newer copy replaces the older
        }
        catch
        {
            TryDelete(temp);
            throw;
        }

        var old = Directory.GetFiles(_folder, "rows-*.db").Where(f => f.EndsWith(".db", StringComparison.Ordinal))
            .OrderByDescending(f => f, StringComparer.Ordinal).Skip(Math.Max(1, _options.BackupsToKeep));
        foreach (var path in old) TryDelete(path); // one that fails must not stop the others; the next run tries it again
        return file;
    }

    private void TryDelete(string path)
    {
        try
        {
            _delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Could not delete the backup file {File}.", path);
        }
    }

    /// <summary>
    /// <see cref="RunOnce"/> for the timer: a file, permission or database error is logged and the job tries again at the
    /// next interval (an exception that left <c>ExecuteAsync</c> would stop the whole service). Null when it failed.
    /// </summary>
    public string? TryRunOnce()
    {
        try
        {
            return RunOnce();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            _log.LogError(ex, "Backup of the row store failed; trying again at the next interval.");
            return null;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.BackupIntervalHours <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(_options.BackupIntervalHours), _time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                TryRunOnce();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
