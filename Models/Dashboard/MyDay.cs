using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;

namespace Olympus_2.Models.Dashboard;

/// <summary>One line of My day (DSH.15): a task or visit of today in time order, or an overdue task of yours.</summary>
public sealed record MyDayItem(string When, string Title, string Detail, string Tone, int? TaskId, int? SiteId, DateTime SortAt)
{
    public string AccessibleName => $"{When}: {Title}" + (Detail.Length > 0 ? $", {Detail}" : "") + ".";
}

/// <summary>My day (DSH.15): today's tasks and visits in time order, the route between today's sites and what is overdue and yours.</summary>
public sealed record MyDayPlan(IReadOnlyList<MyDayItem> Today, IReadOnlyList<MyDayItem> Overdue, RoutePlan? Route, int OverdueUnits)
{
    public bool HasRoute => Route is { Order.Count: > 1 };
    public string RouteText => Route?.Text ?? string.Empty;

    /// <summary>"3 tasks today · 2 overdue tasks · 4 overdue units".</summary>
    public string Summary => string.Join(" · ", new[]
    {
        Today.Count == 0 ? "Nothing planned today" : $"{Today.Count.Plural("task")} today",
        Overdue.Count > 0 ? $"{Overdue.Count.Plural("overdue task")}" : null,
        OverdueUnits > 0 ? $"{OverdueUnits.Plural("overdue unit")} of yours" : null
    }.Where(s => s is not null));
}

/// <summary>Builds My day from the account's tasks (DSH.15): pure; the route is <see cref="RouteOrder"/>'s over today's visit sites.</summary>
public static class MyDay
{
    /// <summary>Overdue tasks of the last this many days are listed.</summary>
    public const int OverdueDays = 60;

    public static MyDayPlan Build(IEnumerable<CalendarTask> todays, IEnumerable<CalendarTask> overdue, IEnumerable<Sites> sites, int overdueUnits,
        DateTime now)
    {
        var today = now.Date;
        var list = todays.Where(t => !t.IsCompleted && t.StartAt.Date <= today && (t.EndAt > today || t.StartAt.Date == today))
            .OrderBy(t => t.StartAt.Date < today || t.StartAt.TimeOfDay == TimeSpan.Zero ? today : t.StartAt).ThenBy(t => t.Id).ToList();
        var items = list.Select(t => Item(t, today, overdue: false)).ToList();
        var late = overdue.Where(t => t.IsScheduled && !t.IsCompleted && t.EndAt < now && list.All(x => x.Id != t.Id))
            .OrderBy(t => t.EndAt).Select(t => Item(t, today, overdue: true)).ToList();

        var located = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        var stops = list.Where(t => t.Kind == TaskKind.Visit && t.WorkSiteId is { } id && located.ContainsKey(id))
            .Select(t => located[t.WorkSiteId!.Value]).Select(s => new RouteStop(s.SiteID!.Value, s.Name ?? string.Empty, s.Latitude, s.Longitude))
            .ToList();
        var route = stops.Count == 0 ? null : RouteOrder.Plan(stops, keepFirst: true);
        return new MyDayPlan(items, late, route, overdueUnits);
    }

    private static MyDayItem Item(CalendarTask task, DateTime today, bool overdue)
    {
        var when = overdue ? "Due " + task.EndAt.ToString("d MMM", CultureInfo.CurrentCulture)
            : task.StartAt.Date < today || task.StartAt.TimeOfDay == TimeSpan.Zero ? "All day"
            : task.StartAt.ToString("t", CultureInfo.CurrentCulture);
        var detail = string.Join(" · ", new[] { task.CoverMark, task.KindText, task.LinkText.NullIfBlank(), task.VisitProgressText }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var tone = overdue ? "Bad" : task.Kind == TaskKind.Visit ? "Info" : "Neutral";
        return new MyDayItem(when, task.Name, detail, tone, task.Id, task.WorkSiteId, overdue ? task.EndAt : task.StartAt);
    }
}
