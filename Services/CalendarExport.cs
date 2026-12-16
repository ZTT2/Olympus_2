using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts.Calendar;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>How far ahead a calendar export reaches, from today.</summary>
public enum CalendarExportRange
{
    Next30Days,
    Next90Days,
    AllFuture
}

/// <summary>What a calendar export holds: the range, only the signed-in account's tasks or every task it sees, and the due dates.</summary>
public sealed record CalendarExportOptions(CalendarExportRange Range, bool OnlyMyTasks, bool IncludeDueUnits)
{
    /// <summary>The sites of the chosen site group; null for every task, also one of no site.</summary>
    public IReadOnlySet<int>? SiteIds { get; init; }
}

/// <summary>
/// Export to Calendar: the schedule's calendar tasks (and, optionally, the units' due dates as all-day "Test due" entries) as an
/// iCalendar file. A task's UID is its id, a due date's the unit's id, so importing a newer file moves the entries already imported.
/// </summary>
public static class CalendarExport
{
    /// <summary>"All future" reaches this many years ahead (the schedule has no end).</summary>
    public const int AllFutureYears = 10;

    public static string TaskUid(int taskId) => $"task-{taskId.ToString(CultureInfo.InvariantCulture)}@olympus";

    public static string DueUid(int unitId) => $"due-unit-{unitId.ToString(CultureInfo.InvariantCulture)}@olympus";

    /// <summary>The last day the export covers.</summary>
    public static DateTime LastDay(CalendarExportRange range, DateTime today) => range switch
    {
        CalendarExportRange.Next30Days => today.Date.AddDays(30),
        CalendarExportRange.Next90Days => today.Date.AddDays(90),
        _ => today.Date.AddYears(AllFutureYears)
    };

    /// <summary>All-day as the schedule shows it: starts and ends at midnight (one day or several).</summary>
    public static bool IsAllDay(CalendarTask task) =>
        task.StartAt.TimeOfDay == TimeSpan.Zero && task.EndAt.TimeOfDay == TimeSpan.Zero && task.EndAt > task.StartAt;

    /// <summary>"Providence Imaging Center, 1 Main St, Anchorage, Alaska 99501"; null without a site.</summary>
    public static string? Location(Sites? site)
    {
        if (site is null) return null;
        var place = string.Join(" ", new[] { site.State, site.ZIP }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var parts = new[] { site.Name, site.AddressLine1, site.AddressLine2, site.City, place }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim());
        var text = string.Join(", ", parts);
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// The entries of the file: the tasks (only those assigned to <paramref name="userId"/> when the options say so), then the
    /// due dates in the range of units that have no open task (their task is already in the file).
    /// </summary>
    public static List<IcsEvent> Events(IEnumerable<CalendarTask> tasks, IEnumerable<DueItem> due, IReadOnlyCollection<Sites> sites,
        IReadOnlyCollection<Units> units, ISet<int> unitsWithOpenTask, CalendarExportOptions options, DateTime today, int? userId)
    {
        var siteById = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        var unitById = units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
        Sites? SiteOf(int? siteId, int? unitId) =>
            siteId is { } s && siteById.TryGetValue(s, out var site) ? site
            : unitId is { } u && unitById.TryGetValue(u, out var unit) && unit.SiteID is { } us ? siteById.GetValueOrDefault(us)
            : null;

        bool InGroup(int? siteId, int? unitId) => options.SiteIds is null
            || (siteId ?? (unitId is { } u ? unitById.GetValueOrDefault(u)?.SiteID : null)) is { } at && options.SiteIds.Contains(at);

        var chosen = tasks.Where(t => (!options.OnlyMyTasks || t.AssignedUserId == userId) && InGroup(t.SiteId, t.UnitId)).ToList();
        var events = chosen.Select(t => new IcsEvent(TaskUid(t.Id), t.StartAt, t.EndAt, IsAllDay(t), t.Name,
            Location(SiteOf(t.SiteId, t.UnitId)), TaskDescription(t))).ToList();
        if (!options.IncludeDueUnits) return events;

        var last = LastDay(options.Range, today);
        var taskNames = chosen.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in due)
        {
            if (item.NextDue is not { } day || day.Date < today.Date || day.Date > last || item.Unit.id is not { } unitId) continue;
            if (!InGroup(item.Unit.SiteID, unitId) || unitsWithOpenTask.Contains(unitId) || taskNames.Contains(item.TaskName)) continue;
            events.Add(new IcsEvent(DueUid(unitId), day.Date, day.Date.AddDays(1), true, item.TaskName,
                Location(SiteOf(item.Unit.SiteID, unitId)), DueDescription(item)));
        }

        return events;
    }

    /// <summary>Reads what the viewer sees on the schedule and the units' due dates, and writes the file.</summary>
    public static string Build(User viewer, CalendarExportOptions options, DateTime nowUtc)
    {
        var today = nowUtc.ToLocalTime().Date;
        var tasks = CalendarTaskRepository.GetTasksInRange(today, LastDay(options.Range, today), viewer);
        var sites = EquipmentManager.GetSites();
        var units = EquipmentManager.GetUnits();
        var due = options.IncludeDueUnits ? TestSchedule.GetSchedule(units, sites, today) : new List<DueItem>();
        var open = options.IncludeDueUnits ? CalendarTaskRepository.OpenTaskUnitIds() : new HashSet<int>();
        return IcsWriter.Build(Events(tasks, due, sites, units, open, options, today, viewer.UserId), nowUtc);
    }

    /// <summary>"Olympus calendar 2026-12-08.ics".</summary>
    public static string FileName(DateTime today) => $"Olympus calendar {today:yyyy-MM-dd}.ics";

    private static string TaskDescription(CalendarTask task)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(task.Description)) lines.Add(task.Description.Trim());
        if (!string.IsNullOrWhiteSpace(task.AssignedUserName)) lines.Add("Assigned to: " + task.AssignedUserName);
        if (task.HasLink) lines.Add("Linked to: " + task.LinkText);
        if (task.HasBoardColumn) lines.Add("Board: " + task.BoardColumnText);
        return string.Join("\n", lines);
    }

    private static string DueDescription(DueItem item)
    {
        var last = item.LastTested is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "never";
        return $"{item.Unit.Modality} · {item.UnitLabel}" + (string.IsNullOrWhiteSpace(item.Unit.SerialNumber) ? "" : $" (S/N {item.Unit.SerialNumber})")
               + $"\nLast tested: {last}\nTest interval: {item.IntervalText}";
    }
}
