using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// The database of a practice that was used before is gone or has no bytes (Q86). It is never replaced by a new empty one in silence,
/// because that would look like lost data and its later backups would push the good ones out. The person decides on the Database Not
/// Found page: restore a backup, or start empty after typing <see cref="StartEmptyWord"/>. Until then the app stays locked and every
/// connection is read only (<see cref="GlobalConfig.databaseMissing"/>).
/// </summary>
public static partial class DatabaseEncryption
{
    /// <summary>What the person types to start with an empty database.</summary>
    public const string StartEmptyWord = "START EMPTY";

    private const string FileIsBack = "The database file is there again. Close Olympus and start it again.";

    private static string? _restoredFrom;

    /// <summary>The database is gone and nobody has decided yet (<see cref="IsLocked"/> is true as well).</summary>
    public static bool IsMissing { get; private set; }

    /// <summary>When a person started empty in place of a lost database: backups from before it are never deleted automatically.</summary>
    public static DateTime? StartedEmptyAt
    {
        get
        {
            lock (Gate) return state?.StartedEmptyAt;
        }
    }

    private static void SetMissing(bool missing) => GlobalConfig.databaseMissing = IsMissing = missing;

    private static bool IsEmptyPlace(string db) => !File.Exists(db) || new FileInfo(db).Length == 0;

    // A practice that was added here waits with the password of its administrator. Without it, a new database would open to Admin/Admin.
    private static bool IsAdministratorMissing() =>
        Practices.IsAvailable && !Practices.IsFirstOpen && Practices.NewAdministratorPasswordHash() is null;

    private static bool HasBackups() => BackupsToRestore().Count > 0;

    /// <summary>The backups of this practice's folder, with the plain copies of the encryption upgrade; newest first.</summary>
    public static System.Collections.Generic.IReadOnlyList<BackupInfo> BackupsToRestore()
    {
        var upgrades = Directory.Exists(BeforeEncryptionFolder)
            ? Directory.GetFiles(BeforeEncryptionFolder, "*.db").Select(f => new FileInfo(f)).Select(f => new BackupInfo(f.FullName, f.LastWriteTime, f.Length))
            : [];
        return BackupService.GetBackups().Concat(upgrades).Where(b => b.Size > 0).OrderByDescending(b => b.Created).ToList();
    }

    /// <summary>
    /// Puts a checked copy of the backup in the place of the missing database. Null when it is there, otherwise what to tell the person;
    /// the caller then runs <see cref="ContinueAfterMissing"/> on the UI thread. The backup itself is not changed.
    /// </summary>
    /// <param name="recoveryKey">For a backup that this computer's key does not open.</param>
    /// <param name="needsRecoveryKey">The backup was made with another key.</param>
    public static string? RestoreMissing(string backup, string? recoveryKey, DateTime now, out bool needsRecoveryKey)
    {
        needsRecoveryKey = false;
        lock (Gate)
        {
            if (!IsMissing || secrets is null || state is null) return "Olympus is still starting. Try again in a moment.";
            var db = GlobalConfig.currentDBPath;
            if (!IsEmptyPlace(db)) return FileIsBack;
            DatabaseKey? given = null;
            if (!string.IsNullOrWhiteSpace(recoveryKey))
            {
                given = DatabaseKey.ParseRecoveryKey(recoveryKey, out var mistyped);
                if (given is null) return mistyped;
            }

            var keyName = DeviceSecrets.DatabaseKeyName(state.InstallationId);
            var stored = secrets.Read(keyName) is { Length: DatabaseKey.Length } bytes ? DatabaseKey.FromBytes(bytes) : null;
            var isPlain = IsPlainFile(backup);
            var opensWith = isPlain ? null : given ?? stored;
            if (!isPlain && opensWith is null)
            {
                needsRecoveryKey = true;
                return "This computer has no key for this backup. Enter the recovery key that an administrator saved.";
            }

            var check = BackupService.Validate(backup, opensWith);
            if (!check.IsValid)
            {
                needsRecoveryKey = check.NeedsRecoveryKey;
                return check.Message;
            }

            // The key of this computer stays; without one the recovery key becomes it, so the other backups open too.
            var key = stored ?? given;
            if (key is null) key = NewKey(secrets, keyName);
            else if (stored is null)
            {
                secrets.Write(keyName, key.ToBytes());
                state = state with { RecoveryKeySaved = true, WasUsed = true };
                SaveState(state);
            }

            var copy = db + ".restoring";
            DeleteLeftover(copy);
            EncryptCopy(backup, opensWith, copy, key);
            SqliteConnection.ClearAllPools();
            SetAsideLogs(db, now);
            if (!IsEmptyPlace(db)) return FileIsBack;
            File.Move(copy, db, overwrite: true);
            _restoredFrom = backup;
            SetMissing(false);
            Use(key);
            LogService.Info($"Database: restored from {Path.GetFileName(backup)} in place of the missing file");
            return null;
        }
    }

    /// <summary>
    /// Starts with a new empty database in place of the missing one, after the person typed <see cref="StartEmptyWord"/>. Null when it
    /// may go on (<see cref="ContinueAfterMissing"/>), otherwise what to tell the person. No backup is deleted, now or later.
    /// </summary>
    public static string? StartEmpty(string? typed, DateTime now)
    {
        lock (Gate)
        {
            if (!IsMissing || secrets is null || state is null) return "Olympus is still starting. Try again in a moment.";
            if (!string.Equals(typed?.Trim(), StartEmptyWord, StringComparison.Ordinal)) return $"Type {StartEmptyWord} to start with an empty database.";
            var db = GlobalConfig.currentDBPath;
            if (!IsEmptyPlace(db)) return FileIsBack;
            var keyName = DeviceSecrets.DatabaseKeyName(state.InstallationId);
            var key = secrets.Read(keyName) is { Length: DatabaseKey.Length } bytes ? DatabaseKey.FromBytes(bytes) : NewKey(secrets, keyName);
            SetAsideLogs(db, now);
            // Stored first: the backups are protected before there is a database that could be backed up.
            state = state with { StartedEmptyAt = now };
            SaveState(state);
            SetMissing(false);
            Use(key);
            LogService.Warn("Database: a person started with an empty database in place of the missing file; the old backups are kept");
            return null;
        }
    }

    /// <summary>Opens the database after <see cref="RestoreMissing"/> or <see cref="StartEmpty"/>, as after Unlock: the schema, then the sign-in page.</summary>
    public static void ContinueAfterMissing()
    {
        var from = _restoredFrom;
        _restoredFrom = null;
        Unlocked?.Invoke(null, EventArgs.Empty);
        if (from is not null) BackupService.FinishRestoreInPlace(from);
    }

    // The write-ahead log of the lost database must not run into another one; it can still hold the last changes, so it is kept.
    private static void SetAsideLogs(string db, DateTime now)
    {
        foreach (var suffix in new[] { "-wal", "-shm" })
            if (File.Exists(db + suffix))
                File.Move(db + suffix, $"{db}{suffix}.kept {now.ToString(DateFormat, CultureInfo.InvariantCulture)}", overwrite: true);
    }
}
