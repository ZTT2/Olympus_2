using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>The start-up work that runs after the first frame: the integrity check and the scheduled backup.</summary>
public class StartupTasksTests
{
    /// <summary>
    /// Sets the Backups folder's files aside (and the backup settings) so the test starts with an empty folder;
    /// dispose to delete what the test made and put everything back.
    /// </summary>
    private sealed class BackupsSetAside : IDisposable
    {
        private readonly string _holding = Path.Combine(TestEnvironment.Root, "backups_aside_" + Guid.NewGuid().ToString("N"));
        private readonly bool _automatic = BackupService.Settings.AutomaticBackups;
        private readonly bool _onExit = BackupService.Settings.BackupOnExit;
        private readonly int _keep = BackupService.Settings.KeepCount;
        private readonly int _interval = BackupService.Settings.IntervalHours;
        private readonly bool _assets = BackupService.Settings.AssetBackupAfterAutomatic;

        public BackupsSetAside()
        {
            SqliteConnection.ClearAllPools();
            Directory.CreateDirectory(_holding);
            if (Directory.Exists(BackupService.Folder))
                foreach (var file in Directory.GetFiles(BackupService.Folder))
                    File.Move(file, Path.Combine(_holding, Path.GetFileName(file)));
            BackupService.Settings.AssetBackupAfterAutomatic = false;
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(BackupService.Folder))
                foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
            Directory.CreateDirectory(BackupService.Folder);
            foreach (var file in Directory.GetFiles(_holding))
                File.Move(file, Path.Combine(BackupService.Folder, Path.GetFileName(file)));
            Directory.Delete(_holding);

            var s = BackupService.Settings;
            s.AutomaticBackups = _automatic;
            s.BackupOnExit = _onExit;
            s.KeepCount = _keep;
            s.IntervalHours = _interval;
            s.AssetBackupAfterAutomatic = _assets;
        }
    }

    private static string QuickCheck(string path)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        c.Open();
        return Db.Query(c, "PRAGMA quick_check", r => r.Str(0) ?? string.Empty).First();
    }

    private static int LoggedCount(string text)
    {
        if (!File.Exists(LogService.CurrentFile)) return 0;
        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var content = new StreamReader(stream).ReadToEnd();
        return content.Split(text).Length - 1;
    }

    [Fact]
    public void RunDeferred_never_throws_and_logs_when_the_work_fails()
    {
        using var db = TestDatabase.Create();
        using var aside = new BackupsSetAside();
        BackupService.Settings.AutomaticBackups = false;
        StartupTasks.IntegrityProblem = null;
        var before = LoggedCount("Deferred start-up work failed");
        var goodPath = GlobalConfig.dbLocation_test;
        try
        {
            GlobalConfig.dbLocation_test = "bad\0path.db";      // not a SqliteException, so the integrity check lets it through

            var ex = Record.Exception(() => StartupTasks.RunDeferred(DateTime.Now));

            Assert.Null(ex);
        }
        finally
        {
            GlobalConfig.dbLocation_test = goodPath;
        }

        Assert.Equal(before + 1, LoggedCount("Deferred start-up work failed"));
        Assert.Null(StartupTasks.IntegrityProblem);
    }

    [Fact]
    public void RunDeferred_reports_a_healthy_database()
    {
        using var db = TestDatabase.Create();
        using var aside = new BackupsSetAside();
        BackupService.Settings.AutomaticBackups = false;

        StartupTasks.RunDeferred(DateTime.Now);

        Assert.Null(StartupTasks.IntegrityProblem);
        Assert.Empty(BackupService.GetBackups());
    }

    [Fact]
    public void RunDeferred_takes_the_scheduled_backup_when_due()
    {
        using var db = TestDatabase.Create();
        using var aside = new BackupsSetAside();
        BackupService.Settings.AutomaticBackups = true;

        StartupTasks.RunDeferred(DateTime.Now);

        var backup = Assert.Single(BackupService.GetBackups());
        Assert.True(backup.IsAutomatic);
        Assert.Null(StartupTasks.IntegrityProblem);
    }

    [Fact]
    public async Task Two_backups_at_once_both_complete()
    {
        using var db = TestDatabase.Create();
        using var aside = new BackupsSetAside();
        var now = DateTime.Now;
        var token = TestContext.Current.CancellationToken;

        var backups = await Task.WhenAll(
            Task.Run(() => BackupService.CreateBackup(BackupService.ManualPrefix, now), token),
            Task.Run(() => BackupService.CreateBackup(BackupService.ManualPrefix, now), token));

        Assert.NotEqual(backups[0].Path, backups[1].Path);
        Assert.All(backups, b => Assert.Equal("ok", QuickCheck(b.Path)));
    }
}
