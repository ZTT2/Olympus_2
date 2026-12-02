using System;
using System.Threading;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Start-up work whose cost grows with the database, run on the thread pool after the first frame so the window
/// appears first: the integrity check and the scheduled backup (then the asset backup when ticked). Only the
/// desktop app starts it (<see cref="App"/>); headless tests call <see cref="RunDeferred"/> directly. Also the
/// backups made when Olympus closes (<see cref="RunOnExit"/>), and the file recovery that runs before the sign-in
/// window (<see cref="RecoverFiles"/>).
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
    /// When Olympus closes: the exit backup when the database changed, then the asset backup when ticked. The asset
    /// backup is a system task (like the one at start-up), so it runs whichever account is signed in. Closing waits at
    /// most <see cref="AssetBackupService.ExitBudget"/>; an unfinished run isn't marked complete and the next run
    /// copies the rest. Never throws; returns the asset backup's result (null when none ran or it failed).
    /// </summary>
    public static AssetBackupResult? RunOnExit(DateTime now)
    {
        // A database still locked at exit was never opened: nothing to back up (D148).
        if (DatabaseEncryption.IsLocked) return null;
        if (BackupService.RunExitBackup(now) is null) return null;
        using var budget = new CancellationTokenSource(AssetBackupService.ExitBudget);
        try
        {
            // Run on the thread pool: blocking the UI thread on a task that resumes there would deadlock.
            var run = System.Threading.Tasks.Task.Run(() => AssetBackupService.RunAfterAutomaticBackupAsync(budget.Token, systemTask: true));
            return run.Wait(AssetBackupService.ExitBudget + TimeSpan.FromSeconds(5)) ? run.Result : null;
        }
        catch (AggregateException e)
        {
            LogService.Error("Asset backup on exit failed", e);
            return null;
        }
    }

    /// <summary>
    /// The file recovery and sweeps that run synchronously before the sign-in window (desktop app only), in this order: first
    /// the image saves interrupted between registering and moving are finished (<see cref="Imaging.SeriesSaver.RecoverInterruptedSaves"/>,
    /// A15-22), and only then any staging sweep runs (<see cref="Simulation.SimulationStore.SweepStaging"/>, which keeps to the
    /// simulation cache), so no sweep can remove the only copy of a registered series. Never throws.
    /// </summary>
    public static void RecoverFiles()
    {
        try { Imaging.SeriesSaver.RecoverInterruptedSaves(); }
        catch (Exception e) when (e is not OutOfMemoryException) { LogService.Error("Image series start-up recovery did not run", e); }

        // Files a simulation left in the cache's staging folder (and half-written stage results) when the app stopped mid-run.
        try { Simulation.SimulationStore.Default.SweepStaging(); }
        catch (Exception e) when (e is not OutOfMemoryException) { LogService.Error("Simulation staging sweep did not run", e); }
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

            // Plain backups from before database encryption (D148) are encrypted once; the upgrade's own plain copy is
            // kept for 7 days in its own folder, then deleted.
            DatabaseEncryption.EncryptPlainBackups();
            DatabaseEncryption.PruneBeforeEncryptionCopies(now);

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
