using System;
using System.Collections.Generic;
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

    private static string? _restoredFrom, _restoredNote;

    /// <summary>Test hook: runs at a named moment while a backup is put in place ("copied", "logs aside").</summary>
    internal static Action<string>? AtStep { get; set; }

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
    public static IReadOnlyList<BackupInfo> BackupsToRestore()
    {
        return BackupService.NewestFirst(BackupService.GetBackups().Concat(PlainCopies()).Where(b => b.Size > 0));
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
            DeleteCopy(copy);
            EncryptCopy(backup, opensWith, copy, key);
            SqliteConnection.ClearAllPools();
            // Only the file itself is moved, so nothing of it may still be in its log.
            if (File.Exists(copy + "-wal") && new FileInfo(copy + "-wal").Length > 0) throw new InvalidOperationException("The copy of the backup is not complete.");
            AtStep?.Invoke("copied");
            if (!PutInEmptyPlace(copy, db, now))
            {
                DeleteCopy(copy);
                return FileIsBack;
            }
            DeleteCopy(copy);   // the empty log files beside it
            DeleteWaitingAdministrator();
            NoteRestored(now);
            _restoredFrom = backup;
            SetMissing(false);
            Use(key);
            LogService.Info($"Database: restored from {Path.GetFileName(backup)} in place of the missing file");
            return null;
        }
    }

    private static void DeleteCopy(string copy)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) DeleteLeftover(copy + suffix);
    }

    /// <summary>
    /// A person restored a backup: after an empty start the plain before-encryption copies go through the normal clean-up again
    /// (<see cref="PruneBeforeEncryptionCopies"/>). The old encrypted backups stay protected.
    /// </summary>
    internal static void NoteRestored(DateTime now)
    {
        lock (Gate)
        {
            if (state is not { StartedEmptyAt: not null }) return;
            state = state with { RestoredAt = now };
            SaveState(state);
        }
    }

    /// <summary>True while the plain copies can be all that is left of a lost database: a person started empty and has restored no backup since.</summary>
    public static bool KeepsPlainCopies
    {
        get
        {
            lock (Gate) return state?.StartedEmptyAt is { } started && !(state.RestoredAt >= started);
        }
    }

    /// <summary>The unencrypted copies that the encryption upgrade kept, newest first.</summary>
    public static IReadOnlyList<BackupInfo> PlainCopies() =>
        Directory.Exists(BeforeEncryptionFolder)
            ? BackupService.NewestFirst(Directory.GetFiles(BeforeEncryptionFolder, "*.db").Select(f => BackupInfo.Of(new FileInfo(f))))
            : [];

    /// <summary>Deletes the plain copies (administrators only), after the audit entry. Returns how many could not be deleted.</summary>
    public static int DeletePlainCopies()
    {
        Models.ClientAccess.EnsureAdministrator("Only an administrator can delete the unencrypted copies.");
        var copies = PlainCopies();
        if (copies.Count == 0) return 0;
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            Models.Audit.AuditTrail.Record(transaction, BackupService.RestoreEntity, "Before encryption", Models.Audit.AuditTrail.Deleted, null,
                string.Join(", ", copies.Select(c => c.FileName)), null);
            transaction.Commit();
        }
        return copies.Count(c => !Cleanup.TryDeleteFile(c.Path, "before-encryption copy"));
    }

    /// <summary>
    /// Starts with a new empty database in place of the missing one, after the person typed <see cref="StartEmptyWord"/>. Null when it
    /// may go on (<see cref="ContinueAfterMissing"/>), otherwise what to tell the person. No backup is deleted, now or later.
    /// </summary>
    /// <param name="administratorPasswordHash">The password of the new database's administrator, so that the shipped one never opens it.</param>
    public static string? StartEmpty(string? typed, string administratorPasswordHash, DateTime now)
    {
        ArgumentException.ThrowIfNullOrEmpty(administratorPasswordHash);
        lock (Gate)
        {
            if (!IsMissing || secrets is null || state is null) return "Olympus is still starting. Try again in a moment.";
            if (!string.Equals(typed?.Trim(), StartEmptyWord, StringComparison.Ordinal)) return $"Type {StartEmptyWord} to start with an empty database.";
            var db = GlobalConfig.currentDBPath;
            if (!IsEmptyPlace(db)) return FileIsBack;
            var keyName = DeviceSecrets.DatabaseKeyName(state.InstallationId);
            var key = secrets.Read(keyName) is { Length: DatabaseKey.Length } bytes ? DatabaseKey.FromBytes(bytes) : NewKey(secrets, keyName);
            var aside = SetAsideLogs(db, now);
            AtStep?.Invoke("logs aside");
            if (!IsEmptyPlace(db))
            {
                PutBackLogs(aside);
                return FileIsBack;
            }
            // Both stored first: the backups are protected before there is a database that could be backed up.
            state = state with { StartedEmptyAt = now };
            SaveState(state);
            secrets.Write(AdministratorSecret(state.InstallationId), System.Text.Encoding.UTF8.GetBytes(StampOf(now) + administratorPasswordHash));
            SetMissing(false);
            Use(key);
            LogService.Warn("Database: a person started with an empty database in place of the missing file; the old backups are kept");
            return null;
        }
    }

    // In front of the hash: which empty start it belongs to. One of an older start is never used.
    private static string StampOf(DateTime start) => start.ToString("O", CultureInfo.InvariantCulture) + "\n";

    private static string AdministratorSecret(string installation) => $"start-empty-administrator-{installation}";

    /// <summary>
    /// The password hash that <see cref="StartEmpty"/> got, for the schema step that makes the administrator; null otherwise. It waits in
    /// the device secret store, so a start that did not finish never ends with the shipped password.
    /// </summary>
    public static string? NewAdministratorPasswordHash()
    {
        lock (Gate)
        {
            if (state?.StartedEmptyAt is not { } start || secrets?.Read(AdministratorSecret(state.InstallationId)) is not { Length: > 0 } bytes) return null;
            var (text, stamp) = (System.Text.Encoding.UTF8.GetString(bytes), StampOf(start));
            return text.StartsWith(stamp, StringComparison.Ordinal) ? text[stamp.Length..] : null;
        }
    }

    /// <summary>The database is there with its administrator: the waiting hash goes.</summary>
    public static void ForgetNewAdministratorPassword()
    {
        lock (Gate) DeleteWaitingAdministrator();
    }

    private static void DeleteWaitingAdministrator()
    {
        if (state?.StartedEmptyAt is not null) secrets?.Delete(AdministratorSecret(state.InstallationId));
    }

    /// <summary>Opens the database after <see cref="RestoreMissing"/> or <see cref="StartEmpty"/>, as after Unlock: the schema, then the sign-in page.</summary>
    public static void ContinueAfterMissing()
    {
        var (from, note) = (_restoredFrom, _restoredNote);
        (_restoredFrom, _restoredNote) = (null, null);
        Unlocked?.Invoke(null, EventArgs.Empty);
        if (from is not null) BackupService.FinishRestoreInPlace(from, note);
    }

    // The write-ahead log of the lost database must not run into another one; it can still hold the last changes, so it is kept.
    private static List<(string Log, string Kept)> SetAsideLogs(string db, DateTime now)
    {
        var moved = new List<(string Log, string Kept)>();
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            if (!File.Exists(db + suffix)) continue;
            var kept = $"{db}{suffix}.kept {now.ToString(DateFormat, CultureInfo.InvariantCulture)}";
            File.Move(db + suffix, kept, overwrite: true);
            moved.Add((db + suffix, kept));
        }
        return moved;
    }

    // The database is there again: its log belongs beside it. One that came back with it stays, and the kept one too.
    private static void PutBackLogs(List<(string Log, string Kept)> aside)
    {
        foreach (var (log, kept) in aside)
            if (!File.Exists(log)) File.Move(kept, log, overwrite: false);
    }

    /// <summary>
    /// Moves the copy to the place of the lost database, and nothing is ever written over: false, with everything as it was, when a file
    /// with content is there (a drive or a cloud folder came back).
    /// </summary>
    private static bool PutInEmptyPlace(string copy, string db, DateTime now)
    {
        if (!IsEmptyPlace(db)) return false;
        var aside = SetAsideLogs(db, now);
        try
        {
            AtStep?.Invoke("logs aside");
            if (TakeAwayEmptyFile(db))
            {
                File.Move(copy, db, overwrite: false);   // fails when a file came back in this moment
                return true;
            }
        }
        catch (IOException) when (File.Exists(db) && File.Exists(copy))
        {
            LogService.Warn("Database: the file came back while a backup was put in its place; the backup was not used");
        }
        catch
        {
            PutBackLogs(aside);
            throw;
        }

        PutBackLogs(aside);
        return false;
    }

    // Moved before its size is read, so a file that gets its content in between is never deleted.
    private static bool TakeAwayEmptyFile(string db)
    {
        if (!File.Exists(db)) return true;
        var aside = db + ".empty";
        DeleteEmptyFile(aside);
        File.Move(db, aside, overwrite: false);
        if (DeleteEmptyFile(aside)) return true;
        File.Move(aside, db, overwrite: false);
        return false;
    }

    private static bool DeleteEmptyFile(string path)
    {
        if (!File.Exists(path)) return true;
        if (new FileInfo(path).Length > 0) return false;
        File.Delete(path);
        return true;
    }
}
