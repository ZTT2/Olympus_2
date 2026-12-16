using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>What <see cref="DatabaseEncryption.Prepare"/> found.</summary>
public enum DatabaseLockState
{
    /// <summary>The device key is known and opens the database (or there is no database yet).</summary>
    Ready,

    /// <summary>The database is encrypted and this computer has no key that opens it: the recovery key is needed.</summary>
    Locked,

    /// <summary>The practice was used before and its database is gone or empty: the person decides (<see cref="DatabaseEncryption.IsMissing"/>).</summary>
    Missing,

    /// <summary>A crash stopped a join of a sync service: the person decides (<see cref="DatabaseEncryption.InterruptedJoin"/>).</summary>
    JoinInterrupted,
}

/// <summary>
/// Database encryption (rev. 2 Stage 1d, D148): the installation's database is encrypted with SQLCipher 4 (SQLite3
/// Multiple Ciphers) and the device key, which this computer's secret store keeps. At start-up
/// <see cref="Prepare"/> finds the key, creates it for a new installation, or encrypts an existing plain database in place
/// (a one-time upgrade that keeps the plain original as a before-encryption copy for 7 days). Without a key that opens
/// the database the app is locked until someone enters the recovery key (<see cref="Unlock"/>).
/// </summary>
public static partial class DatabaseEncryption
{
    /// <summary>The file in the data folder that holds this installation's id and whether the recovery key was saved.</summary>
    public const string StateFileName = "database-encryption.json";

    /// <summary>Folder (under Backups) of the plain copies kept by the upgrade; never listed with the backups.</summary>
    public const string BeforeEncryptionFolderName = "Before encryption";

    /// <summary>Name start of a before-encryption copy.</summary>
    public const string BeforeEncryptionPrefix = "Olympus before encryption ";

    /// <summary>How long the upgrade's plain copy is kept (rev. 2 §4.2).</summary>
    public static readonly TimeSpan BeforeEncryptionKeep = TimeSpan.FromDays(7);

    private const string DateFormat = "yyyy-MM-dd HHmmss";
    private static readonly object Gate = new();
    private static IDeviceSecrets? secrets;
    private static EncryptionState? state;

    /// <summary>Raised on the calling thread when <see cref="Unlock"/> has opened the database.</summary>
    public static event EventHandler? Unlocked;

    /// <summary>True while the database is encrypted and no key that opens it is known (the unlock screen shows).</summary>
    public static bool IsLocked { get; private set; }

    /// <summary>
    /// This installation's id and the secret store <see cref="Prepare"/> chose, or null before it ran: the sync refresh tokens
    /// are kept there under the installation id (3b).
    /// </summary>
    public static (string InstallationId, IDeviceSecrets Secrets)? Device
    {
        get
        {
            lock (Gate) return state is { } s && secrets is { } store ? (s.InstallationId, store) : null;
        }
    }

    /// <summary>The folder of the plain copies the upgrade keeps.</summary>
    public static string BeforeEncryptionFolder => Path.Combine(BackupService.Folder, BeforeEncryptionFolderName);

    /// <summary>
    /// True when the installation's database is encrypted (the sync client's sign-in says so, D147): there is a device key
    /// and the file on disk is not plain SQLite. A database not yet created counts as encrypted, because the key is set.
    /// </summary>
    public static bool IsEncrypted =>
        GlobalConfig.databaseKey is not null && !IsPlainFile(GlobalConfig.currentDBPath);

    /// <summary>True when an administrator still has to be shown the recovery key (a new key, not yet marked saved).</summary>
    public static bool RecoveryKeyNeedsSaving
    {
        get
        {
            lock (Gate) return GlobalConfig.databaseKey is not null && state is { RecoveryKeySaved: false };
        }
    }

    /// <summary>
    /// Finds or makes the device key before anything opens the database. A new installation gets a new key; a plain
    /// database is encrypted in place; an encrypted database is opened with the key in <paramref name="store"/>. Sets
    /// <see cref="GlobalConfig.databaseKey"/> unless the result is <see cref="DatabaseLockState.Locked"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The upgrade's copy did not match the original (the original is left as it was).</exception>
    public static DatabaseLockState Prepare(IDeviceSecrets store, DateTime now)
    {
        lock (Gate)
        {
            secrets = store;
            Problem = null;
            IsFileBusy = false;
            InterruptedJoin = null;
            SetMissing(false);
            try
            {
                if (WaitUntilReadable(GlobalConfig.currentDBPath) is { } held) return LockBusy(held);
                return PrepareLocked(store, now);
            }
            catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6 or 14)   // busy, locked, can't open
            {
                return LockBusy(e);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Fail closed (security review of 1 Dec): a key store that refuses, an unreadable state file or a failed
                // upgrade check never lets Olympus create or use a database without the key. The one exception is a
                // database that is still plain: it stays as it was (as before 2.19.0) and the next start tries again.
                LogService.Error("Database encryption could not be prepared", e);
                var db = GlobalConfig.currentDBPath;
                if (IsPlainAndReadable(db))
                {
                    GlobalConfig.databaseKey = null;
                    IsLocked = false;
                    return DatabaseLockState.Ready;
                }
                GlobalConfig.databaseKey = null;
                IsLocked = true;
                Problem = "Olympus could not read this computer's key store (" + e.Message + "). Close Olympus and start it " +
                          "again; if this keeps happening, enter the recovery key.";
                return DatabaseLockState.Locked;
            }
        }
    }

    /// <summary>Why the database is locked when it is not just a missing key (the key store failed, another program has the file); null otherwise.</summary>
    public static string? Problem { get; private set; }

    /// <summary>Another program holds the database file, so no key was tried: the page asks for none.</summary>
    public static bool IsFileBusy { get; private set; }

    public const string FileBusyText = "Another program is using the database file. Close it and start Olympus again.";

    /// <summary>The wait between two tries to read a database file that another program holds (a backup or virus scan is often quick).</summary>
    internal static TimeSpan BusyWait { get; set; } = TimeSpan.FromMilliseconds(300);

    private const int BusyTries = 6;

    /// <summary>Null when the file can be read (or is not there), otherwise what stood in the way after the last try.</summary>
    private static Exception? WaitUntilReadable(string db)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(db))
                    using (new FileStream(db, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"The database file can't be read (try {attempt.ToString(CultureInfo.InvariantCulture)}): {e.Message}");
                if (attempt == BusyTries) return e;
            }

            System.Threading.Thread.Sleep(BusyWait);
        }
    }

    private static DatabaseLockState LockBusy(Exception e)
    {
        LogService.Error("Database: the file can't be read now; Olympus waits for a new start", e);
        GlobalConfig.databaseKey = null;
        IsLocked = IsFileBusy = true;
        Problem = e is UnauthorizedAccessException ? "This Windows account may not read the database file. Ask who manages this computer, then start Olympus again." : FileBusyText;
        return DatabaseLockState.Locked;
    }

    private static bool IsPlainAndReadable(string db)
    {
        try
        {
            return IsPlainFile(db);   // false without a file
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static DatabaseLockState PrepareLocked(IDeviceSecrets store, DateTime now)
    {
        {
            var known = LoadState();
            state = known ?? new EncryptionState(Guid.NewGuid().ToString("N"), RecoveryKeySaved: false, WasUsed: false);
            SaveState(state);

            var db = GlobalConfig.currentDBPath;
            DeleteLeftover(UpgradePathFor(db));
            var keyName = DeviceSecrets.DatabaseKeyName(state.InstallationId);
            var stored = store.Read(keyName) is { Length: DatabaseKey.Length } bytes ? DatabaseKey.FromBytes(bytes) : null;
            LogService.Info($"Device secrets: {store.Kind}");

            if (IsEmptyPlace(db))
            {
                // A computer that had this practice before never gets a new empty one in silence. A stored key alone says only that a
                // first start did not finish.
                if (known is { WasUsed: not false } || HasBackups() || IsAdministratorMissing())
                {
                    GlobalConfig.databaseKey = null;
                    IsLocked = true;
                    SetMissing(true);
                    LogService.Error("Database: the file of a practice that was used before is missing or empty; waiting for a decision");
                    return DatabaseLockState.Missing;
                }

                var key = stored ?? NewKey(store, keyName);
                Use(key);
                LogService.Info("Database encryption: a new database will be created encrypted");
                return DatabaseLockState.Ready;
            }

            if (state.WasUsed == false)
            {
                state = state with { WasUsed = true };
                SaveState(state);
            }

            if (IsPlainFile(db))
            {
                var key = stored ?? NewKey(store, keyName);
                EncryptInPlace(db, key, now);
                Use(key);
                return DatabaseLockState.Ready;
            }

            // The file of a join that the power cut in two may not open at all: its page then offers the copy, not the recovery key.
            if (stored is not null && (state.Join is not null || CanOpen(db, stored)))
            {
                if (FindInterruptedJoin(db, stored) is { } join) return LockForInterruptedJoin(join);
                Use(stored);
                return DatabaseLockState.Ready;
            }

            GlobalConfig.databaseKey = null;
            IsLocked = true;
            LogService.Warn("Database encryption: no key on this computer opens the database; the recovery key is needed");
            return DatabaseLockState.Locked;
        }
    }

    /// <summary>
    /// Opens a locked database with a recovery key: checks it opens the file, stores it in this computer's secret store and
    /// raises <see cref="Unlocked"/>. Returns null, or the sentence to show.
    /// </summary>
    public static string? Unlock(string? recoveryKey)
    {
        DatabaseKey? key;
        lock (Gate)
        {
            if (secrets is null || state is null) return "Olympus is still starting. Try again in a moment.";
            key = DatabaseKey.ParseRecoveryKey(recoveryKey, out var problem);
            if (key is null) return problem;
            if (!CanOpen(GlobalConfig.currentDBPath, key)) return "That recovery key doesn't open this database. It may belong to another installation.";

            secrets.Write(DeviceSecrets.DatabaseKeyName(state.InstallationId), key.ToBytes());
            // Whoever typed it has it: there is nothing new to save.
            state = state with { RecoveryKeySaved = true };
            SaveState(state);
            Use(key);
            LogService.Info("Database encryption: unlocked with the recovery key");
        }
        Unlocked?.Invoke(null, EventArgs.Empty);
        return null;
    }

    /// <summary>The recovery key of the device key in use (administrators only: the dialog that shows it checks).</summary>
    /// <exception cref="InvalidOperationException">The database is locked.</exception>
    public static string CurrentRecoveryKey() =>
        (GlobalConfig.databaseKey ?? throw new InvalidOperationException("The database is locked.")).ToRecoveryKey();

    /// <summary>The database is there with its tables: from now on it is never replaced by a new empty one without a question.</summary>
    public static void MarkUsed()
    {
        lock (Gate)
        {
            if (state is not { WasUsed: not true }) return;
            state = state with { WasUsed = true };
            SaveState(state);
        }
    }

    /// <summary>Records that an administrator saved the recovery key, so it is not shown again at sign-in.</summary>
    public static void MarkRecoveryKeySaved()
    {
        lock (Gate)
        {
            if (state is null) return;
            state = state with { RecoveryKeySaved = true };
            SaveState(state);
        }
    }

    // ------------------------------------------------------------------ file operations

    /// <summary>True when the file starts with SQLite's plain header ("SQLite format 3"): not encrypted.</summary>
    public static bool IsPlainFile(string path)
    {
        if (!File.Exists(path)) return false;
        var expected = "SQLite format 3\0"u8;
        Span<byte> header = stackalloc byte[16];
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return stream.Read(header) == header.Length && header.SequenceEqual(expected);
    }

    /// <summary>
    /// True when <paramref name="key"/> (null for a plain file) opens the database file. Opened as immutable, so the check
    /// takes no lock and leaves no <c>-wal</c> or <c>-shm</c> file beside a backup (which would stop it being replaced).
    /// </summary>
    public static bool CanOpen(string path, DatabaseKey? key)
    {
        try
        {
            using var connection = Db.Open(new SqliteConnectionStringBuilder
            {
                DataSource = Db.FileUri(path, "&immutable=1"), Password = key?.ToRawKey() ?? string.Empty,
                Mode = SqliteOpenMode.ReadOnly, Pooling = false,
            }.ToString());
            Db.ScalarLong(connection, "SELECT COUNT(*) FROM sqlite_master");
            return true;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 26)
        {
            return false; // SQLITE_NOTADB: wrong key, or not a database at all
        }
    }

    /// <summary>
    /// Writes an encrypted copy of a database file: copies the file to <paramref name="target"/> (which must not exist),
    /// re-keys the copy from <paramref name="sourceKey"/> (null: plain) to <paramref name="key"/> page by page, so rows and
    /// row ids are unchanged, and checks it: the integrity check passes and every table has as many rows as the source.
    /// The source must not be written to meanwhile and must have no unmerged <c>-wal</c> file (a backup has none).
    /// </summary>
    /// <exception cref="InvalidOperationException">The copy does not match; the copy is deleted.</exception>
    public static void EncryptCopy(string source, DatabaseKey? sourceKey, string target, DatabaseKey key)
    {
        IReadOnlyDictionary<string, long> before;
        using (var connection = Db.Open(Db.ConnectionStringFor(source, sourceKey, readOnly: true, pooling: false)))
            before = TableCounts(connection);

        File.Copy(source, target, overwrite: false);
        try
        {
            using (var connection = Db.Open(Db.ConnectionStringFor(target, sourceKey, pooling: false)))
                Db.Execute(connection, $"PRAGMA rekey = \"{key.ToRawKey()}\"");

            using var check = Db.Open(Db.ConnectionStringFor(target, key, readOnly: true, pooling: false));
            var integrity = Db.Query(check, "PRAGMA integrity_check", r => r.Str(0) ?? string.Empty);
            if (integrity is not ["ok"]) throw new InvalidOperationException("The encrypted copy failed the integrity check: " + string.Join("; ", integrity.Take(3)));
            var after = TableCounts(check);
            var different = before.Where(t => !after.TryGetValue(t.Key, out var n) || n != t.Value).Select(t => t.Key).ToList();
            if (different.Count > 0 || after.Count != before.Count)
                throw new InvalidOperationException("The encrypted copy does not hold the same rows (" + string.Join(", ", different.Take(5)) + ").");
        }
        catch
        {
            SqliteConnection.ClearAllPools();
            DeleteLeftover(target);
            throw;
        }
    }

    /// <summary>Rows per table (sqlite_master's tables), for checking a copy.</summary>
    internal static IReadOnlyDictionary<string, long> TableCounts(SqliteConnection connection) =>
        Db.Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", r => r.Str(0) ?? string.Empty)
            .ToDictionary(t => t, t => Db.ScalarLong(connection, $"SELECT COUNT(*) FROM \"{t.Replace("\"", "\"\"", StringComparison.Ordinal)}\""), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The one-time upgrade: merges the plain database's WAL, writes an encrypted copy beside it, keeps the plain file as a
    /// before-encryption copy, then moves the encrypted copy over the database. A crash before the move leaves the plain
    /// database as it was (the next start does it again); after the move the key is already stored.
    /// </summary>
    private static void EncryptInPlace(string db, DatabaseKey key, DateTime now)
    {
        LogService.Info("Database encryption: encrypting the existing database (one-time upgrade)");
        SqliteConnection.ClearAllPools();
        using (var connection = Db.Open(Db.ConnectionStringFor(db, null, pooling: false)))
            Db.Query(connection, "PRAGMA wal_checkpoint(TRUNCATE)", r => r.Int(0));
        SqliteConnection.ClearAllPools();

        var upgrade = UpgradePathFor(db);
        EncryptCopy(db, null, upgrade, key);

        Directory.CreateDirectory(BeforeEncryptionFolder);
        var copy = Path.Combine(BeforeEncryptionFolder, BeforeEncryptionPrefix + now.ToString(DateFormat, CultureInfo.InvariantCulture) + ".db");
        File.Copy(db, copy, overwrite: true);

        SqliteConnection.ClearAllPools();
        DeleteLeftover(db + "-wal");
        DeleteLeftover(db + "-shm");
        File.Move(upgrade, db, overwrite: true);
        LogService.Info($"Database encryption: done; the plain original is kept as {Path.GetFileName(copy)} until {(now + BeforeEncryptionKeep).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// Encrypts the plain backups in the Backups folder with the device key (taken before Stage 1d, or restored from
    /// elsewhere), each through a copy that replaces it only when it checks out. Returns how many. Runs inside the backup gate.
    /// </summary>
    public static int EncryptPlainBackups()
    {
        var key = GlobalConfig.databaseKey;
        if (key is null || !Directory.Exists(BackupService.Folder)) return 0;
        var done = 0;
        BackupService.Serialised(() =>
        {
            foreach (var backup in Directory.GetFiles(BackupService.Folder, "*.db"))
            {
                try
                {
                    if (!IsPlainFile(backup)) continue;
                    var written = File.GetLastWriteTime(backup);
                    var temporary = backup + ".partial"; // swept by the backup pruning if a crash leaves it
                    DeleteLeftover(temporary);
                    EncryptCopy(backup, null, temporary, key);
                    SqliteConnection.ClearAllPools();
                    File.Move(temporary, backup, overwrite: true);
                    File.SetLastWriteTime(backup, written); // the backup keeps its date in the list
                    done++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or InvalidOperationException)
                {
                    LogService.Error($"Could not encrypt the backup {Path.GetFileName(backup)}", e);
                }
            }
        });
        if (done > 0) LogService.Info($"Database encryption: encrypted {done.ToString(CultureInfo.InvariantCulture)} plain backups");
        return done;
    }

    /// <summary>
    /// Deletes before-encryption copies older than <see cref="BeforeEncryptionKeep"/> (by the date in the name). Returns how many. None
    /// while <see cref="KeepsPlainCopies"/>.
    /// </summary>
    public static int PruneBeforeEncryptionCopies(DateTime now)
    {
        if (!Directory.Exists(BeforeEncryptionFolder) || KeepsPlainCopies) return 0;
        var removed = 0;
        foreach (var file in Directory.GetFiles(BeforeEncryptionFolder, BeforeEncryptionPrefix + "*.db"))
        {
            var stem = Path.GetFileNameWithoutExtension(file)[BeforeEncryptionPrefix.Length..];
            if (!DateTime.TryParseExact(stem, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)) continue;
            if (now - taken < BeforeEncryptionKeep) continue;
            if (Cleanup.TryDeleteFile(file, "before-encryption copy")) removed++;
        }
        return removed;
    }

    // ------------------------------------------------------------------ state

    /// <param name="WasUsed">False only until the database was made or found (<see cref="MarkUsed"/>); a state file from before 2.101.0 has null and counts as used.</param>
    /// <param name="StartedEmptyAt">When a person started with an empty database in place of a lost one.</param>
    /// <param name="RestoredAt">When a person restored a backup after that.</param>
    /// <param name="Join">The copy of a join that has not ended (<see cref="InterruptedJoin"/>).</param>
    private sealed record EncryptionState(string InstallationId, bool RecoveryKeySaved, bool? WasUsed = null, DateTime? StartedEmptyAt = null,
        DateTime? RestoredAt = null, JoinNote? Join = null);

    private static string StatePath => Path.Combine(GlobalConfig.appFolder, StateFileName);

    private static string UpgradePathFor(string db) => db + ".encrypting";

    private static DatabaseKey NewKey(IDeviceSecrets store, string name)
    {
        var key = DatabaseKey.Create();
        store.Write(name, key.ToBytes());
        // The key must be readable back before any data depends on it.
        if (store.Read(name) is not { } back || !DatabaseKey.FromBytes(back).Equals(key))
            throw new InvalidOperationException($"The device key could not be stored ({store.Kind}).");
        state = state! with { RecoveryKeySaved = false };
        SaveState(state);
        LogService.Info("Database encryption: a new device key was made");
        return key;
    }

    private static void Use(DatabaseKey key)
    {
        GlobalConfig.databaseKey = key;
        IsLocked = false;
    }

    /// <summary>
    /// The state file, or its <c>.bak</c> copy when the file can't be read; null only when neither exists (a new
    /// installation). An existing state that can't be read is never replaced (security review of 1 Dec): its installation
    /// id names the stored key, so a new id would lose it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The state exists but neither copy can be read.</exception>
    private static EncryptionState? LoadState()
    {
        var backup = StatePath + ".bak";
        if (!File.Exists(StatePath) && !File.Exists(backup)) return null;
        foreach (var path in new[] { StatePath, backup })
        {
            try
            {
                if (File.Exists(path) && JsonSerializer.Deserialize<EncryptionState>(File.ReadAllText(path)) is { InstallationId.Length: > 0 } read)
                    return read;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                LogService.Warn($"Could not read {Path.GetFileName(path)}: {e.Message}");
            }
        }
        throw new InvalidOperationException($"{StateFileName} can't be read");
    }

    // The .bak is written first, so one complete copy exists at every moment.
    private static void SaveState(EncryptionState value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions { WriteIndented = true });
        DeviceSecrets.WriteAtomically(StatePath + ".bak", bytes);
        DeviceSecrets.WriteAtomically(StatePath, bytes);
    }

    private static void DeleteLeftover(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Test hook: forgets the state read by <see cref="Prepare"/> (each test has its own data folder).</summary>
    internal static void ResetForTests()
    {
        lock (Gate)
        {
            secrets = null;
            state = null;
            IsLocked = false;
            Problem = null;
            IsFileBusy = false;
            InterruptedJoin = null;
            SetMissing(false);
        }
    }
}
