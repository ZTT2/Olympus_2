using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Qc;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The QC record a follow-up was logged from (QC-05): the check, the value and the day, for "From QC: Water CT number 7.2 HU on
/// 2026-12-08" and the link back to the record.
/// </summary>
public sealed record QcFollowUpSource(int IssueId, int RecordId, int CheckId, int UnitId, string CheckName, double? Value, string? Units, DateTime Performed)
{
    /// <summary>The value with its units ("7.2 HU"), or "no value".</summary>
    public string ValueText => Value is { } v
        ? string.IsNullOrWhiteSpace(Units) ? v.ToString("G", CultureInfo.CurrentCulture) : $"{v.ToString("G", CultureInfo.CurrentCulture)} {Units}"
        : "no value";

    /// <summary>"From QC: Water CT number 7.2 HU on 2026-12-08".</summary>
    public string Text => $"From QC: {CheckName} {ValueText} on {Performed.ToIsoDay()}";
}

public static partial class TestIssues
{
    /// <summary>How the TestID of a QC follow-up starts; the QC record's Uid follows, so the id is the same on every installation.</summary>
    public const string QcTestIdPrefix = "qc:";

    /// <summary>
    /// Log follow-up from an out-of-range QC value (QC-05): opens a follow-up linked to the record (SessionID 0, TestID
    /// "qc:{record Uid}", QcRecordID), named "QC · {check}", Major. A record that already has one returns it. Returns the follow-up's ID.
    /// </summary>
    public static int OpenForQcRecord(int recordId, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT ID FROM TestIssues WHERE QcRecordID = $r", r => r.GetInt32(0), ("$r", recordId)).FirstOrDefault();
        if (existing > 0) return existing;
        var record = Db.Query(transaction, """
                                           SELECT q.Status, q.Uid, c.Name FROM QcRecords q JOIN QcChecks c ON c.ID = q.CheckID WHERE q.ID = $r
                                           """, r => (Status: r.Str(0), Uid: r.Str(1), Check: r.Str(2) ?? "QC check"), ("$r", recordId))
            .FirstOrDefault();
        if (record.Status is null) throw new InvalidOperationException("That QC record no longer exists.");
        if (record.Status != QualityControl.Fail)
            throw new InvalidOperationException("Only a value outside its allowed range opens a follow-up.");
        var testId = QcTestIdPrefix + (record.Uid ?? SyncUid.New());
        var name = $"QC · {record.Check}";
        var issueId = (int)Db.Insert(transaction, """
                                                  INSERT INTO TestIssues (SessionID, TestID, TestName, Severity, OpenedDate, QcRecordID, Uid)
                                                  VALUES (0, $t, $n, $sev, $opened, $q, $uid)
                                                  """,
            ("$t", testId), ("$n", name), ("$sev", Major), ("$opened", now), ("$q", recordId),
            ("$uid", SyncStore.TestIssueUid(transaction, 0, testId)));
        AuditTrail.Record(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "TestName", null, name, now);
        transaction.Commit();
        return issueId;
    }

    /// <summary>The follow-up logged from each of <paramref name="recordIds"/> that has one (record ID → follow-up ID).</summary>
    public static IReadOnlyDictionary<int, int> ForQcRecords(IEnumerable<int> recordIds)
    {
        var ids = recordIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, int>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"SELECT QcRecordID, ID FROM TestIssues WHERE QcRecordID IN ({list})", r => (Record: r.GetInt32(0), Issue: r.GetInt32(1)))
            .GroupBy(x => x.Record).ToDictionary(g => g.Key, g => g.Min(x => x.Issue));
    }

    /// <summary>Where each of <paramref name="issueIds"/> that came from a QC value came from (follow-up ID → source).</summary>
    public static IReadOnlyDictionary<int, QcFollowUpSource> QcSources(IEnumerable<int> issueIds)
    {
        var ids = issueIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, QcFollowUpSource>();
        var list = string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT i.ID, q.ID, q.CheckID, q.UnitID, c.Name, q.ResultValue, c.Units, q.PerformedDate
                         FROM TestIssues i JOIN QcRecords q ON q.ID = i.QcRecordID JOIN QcChecks c ON c.ID = q.CheckID
                         WHERE i.ID IN ({list})
                         """, r => new QcFollowUpSource(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.Str(4) ?? "QC check", r.Real(5),
                r.Str(6), r.Date(7) ?? DateTime.MinValue))
            .ToDictionary(s => s.IssueId);
    }
}
