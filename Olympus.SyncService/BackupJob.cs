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

    public BackupJob(IRowStore store, IOptions<SyncOptions> options, TimeProvider time, DataPaths paths, ILogger<BackupJob> log)
    {
        _store = store;
        _options = options.Value;
        _time = time;
        _folder = paths.Backups;
        _log = log;
    }

    /// <summary>Makes one backup now and removes the oldest ones. Returns the new file.</summary>
    public string RunOnce()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, $"rows-{_time.GetUtcNow():yyyyMMdd-HHmmssfff}.db");
        _store.BackupTo(file);

        var old = Directory.GetFiles(_folder, "rows-*.db").OrderByDescending(f => f, StringComparer.Ordinal).Skip(Math.Max(1, _options.BackupsToKeep));
        foreach (var path in old) File.Delete(path);
        return file;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.BackupIntervalHours <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(_options.BackupIntervalHours), _time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    RunOnce();
                }
                catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException)
                {
                    _log.LogError(ex, "Backup of the row store failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
