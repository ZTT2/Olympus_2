using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// The days of a month calendar (the Dashboard's calendar, Boards' Month view): whole weeks from Monday to Sunday, from the
/// week of the month's first day to the week of its last, so five or six rows (four for a February that starts on a Monday).
/// </summary>
public static class MonthGrid
{
    /// <summary>The Monday of <paramref name="day"/>'s week.</summary>
    public static DateTime MondayOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The first day of <paramref name="day"/>'s month.</summary>
    public static DateTime FirstOf(DateTime day) => new(day.Year, day.Month, 1);

    /// <summary>Every day the grid of <paramref name="month"/> shows, Monday first, in whole weeks.</summary>
    public static IReadOnlyList<DateTime> Days(DateTime month)
    {
        var first = FirstOf(month);
        var start = MondayOf(first);
        var end = MondayOf(first.AddMonths(1).AddDays(-1)).AddDays(6);
        return Enumerable.Range(0, (end - start).Days + 1).Select(i => start.AddDays(i)).ToList();
    }

    /// <summary>The weekday names over the grid's columns, Monday first ("Mon" … "Sun" in the current culture).</summary>
    public static IReadOnlyList<string> WeekdayNames() =>
        Enumerable.Range(0, 7).Select(i => MondayOf(DateTime.Today).AddDays(i)
            .ToString("ddd", System.Globalization.CultureInfo.CurrentCulture)).ToList();
}
