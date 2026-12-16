using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>
/// A practice that was used before and whose database file is gone or empty (Q86): never a new empty one in silence, and no backup that
/// was made before is deleted after an empty start. Every folder here is a temporary one.
/// </summary>
public sealed class MissingDatabaseTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 0, 0);
    private readonly (string Folder, string Database, DatabaseKey? Key) _before = (GlobalConfig.appFolder, GlobalConfig.dbLocation_test, GlobalConfig.databaseKey);
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "gone_" + Guid.NewGuid().ToString("N")[..8]);
    private InMemorySecrets _secrets = new();

    public MissingDatabaseTests()
    {
        Directory.CreateDirectory(_folder);
        Forget();
        GlobalConfig.appFolder = _folder;
        GlobalConfig.dbLocation_test = Database;
    }

    public void Dispose()
    {
        Forget();
        GlobalConfig.currentUser = null;
        (GlobalConfig.appFolder, GlobalConfig.dbLocation_test, GlobalConfig.databaseKey) = _before;
        Directory.Delete(_folder, recursive: true);
    }

    private string Database => Path.Combine(_folder, "Olympus2_Test.db");

    private static void Forget()
    {
        SqliteConnection.ClearAllPools();
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
    }

    private DatabaseLockState Start() => DatabaseEncryption.Prepare(_secrets, Now);

    /// <summary>An installation in use: a stored key, a database with one site and one backup. Then its database goes.</summary>
    private string UsedAndLost(bool emptyFile = false)
    {
        Assert.Equal(DatabaseLockState.Ready, Start());
        DatabaseSchema.EnsureCreated(false);
        DatabaseEncryption.MarkUsed();
        Db.Execute("INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode) VALUES ('Mercy Hospital', 'Mercy Hospital', '', '', '', '', 'MER')");
        var backup = BackupService.CreateBackup(BackupService.AutomaticPrefix, Now.AddDays(-1)).Path;
        Forget();
        File.Delete(Database);
        File.Delete(Database + "-wal");
        File.Delete(Database + "-shm");
        if (emptyFile) File.WriteAllText(Database, "");
        return backup;
    }

    [Fact]
    public void A_real_first_start_is_as_it_was()
    {
        Assert.Equal(DatabaseLockState.Ready, Start());
        Assert.False(DatabaseEncryption.IsMissing);
        Assert.Null(DatabaseEncryption.StartedEmptyAt);
        DatabaseSchema.EnsureCreated(false);
        Assert.Single(UserManager.GetUsers());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_key_and_no_database_stops_and_makes_nothing(bool emptyFile)
    {
        UsedAndLost(emptyFile);

        Assert.Equal(DatabaseLockState.Missing, Start());

        Assert.True(DatabaseEncryption.IsMissing);
        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(GlobalConfig.databaseKey);
        Assert.ThrowsAny<SqliteException>(() => EquipmentManager.GetSites());   // whatever asks, no file is made
        Assert.Equal(emptyFile, File.Exists(Database));
        Assert.Null(BackupService.RunExitBackup(Now));
        Assert.Null(BackupService.RunScheduledBackup(Now));
    }

    [Fact]
    public void A_lost_key_an_older_state_file_and_a_backup_alone_stop_too()
    {
        // The key can't be read any more (another Windows account): the state file says that it was used.
        var backup = UsedAndLost();
        _secrets = new InMemorySecrets();
        Assert.Equal(DatabaseLockState.Missing, Start());
        Forget();

        // The state file of a version before 2.101.0.
        File.Delete(backup);
        var state = Path.Combine(_folder, DatabaseEncryption.StateFileName);
        foreach (var path in new[] { state, state + ".bak" }) File.WriteAllText(path, """{"InstallationId":"abc","RecoveryKeySaved":true}""");
        Assert.Equal(DatabaseLockState.Missing, Start());
        Forget();

        // Only a backup is left.
        File.Delete(state);
        File.Delete(state + ".bak");
        File.WriteAllText(Path.Combine(BackupService.Folder, "Olympus backup 2026-12-01 090000.db"), "x");
        Assert.Equal(DatabaseLockState.Missing, Start());
    }

    [Fact]
    public void A_key_store_that_refused_at_the_first_start_does_not_count_as_used()
    {
        File.WriteAllText(Path.Combine(_folder, DatabaseEncryption.StateFileName), """{"InstallationId":"abc","RecoveryKeySaved":false,"WasUsed":false}""");
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    [Fact]
    public void A_stored_key_without_a_database_that_was_ever_made_is_still_a_first_start()
    {
        Assert.Equal(DatabaseLockState.Ready, Start());   // the key is stored; making the tables then failed
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
        DatabaseSchema.EnsureCreated(false);
        DatabaseEncryption.MarkUsed();
        Forget();
        File.Delete(Database);
        Assert.Equal(DatabaseLockState.Missing, Start());
    }

    [Theory]
    [InlineData("copied")]
    [InlineData("logs aside")]
    public void A_database_and_its_log_that_come_back_during_the_restore_stay_as_they_are(string moment)
    {
        var backup = UsedAndLost(emptyFile: true);
        if (moment == "logs aside") File.WriteAllText(Database + "-wal", "the last changes");
        Assert.Equal(DatabaseLockState.Missing, Start());
        DatabaseEncryption.AtStep = step =>
        {
            if (step != moment) return;
            File.WriteAllText(Database, "the real one");
            if (moment == "copied") File.WriteAllText(Database + "-wal", "the last changes");
        };
        try
        {
            Assert.NotNull(DatabaseEncryption.RestoreMissing(backup, null, Now, out _));
        }
        finally
        {
            DatabaseEncryption.AtStep = null;
        }

        Assert.Equal("the real one", File.ReadAllText(Database));
        Assert.Equal("the last changes", File.ReadAllText(Database + "-wal"));
        Assert.True(DatabaseEncryption.IsMissing);   // nothing opens it before a new start
        Assert.Equal([Path.GetFileName(Database), Path.GetFileName(Database) + "-wal"],
            Directory.GetFiles(_folder, Path.GetFileName(Database) + "*").Select(Path.GetFileName).Order());
    }

    [Fact]
    public void A_log_that_comes_back_with_the_database_is_not_written_over_by_the_one_put_aside()
    {
        var backup = UsedAndLost();
        File.WriteAllText(Database + "-wal", "older");
        Start();
        DatabaseEncryption.AtStep = step =>
        {
            if (step != "logs aside") return;
            File.WriteAllText(Database, "the real one");
            File.WriteAllText(Database + "-wal", "the last changes");
        };
        try
        {
            Assert.NotNull(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, "hash", Now));
            Assert.Null(DatabaseEncryption.StartedEmptyAt);
        }
        finally
        {
            DatabaseEncryption.AtStep = null;
        }
        Assert.Equal("the last changes", File.ReadAllText(Database + "-wal"));
        Assert.Equal("older", File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, "*-wal.kept*"))));
        Assert.True(File.Exists(backup));
    }

    [AvaloniaFact]
    public void A_database_that_another_program_holds_locks_Olympus_with_a_message_and_opens_at_the_next_start()
    {
        Start();
        DatabaseSchema.EnsureCreated(false);
        Forget();
        var wait = DatabaseEncryption.BusyWait;
        DatabaseEncryption.BusyWait = TimeSpan.FromMilliseconds(1);
        try
        {
            using (new FileStream(Database, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Equal(DatabaseLockState.Locked, Start());
                Assert.True(DatabaseEncryption.IsFileBusy);
                Assert.False(DatabaseEncryption.IsMissing);
                Assert.Null(GlobalConfig.databaseKey);
                var page = new UnlockDatabaseViewModel();
                Assert.Equal("Another program is using the database file. Close it and start Olympus again.", page.Description);
                Assert.False(page.AsksForKey);
                Assert.False(page.UnlockCommand.CanExecute(null));
                var view = new Olympus_2.Views.UnlockDatabaseView { DataContext = page };
                var window = TestSupport.TestWindows.Show(view, 1000, 800);
                Assert.False(view.FindControl<TextBox>("RecoveryKeyBox")!.IsEffectivelyVisible);
                window.Close();
            }
            Forget();
            Assert.Equal(DatabaseLockState.Ready, Start());
            Assert.False(DatabaseEncryption.IsFileBusy);
        }
        finally
        {
            DatabaseEncryption.BusyWait = wait;
        }
    }

    [Fact]
    public void A_program_that_lets_go_soon_does_not_stop_the_start()
    {
        Start();
        DatabaseSchema.EnsureCreated(false);
        Forget();
        var held = new FileStream(Database, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var timer = new Timer(_ => held.Dispose(), null, 350, Timeout.Infinite);
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    [Fact]
    public void Backups_go_by_the_date_in_their_name_and_not_by_the_time_of_the_file()
    {
        Directory.CreateDirectory(BackupService.Folder);
        string Put(string name, DateTime written)
        {
            var path = Path.Combine(BackupService.Folder, name);
            File.WriteAllText(path, "x");
            File.SetLastWriteTime(path, written);
            return path;
        }
        // Reversed, equal, and a name without a date.
        Put("Olympus auto 2026-12-14 181203.db", Now.AddDays(-9));
        Put("Olympus backup 2026-12-01 090000.db", Now);
        Put("Olympus auto 2026-12-02 090000.db", Now);
        Put("from the old laptop.db", new DateTime(2026, 12, 3, 8, 0, 0));
        Put("Olympus before upgrade Olympus 2025-01-01 000000 2026-11-30 070000 (2).db", Now);

        Assert.Equal(DatabaseLockState.Missing, Start());
        var page = new MissingDatabaseViewModel();
        Assert.Equal(["Olympus auto 2026-12-14 181203.db", "from the old laptop.db", "Olympus auto 2026-12-02 090000.db", "Olympus backup 2026-12-01 090000.db",
            "Olympus before upgrade Olympus 2025-01-01 000000 2026-11-30 070000 (2).db"], page.Backups.Select(b => b.FileName));
        Assert.Equal("Olympus auto 2026-12-14 181203.db", page.SelectedBackup!.FileName);
        Assert.Equal(new DateTime(2026, 12, 14, 18, 12, 3), page.SelectedBackup.Created);
        Assert.EndsWith("(file date)", page.Backups[1].CreatedDisplay);
        Assert.All(page.Backups.Where((_, i) => i != 1), b => Assert.DoesNotContain("file date", b.CreatedDisplay));
    }

    [Fact]
    public void A_backup_goes_back_in_place_and_the_log_of_the_lost_file_does_not_run_into_it()
    {
        var backup = UsedAndLost();
        File.WriteAllText(Database + "-wal", "the last changes");
        Assert.Equal(DatabaseLockState.Missing, Start());
        var before = File.ReadAllBytes(backup);

        Assert.Null(DatabaseEncryption.RestoreMissing(backup, null, Now, out _));
        DatabaseSchema.EnsureCreated(false);
        DatabaseEncryption.ContinueAfterMissing();

        Assert.False(DatabaseEncryption.IsLocked);
        Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).Name);
        Assert.Equal(before, File.ReadAllBytes(backup));
        Assert.Single(Directory.GetFiles(_folder, "Olympus2_Test.db-wal.kept*"));
        Assert.Contains(AuditTrail.Recent(), e => e.Entity == BackupService.RestoreEntity);
        Assert.Null(DatabaseEncryption.StartedEmptyAt);
    }

    [Fact]
    public void A_backup_of_a_lost_key_opens_with_the_recovery_key_which_becomes_the_key()
    {
        var backup = UsedAndLost();
        Start();
        Assert.Null(DatabaseEncryption.RestoreMissing(backup, null, Now, out _));
        var recovery = DatabaseEncryption.CurrentRecoveryKey();
        Forget();
        File.Delete(Database);
        _secrets = new InMemorySecrets();
        Assert.Equal(DatabaseLockState.Missing, Start());

        Assert.NotNull(DatabaseEncryption.RestoreMissing(backup, null, Now, out var needsKey));
        Assert.True(needsKey);
        Assert.NotNull(DatabaseEncryption.RestoreMissing(backup, DatabaseKey.Create().ToRecoveryKey(), Now, out needsKey));
        Assert.True(needsKey);
        Assert.True(DatabaseEncryption.IsMissing);
        Assert.False(File.Exists(Database));

        Assert.Null(DatabaseEncryption.RestoreMissing(backup, recovery, Now, out _));
        Assert.Equal(recovery, DatabaseEncryption.CurrentRecoveryKey());
    }

    [Fact]
    public void A_file_that_came_back_is_never_written_over()
    {
        var backup = UsedAndLost();
        Start();
        File.WriteAllText(Database, "the real one");
        Assert.NotNull(DatabaseEncryption.RestoreMissing(backup, null, Now, out _));
        Assert.NotNull(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, "hash", Now));
        Assert.Equal("the real one", File.ReadAllText(Database));
    }

    [Fact]
    public void After_an_empty_start_no_automatic_backup_pushes_an_older_one_out()
    {
        var backup = UsedAndLost();
        Start();
        Assert.NotNull(DatabaseEncryption.StartEmpty("start empty", "hash", Now));   // the word as it is written
        Assert.True(DatabaseEncryption.IsMissing);

        var hash = Olympus.Sync.Contracts.PasswordHasher.Hash("north horse", 1000);
        Assert.Null(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, hash, Now));
        Forget();   // Olympus ended here: the question comes again, and the password still waits
        Assert.Equal(DatabaseLockState.Missing, Start());
        Assert.Equal(hash, DatabaseEncryption.NewAdministratorPasswordHash());
        Assert.Null(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, hash, Now));
        DatabaseSchema.EnsureCreated(false, DatabaseEncryption.NewAdministratorPasswordHash());
        DatabaseEncryption.ForgetNewAdministratorPassword();
        Assert.Null(DatabaseEncryption.NewAdministratorPasswordHash());
        Assert.NotNull(UserManager.Authenticate("Admin", "north horse", recordSignIn: false));
        Assert.Null(UserManager.Authenticate("Admin", EquipmentManager.DefaultAdminPassword, recordSignIn: false));
        Directory.CreateDirectory(DatabaseEncryption.BeforeEncryptionFolder);
        var plain = Path.Combine(DatabaseEncryption.BeforeEncryptionFolder, DatabaseEncryption.BeforeEncryptionPrefix + "2026-01-01 080000.db");
        File.WriteAllText(plain, "x");
        Assert.Equal(0, DatabaseEncryption.PruneBeforeEncryptionCopies(Now));   // it can be all that is left
        Assert.True(File.Exists(plain));
        Assert.True(DatabaseEncryption.KeepsPlainCopies);
        BackupService.Restore(BackupService.CreateBackup(BackupService.ManualPrefix, Now).Path, Now);
        Assert.Equal(1, DatabaseEncryption.PruneBeforeEncryptionCopies(Now));   // a backup was restored: the normal clean-up again
        Assert.Empty(EquipmentManager.GetSites());

        var keep = BackupService.Settings.KeepCount;
        try
        {
            BackupService.Settings.KeepCount = 2;
            for (var day = 1; day <= 5; day++) Assert.NotNull(BackupService.RunScheduledBackup(Now.AddDays(day)));
            Assert.True(File.Exists(backup));
            Assert.Equal(3, BackupService.GetBackups().Count(b => b.IsAutomatic));   // the old one and the two newest

            // Also after another start.
            Forget();
            Assert.Equal(DatabaseLockState.Ready, Start());
            Assert.Equal(Now, DatabaseEncryption.StartedEmptyAt);
            Assert.NotNull(BackupService.RunScheduledBackup(Now.AddDays(9)));
            Assert.True(File.Exists(backup));
        }
        finally
        {
            BackupService.Settings.KeepCount = keep;
        }
    }

    [Fact]
    public void A_waiting_administrator_password_is_used_once_and_only_by_the_start_it_was_given_for()
    {
        var backup = UsedAndLost();
        Start();
        Assert.Null(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, "first", Now));
        Assert.Equal("first", DatabaseEncryption.NewAdministratorPasswordHash());

        // Another practice has a folder, an id and a secret store of its own; here even the same store.
        var state = Path.Combine(_folder, DatabaseEncryption.StateFileName);
        var own = File.ReadAllText(state);
        void Restart(string text)
        {
            Forget();
            foreach (var path in new[] { state, state + ".bak" }) File.WriteAllText(path, text);
            Start();
        }
        var json = System.Text.Json.JsonDocument.Parse(own).RootElement;
        Restart(own.Replace(json.GetProperty("InstallationId").GetString()!, "another"));
        Assert.Null(DatabaseEncryption.NewAdministratorPasswordHash());

        // A later empty start whose password was not stored.
        Restart(own.Replace(json.GetProperty("StartedEmptyAt").GetString()!, "2026-12-16T10:00:00"));
        Assert.Null(DatabaseEncryption.NewAdministratorPasswordHash());

        // A restore in place of the empty start: the password goes.
        Restart(own);
        Assert.Equal("first", DatabaseEncryption.NewAdministratorPasswordHash());
        Assert.Null(DatabaseEncryption.RestoreMissing(backup, null, Now, out _));
        Assert.Null(DatabaseEncryption.NewAdministratorPasswordHash());
        Assert.False(DatabaseEncryption.KeepsPlainCopies);
        Assert.Empty(Directory.GetFiles(_folder, "*.restoring*"));
    }

    [AvaloniaFact]
    public void An_administrator_sees_and_deletes_the_unencrypted_copies()
    {
        Start();
        DatabaseSchema.EnsureCreated(false);
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };
        var admin = new AdminViewModel();
        Assert.False(admin.HasPlainCopies);
        Directory.CreateDirectory(DatabaseEncryption.BeforeEncryptionFolder);
        foreach (var day in new[] { "01", "02" })
            File.WriteAllText(Path.Combine(DatabaseEncryption.BeforeEncryptionFolder, $"{DatabaseEncryption.BeforeEncryptionPrefix}2026-12-{day} 080000.db"), "x");
        Assert.True(admin.HasPlainCopies);
        Assert.Contains("2 unencrypted copies", admin.PlainCopiesText);
        Assert.Contains(DatabaseEncryption.BeforeEncryptionFolder, admin.PlainCopiesText);

        var window = TestSupport.TestWindows.Show(new Olympus_2.Views.AdminBackupsTab { DataContext = admin }, 1400, 1000);
        admin.DeletePlainCopiesCommand.Execute(null);
        Assert.True(admin.HasPlainCopies);   // it asks first
        GlobalConfig.currentUser = new User { UserId = 2, Username = "pat", AccessLevel = AccessLevels.Physicist };
        Assert.Throws<UnauthorizedAccessException>(() => DatabaseEncryption.DeletePlainCopies());
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };
        admin.DeletePlainCopiesNow();
        Assert.False(admin.HasPlainCopies);
        Assert.Single(AuditTrail.For("Backup", "Before encryption"));
        window.Close();
        admin.Dispose();
    }

    [Fact]
    public void A_practice_without_the_password_of_its_administrator_does_not_open_to_the_shipped_one()
    {
        var store = new PracticeStore(_folder, Path.Combine(_folder, "Olympus2"));
        var north = store.Add("North");
        using var scope = Practices.UseForTests(store, store.Read() with { OpenId = north.Id });
        Assert.Equal(DatabaseLockState.Missing, Start());
    }

    /// <summary>An installation with one site whose join of a sync service stops right after the swap, as by a power cut.</summary>
    private void JoinInterrupted(bool withAccount = false)
    {
        Assert.Equal(DatabaseLockState.Ready, Start());
        DatabaseSchema.EnsureCreated(false);
        DatabaseEncryption.MarkUsed();
        Db.Execute("INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode) VALUES ('Mercy Hospital', 'Mercy Hospital', '', '', '', '', 'MER')");
        GlobalConfig.currentUser = new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };
        BackupService.ReplaceWithJoiningDatabase(Now);
        Assert.Empty(EquipmentManager.GetSites());
        if (withAccount) Db.Execute("INSERT INTO Users (Username, Password, FirstName, LastName, AccessLevel, PasswordResetFlag) VALUES ('pat', 'x', 'Pat', 'Physicist', 2, 0)");
        GlobalConfig.currentUser = null;
        Forget();
    }

    [AvaloniaFact]
    public void A_join_that_a_crash_stopped_offers_its_own_copy_at_the_next_start()
    {
        JoinInterrupted();

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(GlobalConfig.databaseKey);
        Assert.False(DatabaseEncryption.IsMissing);
        var opened = 0;
        EventHandler onUnlocked = (_, _) => opened++;
        DatabaseEncryption.Unlocked += onUnlocked;
        try
        {
            var page = new InterruptedJoinViewModel();
            Assert.Contains(BackupService.BeforeJoiningPrefix, page.CopyText);
            Assert.False(page.CanKeep);   // nobody could sign in to it
            Assert.NotNull(DatabaseEncryption.KeepInterruptedJoin());
            var window = TestSupport.TestWindows.Show(new Olympus_2.Views.InterruptedJoinView { DataContext = page }, 1000, 800);
            page.PutBackCommand.Execute(null);
            window.Close();
            Assert.Null(page.Message);
            Assert.Equal(1, opened);
        }
        finally
        {
            DatabaseEncryption.Unlocked -= onUnlocked;
        }

        Assert.False(DatabaseEncryption.IsLocked);
        Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).FacilityName);
        Assert.Single(UserManager.GetUsers());
        Assert.Single(BackupService.GetBackups(), b => b.FileName.StartsWith(BackupService.BeforeRestorePrefix));   // the half-joined database
        NamesNobody("Admin");
        Assert.NotNull(DatabaseEncryption.PutBackInterruptedJoin(Now));   // once
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    /// <summary>The restore's audit entry: nobody was signed in; who started the join is only in the text.</summary>
    private static void NamesNobody(string startedBy)
    {
        var entry = Assert.Single(AuditTrail.For(BackupService.RestoreEntity, BackupService.RestoreEntityId));
        Assert.Equal("(not signed in)", entry.UserName);
        Assert.Contains("join started by " + startedBy, entry.NewValue);
    }

    [AvaloniaTheory]
    [InlineData(0)]         // nothing of the file can be read
    [InlineData(4096 * 2)]  // it opens, and then it is damaged
    public void A_new_database_that_the_crash_damaged_is_set_aside_and_the_copy_goes_back(int from)
    {
        JoinInterrupted();
        File.Delete(Database + "-wal");
        File.Delete(Database + "-shm");
        var damaged = File.ReadAllBytes(Database);
        new Random(1).NextBytes(damaged.AsSpan(from));
        File.WriteAllBytes(Database, damaged);

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        var page = new InterruptedJoinViewModel();
        Assert.True(page.CanPutBack);
        Assert.False(page.CanKeep);
        page.PutBackCommand.Execute(null);
        Assert.Null(page.Message);
        Assert.False(DatabaseEncryption.IsLocked);
        Assert.False(DatabaseEncryption.IsMissing);
        Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).FacilityName);
        NamesNobody("Admin");
        var kept = Directory.GetFiles(_folder, "*.db.kept *").Single();
        Assert.Equal(damaged, File.ReadAllBytes(kept));
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    [Theory]
    [InlineData(false)]   // the key is here, the file does not open
    [InlineData(true)]    // the key is gone
    public void Without_the_note_of_a_join_a_database_that_does_not_open_still_asks_for_the_recovery_key(bool lostKey)
    {
        JoinInterrupted();
        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        DatabaseEncryption.ForgetJoin();
        Forget();
        if (lostKey) _secrets = new InMemorySecrets();
        else
        {
            File.Delete(Database + "-wal");
            File.Delete(Database + "-shm");
            var damaged = File.ReadAllBytes(Database);
            new Random(3).NextBytes(damaged);
            File.WriteAllBytes(Database, damaged);
        }

        Assert.Equal(DatabaseLockState.Locked, Start());
        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(DatabaseEncryption.InterruptedJoin);
        Assert.False(DatabaseEncryption.IsMissing);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_damaged_copy_counts_as_gone(bool withAccount)
    {
        JoinInterrupted(withAccount);
        var copy = Assert.Single(BackupService.GetBackups(), b => b.IsBeforeJoining);
        var other = Path.Combine(BackupService.Folder, "Olympus backup 2026-12-01 090000.db");
        File.Copy(copy.Path, other);
        var bytes = File.ReadAllBytes(copy.Path);
        new Random(2).NextBytes(bytes.AsSpan(4096 * 3, 4096 * 6));
        File.WriteAllBytes(copy.Path, bytes);

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        var page = new InterruptedJoinViewModel();
        Assert.Contains("is damaged", page.CopyText);
        Assert.False(page.CanPutBack);
        Assert.Equal(withAccount, page.CanKeep);
        Assert.NotNull(DatabaseEncryption.PutBackInterruptedJoin(Now, typed: DatabaseEncryption.PutBackWord));
        Assert.True(File.Exists(copy.Path));
        if (withAccount)
        {
            Assert.Empty(page.Backups);
            page.KeepCommand.Execute(null);
            Assert.Null(page.Message);
            Assert.Single(UserManager.GetUsers());
            return;
        }
        Assert.Equal(other, Assert.Single(page.Backups).Path);   // the damaged one is no choice
        page.RestoreCommand.Execute(null);
        Assert.Null(page.Message);
        Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).FacilityName);
    }

    [Fact]
    public void A_stopped_join_with_accounts_can_go_on_and_asks_again_until_the_first_pull_is_complete()
    {
        JoinInterrupted(withAccount: true);
        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        Assert.Null(DatabaseEncryption.KeepInterruptedJoin());
        Assert.False(DatabaseEncryption.IsLocked);
        Forget();

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        Assert.Null(DatabaseEncryption.KeepInterruptedJoin());
        Db.Execute("DELETE FROM SyncState WHERE Key = 'JoinPending'");
        Forget();

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());   // complete, but the join itself never said so
        Assert.True(DatabaseEncryption.InterruptedJoin!.IsComplete);
        Assert.Null(DatabaseEncryption.KeepInterruptedJoin());
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    [Fact]
    public void Another_file_in_the_note_is_never_put_back_and_a_crash_before_the_swap_asks_nothing()
    {
        JoinInterrupted();
        var state = Path.Combine(_folder, DatabaseEncryption.StateFileName);
        var text = File.ReadAllText(state);
        var copy = Assert.Single(BackupService.GetBackups(), b => b.IsBeforeJoining);
        Assert.Contains(copy.FileName, text);

        // Another file of the folder, and one outside it.
        var other = Path.Combine(BackupService.Folder, "Olympus backup 2026-12-01 090000.db");
        File.Copy(copy.Path, other);
        File.Copy(copy.Path, Path.Combine(_folder, copy.FileName));
        foreach (var name in new[] { Path.GetFileName(other), "../" + copy.FileName })
        {
            foreach (var path in new[] { state, state + ".bak" }) File.WriteAllText(path, text.Replace(copy.FileName, name));
            Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
            Assert.True(DatabaseEncryption.InterruptedJoin!.IsCopyMissing);
            Assert.Equal("Choose a backup.", DatabaseEncryption.PutBackInterruptedJoin(Now));
            Assert.Null(GlobalConfig.databaseKey);
            Forget();
        }

        foreach (var path in new[] { state, state + ".bak" }) File.WriteAllText(path, text);
        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());

        // The old database is still there: the power went before the swap.
        Assert.Null(DatabaseEncryption.PutBackInterruptedJoin(Now));
        DatabaseEncryption.NoteJoin(copy, "Admin");
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
        Assert.DoesNotContain(copy.FileName, File.ReadAllText(state));
    }

    [AvaloniaFact]
    public void A_join_that_ended_well_but_kept_its_note_only_goes_on()
    {
        JoinInterrupted(withAccount: true);
        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        Assert.Null(DatabaseEncryption.KeepInterruptedJoin());
        Db.Execute("DELETE FROM SyncState WHERE Key = 'JoinPending'");
        Forget();

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        var page = new InterruptedJoinViewModel();
        Assert.True(page.IsComplete);
        Assert.False(page.CanPutBack);
        Assert.False(page.HasLossText);
        Assert.Contains("Admin › Backups", page.Description);
        var view = new Olympus_2.Views.InterruptedJoinView { DataContext = page };
        var window = TestSupport.TestWindows.Show(view, 1000, 800);
        Assert.False(view.FindControl<Button>("PutBackButton")!.IsEffectivelyVisible);
        Assert.True(view.FindControl<Button>("KeepButton")!.IsEffectivelyVisible);
        window.Close();

        // Not through the command either: nobody has signed in.
        page.PutBackCommand.Execute(null);
        Assert.True(page.HasMessage);
        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(GlobalConfig.databaseKey);
        page.KeepCommand.Execute(null);
        Assert.Null(page.Message);
        Assert.Single(UserManager.GetUsers());
        Forget();
        Assert.Equal(DatabaseLockState.Ready, Start());
    }

    [AvaloniaFact]
    public void An_unfinished_join_that_went_on_names_the_work_that_a_put_back_takes_away_and_keeps_it()
    {
        JoinInterrupted(withAccount: true);
        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        Assert.Null(DatabaseEncryption.KeepInterruptedJoin());
        Db.Execute("DELETE FROM SyncOutbox");
        Db.Execute("INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode) VALUES ('North Clinic', 'North Clinic', '', '', '', '', 'NOR')");
        long unsent;
        using (var connection = Db.Open()) unsent = Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncOutbox");
        Assert.True(unsent > 0);
        Forget();

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        var page = new InterruptedJoinViewModel();
        Assert.False(page.IsComplete);
        Assert.True(page.CanKeep);
        Assert.True(page.CanPutBack);
        Assert.Contains(Now.ToString("g", System.Globalization.CultureInfo.CurrentCulture), page.LossText);
        Assert.Contains(unsent.Plural("change"), page.LossText);
        Assert.StartsWith("Olympus closed while this computer joined the sync service", page.Description);
        var view = new Olympus_2.Views.InterruptedJoinView { DataContext = page };
        var window = TestSupport.TestWindows.Show(view, 1000, 800);
        Assert.True(view.FindControl<TextBox>("WordBox")!.IsEffectivelyVisible);
        window.Close();

        // That work is nowhere else: only after the word, and the service checks it too.
        Assert.False(page.PutBackCommand.CanExecute(null));
        Assert.Contains(DatabaseEncryption.PutBackWord, DatabaseEncryption.PutBackInterruptedJoin(Now));
        page.TypedWord = "put back";
        Assert.False(page.PutBackCommand.CanExecute(null));
        page.TypedWord = DatabaseEncryption.PutBackWord;
        page.PutBackCommand.Execute(null);
        Assert.Null(page.Message);
        Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).FacilityName);
        var kept = Assert.Single(BackupService.GetBackups(), b => b.FileName.StartsWith(BackupService.BeforeRestorePrefix));
        using (var copy = Db.Open(Db.ConnectionStringFor(kept.Path, GlobalConfig.databaseKey, readOnly: true, pooling: false)))
            Assert.Equal(1, Db.ScalarLong(copy, "SELECT COUNT(*) FROM Sites WHERE SiteName = 'North Clinic'"));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stopped_join_whose_copy_is_gone_says_so(bool withAccount)
    {
        JoinInterrupted(withAccount);
        var other = Path.Combine(BackupService.Folder, "Olympus backup 2026-12-01 090000.db");
        File.Move(Assert.Single(BackupService.GetBackups(), b => b.IsBeforeJoining).Path, other);

        Assert.Equal(DatabaseLockState.JoinInterrupted, Start());
        var page = new InterruptedJoinViewModel();
        Assert.Contains("is not in the backup folder", page.CopyText);
        Assert.False(page.CanPutBack);
        Assert.Equal(withAccount, page.CanKeep);
        Assert.Equal(!withAccount, page.HasBackups);
        TestSupport.TestWindows.Show(new Olympus_2.Views.InterruptedJoinView { DataContext = page }, 1000, 800).Close();
        if (withAccount)
        {
            // Somebody can sign in, so another backup goes through Admin, which asks for the right.
            Assert.NotNull(DatabaseEncryption.PutBackInterruptedJoin(Now, BackupInfo.Of(new FileInfo(other))));
            page.KeepCommand.Execute(null);
            Assert.Single(UserManager.GetUsers());
        }
        else
        {
            page.RestoreCommand.Execute(null);
            Assert.Equal("Mercy Hospital", Assert.Single(EquipmentManager.GetSites()).FacilityName);
        }
        Assert.Null(page.Message);
        Assert.False(DatabaseEncryption.IsLocked);
    }

    [AvaloniaFact]
    public void The_page_restores_or_starts_empty_only_after_the_word()
    {
        var backup = UsedAndLost();
        Start();
        var opened = 0;
        EventHandler onUnlocked = (_, _) => opened++;
        DatabaseEncryption.Unlocked += onUnlocked;
        try
        {
            var page = new MissingDatabaseViewModel();
            Assert.Equal(backup, page.SelectedBackup!.Path);
            Assert.False(page.StartEmptyCommand.CanExecute(null));
            page.TypedWord = "start";
            Assert.False(page.StartEmptyCommand.CanExecute(null));
            page.TypedWord = DatabaseEncryption.StartEmptyWord;
            Assert.False(page.StartEmptyCommand.CanExecute(null));   // a password for its administrator too
            page.NewPassword = "north horse";
            page.RepeatedPassword = "north house";
            page.StartEmptyCommand.Execute(null);
            Assert.True(page.HasMessage);
            page.NewPassword = page.RepeatedPassword = "Admin";
            page.StartEmptyCommand.Execute(null);
            Assert.True(page.HasMessage);
            Assert.True(DatabaseEncryption.IsMissing);
            page.RestoreCommand.Execute(null);
            Assert.Null(page.Message);
            Assert.Equal(1, opened);
            Assert.False(DatabaseEncryption.IsMissing);
        }
        finally
        {
            DatabaseEncryption.Unlocked -= onUnlocked;
        }
    }
}
