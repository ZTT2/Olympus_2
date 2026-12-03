using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// Joining a sync service (OLY-19 §14.2, 3b decision 3A): the database in this data folder is replaced by a new, empty one marked
/// as joining, and the old one is kept in the Backups folder as a "before joining" copy (never pruned). The swap uses the same
/// online-backup copy as a restore, so the file keeps this computer's key; a failed join puts the copy back with <see cref="Restore"/>.
/// </summary>
public static partial class BackupService
{
    /// <summary>The copy of the database a join replaced; <see cref="Prune"/> never removes it.</summary>
    public const string BeforeJoiningPrefix = "Olympus before joining ";

    /// <summary>
    /// Saves a "before joining" copy, then replaces the database with a new, empty one that is joining a sync service
    /// (<see cref="SyncStore.PrepareForJoining"/>, then the schema with no seeding). Background work stops first
    /// (<see cref="DatabaseRestoring"/>); <see cref="DatabaseRestored"/> is not raised: the caller finishes the join (sign-in and
    /// the first pull), then calls <see cref="FinishReplacement"/>, or restores the returned copy if it failed. Administrators only.
    /// </summary>
    /// <exception cref="InvalidOperationException">Not an administrator, the database is locked, or background work refused.</exception>
    public static BackupInfo ReplaceWithJoiningDatabase(DateTime now)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can join a sync service.");
        var key = GlobalConfig.databaseKey ?? throw new InvalidOperationException("The database is locked.");
        DatabaseRestoring?.Invoke(null, EventArgs.Empty);

        BackupInfo before;
        lock (BackupGate)
        {
            before = CreateBackup(BeforeJoiningPrefix, now);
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
            }
            finally
            {
                DeletePartial(fresh);
            }

            // The schema, with every seeder held back by JoinPending until the first full pull (D166).
            Models.Testing.Suites.SuiteSeeder.ResetState();
            DatabaseSchema.EnsureCreated(includeSuites: true);
            StartupTasks.IntegrityProblem = null;
        }

        LogService.Info($"Database replaced for joining a sync service (previous database saved as {before.FileName})");
        return before;
    }

    /// <summary>Signs everyone out after a join replaced the database (the accounts are the service's now).</summary>
    public static void FinishReplacement() => DatabaseRestored?.Invoke(null, EventArgs.Empty);
}
