using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Qc;

/// <summary>
/// Link a QC failure to a service call (QC.19): a failed value opens a service call on the unit's service log, with the check and
/// value in its description, linked to the value's QC follow-up (QC-05) through <c>TestIssues.ServiceCallID</c> (the corrective
/// action loop). When the call is closed, its open QC follow-ups are resolved with it (<see cref="ResolveFollowUps"/>).
/// </summary>
public static class QcServiceCalls
{
    /// <summary>The resolution a QC follow-up gets when its service call closes.</summary>
    public const string ClosedResolution = "Fixed by the linked service call";

    /// <summary>The service call linked to each of <paramref name="issueIds"/> that has one (follow-up ID → service call ID).</summary>
    public static IReadOnlyDictionary<int, int> CallsOfIssues(IEnumerable<int> issueIds)
    {
        var ids = issueIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, int>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"SELECT ID, ServiceCallID FROM TestIssues WHERE ID IN ({list}) AND ServiceCallID IS NOT NULL",
            r => (Issue: r.GetInt32(0), Call: r.GetInt32(1))).ToDictionary(x => x.Issue, x => x.Call);
    }

    /// <summary>"QC fail: Water CT number 7.2 HU on 2026-12-08" (the service call's prefilled description).</summary>
    public static string Description(string checkName, double? value, string? units, DateTime performed) =>
        $"QC fail: {checkName} {(value is { } v ? v.ToString(CultureInfo.CurrentCulture) : "no value")}{(units is { Length: > 0 } u ? " " + u : "")} on {performed.ToIsoDay()}";

    /// <summary>
    /// Opens a service call for a failed QC record: the record's follow-up (logged now when it has none) is linked to a new open
    /// call on the unit, named after <paramref name="vendor"/> (the unit's service contact or make when blank). Returns the
    /// follow-up's and the call's IDs.
    /// </summary>
    public static (int IssueId, int CallId) OpenForRecord(int recordId, string? vendor, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var info = Db.Query("""
                            SELECT q.UnitID, q.ResultValue, q.PerformedDate, c.Name, c.Units, u.ServiceContact, u.Make
                            FROM QcRecords q JOIN QcChecks c ON c.ID = q.CheckID LEFT JOIN Units u ON u.ID = q.UnitID
                            WHERE q.ID = $r
                            """, r => (Unit: r.Int(0) ?? 0, Value: r.Real(1), Day: r.Date(2) ?? now.Date, Check: r.Str(3) ?? "QC check",
                Units: r.Str(4), Contact: r.Str(5), Make: r.Str(6)), ("$r", recordId)).FirstOrDefault();
        if (info.Unit == 0) throw new InvalidOperationException("That QC record no longer exists.");
        var issueId = TestIssues.OpenForQcRecord(recordId, now);
        var existing = CallsOfIssues([issueId]);
        if (existing.TryGetValue(issueId, out var linked)) return (issueId, linked);
        var who = vendor.NullIfBlank() ?? info.Contact.NullIfBlank() ?? info.Make.NullIfBlank() ?? "Vendor";
        var callId = ServiceCalls.Add(info.Unit, now.Date, null, who, Description(info.Check, info.Value, info.Units, info.Day), [issueId]);
        return (issueId, callId);
    }

    /// <summary>
    /// Inside the service call's own write: resolves the call's open QC follow-ups (those logged from a QC value) when the call is
    /// closed, with one audit row each. Follow-ups of tests and verifications are left for the physicist to resolve.
    /// </summary>
    internal static void ResolveFollowUps(SqliteTransaction transaction, int callId, DateTime closed)
    {
        var open = Db.Query(transaction, "SELECT ID FROM TestIssues WHERE ServiceCallID = $c AND QcRecordID IS NOT NULL AND ResolvedDate IS NULL",
            r => r.GetInt32(0), ("$c", callId));
        foreach (var id in open)
        {
            Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = $d, Resolution = $r WHERE ID = $id",
                ("$d", closed), ("$r", ClosedResolution), ("$id", id));
            AuditTrail.Record(transaction, "TestIssue", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "ResolvedDate", null, closed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }
}
