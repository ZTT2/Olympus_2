using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Qc;

/// <summary>
/// The working days of a daily QC check (decision N5, WP-16), stored in <c>QcChecks.WorkingDays</c> as a seven-day bit mask:
/// Monday 1, Tuesday 2, Wednesday 4, Thursday 8, Friday 16, Saturday 32, Sunday 64 (Monday to Friday is 31, every day 127).
/// A day that is not a working day is never due and never missed. Weekly checks ignore the mask and store every day.
/// </summary>
public static class QcWorkingDays
{
    /// <summary>The default for a daily check: Monday to Friday.</summary>
    public const int MondayToFriday = 31;

    /// <summary>All seven days (weekly checks, and daily checks that run every day).</summary>
    public const int EveryDay = 127;

    /// <summary>The days of the week in mask order, Monday first.</summary>
    public static IReadOnlyList<DayOfWeek> Week { get; } = new[]
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    };

    /// <summary>The day's bit: Monday 1 … Sunday 64.</summary>
    public static int Bit(DayOfWeek day) => 1 << (((int)day + 6) % 7);

    /// <summary>True when the mask includes the day.</summary>
    public static bool Includes(int mask, DayOfWeek day) => (mask & Bit(day)) != 0;

    /// <summary>The mask of the given days.</summary>
    public static int Of(IEnumerable<DayOfWeek> days) => days.Aggregate(0, (mask, day) => mask | Bit(day));

    /// <summary>The short name shown on the editor's toggles and in the audit trail: "Mon" … "Sun".</summary>
    public static string ShortName(DayOfWeek day) => day.ToString()[..3];

    /// <summary>The mask as text: "Monday to Friday", "Every day", "None", or the short names ("Mon, Wed, Sat").</summary>
    public static string Text(int mask) => (mask & EveryDay) switch
    {
        MondayToFriday => "Monday to Friday",
        EveryDay => "Every day",
        0 => "None",
        var m => string.Join(", ", Week.Where(d => Includes(m, d)).Select(ShortName))
    };

    /// <summary>The last working day before <paramref name="day"/> (at most a week back), or null when the mask has none.</summary>
    public static DateTime? PreviousWorkingDay(int mask, DateTime day)
    {
        for (var back = 1; back <= 7; back++)
        {
            var d = day.Date.AddDays(-back);
            if (Includes(mask, d.DayOfWeek)) return d;
        }

        return null;
    }
}
