using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models.Boards;

/// <summary>The three groups of the Needs planning tray (BRD-03).</summary>
public enum TrayGroup
{
    /// <summary>A unit whose test is overdue or due soon and that no open task covers.</summary>
    UnitDue,

    /// <summary>An open follow-up with no retest and no open task linked to it.</summary>
    RetestWaiting,

    /// <summary>An open task with no date yet.</summary>
    Undated
}

/// <summary>
/// One piece of work that needs a date (BRD-03): dropped on a column or a day, it becomes a Test due, Retest or (for an
/// undated task) the task itself on that day. Nothing is suggested by itself: the tray only lists what is waiting.
/// </summary>
public sealed record TrayItem(TrayGroup Group, string Key, string Title, string Detail, string? Pill, string PillTone,
    int? UnitId = null, int? SiteId = null, int? FollowUpId = null, CalendarTask? Task = null, DueItem? Due = null)
{
    /// <summary>The kind of card the item becomes.</summary>
    public TaskKind Kind => Group switch
    {
        TrayGroup.UnitDue => TaskKind.TestDue,
        TrayGroup.RetestWaiting => TaskKind.Retest,
        _ => Task?.Kind ?? TaskKind.Task
    };
}

/// <summary>Reads the Needs planning tray: units due, retests waiting and undated tasks (off the UI thread).</summary>
public static class PlanningTray
{
    /// <summary>The most items a group lists; the group's count still says how many there are.</summary>
    public const int GroupLimit = 50;

    public sealed record Contents(IReadOnlyList<TrayItem> UnitsDue, int UnitsDueCount, IReadOnlyList<TrayItem> Retests, int RetestsCount,
        IReadOnlyList<TrayItem> Undated, int UndatedCount);

    /// <summary>
    /// Units due (overdue first, then the earliest due) that no open task covers, open follow-ups with no retest session and no
    /// open task linked, and the open undated tasks <paramref name="viewer"/> may see (all for an administrator, else their own).
    /// </summary>
    public static Contents Read(User viewer, DateTime today)
    {
        var data = SitesAndUnits.Read();
        var units = data.Units.Where(u => !u.IsRetired && u.id is not null).ToList();
        var openTasks = CalendarTaskRepository.GetOpenUnitTasks();
        var taskedUnits = openTasks.Where(t => t.UnitId is not null).Select(t => t.UnitId!.Value).ToHashSet();
        var taskedFollowUps = openTasks.Where(t => t.FollowUpId is not null).Select(t => t.FollowUpId!.Value).ToHashSet();

        var due = TestSchedule.GetSchedule(units, data.Sites, today)
            .Where(d => (d.IsOverdue || d.IsDueSoon) && d.Unit.id is { } id && !taskedUnits.Contains(id))
            .OrderBy(d => d.IsOverdue ? 0 : 1).ThenBy(d => d.NextDue ?? DateTime.MinValue)
            .Select(d => new TrayItem(TrayGroup.UnitDue, $"due:{d.Unit.id}", d.UnitLabel, d.Detail, d.StateText, d.IsOverdue ? "Bad" : "Warn",
                UnitId: d.Unit.id, SiteId: d.Unit.SiteID, Due: d))
            .ToList();

        var byId = units.ToDictionary(u => u.id!.Value);
        var retests = TestIssues.Get()
            .Where(i => i.RetestSessionId is null && i.UnitId != 0 && byId.ContainsKey(i.UnitId) && !taskedFollowUps.Contains(i.Id))
            .OrderBy(i => i.OpenedDate)
            .Select(i =>
            {
                var unit = byId[i.UnitId];
                var site = data.SiteName(unit.SiteID);
                return new TrayItem(TrayGroup.RetestWaiting, $"retest:{i.Id}", Units.MakeModelLabel(unit),
                    string.Join(" · ", new[] { site, i.TestName }.Where(s => !string.IsNullOrWhiteSpace(s))), i.Severity,
                    i.Severity == TestIssues.Critical ? "Bad" : "Warn", UnitId: unit.id, SiteId: unit.SiteID, FollowUpId: i.Id);
            })
            .ToList();

        var undated = CalendarTaskRepository.GetUndatedTasks(viewer)
            .Select(t => new TrayItem(TrayGroup.Undated, $"undated:{t.Id}", t.Name,
                string.Join(" · ", new[] { t.BoardColumnText, t.LinkText }.Where(s => !string.IsNullOrWhiteSpace(s))),
                t.Kind == TaskKind.Task ? null : t.KindText, "Info", t.UnitId, t.SiteId, t.FollowUpId, t))
            .ToList();

        return new Contents(due.Take(GroupLimit).ToList(), due.Count, retests.Take(GroupLimit).ToList(), retests.Count,
            undated.Take(GroupLimit).ToList(), undated.Count);
    }
}
