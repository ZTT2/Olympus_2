using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Audit;

/// <summary>A record as it stood on a day (B4.12): whether it existed then, and its sections.</summary>
public sealed record RecordAsOf(DateTime Day, string Title, bool? Existed, IReadOnlyList<AsOfSection> Sections)
{
    /// <summary>"As it stood at the end of 2026-03-01. Read-only: rebuilt from the audit trail; what it cannot rebuild shows as Unknown."</summary>
    public string Banner => Existed switch
    {
        false => $"{Title} was not in Olympus yet at the end of {TimeMachine.Day(Day)}.",
        null => $"Olympus cannot tell whether {Title} was recorded by the end of {TimeMachine.Day(Day)}: its history starts later. What is known is shown.",
        _ => $"As it stood at the end of {TimeMachine.Day(Day)}. Read-only: rebuilt from the audit trail; what it cannot rebuild shows as Unknown."
    };
}

/// <summary>
/// Reads a unit or a site as it stood at the end of a day (B4.12, the time machine): details through the audit trail, the practice default
/// release and its suite version then with that version's limits, the QC check limits then, the tests signed by then and the follow-ups open
/// then. Read-only.
/// </summary>
public static class TimeMachineData
{
    /// <summary>When the audit trail began: its oldest row, in UTC; null when it is empty.</summary>
    public static DateTime? AuditSince() =>
        Db.Query("SELECT MIN(At) FROM AuditLog", r => r.Date(0)).FirstOrDefault() is { } at ? TimeMachine.Utc(at) : null;

    public static RecordAsOf Unit(int unitId, DateTime day)
    {
        var unit = EquipmentManager.GetUnit(unitId) ?? throw new InvalidOperationException("The unit is no longer in Olympus.");
        var end = TimeMachine.EndUtc(day);
        var since = AuditSince();
        var audit = AuditTrail.For("Unit", Id(unitId));
        var sessions = TestManager.GetSessions(unitId);
        var title = Units.MakeModelLabel(unit);
        var existed = TimeMachine.Existed(audit, end, FirstOf(unit.InstallDate, sessions.Where(s => s.IsComplete).Select(s => (DateTime?)s.TestDate).Min()));
        if (existed == false) return new RecordAsOf(day, title, false, []);

        var site = unit.SiteID is { } siteId ? EquipmentManager.GetSite(siteId) : null;
        var reference = unit.ReferenceModelID is { } modelId && ReferenceDataManager.GetReferenceModel(modelId) is { } model ? $"{model.Make} {model.Model}" : null;
        var fields = new[]
        {
            new AuditedField("Site", "Site", site?.Name), new AuditedField("Make", "Make", unit.Make), new AuditedField("Model", "Model", unit.Model),
            new AuditedField("SerialNumber", "Serial number", unit.SerialNumber), new AuditedField("LocalID", "Local ID", unit.LocalID),
            new AuditedField("Room", "Room", unit.Room), new AuditedField("Location", "Location", unit.Location),
            new AuditedField("ReferenceModel", "Reference model", reference),
            new AuditedField("SoftwareVersion", "Software version", unit.SoftwareVersion),
            new AuditedField("DetectorSerial", "Detector serial", unit.DetectorSerial), new AuditedField("TubeSerial", "Tube serial", unit.TubeSerial),
            new AuditedField("ServiceStatus", "Service status", UnitServiceStatus.ToStored(unit.ServiceStatus)),
            new AuditedField("TestIntervalMonths", "Test interval (months)", unit.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture)),
            new AuditedField("Owner", "Owner", unit.Owner)
        };
        var details = TimeMachine.Fields(fields, audit, end, since);
        var make = details.First(l => l.Label == "Make");
        var modelThen = details.First(l => l.Label == "Model");
        var sections = new List<AsOfSection>
        {
            new("Unit details", details, string.Empty),
            SuiteSection(unit.Modality, make.Known ? make.Value : unit.Make, modelThen.Known ? modelThen.Value : unit.Model, end, since),
            QcSection(unitId, end, since),
            SessionsSection(sessions, day, end, null),
            FollowUpsSection(TestIssues.Get(unitId, includeResolved: true), day, null)
        };
        return new RecordAsOf(day, title, existed, sections);
    }

    public static RecordAsOf Site(int siteId, DateTime day)
    {
        var site = EquipmentManager.GetSite(siteId) ?? throw new InvalidOperationException("The site is no longer in Olympus.");
        var end = TimeMachine.EndUtc(day);
        var since = AuditSince();
        var audit = AuditTrail.For("Site", Id(siteId));
        var units = EquipmentManager.GetUnitsOfSite(siteId);
        var sessions = TestManager.GetSessionsForSite(siteId);
        var title = site.Name ?? "The site";
        var existed = TimeMachine.Existed(audit, end, sessions.Where(s => s.IsComplete).Select(s => (DateTime?)s.TestDate).Min());
        if (existed == false) return new RecordAsOf(day, title, false, []);

        var fields = new[]
        {
            new AuditedField("SiteName", "Site name", site.Name), new AuditedField("FacilityName", "Facility", site.FacilityName),
            new AuditedField("AddressLine1", "Address", site.AddressLine1), new AuditedField("City", "City", site.City),
            new AuditedField("State", "State", site.State), new AuditedField("ZIP", "ZIP", site.ZIP), new AuditedField("Owner", "Owner", site.Owner)
        };
        var unitLines = new List<AsOfLine>();
        var labels = units.Where(u => u.id is not null).ToDictionary(u => u.id!.Value, Units.LabelWithSerial);
        foreach (var u in units.Where(u => u.id is not null))
        {
            var unitAudit = AuditTrail.For("Unit", Id(u.id!.Value));
            var was = TimeMachine.Existed(unitAudit, end, u.InstallDate);
            if (was == false) continue;
            var siteThen = TimeMachine.Field(new AuditedField("Site", "Site", site.Name), unitAudit, end, since);
            if (siteThen.Known && !string.Equals(siteThen.Value, site.Name, StringComparison.Ordinal)) continue;   // moved here later
            var retired = u.RetiredDate is { } r && r.Date <= day.Date;
            unitLines.Add(new AsOfLine(labels[u.id.Value], retired ? "Retired" : was is null || !siteThen.Known ? "Unknown whether it was here" : "At the site",
                !(was is null || !siteThen.Known) || retired, Note: u.Modality));
        }

        var unitIds = labels.Keys.ToHashSet();
        var sections = new List<AsOfSection>
        {
            new("Site details", TimeMachine.Fields(fields, audit, end, since), string.Empty),
            new("Units then", unitLines, "No unit was recorded at the site then."),
            SessionsSection(sessions, day, end, labels),
            FollowUpsSection(TestIssues.ForSite(siteId).Where(i => unitIds.Contains(i.UnitId)), day, labels)
        };
        return new RecordAsOf(day, title, existed, sections);
    }

    /// <summary>The practice default release then, its suite version for the modality, and that version's limits after the make and model layers.</summary>
    private static AsOfSection SuiteSection(string? modality, string? make, string? model, DateTime end, DateTime? since)
    {
        const string title = "Suite and limits in force";
        var lines = new List<AsOfLine>();
        var defaults = AuditTrail.For("PracticeDefaultRelease", "default");
        var current = AppSettings.Get(AppSettings.DefaultReleaseId);
        var release = TimeMachine.Setting("Practice default release", "PracticeDefaultRelease", "ReleaseID", current, defaults, end, since);
        if (!release.Known || !int.TryParse(release.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var releaseId)
            || ReleaseManager.GetRelease(releaseId) is not { } r)
        {
            lines.Add(new AsOfLine("Practice default release", null, release.Known && string.IsNullOrWhiteSpace(release.Value),
                Note: release.Known ? "none was set" : "not recorded that far back"));
            return new AsOfSection(title, lines, string.Empty);
        }

        lines.Add(new AsOfLine("Practice default release", r.Name, Note: "a physicist with a pinned release may have used another"));
        var item = ReleaseManager.GetItems(releaseId).FirstOrDefault(i => Modalities.Is(i.Modality, modality ?? ""));
        if (item is null || SuiteManager.GetVersion(item.SuiteVersionId) is not { } version)
        {
            lines.Add(new AsOfLine("Suite version", "None for this modality"));
            return new AsOfSection(title, lines, string.Empty);
        }

        lines.Add(new AsOfLine("Suite version", $"Version {version.VersionNumber?.ToString(CultureInfo.CurrentCulture)}"
                                                 + (version.PublishedDate is { } p ? $", published {TimeMachine.Day(p)}" : "")));
        var resolved = SuiteResolver.TestsFor(version.ParseDefinition(), make, model);
        foreach (var test in resolved.TestList.Where(t => !t.IsInformational))
            lines.Add(new AsOfLine(test.Name, LimitText(test)));
        return new AsOfSection(title, lines, string.Empty);
    }

    /// <summary>A suite test's limits as written: numbers formatted, a formula as its text, a checklist as "All items pass".</summary>
    internal static string LimitText(SuiteTest test)
    {
        if (test.IsChecklist) return "All items pass";
        if (test.Limits is not { } l) return "No limits";
        if (!string.IsNullOrWhiteSpace(l.Pass)) return "Pass condition: " + l.Pass!.Trim();
        var min = TestUsage.Literal(l.Min);
        var max = TestUsage.Literal(l.Max);
        if ((string.IsNullOrWhiteSpace(l.Min) || min is not null) && (string.IsNullOrWhiteSpace(l.Max) || max is not null))
            return min is null && max is null ? "No limits" : TestFormat.Limits(min, max, test.Decimals, test.ResultUnit, false, l.MinExclusive, l.MaxExclusive);
        return string.Join(" · ", new[] { l.Min is { Length: > 0 } a ? "min " + a.Trim() : null, l.Max is { Length: > 0 } b ? "max " + b.Trim() : null }
            .Where(t => t is not null));
    }

    private static AsOfSection QcSection(int unitId, DateTime end, DateTime? since)
    {
        var lines = new List<AsOfLine>();
        foreach (var check in QualityControl.ChecksFor(unitId, includeRetired: true).Where(c => c.Id is not null))
        {
            var audit = AuditTrail.For("QcCheck", Id(check.Id!.Value));
            if (TimeMachine.Existed(audit, end) == false) continue;
            var low = TimeMachine.Field(new AuditedField("LowLimit", "Low", Number(check.LowLimit)), audit, end, since);
            var high = TimeMachine.Field(new AuditedField("HighLimit", "High", Number(check.HighLimit)), audit, end, since);
            var then = new QcCheck { LowLimit = Parse(low.Value), HighLimit = Parse(high.Value), Units = check.Units }.LimitText;
            lines.Add(new AsOfLine(check.Name, then, low.Known && high.Known, check.LimitText));
        }

        return new AsOfSection("QC check limits", lines, "No QC check was set up then.");
    }

    /// <summary>The stored tests done by the day: signed by then, or not signed yet then; one amended since says its results are the amended ones.</summary>
    private static AsOfSection SessionsSection(IEnumerable<TestSession> sessions, DateTime day, DateTime end, IReadOnlyDictionary<int, string>? units)
    {
        var lines = new List<AsOfLine>();
        foreach (var s in sessions.Where(s => (s.IsComplete || s.IsImported) && s.TestDate.Date <= day.Date).OrderByDescending(s => s.TestDate))
        {
            if (s.IsImported && s.ImportedDate is { } imported && imported.Date > day.Date) continue;
            var label = TimeMachine.Day(s.TestDate) + " · " + s.TestType + (units is not null && units.TryGetValue(s.UnitId, out var u) ? " · " + u : "");
            var signedThen = s.SignedDate is { } signed && TimeMachine.EndUtc(signed.Date) <= end;
            if (!signedThen)
            {
                lines.Add(new AsOfLine(label, s.IsImported ? "Imported" : "Not signed yet then", Note: s.SignedDate is { } later ? "signed " + TimeMachine.Day(later) : null));
                continue;
            }

            var amendedLater = s.Version > 1 && s.Id is { } id
                               && AuditTrail.ForTestSession(id).Any(e => e.Action == AuditTrail.Amended && TimeMachine.Utc(e.At) >= end);
            lines.Add(amendedLater
                ? new AsOfLine(label, null, false, Note: "amended later; the results as first signed are not kept")
                : new AsOfLine(label, $"Signed {TimeMachine.Day(s.SignedDate!.Value)}" + (s.OverallResult is { Length: > 0 } o ? " · " + o : "")));
        }

        return new AsOfSection("Tests by then", lines, "No test was stored by then.");
    }

    private static AsOfSection FollowUpsSection(IEnumerable<TestIssue> issues, DateTime day, IReadOnlyDictionary<int, string>? units)
    {
        var lines = issues.Where(i => i.OpenedDate.Date <= day.Date && (i.ResolvedDate is null || i.ResolvedDate.Value.Date > day.Date))
            .OrderBy(i => i.OpenedDate)
            .Select(i => new AsOfLine(i.TestName + (units is not null && units.TryGetValue(i.UnitId, out var u) ? " · " + u : ""),
                $"{i.Severity}, opened {TimeMachine.Day(i.OpenedDate)}", Note: i.ResolvedDate is { } r ? "resolved " + TimeMachine.Day(r) : "still open"))
            .ToList();
        return new AsOfSection("Follow-ups open then", lines, "No follow-up was open then.");
    }

    private static DateTime? FirstOf(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a < b ? a : b;
    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string? Number(double? v) => v?.ToString(CultureInfo.InvariantCulture);
    private static double? Parse(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
