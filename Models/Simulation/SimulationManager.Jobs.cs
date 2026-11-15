using System;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Simulation;

/// <summary>The writes of a simulation job's acquisition (Services/Simulation/SimulationJobs), each for the account the job captured.</summary>
public static partial class SimulationManager
{
    /// <summary>The error of a study that was Running when Olympus closed (set by <see cref="InterruptRunning"/>).</summary>
    public const string InterruptedMessage = "Olympus closed while this study was running";

    /// <summary>
    /// The acquisition finished: in one transaction the study becomes Complete (raw data size, fingerprint, duration in
    /// seconds) and its first reconstruction is registered (see <see cref="AddReconstruction(SimulationReconstruction, User?)"/>);
    /// the caller then moves the staged files into place. Not audited. Returns the reconstruction's id.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or not Running.</exception>
    public static int CompleteAcquisition(int id, long rawBytes, string? fingerprintJson, double durationSeconds,
        SimulationReconstruction reconstruction, User? by)
    {
        ArgumentNullException.ThrowIfNull(reconstruction);
        ClientAccess.EnsureCanEdit(by);
        reconstruction.StudyId = id;
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        CompleteIn(tx, id, rawBytes, fingerprintJson, durationSeconds);
        var apply = InsertReconstruction(tx, reconstruction);
        tx.Commit();
        return apply();
    }

    /// <summary>
    /// The files of a completed acquisition could not be moved into place: the reconstruction row goes and the study becomes
    /// Failed with <paramref name="error"/>, so no row names a missing folder. Not audited.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static void UndoCompletion(int id, int reconstructionId, string error, User? by)
    {
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        RequireState(tx, id, NotRunningMessage, SimulatedStudyState.Complete);
        Db.Execute(tx, "DELETE FROM SimulationReconstructions WHERE ID = $r AND StudyID = $id", ("$r", reconstructionId), ("$id", id));
        Db.Execute(tx, """
                       UPDATE SimulatedStudies SET State = $s, Error = $e, RawBytes = 0, FingerprintJson = NULL, CompletedAt = NULL,
                           DurationSeconds = NULL
                       WHERE ID = $id
                       """, ("$s", nameof(SimulatedStudyState.Failed)), ("$e", error), ("$id", id));
        tx.Commit();
    }

    /// <summary>
    /// A cancelled acquisition stores nothing: Running goes back to Draft (the set-up can change again). Audited under
    /// <paramref name="by"/>'s name, as the Acquire that it undoes.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or not Running.</exception>
    public static void ReturnToDraft(int id, User? by)
    {
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        RequireState(tx, id, NotRunningMessage, SimulatedStudyState.Running);
        Db.Execute(tx, "UPDATE SimulatedStudies SET State = $s, Error = NULL WHERE ID = $id",
            ("$s", nameof(SimulatedStudyState.Draft)), ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "State", nameof(SimulatedStudyState.Running), nameof(SimulatedStudyState.Draft),
            user: AuditTrail.NameOf(by));
        tx.Commit();
    }

    /// <summary>
    /// Start-up, before any simulation job exists: every study left Running becomes Interrupted with
    /// <see cref="InterruptedMessage"/>. Not audited (nobody is signed in). Returns how many changed.
    /// </summary>
    public static int InterruptRunning()
    {
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var changed = Db.Execute(tx, "UPDATE SimulatedStudies SET State = $i, Error = $e WHERE State = $r",
            ("$i", nameof(SimulatedStudyState.Interrupted)), ("$e", InterruptedMessage), ("$r", nameof(SimulatedStudyState.Running)));
        tx.Commit();
        return changed;
    }
}
