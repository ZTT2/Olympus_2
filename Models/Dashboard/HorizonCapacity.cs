using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>
/// One week of the 12-week horizon against the team's capacity (DSH.04): the units due and their estimated hours, the testing hours
/// the physicists have that week, and how many units too many (0 when it fits).
/// </summary>
public sealed record WeekCapacity(DateTime WeekStart, int UnitsDue, double HoursDue, double CapacityHours, int OverBy)
{
    public bool IsOver => OverBy > 0;

    /// <summary>About how many units the capacity covers, at this week's average hours per unit (the mark on the column).</summary>
    public double CapacityUnits => UnitsDue == 0 ? 0 : CapacityHours / (HoursDue / UnitsDue);

    /// <summary>"Over by 6"; empty when the week fits.</summary>
    public string OverText => IsOver ? $"Over by {OverBy}" : string.Empty;

    /// <summary>"38 h due · 64 h available".</summary>
    public string Text => $"{Num(HoursDue)} h due · {Num(CapacityHours)} h available" + (IsOver ? $" · over by {OverBy.Plural("unit")}" : "");

    private static string Num(double hours) => Math.Round(hours).ToString("0", CultureInfo.CurrentCulture);
}

/// <summary>
/// Capacity on the 12-week horizon (DSH.04): each physicist's testing hours on each working day (Monday to Friday), less the days they
/// are away (an Away task, the hours and load block #13), against the hours of the units due that week (<see cref="DueForecast.StandardHours"/>
/// per modality). Shows the weeks where units due exceed what the team can test. Pure.
/// </summary>
public static class HorizonCapacity
{
    public const double DefaultHoursPerDay = 6;

    /// <summary>The testing hours a day the horizon card offers.</summary>
    public static IReadOnlyList<double> HoursChoices { get; } = new double[] { 2, 3, 4, 5, 6, 7, 8 };

    /// <param name="weeks">The horizon's weeks (their units due by modality).</param>
    /// <param name="physicists">The ids of the physicists whose time counts.</param>
    /// <param name="away">Load items; only the Away ones of the physicists are read.</param>
    /// <param name="holidays">Public holidays (Q14): days without testing hours.</param>
    public static IReadOnlyList<WeekCapacity> Build(IReadOnlyList<DueWeek> weeks, IReadOnlyCollection<int> physicists, IEnumerable<LoadItem> away,
        double hoursPerDay, IReadOnlySet<DateTime>? holidays = null)
    {
        var awayItems = away.Where(a => a.IsAway && physicists.Contains(a.PersonId)).ToList();
        return weeks.Select(week =>
        {
            var hoursDue = week.ByModality.Sum(v => v.Count * DueForecast.StandardHours(v.Name));
            var capacity = 0.0;
            for (var d = 0; d < 7; d++)
            {
                var day = week.WeekStart.Date.AddDays(d);
                if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || holidays?.Contains(day) == true) continue;
                capacity += physicists.Count(p => !awayItems.Any(a => a.PersonId == p && WorkLoad.Covers(a, day))) * hoursPerDay;
            }
            var over = hoursDue > capacity + 0.001 && week.Total > 0
                ? (int)Math.Ceiling((hoursDue - capacity) / (hoursDue / week.Total))
                : 0;
            return new WeekCapacity(week.WeekStart, week.Total, hoursDue, capacity, over);
        }).ToList();
    }

    /// <summary>
    /// The physicists whose time counts: the accounts that are a Primary physicist of a unit (by name), else every account a task can
    /// be assigned to.
    /// </summary>
    public static IReadOnlyList<int> Physicists(IEnumerable<User> accounts, IEnumerable<string?> primaryPhysicists)
    {
        var list = accounts.Where(a => a.UserId is not null).ToList();
        var names = primaryPhysicists.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = list.Where(a => names.Contains(a.DisplayName.Trim())).Select(a => a.UserId!.Value).ToList();
        return named.Count > 0 ? named : list.Select(a => a.UserId!.Value).ToList();
    }

    /// <summary>The team's Away tasks over the days (every account's: only the days count here), as load items (any thread).</summary>
    public static IReadOnlyList<LoadItem> ReadAway(DateTime firstDay, DateTime lastDay) =>
        Db.Query("""
                 SELECT AssignedUserID, StartAt, EndAt FROM CalendarTasks
                 WHERE Kind = $away AND AssignedUserID IS NOT NULL AND StartAt < $end AND EndAt > $start
                 """,
            r => (Person: r.Int(0), Start: r.Date(1), End: r.Date(2)),
            ("$away", Boards.TaskKinds.Store(Boards.TaskKind.Away)), ("$start", firstDay.Date.ToString("s", CultureInfo.InvariantCulture)),
            ("$end", lastDay.Date.AddDays(1).ToString("s", CultureInfo.InvariantCulture)))
            .Where(a => a is { Person: not null, Start: not null, End: not null })
            .Select(a => new LoadItem(a.Person!.Value, string.Empty, a.Start!.Value, a.End!.Value, 0, IsAway: true)).ToList();
}
