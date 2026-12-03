using System;
using System.Linq;
using Microsoft.Data.Sqlite;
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
        SimRadAccess.EnsureCanChangeStudy(id, by);
        reconstruction.StudyId = id;
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        CompleteIn(tx, id, rawBytes, fingerprintJson, durationSeconds);
        var apply = InsertReconstruction(tx, reconstruction);
        tx.Commit();
        return apply();
    }

    /// <summary>Why Acquire Again needs a Complete study.</summary>
    public const string CannotAcquireAgainMessage = "Only a Complete study can be acquired again this way.";

    /// <summary>
    /// Acquire Again of a Complete study whose raw data or reconstruction files are not on this computer: Complete becomes Running for
    /// <paramref name="by"/> with the same set-up and seed (a statistically equivalent result). Its reconstructions stay; the new one
    /// becomes the default. Audited under that account's name. Returns what the study stored as Complete, so a cancelled or failed run
    /// puts it back exactly (<see cref="UndoAcquireAgain"/>).
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or not Complete.</exception>
    public static StudyCompletion AcquireAgain(int id, User? by)
    {
        SimRadAccess.EnsureCanChangeStudy(id, by);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        RequireState(tx, id, CannotAcquireAgainMessage, SimulatedStudyState.Complete);
        var defaultId = Db.Query(tx, "SELECT ID FROM SimulationReconstructions WHERE StudyID = $id AND IsDefault = 1", r => r.Int(0), ("$id", id))
            .FirstOrDefault();
        var completion = Db.Query(tx, "SELECT Error, RawBytes, FingerprintJson, CompletedAt, DurationSeconds FROM SimulatedStudies WHERE ID = $id",
            r => new StudyCompletion(Raw(r, 0), Raw(r, 1), Raw(r, 2), Raw(r, 3), Raw(r, 4), defaultId), ("$id", id)).First();
        Db.Execute(tx, "UPDATE SimulatedStudies SET State = $s, Error = NULL WHERE ID = $id", ("$s", nameof(SimulatedStudyState.Running)), ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "State", nameof(SimulatedStudyState.Complete), nameof(SimulatedStudyState.Running),
            user: AuditTrail.NameOf(by));
        tx.Commit();
        return completion;
    }

    /// <summary>
    /// An Acquire Again that stored nothing (cancelled, failed, or its files could not be moved into place): the study goes back to Complete
    /// exactly as <paramref name="completion"/> recorded it (error, raw data size, fingerprint, completion time, duration and default
    /// reconstruction); <paramref name="reconstructionId"/>, the run's own reconstruction when its row was already added, goes. From Running
    /// this is audited under <paramref name="by"/>'s name, as the Acquire Again it undoes; after the rows committed it is not (the completion
    /// was not audited either).
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or neither Running nor Complete.</exception>
    public static void UndoAcquireAgain(int id, StudyCompletion completion, int? reconstructionId, User? by)
    {
        ArgumentNullException.ThrowIfNull(completion);
        SimRadAccess.EnsureCanChangeStudy(id, by);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var state = RequireState(tx, id, NotRunningMessage, SimulatedStudyState.Running, SimulatedStudyState.Complete);
        if (reconstructionId is { } added)
            Db.Execute(tx, "DELETE FROM SimulationReconstructions WHERE ID = $r AND StudyID = $id", ("$r", added), ("$id", id));
        Db.Execute(tx, """
                       UPDATE SimulatedStudies SET State = $s, Error = $e, RawBytes = $raw, FingerprintJson = $fp, CompletedAt = $at, DurationSeconds = $d
                       WHERE ID = $id
                       """, ("$s", nameof(SimulatedStudyState.Complete)), ("$e", completion.Error), ("$raw", completion.RawBytes),
            ("$fp", completion.FingerprintJson), ("$at", completion.CompletedAt), ("$d", completion.DurationSeconds), ("$id", id));
        if (completion.DefaultReconstructionId is { } kept)
            Db.Execute(tx, "UPDATE SimulationReconstructions SET IsDefault = CASE WHEN ID = $r THEN 1 ELSE 0 END WHERE StudyID = $id",
                ("$r", kept), ("$id", id));
        if (state == SimulatedStudyState.Running)
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "State", nameof(SimulatedStudyState.Running), nameof(SimulatedStudyState.Complete),
                user: AuditTrail.NameOf(by));
        tx.Commit();
    }

    /// <summary>A column's stored value as it is (null for NULL), so writing it back keeps its text and type.</summary>
    private static object? Raw(SqliteDataReader r, int column) => r.IsDBNull(column) ? null : r.GetValue(column);

    /// <summary>A reconstruction job's files could not be moved into place: its row goes (no delete rule: the job made it). Not audited.</summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static void UndoReconstruction(int reconstructionId, User? by)
    {
        SimRadAccess.EnsureCanChangeReconstruction(reconstructionId, by);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        Db.Execute(tx, "DELETE FROM SimulationReconstructions WHERE ID = $r AND IsDefault = 0", ("$r", reconstructionId));
        tx.Commit();
    }

    /// <summary>
    /// The files of a completed acquisition could not be moved into place: the reconstruction row goes and the study becomes
    /// Failed with <paramref name="error"/>, so no row names a missing folder. Not audited.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static void UndoCompletion(int id, int reconstructionId, string error, User? by)
    {
        SimRadAccess.EnsureCanChangeStudy(id, by);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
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
        SimRadAccess.EnsureCanChangeStudy(id, by);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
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
        using var tx = Db.BeginWrite(c);
        var changed = Db.Execute(tx, "UPDATE SimulatedStudies SET State = $i, Error = $e WHERE State = $r",
            ("$i", nameof(SimulatedStudyState.Interrupted)), ("$e", InterruptedMessage), ("$r", nameof(SimulatedStudyState.Running)));
        tx.Commit();
        return changed;
    }
}

/// <summary>
/// What a Complete study stores of its acquisition, as read by <see cref="SimulationManager.AcquireAgain"/>: the columns' stored values
/// (written back unchanged by <see cref="SimulationManager.UndoAcquireAgain"/>) and the id of its default reconstruction.
/// </summary>
public sealed record StudyCompletion(object? Error, object? RawBytes, object? FingerprintJson, object? CompletedAt, object? DurationSeconds,
    int? DefaultReconstructionId);
