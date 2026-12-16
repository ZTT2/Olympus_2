using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Database encryption (rev. 2 Stage 1d, D148): the device key, the recovery key, the start-up preparation (new
/// installation, one-time upgrade, locked database), encrypted backups and restores from plain, own and other computers'
/// backups, and the secret stores.
/// </summary>
public class DatabaseEncryptionTests
{
    private static readonly DatabaseKey OtherKey = DatabaseKey.FromBytes(Enumerable.Range(1, DatabaseKey.Length).Select(i => (byte)(i * 7)).ToArray());

    /// <summary>A data folder of its own with no key set; puts the run's folder, database and key back when disposed.</summary>
    private sealed class DataFolder : IDisposable
    {
        private readonly string appFolder = GlobalConfig.appFolder;
        private readonly string database = GlobalConfig.dbLocation_test;
        private readonly DatabaseKey? key = GlobalConfig.databaseKey;

        public string Folder { get; } = Path.Combine(TestEnvironment.Root, "enc_" + Guid.NewGuid().ToString("N")[..8] + " #% &");
        public string Database => Path.Combine(Folder, "Olympus2_Test.db");
        public InMemorySecrets Secrets { get; } = new();

        public DataFolder()
        {
            Directory.CreateDirectory(Folder);
            DatabaseEncryption.ResetForTests();
            SqliteConnection.ClearAllPools();
            GlobalConfig.appFolder = Folder;
            GlobalConfig.dbLocation_test = Database;
            GlobalConfig.databaseKey = null;
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            DatabaseEncryption.ResetForTests();
            GlobalConfig.appFolder = appFolder;
            GlobalConfig.dbLocation_test = database;
            GlobalConfig.databaseKey = key;
        }
    }

    private static void MakePlainDatabase(string path, int rows = 3)
    {
        using var c = Db.Open(Db.ConnectionStringFor(path, null, pooling: false));
        Db.Execute(c, "PRAGMA journal_mode = WAL");
        Db.Execute(c, "CREATE TABLE T (ID INTEGER PRIMARY KEY, V TEXT); CREATE TABLE N (V TEXT); CREATE INDEX IX ON T (V)");
        Db.Execute(c, "CREATE TRIGGER sync_t AFTER INSERT ON T BEGIN INSERT INTO N (V) VALUES (NEW.V); END");
        for (var i = 0; i < rows; i++) Db.Execute(c, "INSERT INTO T (V) VALUES ($v)", ("$v", "row " + i));
    }

    private static long Count(string path, DatabaseKey? key, string table)
    {
        using var c = Db.Open(Db.ConnectionStringFor(path, key, readOnly: true, pooling: false));
        return Db.ScalarLong(c, $"SELECT COUNT(*) FROM {table}");
    }

    // ------------------------------------------------------------------ the keys

    [Fact]
    public void A_recovery_key_round_trips_and_forgives_case_spaces_and_look_alike_letters()
    {
        var key = DatabaseKey.Create();
        var text = key.ToRecoveryKey();

        Assert.Equal(11, text.Split('-').Length);
        Assert.Equal(key, DatabaseKey.ParseRecoveryKey(text, out _));
        var sloppy = " " + text.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal).Replace('0', 'o').Replace('1', 'l') + " ";
        Assert.Equal(key, DatabaseKey.ParseRecoveryKey(sloppy, out var problem));
        Assert.Null(problem);
    }

    [Fact]
    public void A_mistyped_or_short_recovery_key_is_refused_with_a_reason()
    {
        var text = DatabaseKey.Create().ToRecoveryKey();
        var typo = (text[0] == 'A' ? 'B' : 'A') + text[1..];

        Assert.Null(DatabaseKey.ParseRecoveryKey(typo, out var mistake));
        Assert.Contains("typing mistake", mistake);
        Assert.Null(DatabaseKey.ParseRecoveryKey(text[..20], out var tooShort));
        Assert.Contains("groups of five", tooShort);
        Assert.Null(DatabaseKey.ParseRecoveryKey("  ", out var empty));
        Assert.Equal("Enter the recovery key.", empty);
    }

    [Fact]
    public void A_key_never_prints_itself()
    {
        var key = DatabaseKey.Create();
        Assert.Equal("DatabaseKey", key.ToString());
        Assert.DoesNotContain(Convert.ToHexString(key.ToBytes()), $"{key}", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ start-up

    [Fact]
    public void A_new_installation_gets_a_stored_key_and_an_encrypted_database()
    {
        using var data = new DataFolder();

        Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(data.Secrets, DateTime.Now));
        DatabaseSchema.EnsureCreated(false);

        Assert.NotNull(GlobalConfig.databaseKey);
        Assert.False(DatabaseEncryption.IsPlainFile(data.Database));
        Assert.True(DatabaseEncryption.IsEncrypted);
        Assert.True(DatabaseEncryption.RecoveryKeyNeedsSaving);
        Assert.False(DatabaseEncryption.CanOpen(data.Database, OtherKey));
        Assert.False(DatabaseEncryption.CanOpen(data.Database, null));
        Assert.Single(Directory.GetFiles(data.Folder, DatabaseEncryption.StateFileName));
    }

    [Fact]
    public void The_upgrade_encrypts_a_plain_database_in_place_and_keeps_the_plain_copy()
    {
        using var data = new DataFolder();
        MakePlainDatabase(data.Database, rows: 5);
        Assert.True(DatabaseEncryption.IsPlainFile(data.Database));
        // A crash in an earlier run left half a copy behind: it is thrown away.
        File.WriteAllText(data.Database + ".encrypting", "half a copy");

        Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(data.Secrets, new DateTime(2026, 12, 1, 9, 30, 0)));

        var key = GlobalConfig.databaseKey!;
        Assert.False(DatabaseEncryption.IsPlainFile(data.Database));
        Assert.Equal(5, Count(data.Database, key, "T"));
        Assert.Equal(5, Count(data.Database, key, "N"));
        Assert.False(File.Exists(data.Database + ".encrypting"));
        Assert.False(File.Exists(data.Database + "-wal") && new FileInfo(data.Database + "-wal").Length > 0);

        // Rows written in WAL mode and the triggers came through; the trigger still fires.
        using (var c = Db.Open(Db.ConnectionStringFor(data.Database, key, pooling: false)))
        {
            Db.Execute(c, "INSERT INTO T (V) VALUES ('after')");
            Assert.Equal(6, Db.ScalarLong(c, "SELECT COUNT(*) FROM N"));
            Assert.Equal("wal", Db.Scalar<string>(c, "PRAGMA journal_mode"));
        }

        var copy = Assert.Single(Directory.GetFiles(DatabaseEncryption.BeforeEncryptionFolder));
        Assert.Equal(DatabaseEncryption.BeforeEncryptionPrefix + "2026-12-01 093000.db", Path.GetFileName(copy));
        Assert.True(DatabaseEncryption.IsPlainFile(copy));
        Assert.Equal(5, Count(copy, null, "T"));
        // Not one of the backups the restore list offers.
        Assert.DoesNotContain(BackupService.GetBackups(), b => b.Path == copy);
    }

    [Fact]
    public void An_encrypted_database_opens_with_the_stored_key_at_the_next_start()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        DatabaseSchema.EnsureCreated(false);
        var key = GlobalConfig.databaseKey;

        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();

        Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(data.Secrets, DateTime.Now));
        Assert.Equal(key, GlobalConfig.databaseKey);
        Assert.False(DatabaseEncryption.IsLocked);
    }

    [Fact]
    public void Without_a_key_that_opens_it_the_database_is_locked_until_the_right_recovery_key_is_entered()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        DatabaseSchema.EnsureCreated(false);
        var recovery = DatabaseEncryption.CurrentRecoveryKey();

        // Another computer (or a lost secret store): same data folder, no key.
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();
        var newStore = new InMemorySecrets();

        Assert.Equal(DatabaseLockState.Locked, DatabaseEncryption.Prepare(newStore, DateTime.Now));
        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(GlobalConfig.databaseKey);

        var raised = 0;
        EventHandler handler = (_, _) => raised++;
        DatabaseEncryption.Unlocked += handler;
        try
        {
            Assert.Contains("doesn't open", DatabaseEncryption.Unlock(OtherKey.ToRecoveryKey()));
            Assert.Contains("typing mistake", DatabaseEncryption.Unlock((recovery[0] == 'Z' ? 'Y' : 'Z') + recovery[1..]));
            Assert.Equal(0, raised);

            Assert.Null(DatabaseEncryption.Unlock(recovery));
            Assert.Equal(1, raised);
            Assert.False(DatabaseEncryption.IsLocked);
            Assert.False(DatabaseEncryption.RecoveryKeyNeedsSaving);
            Assert.True(DatabaseEncryption.CanOpen(data.Database, GlobalConfig.databaseKey));
            Assert.Single(newStore.Read(DeviceSecrets.DatabaseKeyName(InstallationId(data))) is { } stored ? new[] { stored } : []);
        }
        finally
        {
            DatabaseEncryption.Unlocked -= handler;
        }
    }

    [AvaloniaFact]
    public void A_locked_database_shows_the_unlock_page_and_the_right_key_leads_to_sign_in()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        DatabaseSchema.EnsureCreated(false);
        var recovery = DatabaseEncryption.CurrentRecoveryKey();
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();
        Assert.Equal(DatabaseLockState.Locked, DatabaseEncryption.Prepare(new InMemorySecrets(), DateTime.Now));

        var shell = Olympus_2.Tests.ViewModels.EncryptionScreensTests.Shell();
        var unlock = Assert.IsType<Olympus_2.ViewModels.UnlockDatabaseViewModel>(shell.CurrentPage);

        unlock.RecoveryKeyText = OtherKey.ToRecoveryKey();
        unlock.UnlockCommand.Execute(null);
        Assert.Contains("doesn't open", unlock.ValidationMessage);
        Assert.Same(unlock, shell.CurrentPage);

        unlock.RecoveryKeyText = recovery.ToLowerInvariant();
        unlock.UnlockCommand.Execute(null);
        Assert.Null(unlock.ValidationMessage);
        Assert.IsType<Olympus_2.ViewModels.LoginViewModel>(shell.CurrentPage);
    }

    /// <summary>A key store that refuses everything (a denied Keychain prompt, a locked keyring).</summary>
    private sealed class RefusingSecrets : IDeviceSecrets
    {
        public string Kind => "Refusing";
        public byte[]? Read(string name) => throw new InvalidOperationException("The key store refused.");
        public void Write(string name, byte[] value) => throw new InvalidOperationException("The key store refused.");
        public void Delete(string name) => throw new InvalidOperationException("The key store refused.");
    }

    [Fact]
    public void A_failing_key_store_never_creates_a_plain_database_or_opens_without_a_key()
    {
        using var data = new DataFolder();

        Assert.Equal(DatabaseLockState.Locked, DatabaseEncryption.Prepare(new RefusingSecrets(), DateTime.Now));

        Assert.True(DatabaseEncryption.IsLocked);
        Assert.Null(GlobalConfig.databaseKey);
        Assert.Contains("key store", DatabaseEncryption.Problem);
        Assert.False(File.Exists(data.Database));
    }

    [Fact]
    public void A_failing_key_store_leaves_a_plain_database_as_it_was()
    {
        using var data = new DataFolder();
        MakePlainDatabase(data.Database);

        Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(new RefusingSecrets(), DateTime.Now));

        Assert.False(DatabaseEncryption.IsLocked);
        Assert.True(DatabaseEncryption.IsPlainFile(data.Database));
        Assert.False(DatabaseEncryption.IsEncrypted);
        Assert.Equal(3, Count(data.Database, null, "T"));
    }

    [Fact]
    public void An_unreadable_state_file_is_read_from_its_copy_and_never_replaced_by_a_new_installation()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        DatabaseSchema.EnsureCreated(false);
        var key = GlobalConfig.databaseKey;
        var statePath = Path.Combine(data.Folder, DatabaseEncryption.StateFileName);

        // Half-written state file: the .bak copy has the same installation id, so the stored key is found.
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();
        File.WriteAllText(statePath, "{ half");
        Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(data.Secrets, DateTime.Now));
        Assert.Equal(key, GlobalConfig.databaseKey);

        // Both copies unreadable: locked, and neither file is replaced by a new installation id.
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();
        File.WriteAllText(statePath, "{ half");
        File.WriteAllText(statePath + ".bak", "");
        Assert.Equal(DatabaseLockState.Locked, DatabaseEncryption.Prepare(data.Secrets, DateTime.Now));
        Assert.Equal("{ half", File.ReadAllText(statePath));
        Assert.Equal("", File.ReadAllText(statePath + ".bak"));
    }

    private static string InstallationId(DataFolder data) =>
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(data.Folder, DatabaseEncryption.StateFileName)))
            .RootElement.GetProperty("InstallationId").GetString()!;

    [Fact]
    public void Marking_the_recovery_key_saved_lasts_across_starts()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        DatabaseSchema.EnsureCreated(false);
        DatabaseEncryption.MarkRecoveryKeySaved();
        DatabaseEncryption.ResetForTests();
        GlobalConfig.databaseKey = null;
        SqliteConnection.ClearAllPools();

        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);

        Assert.False(DatabaseEncryption.RecoveryKeyNeedsSaving);
    }

    [Fact]
    public void Before_encryption_copies_are_deleted_after_seven_days()
    {
        using var data = new DataFolder();
        Directory.CreateDirectory(DatabaseEncryption.BeforeEncryptionFolder);
        var old = Path.Combine(DatabaseEncryption.BeforeEncryptionFolder, DatabaseEncryption.BeforeEncryptionPrefix + "2026-11-20 080000.db");
        var recent = Path.Combine(DatabaseEncryption.BeforeEncryptionFolder, DatabaseEncryption.BeforeEncryptionPrefix + "2026-11-28 080000.db");
        File.WriteAllText(old, "x");
        File.WriteAllText(recent, "x");

        Assert.Equal(1, DatabaseEncryption.PruneBeforeEncryptionCopies(new DateTime(2026, 12, 1, 9, 0, 0)));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    // ------------------------------------------------------------------ backups

    [Fact]
    public void Plain_backups_are_encrypted_once_and_keep_their_date()
    {
        using var data = new DataFolder();
        DatabaseEncryption.Prepare(data.Secrets, DateTime.Now);
        Directory.CreateDirectory(BackupService.Folder);
        var plain = Path.Combine(BackupService.Folder, BackupService.ManualPrefix + "2026-10-01 120000.db");
        MakePlainDatabase(plain);
        SqliteConnection.ClearAllPools();
        var taken = new DateTime(2026, 10, 1, 12, 0, 0);
        File.SetLastWriteTime(plain, taken);

        Assert.Equal(1, DatabaseEncryption.EncryptPlainBackups());
        Assert.Equal(0, DatabaseEncryption.EncryptPlainBackups());

        Assert.False(DatabaseEncryption.IsPlainFile(plain));
        Assert.Equal(3, Count(plain, GlobalConfig.databaseKey, "T"));
        Assert.Equal(taken, File.GetLastWriteTime(plain));
        Assert.Empty(Directory.GetFiles(BackupService.Folder, "*.encrypting"));
    }

    [AvaloniaFact]
    public void A_backup_is_encrypted_with_the_device_key_and_restores()
    {
        using var db = TestDatabase.Create();
        ClearBackups();
        AddSite("Before");
        var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
        // Backing up again over an earlier encrypted backup is allowed (the guard opens it with the key), twice over.
        BackupService.BackupTo(backup.Path);
        BackupService.BackupTo(backup.Path);
        AddSite("After");

        Assert.False(DatabaseEncryption.IsPlainFile(backup.Path));
        Assert.False(DatabaseEncryption.CanOpen(backup.Path, OtherKey));
        Assert.True(BackupService.Validate(backup.Path).IsValid);

        BackupService.Restore(backup.Path, DateTime.Now);

        Assert.Contains(EquipmentManager.GetSites(), s => s.Name == "Before");
        Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.Name == "After");
        Assert.False(DatabaseEncryption.IsPlainFile(db.Path));
        ClearBackups();
    }

    [AvaloniaFact]
    public void A_plain_backup_from_before_encryption_restores_into_the_encrypted_database()
    {
        using var db = TestDatabase.Create();
        ClearBackups();
        AddSite("In the plain backup");
        var plain = PlainCopyOfCurrent();
        AddSite("Later");

        Assert.True(BackupService.Validate(plain).IsValid);
        BackupService.Restore(plain, DateTime.Now);

        Assert.Contains(EquipmentManager.GetSites(), s => s.Name == "In the plain backup");
        Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.Name == "Later");
        Assert.False(DatabaseEncryption.IsPlainFile(db.Path));
        Assert.Empty(Directory.GetFiles(BackupService.Folder, "*.encrypting"));
        ClearBackups();
    }

    [AvaloniaFact]
    public void Another_computers_backup_needs_its_recovery_key_and_is_re_encrypted_with_this_ones()
    {
        using var db = TestDatabase.Create();
        ClearBackups();
        AddSite("From the other computer");
        var foreign = Path.Combine(TestEnvironment.Root, $"foreign_{Guid.NewGuid():N}.db");
        DatabaseEncryption.EncryptCopy(PlainCopyOfCurrent(), null, foreign, OtherKey);
        AddSite("Only here");

        var check = BackupService.Validate(foreign);
        Assert.False(check.IsValid);
        Assert.True(check.NeedsRecoveryKey);
        Assert.Throws<InvalidOperationException>(() => BackupService.Restore(foreign, DateTime.Now));
        var wrong = BackupService.Validate(foreign, DatabaseKey.Create());
        Assert.True(wrong.NeedsRecoveryKey);
        Assert.Contains("doesn't open", wrong.Message);

        var otherKey = DatabaseKey.ParseRecoveryKey(OtherKey.ToRecoveryKey(), out _);
        Assert.True(BackupService.Validate(foreign, otherKey).IsValid);
        BackupService.Restore(foreign, DateTime.Now, otherKey);

        Assert.Contains(EquipmentManager.GetSites(), s => s.Name == "From the other computer");
        Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.Name == "Only here");
        Assert.True(DatabaseEncryption.CanOpen(db.Path, TestEnvironment.TestKey));
        Assert.False(DatabaseEncryption.CanOpen(db.Path, OtherKey));
        ClearBackups();
    }

    /// <summary>A plain (unencrypted) copy of the current test database, as a backup from before Stage 1d would be.</summary>
    private static string PlainCopyOfCurrent()
    {
        var plain = Path.Combine(TestEnvironment.Root, $"plain_{Guid.NewGuid():N}.db");
        var encrypted = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-2)).Path;
        File.Copy(encrypted, plain);
        File.Delete(encrypted);
        using (var c = Db.Open(Db.ConnectionStringFor(plain, GlobalConfig.databaseKey, pooling: false)))
            Db.Execute(c, "PRAGMA rekey = ''");
        Assert.True(DatabaseEncryption.IsPlainFile(plain));
        return plain;
    }

    private static void ClearBackups()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
    }

    private static void AddSite(string name) =>
        EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = "S"
        });

    // ------------------------------------------------------------------ secret stores and file names

    [Fact]
    public void The_windows_store_round_trips_with_dpapi_and_reads_a_foreign_blob_as_missing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "DPAPI is Windows only.");
        if (!OperatingSystem.IsWindows()) return;
        var folder = Path.Combine(TestEnvironment.Root, "dpapi_" + Guid.NewGuid().ToString("N")[..8]);
        var store = new DpapiSecrets(folder);
        var secret = DatabaseKey.Create().ToBytes();

        Assert.Null(store.Read("database-key-x"));
        store.Write("database-key-x", secret);
        Assert.Equal(secret, store.Read("database-key-x"));
        Assert.DoesNotContain(Convert.ToHexString(secret), Convert.ToHexString(File.ReadAllBytes(Path.Combine(folder, "Secrets", "database-key-x.dpapi"))));

        File.WriteAllBytes(Path.Combine(folder, "Secrets", "database-key-y.dpapi"), new byte[64]);
        Assert.Null(store.Read("database-key-y"));
        store.Delete("database-key-x");
        Assert.Null(store.Read("database-key-x"));
    }

    [Fact]
    public void The_file_store_round_trips_and_is_readable_only_by_the_user_on_unix()
    {
        var folder = Path.Combine(TestEnvironment.Root, "file_" + Guid.NewGuid().ToString("N")[..8]);
        var store = new UserOnlyFileSecrets(folder);
        var secret = DatabaseKey.Create().ToBytes();

        store.Write("sync-refresh-token-x", secret);
        Assert.Equal(secret, store.Read("sync-refresh-token-x"));
        if (!OperatingSystem.IsWindows())
        {
            var path = Path.Combine(folder, "Secrets", "sync-refresh-token-x.secret");
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        Assert.Throws<ArgumentException>(() => store.Read("../escape"));
    }

    [Fact]
    public void A_database_in_a_folder_with_spaces_hashes_and_percent_signs_opens_by_its_uri()
    {
        using var data = new DataFolder();
        var path = Path.Combine(data.Folder, "a b#c%d.db");
        using (var c = Db.Open(Db.ConnectionStringFor(path, OtherKey, pooling: false)))
            Db.Execute(c, "CREATE TABLE T (V TEXT)");

        Assert.True(File.Exists(path));
        Assert.True(DatabaseEncryption.CanOpen(path, OtherKey));
        Assert.StartsWith("file:/", Db.FileUri(path), StringComparison.Ordinal);
        Assert.EndsWith(Db.CipherParameters, Db.FileUri(path), StringComparison.Ordinal);
    }
}
