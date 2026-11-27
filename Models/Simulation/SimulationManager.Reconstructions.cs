using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Models.Simulation;

/// <summary>Reconstructions (simulated) of a study: rows of <c>SimulationReconstructions</c>, files under <c>Assets/Simulation/Studies</c>.</summary>
public static partial class SimulationManager
{
    public const int MaxReconstructionNameLength = 80;
    public const string EmptyReconstructionNameMessage = "Enter a name for the reconstruction.";
    public const string LongReconstructionNameMessage = "The reconstruction's name can be at most 80 characters.";
    public const string ReconstructionNotFoundMessage = "This reconstruction no longer exists.";

    private const string ReconstructionColumns = "ID, Uid, StudyID, Name, ParametersJson, Path, IsDefault, SizeBytes, FileCount, CreatedAt";

    /// <summary>A study's reconstructions, oldest first.</summary>
    public static List<SimulationReconstruction> Reconstructions(int studyId) =>
        Db.Query($"SELECT {ReconstructionColumns} FROM SimulationReconstructions WHERE StudyID = $s ORDER BY ID", ReadReconstruction, ("$s", studyId));

    /// <summary>Every study's reconstructions in one read, keyed by study id, oldest first within a study (the Studies list, WP-23).</summary>
    public static ILookup<int, SimulationReconstruction> ReconstructionsByStudy() =>
        Db.Query($"SELECT {ReconstructionColumns} FROM SimulationReconstructions ORDER BY StudyID, ID", ReadReconstruction)
            .ToLookup(r => r.StudyId);

    public static SimulationReconstruction? GetReconstruction(int id) =>
        Db.Query($"SELECT {ReconstructionColumns} FROM SimulationReconstructions WHERE ID = $id", ReadReconstruction, ("$id", id)).FirstOrDefault();

    /// <summary>
    /// Registers a reconstruction of a study (its files are moved into place by <see cref="SimulationStore"/> after this
    /// commits). It gets a new Uid when it has none and the folder <c>Simulation/Studies/&lt;Uid&gt;</c>; the study's first
    /// reconstruction, or one marked <see cref="SimulationReconstruction.IsDefault"/>, becomes the default. Not audited.
    /// Returns its id.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static int AddReconstruction(SimulationReconstruction reconstruction) => AddReconstruction(reconstruction, GlobalConfig.currentUser);

    /// <summary>Registers a reconstruction for <paramref name="by"/> (a simulation job's captured account); otherwise as <see cref="AddReconstruction(SimulationReconstruction)"/>.</summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static int AddReconstruction(SimulationReconstruction reconstruction, User? by)
    {
        ArgumentNullException.ThrowIfNull(reconstruction);
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var apply = InsertReconstruction(tx, reconstruction);
        tx.Commit();
        return apply();
    }

    /// <summary>
    /// Inserts a reconstruction row inside the caller's transaction (name checked, Uid and folder set, default rule applied) and
    /// returns what fills in <paramref name="reconstruction"/> once the transaction has committed (returns the new id).
    /// </summary>
    private static Func<int> InsertReconstruction(SqliteTransaction tx, SimulationReconstruction reconstruction)
    {
        var name = SimulationText.Name(reconstruction.Name, MaxReconstructionNameLength, EmptyReconstructionNameMessage, LongReconstructionNameMessage);
        var uid = string.IsNullOrWhiteSpace(reconstruction.Uid) ? SyncUid.New() : reconstruction.Uid.Trim();
        var path = SimulationStore.StoredReconstructionPath(uid);
        var now = DateTime.UtcNow;
        if (Db.ScalarLong(tx, "SELECT COUNT(*) FROM SimulatedStudies WHERE ID = $s", ("$s", reconstruction.StudyId)) == 0)
            throw new InvalidOperationException(NotFoundMessage);
        var isDefault = reconstruction.IsDefault
                        || Db.ScalarLong(tx, "SELECT COUNT(*) FROM SimulationReconstructions WHERE StudyID = $s", ("$s", reconstruction.StudyId)) == 0;
        if (isDefault) ClearDefault(tx, reconstruction.StudyId);
        var id = (int)Db.ScalarLong(tx, """
                                        INSERT INTO SimulationReconstructions (Uid, StudyID, Name, ParametersJson, Path, IsDefault, SizeBytes, FileCount, CreatedAt)
                                        VALUES ($uid, $s, $name, $params, $path, $default, $size, $files, $now);
                                        SELECT last_insert_rowid();
                                        """,
            ("$uid", uid), ("$s", reconstruction.StudyId), ("$name", name), ("$params", Json(reconstruction.ParametersJson)), ("$path", path),
            ("$default", isDefault), ("$size", reconstruction.SizeBytes), ("$files", reconstruction.FileCount), ("$now", now));
        return () =>
        {
            reconstruction.Id = id;
            reconstruction.Uid = uid;
            reconstruction.Name = name;
            reconstruction.Path = path;
            reconstruction.IsDefault = isDefault;
            reconstruction.CreatedAt = now;
            return id;
        };
    }

    /// <summary>Makes a reconstruction its study's default (the one opened first).</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static void SetDefaultReconstruction(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var studyId = StudyOf(tx, id);
        ClearDefault(tx, studyId);
        Db.Execute(tx, "UPDATE SimulationReconstructions SET IsDefault = 1 WHERE ID = $id", ("$id", id));
        tx.Commit();
    }

    /// <summary>Renames a reconstruction. Not audited.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static void RenameReconstruction(int id, string? name)
    {
        ClientAccess.EnsureCanEdit();
        var trimmed = SimulationText.Name(name, MaxReconstructionNameLength, EmptyReconstructionNameMessage, LongReconstructionNameMessage);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        StudyOf(tx, id);
        Db.Execute(tx, "UPDATE SimulationReconstructions SET Name = $n WHERE ID = $id", ("$n", trimmed), ("$id", id));
        tx.Commit();
    }

    /// <summary>
    /// Deletes a reconstruction and then its folder, with the delete rule of its study (administrators any, physicists their
    /// own). When it was the default, the newest remaining reconstruction becomes the default. An unknown id does nothing.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account, or a physicist deleting from another's study.</exception>
    public static void DeleteReconstruction(int id)
    {
        ClientAccess.EnsureCanEdit();
        string uid;
        using (var c = Db.Open())
        {
            using var tx = c.BeginTransaction();
            var row = Db.Query(tx, """
                                   SELECT r.Uid, r.StudyID, r.IsDefault, s.CreatedBy FROM SimulationReconstructions r
                                   JOIN SimulatedStudies s ON s.ID = r.StudyID WHERE r.ID = $id
                                   """, r => (Uid: r.Str(0), StudyId: r.GetInt32(1), IsDefault: r.Bool(2) ?? false, CreatedBy: r.Str(3)), ("$id", id))
                .FirstOrDefault();
            if (row.Uid is null) return;
            if (!CanDelete(GlobalConfig.currentUser, row.CreatedBy)) throw new UnauthorizedAccessException(DeleteOwnMessage);
            Db.Execute(tx, "DELETE FROM SimulationReconstructions WHERE ID = $id", ("$id", id));
            if (row.IsDefault)
                Db.Execute(tx, """
                               UPDATE SimulationReconstructions SET IsDefault = 1
                               WHERE ID = (SELECT MAX(ID) FROM SimulationReconstructions WHERE StudyID = $s)
                               """, ("$s", row.StudyId));
            tx.Commit();
            uid = row.Uid;
        }

        SimulationStore.Default.DeleteReconstructionFolder(uid);
    }

    private static int StudyOf(SqliteTransaction tx, int reconstructionId) =>
        Db.Query(tx, "SELECT StudyID FROM SimulationReconstructions WHERE ID = $id", r => r.Int(0), ("$id", reconstructionId)).FirstOrDefault()
        ?? throw new InvalidOperationException(ReconstructionNotFoundMessage);

    private static void ClearDefault(SqliteTransaction tx, int studyId) =>
        Db.Execute(tx, "UPDATE SimulationReconstructions SET IsDefault = 0 WHERE StudyID = $s AND IsDefault = 1", ("$s", studyId));

    private static SimulationReconstruction ReadReconstruction(SqliteDataReader r) => new()
    {
        Id = r.Int(0) ?? 0, Uid = r.Str(1) ?? string.Empty, StudyId = r.Int(2) ?? 0, Name = r.Str(3) ?? string.Empty,
        ParametersJson = r.Str(4) ?? "{}", Path = r.Str(5) ?? string.Empty, IsDefault = r.Bool(6) ?? false,
        SizeBytes = r.IsDBNull(7) ? 0 : r.GetInt64(7), FileCount = r.Int(8) ?? 0, CreatedAt = r.Date(9) ?? default
    };
}
