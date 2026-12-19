using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Reporting;

/// <summary>A signed report that uses an older version of a template (B3.11), as the Reissue Signed Reports dialog lists it.</summary>
public sealed record ReissueCandidate(int SessionId, int UnitId, string Site, string Unit, DateTime TestDate, string TestType, int Version, int FromVersionNumber, string? SignedBy)
{
    /// <summary>"12/06/2026 · Annual survey · v3".</summary>
    public string Detail => $"{TestDate.ToString("d", CultureInfo.CurrentCulture)} · {TestType} · template version {FromVersionNumber}";
}

/// <summary>What happened to one report of a reissue.</summary>
public sealed record ReissueOutcome(int SessionId, bool Reissued, string? Problem);

/// <summary>
/// Bulk reissue of signed reports (B3.11; glossary: reissue): signed test reports made with an older published version of a template are
/// moved to the template's newest published version, so their PDF is drawn again with the corrected layout and the current letterhead.
/// Each is an amendment: its version goes up by one, the reason and the template change are in the audit trail, and its readings, results,
/// pass/fail and signature stay as they were. The report as it was issued is kept with the test in the same transaction (a file on the test
/// session, its SHA-256 in the audit trail), so the issued document is never lost; the dialog can also save all of them as a ZIP first.
/// </summary>
public static class ReportReissue
{
    public const int MaxReasonLength = 500;

    /// <summary>The template's newest published version, which a reissue moves reports to; null when it has none.</summary>
    public static ReportTemplateVersion? Target(int templateId) =>
        ReportTemplateManager.GetVersions(templateId).Where(v => v.State == SuiteStates.Published && v.VersionNumber is not null)
            .OrderByDescending(v => v.VersionNumber).FirstOrDefault();

    /// <summary>
    /// The signed, complete reports of the template whose template version is an older one than <see cref="Target"/>, newest test first.
    /// A test from before Olympus (imported) is never listed. For the built-in Standard template, a report with no stamped version uses version 1.
    /// </summary>
    public static List<ReissueCandidate> Candidates(int templateId)
    {
        if (Target(templateId) is not { } target) return new List<ReissueCandidate>();
        var versions = ReportTemplateManager.GetVersions(templateId).Where(v => v.VersionNumber is not null && v.Id != target.Id).ToDictionary(v => v.Id, v => v.VersionNumber!.Value);
        var standard = ReportTemplateManager.GetStandardVersion1();
        var takesUnstamped = standard is not null && standard.TemplateId == templateId && standard.Id != target.Id;
        if (versions.Count == 0 && !takesUnstamped) return new List<ReissueCandidate>();

        using var connection = Db.Open();
        var imported = Db.HasColumn(connection, "TestSessions", "ImportID") ? " AND ImportID IS NULL" : string.Empty;
        var inList = versions.Count == 0 ? "0" : string.Join(",", versions.Keys);
        var rows = Db.Query(connection, $"""
                                        SELECT ID, UnitID, TestDate, TestType, Version, TemplateVersionID, SignedBy FROM TestSessions
                                        WHERE Status = $complete AND SignedDate IS NOT NULL AND SignedDate <> ''{imported}
                                          AND (TemplateVersionID IN ({inList}){(takesUnstamped ? " OR TemplateVersionID IS NULL" : "")})
                                        ORDER BY TestDate DESC, ID DESC
                                        """, r => (Id: r.Int(0) ?? 0, Unit: r.Int(1) ?? 0, Date: r.Date(2) ?? DateTime.MinValue, Type: r.Str(3) ?? "Test",
                Version: r.Int(4) ?? 1, Template: r.Int(5), SignedBy: r.Str(6)), ("$complete", TestSession.Complete));
        var units = EquipmentManager.GetAllUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        var sites = EquipmentManager.GetAllSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value);
        return rows.Select(r =>
        {
            var unit = units.GetValueOrDefault(r.Unit);
            var site = unit?.SiteID is { } siteId ? sites.GetValueOrDefault(siteId) : null;
            return new ReissueCandidate(r.Id, r.Unit, site?.Name ?? "Site", unit is null ? $"Unit {r.Unit}" : Services.ExportService.UnitLabel(unit), r.Date.Date, r.Type, r.Version,
                r.Template is { } v ? versions.GetValueOrDefault(v, 1) : 1, r.SignedBy);
        }).ToList();
    }

    /// <summary>Why a reissue can't start, or null: a reason is needed, and the account must be one that signs and amends tests.</summary>
    public static string? Problem(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return "Give the reason each report will show (for example: Corrected the reference edition in the scope).";
        if (reason.Trim().Length > MaxReasonLength) return $"The reason is too long ({MaxReasonLength} characters at most).";
        return null;
    }

    /// <summary>
    /// Moves each report to <paramref name="targetVersionId"/> as an amendment with <paramref name="reason"/>, each in its own transaction so
    /// one refused report does not hold back the others. A report that changed meanwhile (unsigned, another template, already on the
    /// version) is left as it is and named in its outcome.
    /// </summary>
    /// <param name="issued">Each report's PDF as it is now, by test session; a report without one is not reissued.</param>
    public static List<ReissueOutcome> Reissue(IReadOnlyList<int> sessionIds, int targetVersionId, string reason, DateTime nowUtc,
        IReadOnlyDictionary<int, byte[]> issued)
    {
        ClientAccess.EnsureCanEdit();
        Permissions.Ensure(Permission.SignTests, Permissions.SignRefusal);
        if (Problem(reason) is { } problem) throw new ArgumentException(problem, nameof(reason));
        var target = ReportTemplateManager.GetVersion(targetVersionId);
        if (target is not { State: SuiteStates.Published, VersionNumber: { } targetNumber })
            throw new InvalidOperationException("Reports are reissued only with a published template version.");
        var versions = ReportTemplateManager.GetVersions(target.TemplateId).ToDictionary(v => v.Id);
        var standard = ReportTemplateManager.GetStandardVersion1();
        var text = reason.Trim();
        var outcomes = new List<ReissueOutcome>();
        foreach (var id in sessionIds.Distinct())
        {
            try
            {
                using var connection = Db.Open();
                using var transaction = Db.BeginWrite(connection);
                var row = Db.Query(transaction, "SELECT Status, SignedDate, Version, TemplateVersionID FROM TestSessions WHERE ID = $id",
                    r => (Status: r.Str(0), Signed: r.Str(1), Version: r.Int(2) ?? 1, Template: r.Int(3)), ("$id", id)).FirstOrDefault();
                string? refusal = row.Status is null ? "The test no longer exists."
                    : row.Status != TestSession.Complete || string.IsNullOrEmpty(row.Signed) ? "The test is not signed."
                    : row.Template == targetVersionId ? "The report already uses this version."
                    : row.Template is { } from ? versions.ContainsKey(from) ? null : "The report uses another template."
                    : standard?.TemplateId == target.TemplateId ? null : "The report uses another template.";
                if (refusal is null && (!issued.TryGetValue(id, out var pdf) || pdf.Length == 0))
                    refusal = "The report as issued could not be made, so it was not reissued.";
                if (refusal is not null)
                {
                    outcomes.Add(new ReissueOutcome(id, false, refusal));
                    continue;
                }

                var fromNumber = row.Template is { } t && versions.TryGetValue(t, out var v) ? v.VersionNumber ?? 1 : 1;
                var next = row.Version + 1;
                Db.Execute(transaction, "UPDATE TestSessions SET TemplateVersionID = $v, Version = $next, ModifiedDate = $now WHERE ID = $id AND Version = $old",
                    ("$v", targetVersionId), ("$next", next), ("$now", Db.Value(nowUtc)), ("$id", id), ("$old", row.Version));
                var key = id.ToString(CultureInfo.InvariantCulture);
                // The issued document, kept with the test before it changes (the ZIP is only a convenience).
                var keptName = $"Report version {row.Version.ToString(CultureInfo.InvariantCulture)} as issued.pdf";
                var keptPdf = issued[id];
                RecordAttachments.Add(transaction, "TestSessions", id, keptName, keptPdf, nowUtc);
                AuditTrail.Record(transaction, "TestSession", key, AuditTrail.Amended, "Report as issued", null,
                    $"{keptName} (SHA-256 {Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(keptPdf))})", nowUtc);
                AuditTrail.Record(transaction, "TestSession", key, AuditTrail.Amended, "Version", row.Version.ToString(CultureInfo.InvariantCulture),
                    next.ToString(CultureInfo.InvariantCulture), nowUtc);
                AuditTrail.Record(transaction, "TestSession", key, AuditTrail.Amended, "Reason", null, text, nowUtc);
                AuditTrail.Record(transaction, "TestSession", key, AuditTrail.Amended, "Report template version",
                    $"version {fromNumber} (ID {(row.Template ?? standard?.Id ?? 0).ToString(CultureInfo.InvariantCulture)})",
                    $"version {targetNumber} (ID {targetVersionId.ToString(CultureInfo.InvariantCulture)})", nowUtc);
                transaction.Commit();
                outcomes.Add(new ReissueOutcome(id, true, null));
            }
            catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or ArgumentException)
            {
                Services.LogService.Error($"Reissue of test {id} failed", e);
                outcomes.Add(new ReissueOutcome(id, false, "It could not be saved."));
            }
        }

        return outcomes;
    }
}
