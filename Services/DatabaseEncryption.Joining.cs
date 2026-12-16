using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// A join of a sync service that a crash or a power cut stopped (Q86): the database is then the joining one, perhaps without any account
/// to sign in with. The name of the "before joining" copy is in the state file from before the swap until the join has ended, so the next
/// start finds it and the Joining Was Interrupted page offers to put exactly that copy back.
/// </summary>
public static partial class DatabaseEncryption
{
    /// <summary>A join that has not ended, in the state file.</summary>
    /// <param name="File">The name (not the path) of the "before joining" copy.</param>
    /// <param name="StartedBy">The administrator who started the join.</param>
    public sealed record JoinNote(string File, string? StartedBy);

    /// <summary>What a start found of such a join.</summary>
    /// <param name="HasAccounts">The joining database has accounts, so a person can also sign in to it.</param>
    /// <param name="IsComplete">The first full pull ended: perhaps only the note could not be removed.</param>
    /// <param name="IsCopyMissing">The "before joining" copy is not in the backup folder.</param>
    /// <param name="IsCopyDamaged">It is there, but it is no good database; <paramref name="IsCopyMissing"/> is true as well.</param>
    /// <param name="Unsent">Changes made in the joining database that the service does not have yet.</param>
    public sealed record InterruptedJoinCopy(JoinNote Note, bool HasAccounts = false, bool IsComplete = false, bool IsCopyMissing = false, long Unsent = 0, bool IsCopyDamaged = false)
    {
        /// <summary>
        /// The join ended well and only its note stayed: a person can sign in to a working database, so nothing replaces it from here. An
        /// administrator finds the old one in Admin › Backups.
        /// </summary>
        public bool HasEnded => IsComplete && HasAccounts;

        /// <summary>Nobody can sign in and the copy is gone: only another backup helps.</summary>
        public bool NeedsOtherBackup => IsCopyMissing && !HasAccounts;

        /// <summary>Somebody's work is in the joining database alone: the put-back asks for <see cref="PutBackWord"/>.</summary>
        public bool NeedsWord => HasAccounts && Unsent > 0;
    }

    /// <summary>What the person types to put the old database back when that takes unsent work away.</summary>
    public const string PutBackWord = "PUT BACK";

    /// <summary>Set while a person has to decide about an interrupted join (<see cref="IsLocked"/> is true as well); null otherwise.</summary>
    public static InterruptedJoinCopy? InterruptedJoin { get; private set; }

    /// <summary>A join is about to replace the database; <paramref name="before"/> is the copy of it.</summary>
    internal static void NoteJoin(BackupInfo before, string? startedBy) => SaveJoin(new JoinNote(before.FileName, startedBy));

    /// <summary>The join has ended, or its copy is back. A failure is only logged: the next start then asks once more.</summary>
    internal static void ForgetJoin()
    {
        try
        {
            SaveJoin(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Database: the end of the join could not be noted", e);
        }
    }

    private static void SaveJoin(JoinNote? join)
    {
        lock (Gate)
        {
            if (state is null || state.Join == join) return;
            state = state with { Join = join };
            SaveState(state);
        }
    }

    /// <summary>The copy to offer when this start finds a join that did not end; null when there is nothing to decide.</summary>
    private static InterruptedJoinCopy? FindInterruptedJoin(string db, DatabaseKey key)
    {
        if (state?.Join is not { } note) return null;
        var copy = CopyPath(note);
        var isDamaged = copy is not null && !IsGoodCopy(copy, key);
        var found = new InterruptedJoinCopy(note, IsCopyMissing: copy is null || isDamaged, IsCopyDamaged: isDamaged);
        try
        {
            using var connection = Db.Open(Db.ConnectionStringFor(db, key, pooling: false));
            if (SyncStore.IsJoined(connection))
                return found with
                {
                    HasAccounts = Count(connection, "Users") > 0, IsComplete = !SyncStore.IsJoinPending(connection), Unsent = Count(connection, "SyncOutbox"),
                };
        }
        catch (SqliteException e) when (e.SqliteErrorCode is not (5 or 6 or 14))   // a busy file has its own message
        {
            LogService.Error("Database: the database of an interrupted join can't be read", e);
            return found;
        }

        ForgetJoin();   // stopped before the swap: this is still the old database
        return null;
    }

    private static bool IsGoodCopy(string path, DatabaseKey key)
    {
        try
        {
            return BackupService.Validate(path, key).IsValid;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error("Database: the copy from before joining can't be read", e);
            return false;
        }
    }

    private static bool IsDamaged(string db, DatabaseKey key)
    {
        try
        {
            using var connection = Db.Open(Db.ConnectionStringFor(db, key, readOnly: true, pooling: false));
            return Db.Query(connection, "PRAGMA integrity_check", r => r.Str(0)) is not ["ok"];
        }
        catch (SqliteException e)
        {
            return e.SqliteErrorCode is not (5 or 6 or 14);
        }
    }

    private static long Count(SqliteConnection connection, string table) =>
        Db.TableExists(connection, table) ? Db.ScalarLong(connection, $"SELECT COUNT(*) FROM {table}") : 0;

    // Only a "before joining" copy in this practice's own backup folder, whatever the state file says.
    private static string? CopyPath(JoinNote join)
    {
        if (Path.GetFileName(join.File) != join.File || !join.File.StartsWith(BackupService.BeforeJoiningPrefix, StringComparison.Ordinal)) return null;
        var path = Path.Combine(BackupService.Folder, join.File);
        return File.Exists(path) ? path : null;
    }

    private static DatabaseLockState LockForInterruptedJoin(InterruptedJoinCopy join)
    {
        GlobalConfig.databaseKey = null;
        IsLocked = true;
        InterruptedJoin = join;
        LogService.Error($"Database: joining a sync service was interrupted; waiting for a decision (copy {join.Note.File}{(join.IsCopyDamaged ? ", damaged" : join.IsCopyMissing ? ", not found" : "")})");
        return DatabaseLockState.JoinInterrupted;
    }

    /// <summary>
    /// Puts the copy of the interrupted join back. Null when it is there, otherwise what to tell the person; the caller then runs
    /// <see cref="ContinueAfterMissing"/> on the UI thread. Nobody is signed in here, so it takes only the one copy the join noted; when that
    /// is gone and the joining database has no account, a backup of the list. As every restore, it keeps a copy of the database it replaces;
    /// one that is too damaged to copy stays beside it under a ".kept" name.
    /// </summary>
    /// <param name="other">The backup chosen while <see cref="InterruptedJoinCopy.NeedsOtherBackup"/>; not used otherwise.</param>
    /// <param name="typed"><see cref="PutBackWord"/> when <see cref="InterruptedJoinCopy.NeedsWord"/>.</param>
    internal static string? PutBackInterruptedJoin(DateTime now, BackupInfo? other = null, string? typed = null)
    {
        InterruptedJoinCopy join;
        DatabaseKey key;
        lock (Gate)
        {
            if (InterruptedJoin is not { } open || StoredKey() is not { } stored) return "Olympus is still starting. Try again in a moment.";
            (join, key) = (open, stored);
        }

        if (join.HasEnded) return "This join is complete. An administrator can restore the old database in Admin › Backups.";
        if (join.NeedsWord && !string.Equals(typed?.Trim(), PutBackWord, StringComparison.Ordinal)) return $"Type {PutBackWord} to put the old database back.";
        var path = join.IsCopyMissing ? null : CopyPath(join.Note);
        if (path is null && join.NeedsOtherBackup) path = BackupsToRestore().FirstOrDefault(b => b.Path == other?.Path)?.Path;
        if (path is null) return join.NeedsOtherBackup ? "Choose a backup." : $"The copy {join.Note.File} is damaged or not in the backup folder any more.";
        var isBack = false;
        try
        {
            GlobalConfig.databaseKey = key;   // the app stays locked until the copy is in place
            var check = BackupService.Validate(path);
            if (!check.IsValid) return check.Message;
            var note = join.Note.StartedBy is { } by ? $"join started by {by}" : "after a join that stopped";
            try
            {
                BackupService.PutBackInterruptedJoin(path, now, note);
            }
            catch (Exception e) when (e is not OutOfMemoryException && IsDamaged(GlobalConfig.currentDBPath, key))
            {
                LogService.Error("Database: the new database of the join is too damaged to copy; it is set aside", e);
                if (ReplaceDamaged(path, now, note) is { } problem) return problem;
            }
            isBack = true;
        }
        finally
        {
            if (!isBack) GlobalConfig.databaseKey = null;
        }

        lock (Gate)
        {
            InterruptedJoin = null;
            ForgetJoin();
            NoteRestored(now);
            Use(key);
        }
        return null;
    }

    /// <summary>The way of <see cref="RestoreMissing"/>: the damaged file and its logs get ".kept" names, then the copy takes the empty place.</summary>
    private static string? ReplaceDamaged(string backup, DateTime now, string note)
    {
        lock (Gate)
        {
            var db = GlobalConfig.currentDBPath;
            SqliteConnection.ClearAllPools();
            var aside = SetAsideLogs(db, now);
            var isBack = false;
            try
            {
                var kept = $"{db}.kept {now.ToString(DateFormat, CultureInfo.InvariantCulture)}";
                File.Move(db, kept, overwrite: false);
                aside.Add((db, kept));
                SetMissing(true);
                if (RestoreMissing(backup, null, now, out _) is { } problem) return problem;
                _restoredNote = note;
                isBack = true;
                return null;
            }
            finally
            {
                if (!isBack)
                {
                    SetMissing(false);
                    PutBackLogs(aside);
                }
            }
        }
    }

    /// <summary>
    /// Opens the joining database as it is, when it has accounts. The copy stays in the Backups folder; while the first full pull is
    /// not complete the next start asks again.
    /// </summary>
    public static string? KeepInterruptedJoin()
    {
        lock (Gate)
        {
            if (InterruptedJoin is not { HasAccounts: true } || StoredKey() is not { } key) return "There is no account in the new database yet.";
            using (var connection = Db.Open(Db.ConnectionStringFor(GlobalConfig.currentDBPath, key, pooling: false)))
                if (!SyncStore.IsJoinPending(connection)) ForgetJoin();
            InterruptedJoin = null;
            Use(key);
            return null;
        }
    }

    private static DatabaseKey? StoredKey() =>
        state is not null && secrets?.Read(DeviceSecrets.DatabaseKeyName(state.InstallationId)) is { Length: DatabaseKey.Length } bytes
            ? DatabaseKey.FromBytes(bytes)
            : null;
}
