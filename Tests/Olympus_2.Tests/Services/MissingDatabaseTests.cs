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

        // The state file of a version before 2.100.0.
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
        Assert.NotNull(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, Now));
        Assert.Equal("the real one", File.ReadAllText(Database));
    }

    [Fact]
    public void After_an_empty_start_no_automatic_backup_pushes_an_older_one_out()
    {
        var backup = UsedAndLost();
        Start();
        Assert.NotNull(DatabaseEncryption.StartEmpty("start empty", Now));   // the word as it is written
        Assert.True(DatabaseEncryption.IsMissing);

        Assert.Null(DatabaseEncryption.StartEmpty(DatabaseEncryption.StartEmptyWord, Now));
        DatabaseSchema.EnsureCreated(false);
        Assert.Empty(EquipmentManager.GetSites());

        var keep = BackupService.Settings.KeepCount;
        try
        {
            BackupService.Settings.KeepCount = 2;
            for (var day = 1; day <= 5; day++) Assert.NotNull(BackupService.RunScheduledBackup(Now.AddDays(day)));
            Assert.True(File.Exists(backup));
            Assert.Equal(3, BackupService.GetBackups().Count);   // the old one and the two newest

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
    public void A_practice_without_the_password_of_its_administrator_does_not_open_to_the_shipped_one()
    {
        var store = new PracticeStore(_folder, Path.Combine(_folder, "Olympus2"));
        var north = store.Add("North");
        using var scope = Practices.UseForTests(store, store.Read() with { OpenId = north.Id });
        Assert.Equal(DatabaseLockState.Missing, Start());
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
            Assert.True(page.StartEmptyCommand.CanExecute(null));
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
