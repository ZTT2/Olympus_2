using System;
using System.Threading;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Start-up work whose cost grows with the database, run on the thread pool after the first frame so the window
/// appears first: the integrity check and the scheduled backup (then the asset backup when ticked). Only the
/// desktop app starts it (<see cref="App"/>); headless tests call <see cref="RunDeferred"/> directly.
/// </summary>
public static class StartupTasks
{
    private static string? _integrityProblem;

    /// <summary>SQLite's first finding when the start-up integrity check failed, or null (sound, or not checked yet).</summary>
    public static string? IntegrityProblem
    {
        get => Volatile.Read(ref _integrityProblem);
        internal set => Volatile.Write(ref _integrityProblem, value);
    }

    /// <summary>
    /// The integrity check, then the scheduled backup when one is due (Admin › Backups) and the asset backup after
    /// it. Never throws. <see cref="BackupService"/> serialises backups, so the exit backup waits for this one.
    /// </summary>
    public static void RunDeferred(DateTime now)
    {
        try
        {
            using (LogService.Time("Start-up: integrity check"))
                BackupService.Serialised(() => IntegrityProblem = DatabaseSchema.CheckIntegrity());

            BackupInfo? scheduledBackup;
            using (LogService.Time("Start-up: scheduled backup"))
                scheduledBackup = BackupService.RunScheduledBackup(now);
            if (scheduledBackup is { } backup)
            {
                LogService.Info($"Automatic backup: {backup.FileName}");
                // The asset backup (when ticked) copies files on the thread pool; it logs its own summary.
                _ = AssetBackupService.RunAfterAutomaticBackupAsync(CancellationToken.None, systemTask: true);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Deferred start-up work failed", e);
        }
    }
}
