using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Models.Simulation;

/// <summary>
/// Simulated studies and their reconstructions, owner of <c>SimulatedStudies</c> and <c>SimulationReconstructions</c>
/// (both local only in v1, D90). Every write calls <see cref="ClientAccess.EnsureCanEdit"/>. A Draft study is autosaved
/// (<see cref="SaveDraft"/>, through <see cref="DraftAutosave{T}"/>) and not audited; the audit trail records only
/// <see cref="CreateStudy"/>, <see cref="Acquire(int, User?)"/> (state → Running), <see cref="ReturnToDraft"/> (a cancelled
/// acquisition, Running → Draft), <see cref="Rename"/> and <see cref="Delete"/> (entity <see cref="Entity"/>, named by the
/// study's name). The writes of an acquisition take the account its simulation job captured (<c>User? by</c>).
/// Administrators delete any study, physicists only their own (<see cref="CanDelete"/>), never one that is Running. Files
/// are deleted after the transaction commits and a failure is logged, not thrown.
/// <para>
/// The source rule: a study's synthetic phantom and simulated unit come from its snapshots; the links (a built-in key or a
/// saved row) are optional, at most one of each (the database CHECK). <see cref="CreateStudy"/> needs exactly one of each to
/// take the snapshots; <see cref="SaveDraft"/> and <see cref="Acquire(int, User?)"/> accept a study whose link was cleared
/// (a saved phantom or simulated unit deleted), and Acquire needs non-empty snapshots.
/// </para>
/// </summary>
public static partial class SimulationManager
{
    public const string Entity = "SimulatedStudy";
    public const int MaxNameLength = 120;
    public const string EmptyNameMessage = "Enter a name for the study.";
    public const string LongNameMessage = "The study's name can be at most 120 characters.";
    public const string PhantomSourceMessage = "Choose one synthetic phantom for the study: a built-in one or a saved one.";
    public const string UnitSourceMessage = "Choose one simulated unit for the study: a built-in one or a saved one.";
    public const string NotFoundMessage = "This study no longer exists.";
    public const string NotDraftMessage = "This study has been acquired, so its set-up can't change. Copy it to change the set-up.";
    public const string CannotAcquireMessage = "Only a Draft study, or one whose acquisition failed or was interrupted, can be acquired.";
    public const string NotRunningMessage = "This study's acquisition is not running.";
    public const string DeleteOwnMessage = "Physicists can delete only the studies they made. Ask an administrator to delete this one.";
    public const string DeleteRunningMessage = "Cancel the simulation first.";
    public const string NoSnapshotMessage =
        "This study has no saved copy of its synthetic phantom or simulated unit, so it can't be acquired. Make a new study.";

    private const string Columns =
        "ID, Uid, Name, PhantomID, BuiltInPhantomKey, PhantomSnapshotJson, SimulatedUnitID, BuiltInUnitKey, UnitSnapshotJson, " +
        "PlacementJson, ParametersJson, PhysicsJson, Quality, Seed, FingerprintJson, GroupUid, GroupKind, GroupRole, Notes, State, " +
        "Error, RawBytes, IsDemo, CreatedBy, CreatedAt, CompletedAt, DurationSeconds";

    // ------------------------------------------------------------------ reading

    /// <summary>Every study, newest first.</summary>
    public static List<SimulatedStudy> All() => Db.Query($"SELECT {Columns} FROM SimulatedStudies ORDER BY CreatedAt DESC, ID DESC", Read);

    public static SimulatedStudy? Get(int id) => Db.Query($"SELECT {Columns} FROM SimulatedStudies WHERE ID = $id", Read, ("$id", id)).FirstOrDefault();

    public static SimulatedStudy? GetByUid(string uid) =>
        Db.Query($"SELECT {Columns} FROM SimulatedStudies WHERE Uid = $uid", Read, ("$uid", uid)).FirstOrDefault();

    /// <summary>The studies of one study group (an A/B comparison or a sweep), oldest first.</summary>
    public static List<SimulatedStudy> InGroup(string groupUid) =>
        Db.Query($"SELECT {Columns} FROM SimulatedStudies WHERE GroupUid = $g ORDER BY ID", Read, ("$g", groupUid));

    /// <summary>
    /// True when <paramref name="user"/> may delete a study made by <paramref name="createdBy"/> (Q6): an administrator any,
    /// a physicist only their own (by user name, ignoring case), a client account none. Nobody signed in (start-up, the
    /// test suite) may.
    /// </summary>
    public static bool CanDelete(User? user, string? createdBy) => user switch
    {
        null => true,
        { IsAdministrator: true } => true,
        { CanUsePhysicistApplications: true } => string.Equals(user.Username?.Trim(), createdBy?.Trim(), StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Saves a new study as a Draft (a new <see cref="SimulatedStudy.Uid"/> when it has none) and returns its id. Exactly one
    /// phantom source and one simulated-unit source must be set. Audited.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="ArgumentException">A missing or too long name, or not exactly one source.</exception>
    public static int CreateStudy(SimulatedStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        ClientAccess.EnsureCanEdit();
        var name = SimulationText.Name(study.Name, MaxNameLength, EmptyNameMessage, LongNameMessage);
        CheckSources(study);
        var now = DateTime.UtcNow;
        var uid = string.IsNullOrWhiteSpace(study.Uid) ? SyncUid.New() : study.Uid.Trim();
        var by = string.IsNullOrWhiteSpace(study.CreatedBy) ? AuditTrail.CurrentUserName : study.CreatedBy.Trim();
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        CheckLinks(tx, study);
        var parameters = new List<(string, object?)>(SetupParameters(study))
        {
            ("$uid", uid), ("$name", name), ("$state", nameof(SimulatedStudyState.Draft)), ("$demo", study.IsDemo), ("$by", by), ("$now", now)
        };
        var id = (int)Db.ScalarLong(tx, """
                                        INSERT INTO SimulatedStudies (Uid, Name, PhantomID, BuiltInPhantomKey, PhantomSnapshotJson, SimulatedUnitID,
                                            BuiltInUnitKey, UnitSnapshotJson, PlacementJson, ParametersJson, PhysicsJson, Quality, Seed, GroupUid,
                                            GroupKind, GroupRole, Notes, State, RawBytes, IsDemo, CreatedBy, CreatedAt)
                                        VALUES ($uid, $name, $phantom, $phantomKey, $phantomSnap, $unit, $unitKey, $unitSnap, $placement, $params,
                                            $physics, $quality, $seed, $group, $groupKind, $groupRole, $notes, $state, 0, $demo, $by, $now);
                                        SELECT last_insert_rowid();
                                        """, parameters.ToArray());
        var key = Key(id);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "Name", null, name, now);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "Phantom", null, PhantomLabel(tx, study), now);
        AuditTrail.Record(tx, Entity, key, AuditTrail.Created, "SimulatedUnit", null, UnitLabel(tx, study), now);
        tx.Commit();
        study.Id = id;
        study.Uid = uid;
        study.Name = name;
        study.State = SimulatedStudyState.Draft;
        study.CreatedBy = by;
        study.CreatedAt = now;
        return id;
    }

    /// <summary>
    /// Saves a Draft study's set-up (sources, snapshots, placement, parameters, physics, quality, seed, group, notes): the
    /// autosave, so not audited. The name changes only through <see cref="Rename"/>. A link to a saved phantom or simulated
    /// unit that was deleted meanwhile is saved as cleared (the snapshot stays), so the autosave goes on working.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or no longer a Draft.</exception>
    /// <exception cref="ArgumentException">Two phantom sources or two simulated-unit sources.</exception>
    public static void SaveDraft(SimulatedStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        ClientAccess.EnsureCanEdit();
        CheckAtMostOneSource(study);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        RequireState(tx, study.Id, NotDraftMessage, SimulatedStudyState.Draft);
        ForgetMissingLinks(tx, study);
        var parameters = new List<(string, object?)>(SetupParameters(study)) { ("$id", study.Id) };
        Db.Execute(tx, """
                       UPDATE SimulatedStudies SET PhantomID = $phantom, BuiltInPhantomKey = $phantomKey, PhantomSnapshotJson = $phantomSnap,
                           SimulatedUnitID = $unit, BuiltInUnitKey = $unitKey, UnitSnapshotJson = $unitSnap, PlacementJson = $placement,
                           ParametersJson = $params, PhysicsJson = $physics, Quality = $quality, Seed = $seed, GroupUid = $group,
                           GroupKind = $groupKind, GroupRole = $groupRole, Notes = $notes
                       WHERE ID = $id
                       """, parameters.ToArray());
        tx.Commit();
    }

    /// <summary>Renames a study in any state. Audited.</summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    public static void Rename(int id, string? name)
    {
        ClientAccess.EnsureCanEdit();
        var trimmed = SimulationText.Name(name, MaxNameLength, EmptyNameMessage, LongNameMessage);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var before = Db.Query(tx, "SELECT Name FROM SimulatedStudies WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault()
                     ?? throw new InvalidOperationException(NotFoundMessage);
        if (string.Equals(before, trimmed, StringComparison.Ordinal)) return;
        Db.Execute(tx, "UPDATE SimulatedStudies SET Name = $name WHERE ID = $id", ("$name", trimmed), ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "Name", before, trimmed);
        tx.Commit();
    }

    /// <summary>Acquire for the signed-in account (see <see cref="Acquire(int, User?)"/>).</summary>
    public static void Acquire(int id) => Acquire(id, GlobalConfig.currentUser);

    /// <summary>
    /// Acquire: a Draft, Failed or Interrupted study becomes Running, for <paramref name="by"/> (the account a simulation job
    /// captured; null for nobody). Audited under that account's name. The phantom and unit come from the study's snapshots,
    /// so a cleared link does not matter; both snapshots must be non-empty.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    /// <exception cref="InvalidOperationException">The study is gone, not Draft, Failed or Interrupted, or has an empty snapshot.</exception>
    public static void Acquire(int id, User? by)
    {
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var before = RequireState(tx, id, CannotAcquireMessage, SimulatedStudyState.Draft, SimulatedStudyState.Failed, SimulatedStudyState.Interrupted);
        var snapshots = Db.Query(tx, "SELECT PhantomSnapshotJson, UnitSnapshotJson FROM SimulatedStudies WHERE ID = $id",
            r => (Phantom: r.Str(0), Unit: r.Str(1)), ("$id", id)).First();
        if (!HasSnapshot(snapshots.Phantom) || !HasSnapshot(snapshots.Unit)) throw new InvalidOperationException(NoSnapshotMessage);
        Db.Execute(tx, "UPDATE SimulatedStudies SET State = $s, Error = NULL, CompletedAt = NULL, DurationSeconds = NULL WHERE ID = $id",
            ("$s", nameof(SimulatedStudyState.Running)), ("$id", id));
        AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "State", before.ToString(), nameof(SimulatedStudyState.Running), user: AuditTrail.NameOf(by));
        tx.Commit();
    }

    /// <summary>Complete for the signed-in account (see <see cref="Complete(int, long, string?, double, User?)"/>).</summary>
    public static void Complete(int id, long rawBytes, string? fingerprintJson, double durationSeconds) =>
        Complete(id, rawBytes, fingerprintJson, durationSeconds, GlobalConfig.currentUser);

    /// <summary>The acquisition finished: Running becomes Complete with its raw data size, fingerprint and duration (seconds). Not audited.</summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static void Complete(int id, long rawBytes, string? fingerprintJson, double durationSeconds, User? by)
    {
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        CompleteIn(tx, id, rawBytes, fingerprintJson, durationSeconds);
        tx.Commit();
    }

    /// <summary>Fail for the signed-in account (see <see cref="Fail(int, string, User?)"/>).</summary>
    public static void Fail(int id, string error) => Fail(id, error, GlobalConfig.currentUser);

    /// <summary>The acquisition stopped with <paramref name="error"/>: Running becomes Failed. Not audited.</summary>
    /// <exception cref="UnauthorizedAccessException"><paramref name="by"/> is a client account.</exception>
    public static void Fail(int id, string error, User? by)
    {
        ClientAccess.EnsureCanEdit(by);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        RequireState(tx, id, NotRunningMessage, SimulatedStudyState.Running);
        Db.Execute(tx, "UPDATE SimulatedStudies SET State = $s, Error = $e WHERE ID = $id",
            ("$s", nameof(SimulatedStudyState.Failed)), ("$e", error), ("$id", id));
        tx.Commit();
    }

    private static void CompleteIn(SqliteTransaction tx, int id, long rawBytes, string? fingerprintJson, double durationSeconds)
    {
        RequireState(tx, id, NotRunningMessage, SimulatedStudyState.Running);
        Db.Execute(tx, """
                       UPDATE SimulatedStudies SET State = $s, RawBytes = $raw, FingerprintJson = $fp, CompletedAt = $now, DurationSeconds = $d
                       WHERE ID = $id
                       """,
            ("$s", nameof(SimulatedStudyState.Complete)), ("$raw", rawBytes), ("$fp", fingerprintJson), ("$now", DateTime.UtcNow),
            ("$d", durationSeconds), ("$id", id));
    }

    /// <summary>
    /// Deletes a study with its reconstructions, then its raw data, reconstruction folders and staging. Administrators
    /// delete any study, physicists only their own. A Running study (queued or running) is refused: its job would write to
    /// a row that is gone. Audited. An unknown id does nothing.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account, or a physicist deleting another's study.</exception>
    /// <exception cref="InvalidOperationException">The study is Running (<see cref="DeleteRunningMessage"/>).</exception>
    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        List<string> reconstructionUids;
        string studyUid;
        using (var c = Db.Open())
        {
            using var tx = c.BeginTransaction();
            var row = Db.Query(tx, "SELECT Uid, Name, CreatedBy, State FROM SimulatedStudies WHERE ID = $id",
                r => (Uid: r.Str(0) ?? string.Empty, Name: r.Str(1), CreatedBy: r.Str(2), State: r.Str(3)), ("$id", id)).FirstOrDefault();
            if (row.Name is null) return;
            if (!CanDelete(GlobalConfig.currentUser, row.CreatedBy)) throw new UnauthorizedAccessException(DeleteOwnMessage);
            if (DeleteRefusal(tx, id, row.State, row.Uid) is { } refusal) throw new InvalidOperationException(refusal);
            reconstructionUids = Db.Query(tx, "SELECT Uid FROM SimulationReconstructions WHERE StudyID = $id", r => r.GetString(0), ("$id", id));
            Db.Execute(tx, "DELETE FROM SimulationReconstructions WHERE StudyID = $id", ("$id", id));
            Db.Execute(tx, "DELETE FROM SimulatedStudies WHERE ID = $id", ("$id", id));
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Deleted, "Name", row.Name, null);
            tx.Commit();
            studyUid = row.Uid;
        }

        // Its Preview Image or reference image may still run: they would show a study that is gone.
        SimulationJobs.CancelLightJobsOf(studyUid);
        SimulationStore.Default.DeleteStudyFiles(studyUid, reconstructionUids);
    }

    /// <summary>
    /// Clears the link to a saved phantom that is being deleted, inside the caller's transaction; the studies keep their
    /// snapshot, which is where their phantom comes from (the source rule), so they still save and acquire.
    /// </summary>
    internal static void ForgetPhantom(SqliteTransaction transaction, int phantomId) =>
        Db.Execute(transaction, "UPDATE SimulatedStudies SET PhantomID = NULL WHERE PhantomID = $id", ("$id", phantomId));

    /// <summary>Clears the link to a saved simulated unit that is being deleted, inside the caller's transaction; the studies keep their snapshot.</summary>
    internal static void ForgetSimulatedUnit(SqliteTransaction transaction, int unitId) =>
        Db.Execute(transaction, "UPDATE SimulatedStudies SET SimulatedUnitID = NULL WHERE SimulatedUnitID = $id", ("$id", unitId));

    // ------------------------------------------------------------------ helpers

    /// <summary>Creating a study: exactly one phantom source and one simulated-unit source, to take the snapshots from (D90).</summary>
    private static void CheckSources(SimulatedStudy s)
    {
        if ((s.PhantomId is null) == string.IsNullOrWhiteSpace(s.BuiltInPhantomKey)) throw new ArgumentException(PhantomSourceMessage);
        if ((s.SimulatedUnitId is null) == string.IsNullOrWhiteSpace(s.BuiltInUnitKey)) throw new ArgumentException(UnitSourceMessage);
    }

    /// <summary>Saving a Draft: at most one phantom source and one simulated-unit source (the database CHECK); none is a cleared link.</summary>
    private static void CheckAtMostOneSource(SimulatedStudy s)
    {
        if (s.PhantomId is not null && !string.IsNullOrWhiteSpace(s.BuiltInPhantomKey)) throw new ArgumentException(PhantomSourceMessage);
        if (s.SimulatedUnitId is not null && !string.IsNullOrWhiteSpace(s.BuiltInUnitKey)) throw new ArgumentException(UnitSourceMessage);
    }

    /// <summary>
    /// Saving a Draft: a link to a saved phantom or simulated unit that no longer exists (deleted while the study was open)
    /// is cleared on <paramref name="s"/> and so saved as NULL, as <see cref="ForgetPhantom"/> did to the stored row.
    /// </summary>
    private static void ForgetMissingLinks(SqliteTransaction tx, SimulatedStudy s)
    {
        if (s.PhantomId is { } p && Db.ScalarLong(tx, "SELECT COUNT(*) FROM Phantoms WHERE ID = $id", ("$id", p)) == 0) s.PhantomId = null;
        if (s.SimulatedUnitId is { } u && Db.ScalarLong(tx, "SELECT COUNT(*) FROM SimulatedUnits WHERE ID = $id", ("$id", u)) == 0)
            s.SimulatedUnitId = null;
    }

    /// <summary>A snapshot holds a definition: not blank and not the empty JSON object a new record starts with.</summary>
    private static bool HasSnapshot(string? json) => !string.IsNullOrWhiteSpace(json) && !string.Equals(json.Trim(), "{}", StringComparison.Ordinal);

    /// <summary>A saved phantom or simulated unit that the study names must exist (there are no foreign keys, §5.3).</summary>
    private static void CheckLinks(SqliteTransaction tx, SimulatedStudy s)
    {
        if (s.PhantomId is { } p && Db.ScalarLong(tx, "SELECT COUNT(*) FROM Phantoms WHERE ID = $id", ("$id", p)) == 0)
            throw new ArgumentException(PhantomManager.NotFoundMessage);
        if (s.SimulatedUnitId is { } u && Db.ScalarLong(tx, "SELECT COUNT(*) FROM SimulatedUnits WHERE ID = $id", ("$id", u)) == 0)
            throw new ArgumentException(SimulatedUnitManager.NotFoundMessage);
    }

    /// <summary>The study's state, or throws <paramref name="message"/> when it is not one of <paramref name="allowed"/>.</summary>
    private static SimulatedStudyState RequireState(SqliteTransaction tx, int id, string message, params SimulatedStudyState[] allowed)
    {
        var stored = Db.Query(tx, "SELECT State FROM SimulatedStudies WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault()
                     ?? throw new InvalidOperationException(NotFoundMessage);
        var state = ParseEnum(stored, SimulatedStudyState.Failed);
        if (!allowed.Contains(state)) throw new InvalidOperationException(message);
        return state;
    }

    private static (string, object?)[] SetupParameters(SimulatedStudy s) =>
    [
        ("$phantom", s.PhantomId), ("$phantomKey", SimulationText.Optional(s.BuiltInPhantomKey)), ("$phantomSnap", Json(s.PhantomSnapshotJson)),
        ("$unit", s.SimulatedUnitId), ("$unitKey", SimulationText.Optional(s.BuiltInUnitKey)), ("$unitSnap", Json(s.UnitSnapshotJson)),
        ("$placement", Json(s.PlacementJson)), ("$params", Json(s.ParametersJson)), ("$physics", Json(s.PhysicsJson)),
        ("$quality", s.Quality.ToString()), ("$seed", s.Seed), ("$group", SimulationText.Optional(s.GroupUid)),
        ("$groupKind", s.GroupKind?.ToString()), ("$groupRole", SimulationText.Optional(s.GroupRole)), ("$notes", SimulationText.Optional(s.Notes))
    ];

    private static string Json(string? value) => string.IsNullOrWhiteSpace(value) ? "{}" : value;

    private static string PhantomLabel(SqliteTransaction tx, SimulatedStudy s) =>
        SimulationText.Optional(s.BuiltInPhantomKey)
        ?? Db.Query(tx, "SELECT Name FROM Phantoms WHERE ID = $id", r => r.Str(0), ("$id", s.PhantomId)).FirstOrDefault()
        ?? "(saved phantom)";

    private static string UnitLabel(SqliteTransaction tx, SimulatedStudy s) =>
        SimulationText.Optional(s.BuiltInUnitKey)
        ?? Db.Query(tx, "SELECT Name FROM SimulatedUnits WHERE ID = $id", r => r.Str(0), ("$id", s.SimulatedUnitId)).FirstOrDefault()
        ?? "(saved simulated unit)";

    private static T ParseEnum<T>(string? stored, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(stored, ignoreCase: false, out var value) && Enum.IsDefined(value) ? value : fallback;

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static SimulatedStudy Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0) ?? 0, Uid = r.Str(1) ?? string.Empty, Name = r.Str(2) ?? string.Empty, PhantomId = r.Int(3), BuiltInPhantomKey = r.Str(4),
        PhantomSnapshotJson = r.Str(5) ?? "{}", SimulatedUnitId = r.Int(6), BuiltInUnitKey = r.Str(7), UnitSnapshotJson = r.Str(8) ?? "{}",
        PlacementJson = r.Str(9) ?? "{}", ParametersJson = r.Str(10) ?? "{}", PhysicsJson = r.Str(11) ?? "{}",
        Quality = ParseEnum(r.Str(12), SimulationQuality.Realistic), Seed = r.IsDBNull(13) ? 0 : r.GetInt64(13), FingerprintJson = r.Str(14),
        GroupUid = r.Str(15), GroupKind = r.Str(16) is { } kind ? ParseEnum(kind, StudyGroupKind.Compare) : null, GroupRole = r.Str(17),
        Notes = r.Str(18), State = ParseEnum(r.Str(19), SimulatedStudyState.Failed), Error = r.Str(20),
        RawBytes = r.IsDBNull(21) ? 0 : r.GetInt64(21), IsDemo = r.Bool(22) ?? false, CreatedBy = r.Str(23) ?? string.Empty,
        CreatedAt = r.Date(24) ?? default, CompletedAt = r.Date(25), DurationSeconds = r.Real(26)
    };
}
