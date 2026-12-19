using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>Which filter chip of the unit timeline an event falls under.</summary>
public enum TimelineKind
{
    Unit,
    Test,
    Report,
    FollowUp,
    Service,
    Qc
}

/// <summary>What happened at a unit timeline event (its icon and colour are chosen from this).</summary>
public enum TimelineStep
{
    Added,
    Installed,
    Acceptance,
    Tested,
    Signed,
    ReportSent,
    ReportAcknowledged,
    FollowUpOpened,
    SiteTold,
    FollowUpResolved,
    ServiceOpened,
    ServiceClosed,
    Changed,
    Retired,
    Replaced,
    QcStepChange
}

/// <summary>The record a unit timeline event opens.</summary>
public enum TimelineTarget
{
    None,
    Unit,
    Session,
    FollowUp,
    ServiceCall
}

/// <summary>
/// One event of a unit's lifecycle (unit timeline, glossary): what happened on which day, and the record it opens
/// (<see cref="Target"/> and <see cref="TargetId"/>: a test session, follow-up, service call or another unit).
/// </summary>
public sealed record TimelineEvent(DateTime When, TimelineStep Step, string What, string? Detail = null,
    TimelineTarget Target = TimelineTarget.None, int TargetId = 0)
{
    public TimelineKind Kind => UnitTimeline.KindOf(Step);
}

/// <summary>
/// Everything stored about one unit that its timeline is built from: completed test sessions (with their pass counts),
/// follow-ups, service calls, report deliveries, the site's units (for replacement links) and the unit's audited changes.
/// </summary>
public sealed record UnitHistory(
    Units Unit,
    IReadOnlyList<TestSession> Sessions,
    IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyList<ServiceCall> ServiceCalls,
    IReadOnlyDictionary<int, ReportDelivery> Deliveries,
    IReadOnlyList<Units> SiteUnits,
    IReadOnlyList<AuditEntry> UnitChanges,
    IReadOnlyDictionary<int, string>? SessionCounts = null);

/// <summary>
/// Builds the unit timeline (and the Site Workspace's Activity card) from stored records only: nothing is kept for it. Pure.
/// </summary>
public static class UnitTimeline
{
    public const string AcceptanceTestType = "Acceptance test";

    /// <summary>The unit fields whose audited changes are timeline events, with how the event reads.</summary>
    private static readonly IReadOnlyDictionary<string, string> AuditedFields = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ReferenceModel"] = "Reference model changed",
        ["SoftwareVersion"] = "Software version changed",
        ["DetectorSerial"] = "Detector changed",
        ["TubeSerial"] = "X-ray tube changed",
        ["TestIntervalMonths"] = "Test interval changed",
        ["Site"] = "Moved to another site",
    };

    public static TimelineKind KindOf(TimelineStep step) => step switch
    {
        TimelineStep.Tested or TimelineStep.Signed => TimelineKind.Test,
        TimelineStep.ReportSent or TimelineStep.ReportAcknowledged => TimelineKind.Report,
        TimelineStep.FollowUpOpened or TimelineStep.SiteTold or TimelineStep.FollowUpResolved => TimelineKind.FollowUp,
        TimelineStep.ServiceOpened or TimelineStep.ServiceClosed => TimelineKind.Service,
        TimelineStep.QcStepChange => TimelineKind.Qc,
        _ => TimelineKind.Unit
    };

    /// <summary>The filter chip's label of a kind.</summary>
    public static string LabelOf(TimelineKind kind) => kind switch
    {
        TimelineKind.Test => "Tests",
        TimelineKind.Report => "Reports",
        TimelineKind.FollowUp => "Follow-ups",
        TimelineKind.Service => "Service",
        TimelineKind.Qc => "QC",
        _ => "Unit"
    };

    /// <summary>Every event of the unit, newest first (events of the same day: the later step first).</summary>
    public static IReadOnlyList<TimelineEvent> Build(UnitHistory h)
    {
        var events = new List<TimelineEvent>();
        var unit = h.Unit;
        var sessions = h.Sessions.Where(s => s.IsComplete).OrderBy(s => s.TestDate).ThenBy(s => s.Id).ToList();
        var acceptance = sessions.FirstOrDefault(s => string.Equals(s.TestType, AcceptanceTestType, StringComparison.OrdinalIgnoreCase));

        if (unit.InstallDate is { } installed)
            events.Add(new TimelineEvent(installed, TimelineStep.Installed, "Installed", Join(unit.Room, unit.Location)));
        if (acceptance is null && unit.AcceptanceTestDate is { } accepted)
            events.Add(new TimelineEvent(accepted, TimelineStep.Acceptance, "Acceptance test", "Date recorded on the unit"));

        foreach (var s in sessions)
        {
            var id = s.Id ?? 0;
            var name = s.ProtocolName ?? s.TestType;
            var lead = ReferenceEquals(s, acceptance) ? AcceptanceTestType
                : acceptance is null && unit.AcceptanceTestDate is null && ReferenceEquals(s, sessions[0]) ? $"First test · {s.TestType}"
                : s.TestType;
            var count = h.SessionCounts is not null && h.SessionCounts.TryGetValue(id, out var c) ? c : s.OverallResult;
            var detail = Join(count, s.RetestOfSessionId is not null ? "retest" : null,
                s.Version > 1 ? $"amended to version {s.Version.ToString(CultureInfo.CurrentCulture)}" : null);
            events.Add(new TimelineEvent(s.TestDate, TimelineStep.Tested, $"{lead} · {name}", detail, TimelineTarget.Session, id));
            if (s.SignedDate is { } signed)
                events.Add(new TimelineEvent(signed, TimelineStep.Signed, $"Test signed · {s.TestType}",
                    Join(s.SignedBy is null ? null : "by " + s.SignedBy, s.SignedCredentials), TimelineTarget.Session, id));
            if (h.Deliveries.TryGetValue(id, out var delivery))
            {
                var of = $"{s.TestType} of {s.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
                events.Add(new TimelineEvent(delivery.SentDate, TimelineStep.ReportSent, "Report sent", of, TimelineTarget.Session, id));
                if (delivery.AcknowledgedDate is { } ack)
                    events.Add(new TimelineEvent(ack, TimelineStep.ReportAcknowledged, "Report acknowledged", of, TimelineTarget.Session, id));
            }
        }

        // Imported tests (Q37) were not done in Olympus: they are never the first or the acceptance test, and each says who imported it.
        foreach (var s in h.Sessions.Where(s => s.IsImported))
            events.Add(new TimelineEvent(s.TestDate, TimelineStep.Tested, $"Imported test · {s.TestType}",
                Join(h.SessionCounts is not null && h.SessionCounts.TryGetValue(s.Id ?? 0, out var counted) ? counted : s.OverallResult, s.ImportedText), TimelineTarget.Session, s.Id ?? 0));

        foreach (var i in h.FollowUps)
        {
            events.Add(new TimelineEvent(i.OpenedDate, TimelineStep.FollowUpOpened, "Follow-up opened · " + i.TestName, i.Severity,
                TimelineTarget.FollowUp, i.Id));
            if (i.NotifiedDate is { } told)
                events.Add(new TimelineEvent(told, TimelineStep.SiteTold, "Site told · " + i.TestName, i.Responsible, TimelineTarget.FollowUp, i.Id));
            if (i.ResolvedDate is { } resolved)
                events.Add(new TimelineEvent(resolved, TimelineStep.FollowUpResolved, "Follow-up resolved · " + i.TestName, i.Resolution,
                    TimelineTarget.FollowUp, i.Id));
        }

        foreach (var call in h.ServiceCalls)
        {
            events.Add(new TimelineEvent(call.OpenedDate, TimelineStep.ServiceOpened, "Service call opened · " + call.Vendor, call.Description,
                TimelineTarget.ServiceCall, call.Id));
            if (call.ClosedDate is { } closed)
                events.Add(new TimelineEvent(closed, TimelineStep.ServiceClosed, "Service call closed · " + call.Vendor, call.Description,
                    TimelineTarget.ServiceCall, call.Id));
        }

        AddChanges(events, h.UnitChanges);
        AddLifecycle(events, unit, h.SiteUnits);
        return Newest(events);
    }

    /// <summary>Events newest first; on the same moment the later step (signed after tested) first.</summary>
    public static IReadOnlyList<TimelineEvent> Newest(IEnumerable<TimelineEvent> events) =>
        events.OrderByDescending(e => e.When).ThenByDescending(e => (int)e.Step).ToList();

    /// <summary>Events grouped by calendar year, newest year first, each year newest first.</summary>
    public static IReadOnlyList<(int Year, IReadOnlyList<TimelineEvent> Events)> ByYear(IEnumerable<TimelineEvent> events) =>
        Newest(events).GroupBy(e => e.When.Year).OrderByDescending(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<TimelineEvent>)g.ToList())).ToList();

    private static void AddChanges(List<TimelineEvent> events, IReadOnlyList<AuditEntry> changes)
    {
        foreach (var e in changes)
        {
            // The audit trail stores UTC; every other event of the timeline is local time (compared with today's local date).
            var at = e.At.Kind == DateTimeKind.Utc ? e.At.ToLocalTime() : e.At;
            if (e.Action == AuditTrail.Created)
                events.Add(new TimelineEvent(at, TimelineStep.Added, "Added to Olympus", "by " + e.UserName));
            else if (e.Action == AuditTrail.Changed && e.Field is { } field && AuditedFields.TryGetValue(field, out var what))
                events.Add(new TimelineEvent(at, TimelineStep.Changed, what,
                    $"{e.OldValue ?? "(blank)"} → {e.NewValue ?? "(blank)"} · by {e.UserName}"));
        }
    }

    private static void AddLifecycle(List<TimelineEvent> events, Units unit, IReadOnlyList<Units> siteUnits)
    {
        if (unit.IsRetired && unit.RetiredDate is { } retired)
        {
            var successor = unit.ReplacedByUnitID is { } by ? siteUnits.FirstOrDefault(u => u.id == by) : null;
            events.Add(new TimelineEvent(retired, TimelineStep.Retired, "Retired",
                Join(unit.RetiredReason, successor is null ? null : "replaced by " + Units.LabelWithSerial(successor)),
                successor is null ? TimelineTarget.None : TimelineTarget.Unit, successor?.id ?? 0));
        }

        foreach (var old in siteUnits.Where(u => u.id != unit.id && u.ReplacedByUnitID == unit.id && u.RetiredDate is not null))
            events.Add(new TimelineEvent(old.RetiredDate!.Value, TimelineStep.Replaced, "Replaced " + Units.LabelWithSerial(old),
                old.RetiredReason, TimelineTarget.Unit, old.id ?? 0));
    }

    private static string? Join(params string?[] parts)
    {
        var text = string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return text.Length == 0 ? null : text;
    }
}
