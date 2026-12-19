using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// A dosimetry report for one patient at one site: the exam, the units it was performed on, the inputs and the results.
/// Filed by site; the units are references only, so a unit can be moved or retired without losing the report.
/// </summary>
public sealed class DoseReport
{
    public const string Radiography = "Radiography";
    public const string Fluoroscopy = "Fluoroscopy";
    public const string Ct = "CT";
    public const string Fetal = "Fetal dose";
    public static readonly IReadOnlyList<string> ExamTypes = new[] { Radiography, Fluoroscopy, Ct, Fetal };

    public int? Id { get; set; }
    public int SiteId { get; set; }
    public string PatientMrn { get; set; } = string.Empty;
    public string? PatientName { get; set; }
    public DateTime? PatientDob { get; set; }
    public string ExamType { get; set; } = Radiography;
    public DateTime ExamDate { get; set; } = DateTime.Today;
    public string? Physicist { get; set; }

    /// <summary>What was used: the measured values and settings (for example output, mAs, distances, region).</summary>
    public Dictionary<string, string?> Inputs { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The results in mGy or mSv (for example "Entrance surface dose (mGy)").</summary>
    public Dictionary<string, double?> Results { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How a result was obtained, when it was supplied rather than calculated (for example the fetal dose method).</summary>
    public string? Method { get; set; }
    public string? Notes { get; set; }

    /// <summary>
    /// What happens next for the patient of a report above a notification level (skin check, letter to the referrer), DOS-05;
    /// printed on the PDF. Free text that may name the patient: stays on the installation (not synced) and is never audited.
    /// </summary>
    public string? FollowUpPlan { get; set; }

    public List<int> UnitIds { get; set; } = new();
}

public static partial class DoseReports
{
    private const string Entity = "DoseReport";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseReports (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   PatientMRN  TEXT NOT NULL,
                                   PatientName  TEXT,
                                   ExamType  TEXT NOT NULL,
                                   ExamDate  TEXT NOT NULL,
                                   Physicist  TEXT,
                                   InputsJson  TEXT,
                                   ResultsJson  TEXT,
                                   Method  TEXT,
                                   Notes  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   ModifiedDate  TEXT NOT NULL);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseReportUnits (
                                   ReportID  INTEGER NOT NULL,
                                   UnitID  INTEGER NOT NULL,
                                   PRIMARY KEY (ReportID, UnitID));
                               """);
        Db.EnsureColumns(connection, "DoseReports", ("PatientDOB", "TEXT"), ("FollowUpPlan", "TEXT"));
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_DoseReports_Site ON DoseReports(SiteID, ExamDate)");
    }

    /// <summary>Why a report can't be saved, or null when it is valid.</summary>
    public static string? Problem(DoseReport report)
    {
        if (report.SiteId <= 0) return "Choose the site the exam was performed at.";
        if (string.IsNullOrWhiteSpace(report.PatientMrn)) return "Enter the patient's MRN.";
        if (report.PatientMrn.Trim().Length > 32) return "The MRN is too long (32 characters at most).";
        if (!DoseReport.ExamTypes.Contains(report.ExamType)) return "Choose an exam type.";
        if (report.ExamDate > DateTime.Today.AddDays(1)) return "The exam date is in the future.";
        if (report.PatientDob is { } dob && dob > report.ExamDate) return "The date of birth is after the exam date.";
        return null;
    }

    /// <summary>Saves a report and its units. Each unit must belong to the report's site.</summary>
    public static int Save(DoseReport report)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(report) is { } problem) throw new ArgumentException(problem, nameof(report));
        using var connection = Db.Open();
        var offSite = report.UnitIds.Count == 0 ? 0 : Db.ScalarLong(connection,
            $"SELECT COUNT(*) FROM Units WHERE ID IN ({string.Join(",", report.UnitIds.Distinct())}) AND SiteID IS NOT $s",
            ("$s", report.SiteId));
        if (offSite > 0) throw new ArgumentException("A unit on this report belongs to a different site.", nameof(report));

        var now = DateTime.UtcNow;
        var inputsJson = JsonSerializer.Serialize(report.Inputs);
        var resultsJson = JsonSerializer.Serialize(report.Results);
        using var transaction = Db.BeginWrite(connection);
        if (report.Id is null)
        {
            report.Id = (int)Db.Insert(transaction, """
                                    INSERT INTO DoseReports (SiteID, PatientMRN, PatientName, PatientDOB, ExamType, ExamDate, Physicist, InputsJson,
                                                             ResultsJson, Method, Notes, FollowUpPlan, CreatedDate, ModifiedDate)
                                    VALUES ($site, $mrn, $name, $dob, $type, $date, $phys, $inputs, $results, $method, $notes, $plan, $now, $now)
                                    """, Values(report, inputsJson, resultsJson));
            AuditTrail.Record(transaction, Entity, report.Id.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "ExamType", null, report.ExamType, now);
        }
        else
        {
            // Read in the transaction, so the audited old values are the ones this save replaces.
            var before = Db.Query(transaction, $"SELECT {Columns} FROM DoseReports WHERE ID = $id", Read, ("$id", report.Id)).FirstOrDefault();
            // Removed on another installation: nothing to update, and unit links must not be written for a report that is gone.
            if (before is null) throw new InvalidOperationException("That report no longer exists.");
            before.UnitIds = Db.Query(transaction, "SELECT UnitID FROM DoseReportUnits WHERE ReportID = $r", r => r.Int(0) ?? 0, ("$r", report.Id));
            // Every changed field is audited (decision N6); names, MRNs and dates of birth never are.
            var changes = Changes(transaction, before, report, resultsJson);
            Db.Execute(transaction, """
                                    UPDATE DoseReports SET SiteID = $site, PatientMRN = $mrn, PatientName = $name, PatientDOB = $dob, ExamType = $type,
                                        ExamDate = $date, Physicist = $phys, InputsJson = $inputs, ResultsJson = $results,
                                        Method = $method, Notes = $notes, FollowUpPlan = $plan, ModifiedDate = $now
                                    WHERE ID = $id
                                    """, Values(report, inputsJson, resultsJson).Append(("$id", report.Id)).ToArray());
            Db.Execute(transaction, "DELETE FROM DoseReportUnits WHERE ReportID = $id", ("$id", report.Id));
            AuditTrail.RecordChanges(transaction, Entity, report.Id.Value.ToString(CultureInfo.InvariantCulture), changes, now);
        }

        foreach (var unitId in report.UnitIds.Distinct())
            Db.Execute(transaction, "INSERT INTO DoseReportUnits (ReportID, UnitID) VALUES ($r, $u)",
                ("$r", report.Id), ("$u", unitId));
        transaction.Commit();
        return report.Id.Value;
    }

    private static (string Name, object? Value)[] Values(DoseReport report, string inputsJson, string resultsJson) =>
    [
        ("$site", report.SiteId), ("$mrn", report.PatientMrn.Trim()), ("$name", report.PatientName.NullIfBlank()),
        ("$dob", report.PatientDob?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("$type", report.ExamType), ("$date", report.ExamDate.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("$phys", report.Physicist.NullIfBlank()), ("$inputs", inputsJson), ("$results", resultsJson),
        ("$method", report.Method.NullIfBlank()), ("$notes", report.Notes.NullIfBlank()), ("$plan", report.FollowUpPlan.NullIfBlank()), ("$now", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture))
    ];

    /// <summary>The reports for the given sites, newest exam first. Null means every site.</summary>
    public static List<DoseReport> ForSites(IReadOnlyCollection<int>? siteIds, User? viewer = null)
    {
        if (siteIds is { Count: 0 }) return new List<DoseReport>();
        var filter = siteIds is null ? "" : $" WHERE SiteID IN ({string.Join(",", siteIds.Distinct())})";
        using var connection = Db.Open();
        var reports = Db.Query(connection, $"SELECT {Columns} FROM DoseReports{filter} ORDER BY ExamDate DESC, ID DESC", Read);
        foreach (var report in reports)
            report.UnitIds = Db.Query(connection, "SELECT UnitID FROM DoseReportUnits WHERE ReportID = $r ORDER BY UnitID",
                r => r.Int(0) ?? 0, ("$r", report.Id));
        // Q77: a limited client account gets the reports whose units are all of its modalities.
        return ClientAccess.AreaRowsOf(viewer ?? GlobalConfig.currentUser) is { } area
            ? reports.Where(r => area.Shows(connection, "DoseReports", r.Id)).ToList()
            : reports;
    }

    /// <summary>The reports of one patient (the same MRN, trimmed, letters without case) at one site, newest exam first (DOS.02).</summary>
    public static List<DoseReport> ForPatient(int siteId, string? mrn)
    {
        if (string.IsNullOrWhiteSpace(mrn)) return new List<DoseReport>();
        using var connection = Db.Open();
        return Db.Query(connection, $"SELECT {Columns} FROM DoseReports WHERE SiteID = $s AND PatientMRN = $m COLLATE NOCASE ORDER BY ExamDate DESC, ID DESC",
            Read, ("$s", siteId), ("$m", mrn.Trim()));
    }

    /// <summary>One report, or null.</summary>
    public static DoseReport? Get(int reportId)
    {
        using var connection = Db.Open();
        var report = Db.Query(connection, $"SELECT {Columns} FROM DoseReports WHERE ID = $id", Read, ("$id", reportId)).FirstOrDefault();
        if (report is not null)
            report.UnitIds = Db.Query(connection, "SELECT UnitID FROM DoseReportUnits WHERE ReportID = $r ORDER BY UnitID",
                r => r.Int(0) ?? 0, ("$r", reportId));
        return report;
    }

    private const string Columns =
        "ID, SiteID, PatientMRN, PatientName, ExamType, ExamDate, Physicist, InputsJson, ResultsJson, Method, Notes, PatientDOB, FollowUpPlan";

    private static DoseReport Read(SqliteDataReader r) => new()
    {
        Id = r.Int(0), SiteId = r.Int(1) ?? 0, PatientMrn = r.Str(2) ?? string.Empty, PatientName = r.Str(3),
        ExamType = r.Str(4) ?? DoseReport.Radiography, ExamDate = r.Date(5) ?? DateTime.Today, Physicist = r.Str(6),
        Inputs = ParseInputs(r.Str(7)), Results = ParseResults(r.Str(8)), Method = r.Str(9), Notes = r.Str(10), PatientDob = r.Date(11),
        FollowUpPlan = r.Str(12)
    };

    private static Dictionary<string, string?> ParseInputs(string? json) =>
        string.IsNullOrWhiteSpace(json) ? new(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string?>(JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, double?> ParseResults(string? json) =>
        string.IsNullOrWhiteSpace(json) ? new(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, double?>(JsonSerializer.Deserialize<Dictionary<string, double?>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Deletes a report. Its removal is recorded in the audit trail (by id and exam type only). <paramref name="alsoRecord"/> writes more audit
    /// rows in the same transaction (the retention schedule's, B3.28).
    /// </summary>
    public static void Delete(int reportId, Action<SqliteTransaction>? alsoRecord = null)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var type = Db.Query(connection, "SELECT ExamType FROM DoseReports WHERE ID = $id", r => r.Str(0), ("$id", reportId)).FirstOrDefault();
        Records.LegalHolds.EnsureDoseReportNotHeld(transaction, reportId);   // B3.28
        // An incident's dose estimate may point at this report (B3.18): a closed incident is the RSO's signed record, so its report stays;
        // an open one loses the link in the same transaction instead of pointing at nothing.
        var closed = Db.Query(transaction, "SELECT Reference FROM RadiationIncidents WHERE DoseReportID = $id AND ClosedDate IS NOT NULL", r => r.Str(0), ("$id", reportId)).FirstOrDefault();
        if (closed is not null)
            throw new InvalidOperationException($"The closed incident {closed} relies on this dose report. An administrator reopens the incident before the report can be deleted.");
        foreach (var incident in Db.Query(transaction, "SELECT ID FROM RadiationIncidents WHERE DoseReportID = $id", r => r.Int(0) ?? 0, ("$id", reportId)))
        {
            Db.Execute(transaction, "UPDATE RadiationIncidents SET DoseReportID = NULL WHERE ID = $i", ("$i", incident));
            AuditTrail.Record(transaction, RadiationSafety.RadiationIncidents.Entity, incident.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "Dose report", reportId.ToString(CultureInfo.InvariantCulture), null);
        }

        // A fetal dose request's letter may name this report (B3.08): the request stays, without the link.
        if (Db.TableExists(transaction.Connection!, "FetalDoseRequests"))
            foreach (var request in Db.Query(transaction, "SELECT ID FROM FetalDoseRequests WHERE DoseReportID = $id", r => r.Int(0) ?? 0, ("$id", reportId)))
            {
                Db.Execute(transaction, "UPDATE FetalDoseRequests SET DoseReportID = NULL WHERE ID = $r", ("$r", request));
                AuditTrail.Record(transaction, "FetalDoseRequest", request.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                    "Dose report", reportId.ToString(CultureInfo.InvariantCulture), null);
            }

        Db.Execute(transaction, "DELETE FROM DoseReportUnits WHERE ReportID = $id", ("$id", reportId));
        DoseReportNotifications.DeleteForReport(transaction, reportId);
        Db.Execute(transaction, "DELETE FROM DoseReports WHERE ID = $id", ("$id", reportId));
        if (type is not null)
            AuditTrail.Record(transaction, Entity, reportId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "ExamType", type, null);
        alsoRecord?.Invoke(transaction);
        transaction.Commit();
    }

}
