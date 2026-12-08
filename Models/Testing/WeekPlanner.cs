using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// One site of a week plan: its units due (overdue, never tested or due within the window), how many are overdue, the
/// earliest due date and the estimated time on site in minutes (<see cref="WeekPlanner.MinutesFor"/> summed).
/// </summary>
public sealed record WeekPlanSite(int SiteId, string SiteName, IReadOnlyList<DueItem> Units, int OverdueCount, DateTime? EarliestDue, int Minutes)
{
    /// <summary>"3 units · 2 overdue · 2.5 h".</summary>
    public string Summary => string.Join(" · ", new[]
    {
        Units.Count.Plural("unit"),
        OverdueCount > 0 ? $"{OverdueCount} overdue" : null,
        WeekPlanner.HoursText(Minutes)
    }.Where(s => s is not null));
}

/// <summary>A site of the plan and the day suggested for it; null = Next week (it did not fit).</summary>
public sealed record WeekPlanEntry(WeekPlanSite Site, DateTime? Day);

/// <summary>
/// The Plan Week dialog's planner (pure): groups the units due by site, ranks the sites by urgency (overdue units,
/// then the earliest due date), estimates the time per site from its units' modalities and spreads the sites over the
/// week's working days (Monday to Friday) up to a daily limit, one site a day while days are free. A site that fits on
/// no day goes to Next week.
/// </summary>
public static class WeekPlanner
{
    /// <summary>Units due within this many days (and every overdue or never-tested unit) are planned.</summary>
    public const int DefaultWindowDays = 45;

    /// <summary>The time on site a day holds at most, in minutes (7 h).</summary>
    public const int DefaultDailyLimitMinutes = 7 * 60;

    /// <summary>Minutes for a unit whose modality is not in <see cref="MinutesByModalityGroup"/> (dental, bone densitometry, unknown).</summary>
    public const int OtherMinutes = 60;

    /// <summary>
    /// The estimated time to test one unit, by major modality (<see cref="ModalityGroup"/>): CT 90, MRI 120, X-ray (DX) 45,
    /// mammography 60, fluoroscopy (RF) 60, ultrasound 30, nuclear medicine 90; any other modality <see cref="OtherMinutes"/>.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> MinutesByModalityGroup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        [ModalityGroup.CT] = 90,
        [ModalityGroup.MRI] = 120,
        [ModalityGroup.XRay] = 45,
        [ModalityGroup.Mammography] = 60,
        [ModalityGroup.Fluoroscopy] = 60,
        [ModalityGroup.Ultrasound] = 30,
        [ModalityGroup.NuclearMedicine] = 90,
    };

    /// <summary>The prefix of the calendar task a planned site gets: "Site visit: North Clinic".</summary>
    public const string SiteTaskPrefix = "Site visit: ";

    public static int MinutesFor(string? modality) =>
        ModalityGroup.ForModality(modality) is { } group && MinutesByModalityGroup.TryGetValue(group.Name, out var minutes)
            ? minutes
            : OtherMinutes;

    /// <summary>"1.5 h", "7 h".</summary>
    public static string HoursText(int minutes) =>
        (minutes / 60.0).ToString("0.#", CultureInfo.CurrentCulture) + " h";

    /// <summary>The Monday of <paramref name="day"/>'s week (a Sunday belongs to the week before it).</summary>
    public static DateTime MondayOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Monday to Friday of the week that starts on <paramref name="monday"/>, without the days before <paramref name="today"/>.</summary>
    public static IReadOnlyList<DateTime> WorkingDays(DateTime monday, DateTime today) =>
        Enumerable.Range(0, 5).Select(i => monday.Date.AddDays(i)).Where(d => d >= today.Date).ToList();

    /// <summary>
    /// The units to plan: overdue or never tested, or due within <paramref name="windowDays"/> of <paramref name="today"/>; only
    /// units of a site, and not those <paramref name="isScheduled"/> says are on the calendar already.
    /// </summary>
    public static List<DueItem> Candidates(IEnumerable<DueItem> schedule, DateTime today, int windowDays, Func<DueItem, bool>? isScheduled = null) =>
        schedule
            .Where(i => i.Unit.SiteID is not null)
            .Where(i => i.IsOverdue || i.State == DueState.DueSoon || i.State == DueState.UpToDate && i.NextDue is { } due && due.Date <= today.Date.AddDays(windowDays))
            .Where(i => isScheduled is null || !isScheduled(i))
            .ToList();

    /// <summary>The candidates grouped by site, most urgent first: most overdue units, then the earliest due date, then by name.</summary>
    public static List<WeekPlanSite> Rank(IEnumerable<DueItem> candidates) =>
        candidates
            .GroupBy(i => i.Unit.SiteID!.Value)
            .Select(g =>
            {
                var units = g.OrderBy(i => i.IsOverdue ? 0 : 1).ThenBy(i => i.NextDue ?? DateTime.MinValue).ToList();
                return new WeekPlanSite(g.Key, units[0].SiteName ?? "Site " + g.Key, units, units.Count(i => i.IsOverdue),
                    EarliestDue(units), units.Sum(i => MinutesFor(i.Unit.Modality)));
            })
            .OrderByDescending(s => s.OverdueCount)
            .ThenBy(s => s.EarliestDue ?? DateTime.MinValue)
            .ThenBy(s => s.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    // A never-tested unit (no due date) is due now: the earliest of all.
    private static DateTime? EarliestDue(IReadOnlyList<DueItem> units) =>
        units.Any(u => u.NextDue is null) ? null : units.Min(u => u.NextDue);

    /// <summary>
    /// Gives each ranked site a day: the first free day while there is one, then the first day with room left; a site
    /// that fits on no day (or alone is over <paramref name="dailyLimitMinutes"/>) gets null (Next week).
    /// </summary>
    public static List<WeekPlanEntry> Pack(IEnumerable<WeekPlanSite> ranked, IReadOnlyList<DateTime> days, int dailyLimitMinutes)
    {
        var load = days.ToDictionary(d => d, _ => 0);
        var result = new List<WeekPlanEntry>();
        foreach (var site in ranked)
        {
            DateTime? day = null;
            if (site.Minutes <= dailyLimitMinutes)
            {
                var free = days.Where(d => load[d] == 0).ToList();
                var fits = (free.Count > 0 ? free : days.Where(d => load[d] + site.Minutes <= dailyLimitMinutes)).ToList();
                if (fits.Count > 0) day = fits[0];
            }

            if (day is { } d0) load[d0] += site.Minutes;
            result.Add(new WeekPlanEntry(site, day));
        }

        return result;
    }

    /// <summary>The whole suggestion: candidates, ranking and packing over the week that starts on <paramref name="monday"/>.</summary>
    public static List<WeekPlanEntry> Plan(IEnumerable<DueItem> schedule, DateTime monday, DateTime today, int windowDays = DefaultWindowDays,
        int dailyLimitMinutes = DefaultDailyLimitMinutes, Func<DueItem, bool>? isScheduled = null) =>
        Pack(Rank(Candidates(schedule, today, windowDays, isScheduled)), WorkingDays(monday, today), dailyLimitMinutes);

    /// <summary>
    /// The calendar tasks for the chosen visits (entries with a day): an all-day "Site visit: &lt;site&gt;" task linked to the
    /// site, and for each of its units an all-day task with the unit's "Test due" name linked to the unit, as Schedule makes
    /// (so the unit's work state is Scheduled). All assigned to <paramref name="assignee"/>.
    /// </summary>
    public static List<CalendarTask> Tasks(IEnumerable<WeekPlanEntry> chosen, User assignee)
    {
        var tasks = new List<CalendarTask>();
        foreach (var (site, day) in chosen)
        {
            if (day is not { } date) continue;
            tasks.Add(AllDay(SiteTaskPrefix + site.SiteName, $"{site.Summary}: " + string.Join(", ", site.Units.Select(u => u.UnitLabel)),
                date, assignee, siteId: site.SiteId));
            tasks.AddRange(site.Units.Select(u => AllDay(u.TaskName, $"{u.Detail} · {u.StateText}", date, assignee,
                siteId: site.SiteId, unitId: u.Unit.id)));
        }

        return tasks;
    }

    private static CalendarTask AllDay(string name, string description, DateTime day, User assignee, int siteId, int? unitId = null) => new()
    {
        Name = name,
        Description = description,
        StartAt = day.Date,
        EndAt = day.Date.AddDays(1),
        AssignedUserId = assignee.UserId ?? 0,
        AssignedUserName = assignee.DisplayName,
        SiteId = siteId,
        UnitId = unitId,
    };

    /// <summary>True when <paramref name="owner"/> (a unit's or site's Primary physicist text) names <paramref name="user"/>: their full name or username, ignoring case and spaces around.</summary>
    public static bool IsPrimaryPhysicist(string? owner, User user)
    {
        var name = owner?.Trim();
        if (string.IsNullOrEmpty(name)) return false;
        return string.Equals(name, user.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase)
               || !string.IsNullOrWhiteSpace(user.Username) && string.Equals(name, user.Username.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
