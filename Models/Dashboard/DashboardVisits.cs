using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Dashboard;

/// <summary>A planned visit with its readiness check (DSH.02).</summary>
public sealed record VisitReadinessCheck(UpcomingVisit Visit, IReadOnlyList<ReadinessLine> Lines)
{
    public string Tone => VisitReadiness.Worst(Lines);
    public int Problems => Lines.Count(l => l.IsProblem);

    public string Word => VisitReadiness.WordOf(Tone);
}

/// <summary>
/// The Next visit card (DSH.01): the visit, the site's contact, the travel time of the last visit there (visit travel), the kit and its
/// readiness check.
/// </summary>
public sealed record NextVisitInfo(UpcomingVisit Visit, string? Contact, int? TravelMinutes, string KitSummary, string KitTone,
    IReadOnlyList<ReadinessLine> Readiness)
{
    /// <summary>"42 min drive (last visit)"; empty when no visit there recorded a travel time.</summary>
    public string TravelText => TravelMinutes is { } m ? $"{VisitTravel.DurationText(m)} travel (last visit)" : string.Empty;
}

/// <summary>Everything the visit cards read in one go: the planned visits with their checks, and the next visit.</summary>
public sealed record VisitPlanning(IReadOnlyList<VisitReadinessCheck> Upcoming, NextVisitInfo? Next)
{
    public static VisitPlanning None { get; } = new(Array.Empty<VisitReadinessCheck>(), null);
}

/// <summary>
/// Reads the signed-in account's planned visits for the Dashboard (DSH.01, DSH.02): its Visit tasks from now to
/// <see cref="VisitReadiness.DaysAhead"/> days ahead, each with its units (the units chosen on the visit, else the site's units due by
/// the visit day), the kit, the suites, the floor maps and the previous reports. Reads only; any thread.
/// </summary>
public static class DashboardVisits
{
    /// <summary>The account's open Visit tasks that end after <paramref name="now"/> and start within the days ahead, soonest first.</summary>
    public static IReadOnlyList<UpcomingVisit> Planned(User viewer, IReadOnlyList<Units> units, IReadOnlyList<Sites> sites,
        IReadOnlyList<DueItem> schedule, DateTime now, int daysAhead = VisitReadiness.DaysAhead)
    {
        if (viewer.UserId is not { } me) return Array.Empty<UpcomingVisit>();
        var tasks = CalendarTaskRepository.GetTasksInRange(now.Date, now.Date.AddDays(daysAhead), viewer)
            .Where(t => t is { Kind: TaskKind.Visit, IsCompleted: false } && t.AssignedUserId == me && t.WorkSiteId is not null && t.EndAt > now)
            .Concat(CalendarTaskRepository.CoveredTasks(WorkCoverStore.For(viewer, now), now)   // Q16: a covered colleague's visits, marked
                .Where(t => t is { Kind: TaskKind.Visit, IsScheduled: true } && t.WorkSiteId is not null && t.EndAt > now && t.StartAt < now.Date.AddDays(daysAhead + 1)))
            .OrderBy(t => t.StartAt).ThenBy(t => t.Id).ToList();
        CalendarTaskRepository.FillVisitUnits(tasks);
        return tasks.Select(t => Visit(t, units, sites, schedule)).ToList();
    }

    /// <summary>A Visit task as a planned visit: its chosen units, else the site's units overdue or due within 30 days of the visit.</summary>
    public static UpcomingVisit Visit(CalendarTask task, IReadOnlyList<Units> units, IReadOnlyList<Sites> sites, IReadOnlyList<DueItem> schedule)
    {
        var siteId = task.WorkSiteId ?? 0;
        var siteName = task.SiteName ?? sites.FirstOrDefault(s => s.SiteID == siteId)?.Name ?? string.Empty;
        var byId = units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        IEnumerable<Units> chosen = task.VisitUnitIds is { Count: > 0 } ids
            ? ids.Where(byId.ContainsKey).Select(i => byId[i])
            : schedule.Where(d => d.Unit.SiteID == siteId && d.Unit.IsInService && d.State is not (DueState.Retired or DueState.NotScheduled)
                                  && (d.IsOverdue || d.NextDue is { } due && due.Date <= task.StartAt.Date.AddDays(TestSchedule.DueSoonDays)))
                .OrderBy(d => d.NextDue ?? DateTime.MinValue).Select(d => d.Unit);
        var list = chosen.Where(u => u.id is not null)
            .Select(u => new VisitUnit(u.id!.Value, Units.MakeModelLabel(u), Modalities.Normalize(u.Modality) ?? u.Modality, u.Room)).ToList();
        return new UpcomingVisit(task.Id, task.Name, siteId, siteName, task.StartAt, task.EndAt, list) { CoverMark = task.CoverMark, AssignedUserId = task.AssignedUserId };
    }

    /// <summary>Reads the planned visits, a readiness check for each and the next visit's card (any thread); with <paramref name="group"/> only the visits to these sites.</summary>
    public static VisitPlanning Read(User viewer, IReadOnlyList<Units> units, IReadOnlyList<Sites> sites, IReadOnlyList<DueItem> schedule, DateTime now,
        IReadOnlySet<int>? group = null)
    {
        var visits = Planned(viewer, units, sites, schedule, now).Where(v => group is null || group.Contains(v.SiteId)).ToList();
        if (visits.Count == 0) return VisitPlanning.None;
        var kits = InstrumentKits.GetAll();
        var instruments = InstrumentManager.GetInstruments(includeRetired: true);
        var bookings = InstrumentBookings.GetActive(now.Date);
        var byId = units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        var unsigned = LastReportUnsigned(visits.SelectMany(v => v.Units).Select(u => u.UnitId).Distinct().ToList());
        var floorMaps = new Dictionary<int, SiteFloorMaps>();
        var checks = new List<VisitReadinessCheck>();
        foreach (var visit in visits)
        {
            var kit = VisitPackingList.Build(kits, instruments, bookings, visit.UnitModalities, visit.StartAt, viewer.UserId);
            var noSuite = new Dictionary<int, string>();
            var notSetUp = false;
            foreach (var unit in visit.Units)
            {
                if (!byId.TryGetValue(unit.UnitId, out var u)) continue;
                var result = ReleaseManager.ResolveFor(viewer.UserId, u);
                if (result.NotSetUp) notSetUp = true;
                else if (!result.IsTestable) noSuite[unit.UnitId] = result.DisabledReason ?? "No test suite";
            }
            if (!floorMaps.TryGetValue(visit.SiteId, out var maps)) floorMaps[visit.SiteId] = maps = FloorMapManager.ForSite(visit.SiteId);
            var input = new VisitReadinessInput(visit, kit, noSuite, notSetUp, maps.Maps.Count > 0,
                maps.Markers.Select(m => m.UnitId).ToHashSet(), unsigned);
            checks.Add(new VisitReadinessCheck(visit, VisitReadiness.Check(input)));
        }

        var next = checks[0];
        var kitLines = VisitPackingList.Build(kits, instruments, bookings, next.Visit.UnitModalities, next.Visit.StartAt, viewer.UserId);
        var info = new NextVisitInfo(next.Visit, ContactOf(next.Visit.SiteId), LastTravelMinutes(next.Visit.SiteId), VisitPackingList.Summary(kitLines),
            kitLines.Any(l => l.IsProblem) ? "Bad" : kitLines.Count == 0 ? "Warn" : "Ok", next.Lines);
        return new VisitPlanning(checks, info);
    }

    /// <summary>The site's primary contact (else its first): "R. Diaz · 555 0101".</summary>
    public static string? ContactOf(int siteId)
    {
        var contact = SiteContacts.ForSite(siteId).OrderByDescending(c => c.IsPrimary).FirstOrDefault();
        return contact is null ? null : string.Join(" · ", new[] { contact.Name, contact.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)));
    }

    /// <summary>The travel time recorded for the latest visit to the site that has one (visit travel), or null.</summary>
    public static int? LastTravelMinutes(int siteId) =>
        Db.Query("SELECT TravelMinutes FROM VisitTravel WHERE SiteID = $s AND TravelMinutes IS NOT NULL ORDER BY VisitDate DESC, ID DESC LIMIT 1",
            r => r.Int(0), ("$s", siteId)).FirstOrDefault();

    /// <summary>The units (of <paramref name="unitIds"/>) whose latest completed test is not signed.</summary>
    public static IReadOnlySet<int> LastReportUnsigned(IReadOnlyCollection<int> unitIds)
    {
        if (unitIds.Count == 0) return new HashSet<int>();
        var ids = string.Join(",", unitIds.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"SELECT UnitID, SignedDate FROM TestSessions WHERE Status = $c AND UnitID IN ({ids}) ORDER BY TestDate DESC, ID DESC",
                r => (Unit: r.Int(0) ?? 0, Signed: r.Str(1)), ("$c", TestSession.Complete))
            .GroupBy(r => r.Unit).Where(g => g.First().Signed is null).Select(g => g.Key).ToHashSet();
    }
}
