using System;
using System.Collections.Concurrent;
using System.IO;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// Joining a sync service (OLY-19 §14.2, 3b decision 3A): the database in this data folder is replaced by a new, empty one marked
/// as joining, and the old one is kept in the Backups folder as a "before joining" copy (never pruned). The swap uses the same
/// online-backup copy as a restore, so the file keeps this computer's key; a failed join puts the copy back with <see cref="PutBackBeforeJoining"/>.
/// </summary>
public static partial class BackupService
{
    /// <summary>The copy of the database a join replaced; <see cref="Prune"/> never removes it.</summary>
    public const string BeforeJoiningPrefix = "Olympus before joining ";

    /// <summary>
    /// Saves a "before joining" copy, then replaces the database with a new, empty one that is joining a sync service
    /// (<see cref="SyncStore.PrepareForJoining"/>, then the schema with no seeding). Background work stops first
    /// (<see cref="DatabaseRestoring"/>); <see cref="DatabaseRestored"/> is not raised: the caller finishes the join (sign-in and
    /// the first pull), then calls <see cref="FinishReplacement"/>, or <see cref="PutBackBeforeJoining"/> if it failed. Administrators only.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">Not an administrator.</exception>
    /// <exception cref="InvalidOperationException">The database is locked, or background work refused: nothing was replaced.</exception>
    /// <exception cref="JoinSwapException">The swap itself failed after the copy was made: put that copy back.</exception>
    public static BackupInfo ReplaceWithJoiningDatabase(DateTime now)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can join a sync service.");
        var key = GlobalConfig.databaseKey ?? throw new InvalidOperationException("The database is locked.");
        DatabaseRestoring?.Invoke(null, EventArgs.Empty);

        BackupInfo before;
        lock (BackupGate)
        {
            before = CreateBackup(BeforeJoiningPrefix, now);
            DatabaseEncryption.NoteJoin(before, GlobalConfig.currentUser?.Username);   // for a crash from here on
            OpenJoins[before.Path] = GlobalConfig.currentUser?.Username;
            var fresh = PartialPathFor(Path.Combine(Folder, "join.db"));
            try
            {
                using (var connection = Db.Open(Db.ConnectionStringFor(fresh, key, pooling: false)))
                    SyncStore.PrepareForJoining(connection);

                // The online backup overwrites every page of the live file with the empty, joining one.
                SqliteConnection.ClearAllPools();
                using (var from = Db.Open(Db.ConnectionStringFor(fresh, key, readOnly: true, pooling: false)))
                using (var target = Db.Open(Db.ConnectionStringFor(GlobalConfig.currentDBPath, key, pooling: false)))
                    from.BackupDatabase(target);
                SqliteConnection.ClearAllPools();

                // The schema, with every seeder held back by JoinPending until the first full pull (D166).
                Models.Testing.Suites.SuiteSeeder.ResetState();
                DatabaseSchema.EnsureCreated(includeSuites: true);
                StartupTasks.IntegrityProblem = null;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                throw new JoinSwapException(before, e);
            }
            finally
            {
                DeletePartial(fresh);
            }
        }

        LogService.Info($"Database replaced for joining a sync service (previous database saved as {before.FileName})");
        return before;
    }

    // The copies of the joins that are still open, each with the administrator who started the join.
    private static readonly ConcurrentDictionary<string, string?> OpenJoins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Signs everyone out after a join replaced the database (the accounts are the service's now).</summary>
    public static void FinishReplacement(BackupInfo before)
    {
        OpenJoins.TryRemove(before.Path, out _);
        DatabaseEncryption.ForgetJoin();
        DatabaseRestored?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Puts back the database that a failed join replaced. It does not ask who is signed in now: an administrator started the join, and
    /// its half-filled database does not know that account. So it takes only the copy that this same join made, and only once; every
    /// other file goes through <see cref="Restore"/>, which asks.
    /// </summary>
    /// <exception cref="InvalidOperationException">Not the copy of an open join, or the copy can't be restored.</exception>
    internal static void PutBackBeforeJoining(BackupInfo before, DateTime now)
    {
        if (!OpenJoins.TryRemove(before.Path, out var startedBy)) throw new InvalidOperationException("This is not the database of a join in progress.");
        RestoreChecked(before.Path, now, backupKey: null, startedBy);
        DatabaseEncryption.ForgetJoin();
    }

    /// <summary>
    /// The same at the start after a crash, for <see cref="DatabaseEncryption.PutBackInterruptedJoin"/>, which chose and checked the copy.
    /// Nothing runs yet, so no restore event is raised. Nobody is signed in: the audit entry names nobody, and <paramref name="note"/> says
    /// who started the join.
    /// </summary>
    internal static void PutBackInterruptedJoin(string path, DateTime now, string note)
    {
        lock (BackupGate) RestoreLocked(path, now, KeyFor(path, backupKey: null), by: null, note);
    }
}

/// <summary>A join failed while it replaced the database: <see cref="Before"/> is the copy to put back.</summary>
public sealed class JoinSwapException(BackupInfo before, Exception inner) : Exception("The database could not be replaced for the join.", inner)
{
    public BackupInfo Before { get; } = before;
}
