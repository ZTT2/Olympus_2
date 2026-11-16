using System;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Models.Simulation;

/// <summary>The study actions of the study screen's ⋯ menu and the Studies tab: Duplicate, notes and Delete Raw Data.</summary>
public static partial class SimulationManager
{
    public const int MaxNotesLength = 20_000;
    public const string LongNotesMessage = "The notes can be at most 20,000 characters.";
    public const string DuplicateSuffix = " (copy)";
    public const string NoRawDataMessage = "This study has no raw data on this computer.";
    public const string RawDataRunningMessage = "Cancel the simulation first.";

    /// <summary>
    /// Duplicate: a new Draft study with the same set-up (sources, snapshots, placement, parameters, physics, quality and notes)
    /// and a new seed, named "&lt;name&gt; (copy)", made by the signed-in account; not in the original's study group. Audited as a
    /// creation. Returns the new study's id.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="InvalidOperationException">The study is gone.</exception>
    public static int Duplicate(int id)
    {
        ClientAccess.EnsureCanEdit();
        var source = Get(id) ?? throw new InvalidOperationException(NotFoundMessage);
        var name = source.Name.Length + DuplicateSuffix.Length <= MaxNameLength
            ? source.Name + DuplicateSuffix
            : source.Name[..(MaxNameLength - DuplicateSuffix.Length)].TrimEnd() + DuplicateSuffix;
        var copy = new SimulatedStudy
        {
            Name = name, PhantomId = source.PhantomId, BuiltInPhantomKey = source.BuiltInPhantomKey, PhantomSnapshotJson = source.PhantomSnapshotJson,
            SimulatedUnitId = source.SimulatedUnitId, BuiltInUnitKey = source.BuiltInUnitKey, UnitSnapshotJson = source.UnitSnapshotJson,
            PlacementJson = source.PlacementJson, ParametersJson = source.ParametersJson, PhysicsJson = source.PhysicsJson, Quality = source.Quality,
            Seed = NewSeed(source.Seed), Notes = source.Notes, IsDemo = false,
        };
        // A link the source lost (its saved phantom or unit was deleted) leaves the copy with only the snapshot; CreateStudy needs a
        // source, so the copy names the built-in key the snapshot came from when it has one. Otherwise it can't be copied.
        if (copy.PhantomId is null && string.IsNullOrWhiteSpace(copy.BuiltInPhantomKey)) throw new InvalidOperationException(PhantomSourceMessage);
        if (copy.SimulatedUnitId is null && string.IsNullOrWhiteSpace(copy.BuiltInUnitKey)) throw new InvalidOperationException(UnitSourceMessage);
        return CreateStudy(copy);
    }

    /// <summary>A seed for a copy: random, never the original's.</summary>
    private static long NewSeed(long original)
    {
        long seed;
        do seed = Random.Shared.NextInt64(1, int.MaxValue);
        while (seed == original);
        return seed;
    }

    /// <summary>
    /// Saves a study's notes in any state (the notes are teaching text, not the set-up, so an acquired study's notes change too).
    /// Autosaved by the study screen, so not audited. Blank notes are stored as none.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account is signed in.</exception>
    /// <exception cref="ArgumentException">The notes are longer than <see cref="MaxNotesLength"/>.</exception>
    /// <exception cref="InvalidOperationException">The study is gone.</exception>
    public static void SaveNotes(int id, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (notes is { Length: > MaxNotesLength }) throw new ArgumentException(LongNotesMessage);
        using var c = Db.Open();
        using var tx = c.BeginTransaction();
        var changed = Db.Execute(tx, "UPDATE SimulatedStudies SET Notes = $n WHERE ID = $id", ("$n", SimulationText.Optional(notes)), ("$id", id));
        if (changed == 0) throw new InvalidOperationException(NotFoundMessage);
        tx.Commit();
    }

    /// <summary>
    /// Delete Raw Data…: the study's raw data and stage previews leave the simulation cache (its reconstructions under Assets
    /// stay and still open); the study keeps its state and shows "Raw data not on this computer", and a new reconstruction needs
    /// Acquire Again. The delete rule of the study applies (administrators any, physicists their own); a Running study is refused.
    /// Audited. Returns the bytes the study had recorded.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">A client account, or a physicist and another's study.</exception>
    /// <exception cref="InvalidOperationException">The study is gone or Running.</exception>
    public static long DeleteRawData(int id)
    {
        ClientAccess.EnsureCanEdit();
        string uid;
        long bytes;
        using (var c = Db.Open())
        {
            using var tx = c.BeginTransaction();
            var row = Db.Query(tx, "SELECT Uid, CreatedBy, State, RawBytes FROM SimulatedStudies WHERE ID = $id",
                r => (Uid: r.Str(0), CreatedBy: r.Str(1), State: r.Str(2), Raw: r.IsDBNull(3) ? 0 : r.GetInt64(3)), ("$id", id)).FirstOrDefault();
            if (row.Uid is null) throw new InvalidOperationException(NotFoundMessage);
            if (!CanDelete(GlobalConfig.currentUser, row.CreatedBy)) throw new UnauthorizedAccessException(DeleteOwnMessage);
            // A reconstruction job reads the raw data while the study stays Complete: refused too, as for an acquisition.
            if (row.State == nameof(SimulatedStudyState.Running) || SimulationJobs.HasAcquisitionOrReconstruction(row.Uid))
                throw new InvalidOperationException(RawDataRunningMessage);
            Db.Execute(tx, "UPDATE SimulatedStudies SET RawBytes = 0 WHERE ID = $id", ("$id", id));
            AuditTrail.Record(tx, Entity, Key(id), AuditTrail.Changed, "RawData",
                AuditSizes.Text(row.Raw), "Deleted from this computer");
            tx.Commit();
            uid = row.Uid;
            bytes = row.Raw;
        }

        SimulationStore.Default.DeleteRawData(uid);
        return bytes;
    }

    /// <summary>
    /// Why a study can't be deleted now, or null: Running (its job would write to a row that is gone). Phase 13 adds "shared with a
    /// client" here (the delete-while-shared refusal), so the study screen and the Studies tab refuse it with the same sentence.
    /// </summary>
    internal static string? DeleteRefusal(SqliteTransaction tx, int id, string? state, string? uid) =>
        state == nameof(SimulatedStudyState.Running) || SimulationJobs.HasAcquisitionOrReconstruction(uid) ? DeleteRunningMessage : SharedRefusal?.Invoke(tx, id);

    /// <summary>The Phase 13 hook: a refusal while the study is shared with a client (null until sharing exists).</summary>
    internal static Func<SqliteTransaction, int, string?>? SharedRefusal { get; set; }
}

/// <summary>Byte counts as the audit trail writes them (invariant, MB with one decimal).</summary>
internal static class AuditSizes
{
    private const double BytesPerMiB = 1024.0 * 1024;

    public static string Text(long bytes) => (bytes / BytesPerMiB).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
}
