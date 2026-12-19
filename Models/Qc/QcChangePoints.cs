using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Qc;

/// <summary>Something that happened to a unit near a step change (B4.08): when, what, and how far from the step ("3 days before").</summary>
public sealed record QcStepEvent(DateTime When, string What, string? Detail = null);

/// <summary>A step change found on a QC check (B4.08): the change point, its sentence and the unit's events around it.</summary>
public sealed record QcStepChange(ChangePoint Point, string Title, string Text, IReadOnlyList<QcStepEvent>? Nearby)
{
    public bool Up => Point.Shift > 0;

    /// <summary>"Near it: Service call closed · Siemens (2 days before); Software version changed (same day)", or that nothing was recorded.</summary>
    public string NearbyText => Nearby is null ? "Looking for what happened on the unit around it…"
        : Nearby.Count == 0
        ? $"Nothing recorded on the unit within {QcChangePoints.WindowDays} days of it."
        : "Near it: " + string.Join("; ", Nearby.Take(6).Select(e => $"{e.What} ({QcChangePoints.Distance(e.When, Point)})"))
          + (Nearby.Count > 6 ? $"; and {Nearby.Count - 6} more." : ".");

    /// <summary>The same with the unit's events filled in.</summary>
    public QcStepChange WithEvents(IEnumerable<QcStepEvent> unitEvents) => this with { Nearby = QcChangePoints.Near(Point, unitEvents) };
}

/// <summary>
/// The change-point detective on QC trends (B4.08): the newest step change of a check's values (<see cref="ChangePoints"/>, two-segment
/// mean shift with a minimum run and effect size), its size and date in words ("+6.1 HU from 2026-03-03"), and the unit's events within
/// <see cref="WindowDays"/> days around it: service calls (a call that names a calibration reads as one), part and software changes
/// (Q13, through the unit's audited fields), follow-ups, tests, down marks and the check's own limit changes.
/// </summary>
public static class QcChangePoints
{
    /// <summary>Days before the last old value and after the first new value in which events are listed.</summary>
    public const int WindowDays = 14;

    /// <summary>The newest step change of the check, with no events yet; null when there is none.</summary>
    public static QcStepChange? Detect(QcCheck check, IEnumerable<QcRecord> records, ChangePointOptions? options = null)
    {
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id)
            .Select(r => (r.Performed, r.Value!.Value)).ToList();
        if (ChangePoints.Latest(values, options) is not { } point) return null;
        return new QcStepChange(point, point.Shift > 0 ? "Step up" : "Step down", StepText(check, point), null);
    }

    /// <summary>"+6.1 HU from 2026-03-03: mean 0.4 → 6.5 HU (12 values before, 8 after)."</summary>
    public static string StepText(QcCheck check, ChangePoint point)
    {
        var units = check.Units is { Length: > 0 } u ? " " + u : string.Empty;
        var sign = point.Shift > 0 ? "+" : "−";
        return $"{sign}{QcDrift.Num(Math.Abs(point.Shift))}{units} from {point.At.ToIsoDay()}: mean {QcDrift.Num(point.MeanBefore)} → "
               + $"{QcDrift.Num(point.MeanAfter)}{units} ({point.CountBefore.Plural("value")} before, {point.CountAfter} after).";
    }

    /// <summary>The events from <see cref="WindowDays"/> days before the last old value to as long after the first new one, nearest first.</summary>
    public static IReadOnlyList<QcStepEvent> Near(ChangePoint point, IEnumerable<QcStepEvent> events)
    {
        var from = point.LastBefore.Date.AddDays(-WindowDays);
        var until = point.At.Date.AddDays(WindowDays);
        return events.Where(e => e.When.Date >= from && e.When.Date <= until)
            .OrderBy(e => Math.Abs((e.When.Date - point.At.Date).TotalDays)).ThenBy(e => e.When).ToList();
    }

    /// <summary>"same day", "3 days before", "1 day after" the step's first new value.</summary>
    public static string Distance(DateTime when, ChangePoint point)
    {
        var days = (int)Math.Round((when.Date - point.At.Date).TotalDays);
        return days == 0 ? "same day" : days < 0 ? $"{(-days).Plural("day")} before" : $"{days.Plural("day")} after";
    }

    /// <summary>
    /// The unit's events a step change is compared with, from its timeline (tests, follow-ups, service calls, audited part, software and detail
    /// changes), its down marks and the check's limit changes. Pure.
    /// </summary>
    public static List<QcStepEvent> UnitEvents(IEnumerable<TimelineEvent> timeline, IEnumerable<UnitDownMark> downMarks, IReadOnlyList<LimitPeriod>? limitPeriods)
    {
        var events = new List<QcStepEvent>();
        foreach (var e in timeline)
        {
            if (e.Step is TimelineStep.Added or TimelineStep.ReportSent or TimelineStep.ReportAcknowledged) continue;
            var what = e.Step is TimelineStep.ServiceOpened or TimelineStep.ServiceClosed
                       && (e.Detail ?? "").Contains("calibrat", StringComparison.OrdinalIgnoreCase)
                ? "Calibration · " + e.What
                : e.What;
            events.Add(new QcStepEvent(e.When, what, e.Detail));
        }

        events.AddRange(downMarks.Select(m => new QcStepEvent(m.MarkedDate, m.Kind switch
        {
            SiteReportWrites.Down => "Reported down",
            SiteReportWrites.Back => "Reported back in use",
            SiteReportWrites.Confirmed => "Out of service confirmed",
            SiteReportWrites.NotDown => "Checked: not down",
            _ => "Back in service"
        }, m.Note)));
        if (limitPeriods is { Count: > 1 })
            for (var i = 1; i < limitPeriods.Count; i++)
                if (limitPeriods[i].From is { } from)
                    events.Add(new QcStepEvent(from, "Check limits changed", $"{QcLimitHistory.Range(limitPeriods[i - 1])} → {QcLimitHistory.Range(limitPeriods[i])}"));
        return events;
    }

    /// <summary>Reads the unit's events for <see cref="UnitEvents"/> (on the pool).</summary>
    public static List<QcStepEvent> ReadUnitEvents(int unitId, IReadOnlyList<LimitPeriod>? limitPeriods)
    {
        if (EquipmentManager.GetUnit(unitId) is not { } unit) return new List<QcStepEvent>();
        var timeline = UnitTimeline.Build(new UnitHistory(unit, TestManager.GetSessions(unitId), TestIssues.Get(unitId, includeResolved: true),
            ServiceCalls.Get(unitId), new Dictionary<int, ReportDelivery>(), Array.Empty<Units>(),
            AuditTrail.For("Unit", unitId.ToString(CultureInfo.InvariantCulture))));
        return UnitEvents(timeline, UnitDownMarks.For(unitId), limitPeriods);
    }

    /// <summary>Every step change on a check as unit timeline events: "QC step change · Water CT number" with "+6.1 HU from 2026-03-03 …". Pure.</summary>
    public static IEnumerable<TimelineEvent> TimelineSteps(QcCheck check, IEnumerable<QcRecord> records, ChangePointOptions? options = null)
    {
        var values = records.Where(r => r.Value is not null).OrderBy(r => r.Performed).ThenBy(r => r.Id)
            .Select(r => (r.Performed, r.Value!.Value)).ToList();
        foreach (var point in ChangePoints.Find(values, options))
            yield return new TimelineEvent(point.At, TimelineStep.QcStepChange, "QC step change · " + check.Name, StepText(check, point));
    }

    /// <summary>The step changes on every current QC check of a unit, as unit timeline events (B4.08). Reads the checks' history.</summary>
    public static List<TimelineEvent> TimelineSteps(int unitId) =>
        QualityControl.ChecksFor(unitId).Where(c => c.Id is not null)
            .SelectMany(c => TimelineSteps(c, QualityControl.History(c.Id!.Value))).ToList();
}
