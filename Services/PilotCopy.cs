using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services;

/// <summary>
/// The pilot copy (D235, <c>deploy/pilot.md</c>): a copy of this database, like Export Database Copy (encrypted with this
/// computer's key, the asset ZIP beside it), without the records that may hold patient values: every dose report (with its
/// units, audit entries and outbox rows) and every artifact image series (D-7: with its files, test links, annotations and
/// audit entries). The copy is built and cleaned in the data folder, its free pages wiped (VACUUM, a checkpoint and a
/// rollback journal), and only the finished file is moved to the chosen place, so that place never holds the removed rows,
/// even for a moment. It is restored on the pilot computer and uploaded to the test sync service from there. This database
/// is not changed. Refused while this database is connected to, or has joined, a sync service.
/// </summary>
public static class PilotCopy
{
    public const string ConnectedMessage =
        "This database is connected to a sync service. Make the pilot copy from a database that has never synced.";

    private const string ArtifactSeries = "SELECT ID FROM ImageSeries WHERE Kind = 'Artifact'";

    /// <summary>What a pilot copy left out.</summary>
    public sealed record Result(int DoseReports, int ArtifactSeries);

    /// <summary>Writes the pilot copy to <paramref name="path"/>.</summary>
    /// <exception cref="InvalidOperationException">Connected or joined (<see cref="ConnectedMessage"/>), or a target
    /// <see cref="BackupService.BackupTo"/> refuses.</exception>
    public static Result Write(string path)
    {
        using (var live = Db.Open())
        {
            if (SyncSettings.ServerAddress(GlobalConfig.ConnectionString) is not null || SyncStore.GetState(live, SyncEngine.JoinedKey) == "1")
                throw new InvalidOperationException(ConnectedMessage);
        }

        BackupService.EnsureTargetCanBeReplaced(path);
        var work = Path.Combine(GlobalConfig.appFolder, $"pilot copy {Guid.NewGuid():N}.partial.db");
        try
        {
            BackupService.BackupTo(work);
            Result result;
            using (var copy = Db.Open(Db.ConnectionStringFor(work, GlobalConfig.databaseKey, pooling: false)))
            {
                result = SyncStore.Untracked(copy, t => new Result(RemoveDoseReports(copy, t), RemoveArtifactSeries(copy, t)));
                // Deleted rows stay readable in free pages until the file is rebuilt; then nothing is left in a WAL either.
                Db.Execute(copy, "VACUUM");
                Db.Execute(copy, "PRAGMA wal_checkpoint(TRUNCATE)");
                Db.Execute(copy, "PRAGMA journal_mode = DELETE");
            }

            File.Move(work, path, overwrite: true);
            var assets = BackupService.AssetsPathFor(work);
            if (File.Exists(assets)) File.Move(assets, BackupService.AssetsPathFor(path), overwrite: true);
            LogService.Info($"Pilot copy written to {Path.GetFileName(path)} without {result.DoseReports} dose reports and {result.ArtifactSeries} artifact series");
            return result;
        }
        finally
        {
            foreach (var leftover in new[] { work, work + "-wal", work + "-shm", work + "-journal", BackupService.AssetsPathFor(work) })
                if (File.Exists(leftover)) Cleanup.TryDeleteFile(leftover, "the unfinished pilot copy");
        }
    }

    private static int RemoveDoseReports(SqliteConnection copy, SqliteTransaction t)
    {
        if (!Db.TableExists(copy, "DoseReports")) return 0;
        Db.Execute(t, "DELETE FROM DoseReportUnits");
        Db.Execute(t, "DELETE FROM AuditLog WHERE Entity = 'DoseReport'");
        if (Db.TableExists(copy, "SyncOutbox")) Db.Execute(t, "DELETE FROM SyncOutbox WHERE TableName IN ('DoseReports', 'DoseReportUnits')");
        return Db.Execute(t, "DELETE FROM DoseReports");
    }

    private static int RemoveArtifactSeries(SqliteConnection copy, SqliteTransaction t)
    {
        if (!Db.TableExists(copy, "ImageSeries")) return 0;
        foreach (var child in new[] { "ImageAnnotations", "ImageSeriesFiles", "ImageSeriesTests" })
            if (Db.TableExists(copy, child))
                Db.Execute(t, $"DELETE FROM {child} WHERE ImageSeriesID IN ({ArtifactSeries})");
        Db.Execute(t, $"DELETE FROM AuditLog WHERE Entity = 'ImageSeries' AND EntityID IN (SELECT CAST(ID AS TEXT) FROM ImageSeries WHERE Kind = 'Artifact')");
        return Db.Execute(t, "DELETE FROM ImageSeries WHERE Kind = 'Artifact'");
    }
}
