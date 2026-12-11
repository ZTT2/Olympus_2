using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// One record of who was told about a dose report above a notification level (DOS.08; glossary: dose notification record): the
/// recipient (a role, never a name), the day and how. Table <c>DoseReportNotifications</c>, a child of the report.
/// </summary>
public sealed record DoseNotificationRecord(int? Id, int ReportId, string Recipient, DateTime NotifiedDate, string Method, string? NotifiedBy)
{
    /// <summary>"2026-12-11 · Referring physician · Phone · Z. Taylor".</summary>
    public string Text => string.Join(" · ", new[] { NotifiedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Recipient, Method, NotifiedBy }
        .Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>
/// The notification records of dose reports (DOS.08): who was told, when and how, for each report above a notification level.
/// A report above a level with no record is "not notified" (the Dosimetry page's Not notified chip). Recipients are roles, so no
/// patient detail is stored; each record is audited on its report.
/// </summary>
public static class DoseReportNotifications
{
    public const string ReferringPhysician = "Referring physician", Patient = "Patient", OtherRecipient = "Other";
    public static readonly IReadOnlyList<string> Recipients = new[] { ReferringPhysician, Patient, OtherRecipient };

    public static readonly IReadOnlyList<string> Methods = new[] { "Phone", "Letter", "Email", "In person", "Other" };

    private const string Entity = "DoseReport";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseReportNotifications (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ReportID  INTEGER NOT NULL,
                                   Recipient  TEXT NOT NULL,
                                   NotifiedDate  TEXT NOT NULL,
                                   Method  TEXT NOT NULL,
                                   NotifiedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_DoseReportNotifications_Report ON DoseReportNotifications(ReportID);
                               """);
    }

    /// <summary>Why a record can't be saved, or null.</summary>
    public static string? Problem(DoseNotificationRecord record)
    {
        if (!Recipients.Contains(record.Recipient)) return "Choose who was told.";
        if (!Methods.Contains(record.Method)) return "Choose how they were told.";
        if (record.NotifiedDate.Date > DateTime.Today.AddDays(1)) return "The day told is in the future.";
        return null;
    }

    /// <summary>Adds a record to a report (audited on the report); returns its ID.</summary>
    public static int Add(DoseNotificationRecord record)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(record) is { } problem) throw new ArgumentException(problem, nameof(record));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM DoseReports WHERE ID = $r", ("$r", record.ReportId)) == 0)
            throw new InvalidOperationException("That report no longer exists.");
        var id = (int)Db.Insert(transaction, """
                                            INSERT INTO DoseReportNotifications (ReportID, Recipient, NotifiedDate, Method, NotifiedBy)
                                            VALUES ($r, $who, $day, $how, $by)
                                            """,
            ("$r", record.ReportId), ("$who", record.Recipient), ("$day", record.NotifiedDate.ToIsoDay()), ("$how", record.Method),
            ("$by", record.NotifiedBy.NullIfBlank()));
        AuditTrail.Record(transaction, Entity, record.ReportId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Notification", null,
            (record with { Id = id }).Text);
        transaction.Commit();
        return id;
    }

    /// <summary>Removes a record (audited on its report).</summary>
    public static void Remove(int recordId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var record = Db.Query(transaction, $"SELECT {Columns} FROM DoseReportNotifications WHERE ID = $id", Read, ("$id", recordId)).FirstOrDefault();
        Db.Execute(transaction, "DELETE FROM DoseReportNotifications WHERE ID = $id", ("$id", recordId));
        if (record is not null)
            AuditTrail.Record(transaction, Entity, record.ReportId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Notification",
                record.Text, null);
        transaction.Commit();
    }

    /// <summary>The records of these reports by report ID, oldest first (every report when <paramref name="reportIds"/> is null).</summary>
    public static Dictionary<int, List<DoseNotificationRecord>> ForReports(IReadOnlyCollection<int>? reportIds)
    {
        if (reportIds is { Count: 0 }) return new Dictionary<int, List<DoseNotificationRecord>>();
        var filter = reportIds is null ? "" : $" WHERE ReportID IN ({string.Join(",", reportIds.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)))})";
        return Db.Query($"SELECT {Columns} FROM DoseReportNotifications{filter} ORDER BY NotifiedDate, ID", Read)
            .GroupBy(n => n.ReportId).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>A deleted report's records go with it (inside the report's delete transaction).</summary>
    internal static void DeleteForReport(SqliteTransaction transaction, int reportId) =>
        Db.Execute(transaction, "DELETE FROM DoseReportNotifications WHERE ReportID = $r", ("$r", reportId));

    private const string Columns = "ID, ReportID, Recipient, NotifiedDate, Method, NotifiedBy";

    private static DoseNotificationRecord Read(SqliteDataReader r) =>
        new(r.Int(0), r.Int(1) ?? 0, r.Str(2) ?? OtherRecipient, r.Date(3) ?? DateTime.Today, r.Str(4) ?? "Other", r.Str(5));
}
