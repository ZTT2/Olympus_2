using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>Automatic backups, restoring, the rolling log and the crash handler's draft saving.</summary>
public class BackupAndLogTests
{
    /// <summary>Every test starts with an empty Backups folder and default settings (the folder is shared by the run).</summary>
    private static void ResetBackups(int keep = 10, int intervalHours = 24)
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        BackupService.Settings.AutomaticBackups = true;
        BackupService.Settings.BackupOnExit = true;
        BackupService.Settings.KeepCount = keep;
        BackupService.Settings.IntervalHours = intervalHours;
    }

    private static Sites AddSite(string name)
    {
        EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = "S"
        });
        return EquipmentManager.GetSites().Single(s => s.Name == name);
    }

    [Fact]
    public void An_automatic_backup_is_made_when_due_and_old_ones_are_pruned()
    {
        using var db = TestDatabase.Create();
        ResetBackups(keep: 3);
        try
        {
            var start = new DateTime(2026, 3, 1, 9, 0, 0);

            Assert.True(BackupService.IsDue(start));                                       // none yet
            Assert.NotNull(BackupService.RunScheduledBackup(start));
            Assert.Null(BackupService.RunScheduledBackup(start.AddHours(2)));              // not due again yet
            Assert.NotNull(BackupService.RunScheduledBackup(start.AddHours(25)));

            for (var i = 2; i <= 5; i++) BackupService.CreateBackup(BackupService.AutomaticPrefix, start.AddDays(i));
            BackupService.CreateBackup(BackupService.ManualPrefix, start);
            BackupService.Prune();

            var backups = BackupService.GetBackups();
            Assert.Equal(3, backups.Count(b => b.IsAutomatic));                            // the newest three
            Assert.Equal(start.AddDays(5), backups.First(b => b.IsAutomatic).Created);
            Assert.Single(backups, b => b.Kind == "Manual");                               // manual backups are never pruned

            BackupService.Settings.AutomaticBackups = false;
            Assert.False(BackupService.IsDue(start.AddYears(1)));
        }
        finally
        {
            ResetBackups();
        }
    }

    [Fact]
    public void The_exit_backup_is_only_made_when_the_database_changed()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            BackupService.CreateBackup(BackupService.AutomaticPrefix, DateTime.Now.AddMinutes(5));
            Assert.Null(BackupService.RunExitBackup(DateTime.Now.AddMinutes(6)));         // nothing changed since

            ResetBackups();
            BackupService.CreateBackup(BackupService.AutomaticPrefix, DateTime.Now.AddMinutes(-5));
            AddSite("Changed Site");
            Assert.NotNull(BackupService.RunExitBackup(DateTime.Now));

            BackupService.Settings.BackupOnExit = false;
            AddSite("Changed Again");
            Assert.Null(BackupService.RunExitBackup(DateTime.Now.AddMinutes(1)));
        }
        finally
        {
            ResetBackups();
        }
    }

    /// <summary>
    /// A commit in WAL mode stays in the <c>-wal</c> file until a checkpoint: the main file keeps an old time (a copied database keeps
    /// its source's), and the exit backup still sees the change (it failed when the run reached this test 5 minutes after the template
    /// database was built).
    /// </summary>
    [Fact]
    public void The_exit_backup_sees_a_change_still_in_the_write_ahead_log()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            var path = GlobalConfig.currentDBPath;
            File.SetLastWriteTime(path, DateTime.Now.AddMinutes(-60));   // the main file last written an hour ago
            BackupService.CreateBackup(BackupService.AutomaticPrefix, DateTime.Now.AddMinutes(-5));
            AddSite("Changed In The Log");

            Assert.True(File.Exists(path + "-wal"), "the change is not in the write-ahead log");
            Assert.True(File.GetLastWriteTime(path) < DateTime.Now.AddMinutes(-30), "the main file was written (checkpointed): not the case under test");
            Assert.NotNull(BackupService.RunExitBackup(DateTime.Now));
        }
        finally
        {
            ResetBackups();
        }
    }

    /// <summary>
    /// After the backup nothing is written, only read (pooled and fresh connections): neither file's time moves, so the exit makes no
    /// backup (the <c>-wal</c> time must not make one on every exit).
    /// </summary>
    [Fact]
    public void Reading_the_database_after_the_last_backup_makes_no_exit_backup()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            var path = GlobalConfig.currentDBPath;
            AddSite("Written Before The Backup");
            // A minute ahead: the write above can be less than 0.1 ms before "now", too close to compare with a file's time.
            // That a read moves neither file's time is checked exactly below.
            BackupService.CreateBackup(BackupService.AutomaticPrefix, DateTime.Now.AddMinutes(1));
            var (dbTime, walTime) = (File.GetLastWriteTime(path), File.GetLastWriteTime(path + "-wal"));

            Thread.Sleep(50);   // a write now would show as a later time (NTFS keeps 100 ns)
            Assert.Contains(EquipmentManager.GetSites(), s => s.Name == "Written Before The Backup");   // pooled connections
            Assert.NotEmpty(EquipmentManager.GetSites());
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM Sites";
                Assert.True(Convert.ToInt64(cmd.ExecuteScalar()) > 0);
            }

            Assert.Equal(dbTime, File.GetLastWriteTime(path));
            Assert.Equal(walTime, File.GetLastWriteTime(path + "-wal"));
            Assert.Null(BackupService.RunExitBackup(DateTime.Now.AddMinutes(2)));
        }
        finally
        {
            ResetBackups();
        }
    }

    [Fact]
    public void Backups_are_checked_before_they_are_restored()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            db.AddSiteAndUnit();
            var good = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now);
            var check = BackupService.Validate(good.Path);
            Assert.True(check.IsValid, check.Message);
            Assert.Contains("1 sites, 1 units", check.Message);

            var garbage = Path.Combine(TestEnvironment.Root, $"not-a-db {Guid.NewGuid():N}.db");
            File.WriteAllText(garbage, "this is not a database");
            Assert.False(BackupService.Validate(garbage).IsValid);

            var empty = Path.Combine(TestEnvironment.Root, $"empty {Guid.NewGuid():N}.db");
            File.WriteAllBytes(empty, Array.Empty<byte>());
            Assert.Contains("empty", BackupService.Validate(empty).Message);

            var other = Path.Combine(TestEnvironment.Root, $"other {Guid.NewGuid():N}.db");
            using (var c = new SqliteConnection(TestEnvironment.ConnectionStringFor(other)))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "CREATE TABLE Something (ID INTEGER)";
                cmd.ExecuteNonQuery();
            }

            Assert.Contains("isn't an Olympus database", BackupService.Validate(other).Message);
            Assert.False(BackupService.Validate(Path.Combine(TestEnvironment.Root, "missing.db")).IsValid);
            Assert.Throws<InvalidOperationException>(() => BackupService.Restore(garbage, DateTime.Now));
        }
        finally
        {
            ResetBackups();
        }
    }

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void Restoring_replaces_the_database_and_keeps_a_copy_of_the_old_one()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        AddSite("Before Backup");
        var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
        AddSite("After Backup");

        var raised = false;
        EventHandler handler = (_, _) => raised = true;
        BackupService.DatabaseRestored += handler;
        try
        {
            var safety = BackupService.Restore(backup.Path, DateTime.Now);

            var names = EquipmentManager.GetSites().Select(s => s.Name).ToList();
            Assert.Contains("Before Backup", names);
            Assert.DoesNotContain("After Backup", names);
            Assert.True(raised);
            Assert.True(safety.IsBeforeRestore);
            Assert.Contains("2 sites", BackupService.Validate(safety.Path).Message);   // the replaced database, kept

            // The restored database is upgraded to the current schema.
            using var connection = db.Open();
            Assert.True(Db.HasColumn(connection, "Units", "TestIntervalMonths"));
        }
        finally
        {
            BackupService.DatabaseRestored -= handler;
            ResetBackups();
        }
    }

    [AvaloniaFact]
    public void Restore_clears_the_integrity_warning()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        var before = StartupTasks.IntegrityProblem;
        try
        {
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            StartupTasks.IntegrityProblem = "x";

            BackupService.Restore(backup.Path, DateTime.Now);

            Assert.Null(StartupTasks.IntegrityProblem);
        }
        finally
        {
            StartupTasks.IntegrityProblem = before;
            ResetBackups();
        }
    }

    [Fact]
    public void Backup_settings_are_saved_and_kept_within_limits()
    {
        ResetBackups();
        try
        {
            BackupService.Settings.KeepCount = 0;
            BackupService.Settings.IntervalHours = 5000;
            Assert.True(BackupService.SaveSettings());
            BackupService.ReloadSettings();
            Assert.Equal(1, BackupService.Settings.KeepCount);
            Assert.Equal(24 * 31, BackupService.Settings.IntervalHours);
        }
        finally
        {
            BackupService.Settings.KeepCount = 10;
            BackupService.Settings.IntervalHours = 24;
            BackupService.SaveSettings();
        }
    }

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1536L, "1.5 KB")]
    [InlineData(5L * 1024 * 1024, "5 MB")]
    public void File_sizes_are_formatted_in_bytes_kb_and_mb(long bytes, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { Assert.Equal(expected, BackupService.FormatSize(bytes)); }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }

    [AvaloniaFact]
    public void The_admin_page_lists_backups_and_makes_one_on_request()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        ResetBackups();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var admin = new AdminViewModel();
            admin.SelectedTab = AdminViewModel.BackupsTab;   // read when the tab opens (ADM-09)
            Assert.False(admin.HasBackups);
            Assert.Contains("No automatic backup yet", admin.BackupSummary);

            admin.BackupNowCommand.Execute(null);
            Assert.True(admin.HasBackups);
            Assert.Equal("Manual", admin.SelectedBackup?.Kind);

            admin.KeepCount = 20;
            BackupService.ReloadSettings();
            Assert.Equal(20, BackupService.Settings.KeepCount);
            admin.SelectedTab = AdminViewModel.PracticeTab;
            Assert.Equal(Modalities.All.Length, admin.Intervals.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            ResetBackups();
            BackupService.SaveSettings();
        }
    }

    [Fact]
    public void The_log_writes_daily_files_and_removes_old_ones()
    {
        Directory.CreateDirectory(LogService.Folder);
        var old = Path.Combine(LogService.Folder, LogService.FileNameFor(DateTime.Today.AddDays(-LogService.DaysToKeep - 3)));
        var recent = Path.Combine(LogService.Folder, LogService.FileNameFor(DateTime.Today.AddDays(-2)));
        File.WriteAllText(old, "old");
        File.WriteAllText(recent, "recent");

        Assert.True(LogService.Prune(DateTime.Now) >= 1);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));

        var marker = $"marker {Guid.NewGuid():N}";
        LogService.Error(marker, new InvalidOperationException("boom"));
        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var text = new StreamReader(stream).ReadToEnd();
        Assert.Contains($"[ERROR] {marker}", text);
        Assert.Contains("InvalidOperationException: boom", text);
        Assert.Contains(LogService.CurrentFile, LogService.Files());
    }

    [Fact]
    public void The_crash_handler_saves_the_registered_draft()
    {
        var owner = new object();
        var calls = 0;
        CrashHandler.RegisterDraftSaver(owner, () => { calls++; return "the open test"; });
        CrashHandler.UnregisterDraftSaver(new object());                 // someone else's: ignored
        Assert.Equal("the open test", CrashHandler.TrySaveDraft());
        Assert.Contains("saved as a draft (the open test)", CrashHandler.MessageFor(new Exception("x"), "the open test"));

        CrashHandler.RegisterDraftSaver(owner, () => throw new InvalidOperationException("can't"));
        Assert.Null(CrashHandler.TrySaveDraft());                           // a failing save is logged, not thrown

        CrashHandler.UnregisterDraftSaver(owner);
        Assert.False(CrashHandler.HasDraftSaver);
        Assert.Null(CrashHandler.TrySaveDraft());
        Assert.Equal(1, calls);
    }

    [AvaloniaFact]
    public void An_open_test_is_saved_as_a_draft_after_an_error_but_a_completed_one_is_left_alone()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        var dialog = new DialogManager();

        var editor = new TestSessionEditorViewModel(dialog, site, unit, protocol);
        editor.Tests.Single(t => t.Definition.Id == "hvl").Inputs[0].Value = "3.1";
        Assert.NotNull(CrashHandler.TrySaveDraft());
        Assert.NotNull(editor.SaveDraftAfterError());                     // a second save updates the same draft
        var sessions = TestManager.GetSessions(unit.id!.Value);
        var draft = Assert.Single(sessions);
        Assert.Equal(TestSession.Draft, draft.Status);

        editor.CompleteCommand.Execute(null);                              // completes that draft, no duplicate
        Assert.Equal(TestSession.Complete, Assert.Single(TestManager.GetSessions(unit.id!.Value)).Status);
        Assert.False(CrashHandler.HasDraftSaver);                          // unregistered once saved

        var completed = TestManager.GetSession(draft.Id!.Value)!;
        var reopened = new TestSessionEditorViewModel(dialog, site, unit, protocol, completed);
        Assert.Null(reopened.SaveDraftAfterError());
        Assert.Equal(TestSession.Complete, TestManager.GetSession(draft.Id!.Value)!.Status);
        reopened.CancelCommand.Execute(null);
    }

    // ------------------------------------------------------------------ the backup target guard (A14-01, A14-02)

    /// <summary>The file's bytes, read so a database open elsewhere doesn't block it.</summary>
    private static byte[] ReadBytes(string path)
    {
        SqliteConnection.ClearAllPools();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A new empty folder for one test's backup targets.</summary>
    private static string NewTargetFolder()
    {
        var folder = Path.Combine(TestEnvironment.Root, "target_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string[] PartialFiles(string folder) => Directory.GetFiles(folder, "*.partial*");

    [Fact]
    public void Backing_up_onto_the_live_database_is_refused_and_leaves_it_unchanged()
    {
        using var db = TestDatabase.Create();
        AddSite("Live Site");
        var live = GlobalConfig.currentDBPath;
        var before = ReadBytes(live);

        var error = Assert.Throws<InvalidOperationException>(() => BackupService.BackupTo(live));

        Assert.Equal("That is the database Olympus is using now. Choose another file name or folder.", error.Message);
        Assert.Equal(before, ReadBytes(live));
    }

    [Fact]
    public void The_live_database_is_recognised_through_dots_letter_case_and_its_wal_files()
    {
        using var db = TestDatabase.Create();
        var live = GlobalConfig.currentDBPath;
        var folder = Path.GetDirectoryName(live)!;
        var name = Path.GetFileName(live);
        var before = ReadBytes(live);

        var variants = new[]
        {
            Path.Combine(folder, "sub", "..", name),
            Path.Combine(folder, name.ToUpperInvariant()),
            live + "-wal",
            live + "-shm",
            live + "-journal",
        };
        foreach (var variant in variants)
        {
            Assert.True(BackupService.IsLiveDatabaseFile(variant), variant);
            Assert.Throws<InvalidOperationException>(() => BackupService.BackupTo(variant));
        }

        Assert.Equal(before, ReadBytes(live));
        Assert.False(BackupService.IsLiveDatabaseFile(Path.Combine(folder, "another.db")));
        Assert.False(BackupService.IsLiveDatabaseFile(Path.Combine(BackupService.Folder, "Olympus backup x.db")));
    }

    [Fact]
    public void Backing_up_through_a_symbolic_link_to_the_live_folder_is_refused()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating a symbolic link needs special rights on Windows.");
        using var db = TestDatabase.Create();
        var live = GlobalConfig.currentDBPath;
        var link = Path.Combine(TestEnvironment.Root, "link_" + Guid.NewGuid().ToString("N"));
        Directory.CreateSymbolicLink(link, Path.GetDirectoryName(live)!);
        try
        {
            var before = ReadBytes(live);
            Assert.Throws<InvalidOperationException>(() => BackupService.BackupTo(Path.Combine(link, Path.GetFileName(live))));
            Assert.Equal(before, ReadBytes(live));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void A_backup_that_fails_after_the_copy_leaves_the_old_file_and_no_partial_file()
    {
        using var db = TestDatabase.Create();
        var folder = NewTargetFolder();
        var target = Path.Combine(folder, "kept.db");
        BackupService.BackupTo(target);
        var before = ReadBytes(target);
        AddSite("Added After First Backup");

        string? seen = null;
        var existedWhenCalled = false;
        BackupService.AfterPartialWrittenForTests = partial =>
        {
            seen = partial;
            existedWhenCalled = File.Exists(partial);
            throw new IOException("simulated failure");
        };
        try
        {
            Assert.Throws<IOException>(() => BackupService.BackupTo(target));
        }
        finally
        {
            BackupService.AfterPartialWrittenForTests = null;
        }

        Assert.NotNull(seen);
        Assert.True(existedWhenCalled);
        Assert.EndsWith(".partial", seen);
        Assert.Equal(before, ReadBytes(target));
        Assert.Empty(PartialFiles(folder));
    }

    [Fact]
    public void A_target_with_a_wal_file_beside_it_is_refused_and_the_wal_file_is_kept()
    {
        using var db = TestDatabase.Create();
        var folder = NewTargetFolder();
        var target = Path.Combine(folder, "open elsewhere.db");
        var wal = target + "-wal";
        File.WriteAllText(wal, "log");

        Assert.Throws<InvalidOperationException>(() => BackupService.BackupTo(target));

        Assert.True(File.Exists(wal));
        Assert.Equal("log", File.ReadAllText(wal));
        Assert.False(File.Exists(target));
        Assert.Empty(PartialFiles(folder));
    }

    [Fact]
    public void A_file_that_is_not_a_database_is_never_overwritten_but_a_backup_or_empty_file_is()
    {
        using var db = TestDatabase.Create();
        var folder = NewTargetFolder();

        var json = Path.Combine(folder, "settings.json");
        File.WriteAllText(json, "{ \"keep\": true }");
        var before = ReadBytes(json);
        Assert.Throws<InvalidOperationException>(() => BackupService.BackupTo(json));
        Assert.Equal(before, ReadBytes(json));
        Assert.Empty(PartialFiles(folder));

        var empty = Path.Combine(folder, "empty.db");
        File.WriteAllBytes(empty, Array.Empty<byte>());
        BackupService.BackupTo(empty);
        Assert.True(BackupService.Validate(empty).IsValid);

        var backup = Path.Combine(folder, "backup.db");
        BackupService.BackupTo(backup);
        AddSite("In The Second Backup");
        BackupService.BackupTo(backup);
        using var copy = new SqliteConnection(TestEnvironment.ConnectionStringFor(backup));
        copy.Open();
        using var cmd = copy.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Sites WHERE SiteName = 'In The Second Backup'";
        Assert.Equal(1L, cmd.ExecuteScalar());
        Assert.Empty(PartialFiles(folder));
    }

    [Fact]
    public void A_backup_into_the_Backups_folder_still_works()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            AddSite("Backed Up");
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now);

            Assert.True(File.Exists(backup.Path));
            Assert.True(BackupService.Validate(backup.Path).IsValid);
            Assert.Empty(PartialFiles(BackupService.Folder));
        }
        finally
        {
            ResetBackups();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Wrong_file_times_never_make_the_clean_up_delete_the_newest_backups(bool reversed)
    {
        using var db = TestDatabase.Create();
        ResetBackups(keep: 2);
        try
        {
            Directory.CreateDirectory(BackupService.Folder);
            var copied = new DateTime(2026, 12, 15, 12, 0, 0);
            string Name(int day) => $"Olympus auto 2026-12-0{day} 090000.db";
            for (var day = 1; day <= 5; day++)
            {
                var path = Path.Combine(BackupService.Folder, Name(day));
                File.WriteAllText(path, "x");
                File.SetLastWriteTime(path, reversed ? copied.AddMinutes(-day) : copied);   // the oldest has the newest file time
            }

            BackupService.Prune();

            var left = BackupService.GetBackups().Select(b => b.FileName).ToList();
            Assert.Equal([Name(5), Name(4)], left.Take(2));
            Assert.Equal(reversed ? 4 : 2, left.Count);   // reversed: the two that the file times call new stay as well
        }
        finally
        {
            ResetBackups();
        }
    }

    [Fact]
    public void A_later_file_time_or_name_never_holds_back_a_backup()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            var now = new DateTime(2026, 12, 15, 12, 0, 0);
            var old = BackupService.CreateBackup(BackupService.AutomaticPrefix, now.AddDays(-3));
            File.SetLastWriteTime(old.Path, now);   // copied here today
            Assert.True(BackupService.IsDue(now));
            File.Delete(old.Path);
            var east = BackupService.CreateBackup(BackupService.AutomaticPrefix, now.AddHours(3));   // made in another time zone
            File.SetLastWriteTime(east.Path, now.AddDays(-2));
            Assert.True(BackupService.IsDue(now));
        }
        finally
        {
            ResetBackups();
        }
    }

    [Fact]
    public void Pruning_removes_old_partial_files_and_keeps_fresh_ones()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            Directory.CreateDirectory(BackupService.Folder);
            var old = Path.Combine(BackupService.Folder, "Olympus backup old.db.aaaa.partial");
            var fresh = Path.Combine(BackupService.Folder, "Olympus backup new.db.bbbb.partial");
            File.WriteAllText(old, "x");
            File.WriteAllText(fresh, "x");
            File.SetLastWriteTime(old, DateTime.Now.AddHours(-2));

            BackupService.Prune();

            Assert.False(File.Exists(old));
            Assert.True(File.Exists(fresh));
        }
        finally
        {
            ResetBackups();
        }
    }
}
