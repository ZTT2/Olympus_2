using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One unit on a site visit: its schedule state and the interval shown on the plan.</summary>
public sealed record VisitItem(Units Unit, DueItem Due);

/// <summary>
/// The units due at one site, for one visit. Units overdue, never tested, or due within the window are queued,
/// most urgent first, so one visit covers the whole site and produces one combined report.
/// </summary>
public static class SiteVisit
{
    public static IReadOnlyList<VisitItem> Plan(int siteId, DateTime today, int windowDays = TestSchedule.DueSoonDays)
    {
        var site = EquipmentManager.GetSite(siteId);
        if (site is null) return Array.Empty<VisitItem>();
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId).ToList();
        var schedule = TestSchedule.GetSchedule(units, new[] { site }, today);
        return schedule
            .Where(d => d.State is DueState.Overdue or DueState.NeverTested || d.DaysUntilDue is { } days && days <= windowDays)
            .OrderBy(d => d.State == DueState.Overdue ? 0 : d.State == DueState.NeverTested ? 1 : 2)
            .ThenBy(d => d.NextDue ?? DateTime.MaxValue)
            .Select(d => new VisitItem(d.Unit, d))
            .ToList();
    }

    /// <summary>The plan as CSV for the visit report: one row per unit, most urgent first.</summary>
    public static string ToCsv(IEnumerable<VisitItem> items) => Services.CsvWriter.Build(
        new[] { "Unit", "Modality", "Serial number", "Room", "Status", "Next due", "Interval" },
        items.Select(i => new string?[]
        {
            i.Due.UnitLabel, i.Unit.Modality, i.Unit.SerialNumber, i.Unit.Room, i.Due.StateText, i.Due.NextDueDisplay, i.Due.IntervalText
        }));
}

/// <summary>The tests completed at a site on one day, for the combined visit report.</summary>
public static class SiteVisitReport
{
    public static List<(Units Unit, TestSession Session)> CompletedOn(int siteId, DateTime day)
    {
        var result = new List<(Units, TestSession)>();
        foreach (var unit in EquipmentManager.GetUnits().Where(u => u.SiteID == siteId).OrderBy(u => u.Modality).ThenBy(u => u.Room))
        {
            if (unit.id is not { } id) continue;
            foreach (var header in TestManager.GetSessions(id).Where(s => s.IsComplete && s.TestDate.Date == day.Date))
                if (TestManager.GetSession(header.Id!.Value) is { } full)
                    result.Add((unit, full));
        }

        return result;
    }

    /// <summary>
    /// The tests completed at a site on one day that nobody has signed yet, this build can sign and whose peer review (D306) lets
    /// them be signed (Sign all).
    /// </summary>
    public static List<(Units Unit, TestSession Session)> ToSign(int siteId, DateTime day) =>
        CompletedOn(siteId, day).Where(d => !d.Session.IsSigned && !d.Session.HasNewerRules && TestReviews.SignBlocker(d.Session) is null).ToList();
}
