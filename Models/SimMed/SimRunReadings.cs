using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Models.SimMed;

/// <summary>One CBT reading linked to a saved run's missed or late expectation (SMD-09).</summary>
/// <param name="ActionKey">The expected action it follows up (<see cref="ExpectationResult.ActionKey"/>).</param>
/// <param name="NodeId">The CBT section (or item); null when it was deleted from the library.</param>
/// <param name="Title">The CBT item's title, or empty when it is gone.</param>
public sealed record SimRunReading(string ActionKey, int? NodeId, string Title);

/// <summary>
/// "Link CBT Reading…" of the end-of-run summary (SMD-09): table <c>SimMedRunReadings</c> (a child of <c>SimMedRuns</c>, synced, hidden
/// from client accounts because they never see CBT), one row per expected action of a saved run with the CBT item to read before the
/// next session. Written by whoever may edit the run (<see cref="SimMedAccess.CanEdit(int)"/>); deleted with the run; a deleted CBT item
/// leaves the row with no item (<see cref="CbtLibrary"/> clears it).
/// </summary>
public static class SimRunReadings
{
    /// <summary>The readings of run <paramref name="runId"/>, in the order they were linked.</summary>
    public static List<SimRunReading> Of(int runId) =>
        Db.Query("""
                 SELECT r.ActionKey, r.NodeID, COALESCE(n.Title, '')
                 FROM SimMedRunReadings r LEFT JOIN CbtNodes n ON n.ID = r.NodeID
                 WHERE r.RunID = $run ORDER BY r.SortOrder, r.ID
                 """, r => new SimRunReading(r.Str(0) ?? string.Empty, r.Int(1), r.Str(2) ?? string.Empty), ("$run", runId));

    /// <summary>
    /// Links CBT item <paramref name="nodeId"/> to <paramref name="actionKey"/> of run <paramref name="runId"/>, in place of any reading it
    /// had; null removes the link. Audited on the run.
    /// </summary>
    /// <exception cref="InvalidOperationException">The run is gone.</exception>
    /// <exception cref="UnauthorizedAccessException">The signed-in account may not change the run.</exception>
    public static void Set(int runId, string actionKey, int? nodeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionKey);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var owner = Db.Query(tx, "SELECT OwnerUserID FROM SimMedRuns WHERE ID = $id", r => r.Int(0), ("$id", runId)).FirstOrDefault()
                    ?? throw new InvalidOperationException(SimMedStore.NotFoundMessage);
        SimMedAccess.EnsureCanEdit(owner);
        var before = Db.Query(tx, "SELECT n.Title FROM SimMedRunReadings r LEFT JOIN CbtNodes n ON n.ID = r.NodeID WHERE r.RunID = $run AND r.ActionKey = $key",
            r => r.Str(0), ("$run", runId), ("$key", actionKey)).FirstOrDefault();
        Db.Execute(tx, "DELETE FROM SimMedRunReadings WHERE RunID = $run AND ActionKey = $key", ("$run", runId), ("$key", actionKey));
        string? after = null;
        if (nodeId is { } node)
        {
            after = Db.Query(tx, "SELECT Title FROM CbtNodes WHERE ID = $id", r => r.Str(0), ("$id", node)).FirstOrDefault()
                    ?? throw new InvalidOperationException("This CBT item no longer exists.");
            var order = Db.Query(tx, "SELECT COALESCE(MAX(SortOrder) + 1, 0) FROM SimMedRunReadings WHERE RunID = $run", r => r.Int(0) ?? 0, ("$run", runId)).First();
            Db.Execute(tx, "INSERT INTO SimMedRunReadings (RunID, ActionKey, NodeID, SortOrder) VALUES ($run, $key, $node, $order)",
                ("$run", runId), ("$key", actionKey), ("$node", node), ("$order", order));
        }
        AuditTrail.Record(tx, SimMedStore.RunEntity, runId.ToString(System.Globalization.CultureInfo.InvariantCulture), AuditTrail.Changed,
            "CbtReading:" + actionKey, before, after);
        tx.Commit();
    }

    /// <summary><see cref="Of"/>, or none when there is no database to read (a console without one).</summary>
    public static List<SimRunReading> OfIfAny(int runId)
    {
        try
        {
            return Of(runId);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return [];
        }
    }

    /// <summary><see cref="Sections"/>, or none when there is no database to read.</summary>
    public static List<(int Id, string Path)> SectionsIfAny()
    {
        try
        {
            return Sections();
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return [];
        }
    }

    /// <summary>The CBT sections a reading can link to, "Library › Section › Sub-section", in library order.</summary>
    public static List<(int Id, string Path)> Sections()
    {
        var all = CbtLibrary.GetAll();
        var byId = all.ToDictionary(n => n.Id);
        string PathOf(CbtNode n)
        {
            var parts = new List<string>();
            for (CbtNode? at = n; at is not null; at = at.ParentId is { } p && byId.TryGetValue(p, out var parent) ? parent : null) parts.Insert(0, at.Title);
            return n.Library + " › " + string.Join(" › ", parts);
        }
        return all.Where(n => n.Kind == CbtKinds.Section).OrderBy(n => n.Library).ThenBy(PathOf, StringComparer.CurrentCultureIgnoreCase)
            .Select(n => (n.Id, PathOf(n))).ToList();
    }
}
