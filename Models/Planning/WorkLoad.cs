using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Planning;

/// <summary>
/// One piece of planned work for the load block: whose it is, when it runs, its estimate in hours, and whether it marks the
/// person as away (leave, training) rather than work.
/// </summary>
public sealed record LoadItem(int PersonId, string PersonName, DateTime Start, DateTime End, double Hours, bool IsAway = false);

/// <summary>One person's planned hours on one day.</summary>
public sealed record PersonLoad(int PersonId, string Name, double Hours, bool IsAway);

/// <summary>
/// Hours and load per person and day (shared block #13; the Boards planning lane is the first user). An item's estimate counts
/// on each day it spans, shared evenly (an end at midnight does not count that day); an away item makes the person's capacity 0.
/// </summary>
public static class WorkLoad
{
    public const double DefaultCapacityHours = 8;

    /// <summary>The daily capacities a page may offer.</summary>
    public static IReadOnlyList<double> CapacityChoices { get; } = new double[] { 6, 7, 7.5, 8, 9, 10 };

    /// <summary>The hours of <paramref name="item"/> that fall on <paramref name="day"/>.</summary>
    public static double HoursOn(LoadItem item, DateTime day)
    {
        if (item.Hours <= 0 || item.IsAway) return 0;
        var (first, last) = Days(item);
        if (day.Date < first || day.Date > last) return 0;
        return item.Hours / ((last - first).Days + 1);
    }

    /// <summary>True when <paramref name="item"/> covers <paramref name="day"/>.</summary>
    public static bool Covers(LoadItem item, DateTime day)
    {
        var (first, last) = Days(item);
        return day.Date >= first && day.Date <= last;
    }

    /// <summary>Each person's load on <paramref name="day"/>, by name; people with no hours and not away are left out.</summary>
    public static List<PersonLoad> For(IEnumerable<LoadItem> items, DateTime day) =>
        items.Where(i => Covers(i, day))
            .GroupBy(i => i.PersonId)
            .Select(g => new PersonLoad(g.Key, g.First().PersonName, Math.Round(g.Sum(i => HoursOn(i, day)), 1), g.Any(i => i.IsAway)))
            .Where(p => p.Hours > 0 || p.IsAway)
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>True when the person has more hours than the capacity, or any hours on a day they are away.</summary>
    public static bool IsOverbooked(PersonLoad load, double capacity) => load.IsAway ? load.Hours > 0 : load.Hours > capacity + 0.001;

    /// <summary>The people who would be over capacity on any day of <paramref name="added"/> if it were added to <paramref name="items"/>.</summary>
    public static List<(DateTime Day, PersonLoad Load)> OverbookedBy(IReadOnlyCollection<LoadItem> items, LoadItem added, double capacity)
    {
        var result = new List<(DateTime, PersonLoad)>();
        var (first, last) = Days(added);
        for (var day = first; day <= last && result.Count < 31; day = day.AddDays(1))
        {
            var load = For(items.Append(added), day).FirstOrDefault(p => p.PersonId == added.PersonId);
            if (load is not null && IsOverbooked(load, capacity)) result.Add((day, load));
        }

        return result;
    }

    /// <summary>"6 h", "7.5 h".</summary>
    public static string HoursText(double hours) => $"{hours.ToString("0.#", CultureInfo.CurrentCulture)} h";

    private static (DateTime First, DateTime Last) Days(LoadItem item)
    {
        var first = item.Start.Date;
        var end = item.End > item.Start && item.End.TimeOfDay == TimeSpan.Zero ? item.End.AddDays(-1) : item.End;
        var last = end.Date < first ? first : end.Date;
        return (first, last);
    }
}
