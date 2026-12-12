using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Olympus_2.Models.Planning;

/// <summary>A unit to test on a multi-day visit: its label, room, the room's availability window (site access) and the hours it takes.</summary>
public sealed record PlanUnit(int UnitId, string Label, string? Modality, string? Room, string? Window, double Hours, string DueText, bool IsOverdue);

/// <summary>
/// The multi-day visit planner (SWS.16): the working days of a visit and a first split of its units over them, filled in order (overdue
/// first, as given) up to the hours per day; what does not fit goes on the last day. Pure; nothing is stored.
/// </summary>
public static class VisitDayPlan
{
    public const int MaxDays = 5;

    /// <summary><paramref name="count"/> working days from <paramref name="first"/> (Saturdays and Sundays skipped).</summary>
    public static IReadOnlyList<DateTime> Days(DateTime first, int count)
    {
        var days = new List<DateTime>();
        for (var d = first.Date; days.Count < Math.Clamp(count, 1, MaxDays); d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days.Add(d);
        return days;
    }

    /// <summary>The day (0-based) of each unit, in the order given: a day takes units until its hours are used; the last day takes the rest.</summary>
    public static IReadOnlyList<int> Assign(IReadOnlyList<PlanUnit> units, int days, double hoursPerDay)
    {
        var result = new List<int>(units.Count);
        var day = 0;
        var used = 0.0;
        foreach (var unit in units)
        {
            if (used > 0 && used + unit.Hours > hoursPerDay && day < days - 1)
            {
                day++;
                used = 0;
            }
            result.Add(day);
            used += unit.Hours;
        }
        return result;
    }

    /// <summary>"6.5 h" with the current culture's decimal mark.</summary>
    public static string HoursText(double hours) => $"{Math.Round(hours, 1).ToString("0.#", CultureInfo.CurrentCulture)} h";

    /// <summary>The plan as plain text for an email or a calendar entry: a block per day with its units, rooms and room windows.</summary>
    public static string Text(string site, IReadOnlyList<DateTime> days, IReadOnlyList<PlanUnit> units, IReadOnlyList<int> assignment)
    {
        var text = new StringBuilder($"Visit plan: {site}\r\n");
        for (var i = 0; i < days.Count; i++)
        {
            var mine = units.Where((_, n) => assignment[n] == i).ToList();
            text.Append("\r\n").Append(days[i].ToString("dddd yyyy-MM-dd", CultureInfo.CurrentCulture))
                .Append(" · ").Append(HoursText(mine.Sum(u => u.Hours))).Append("\r\n");
            if (mine.Count == 0) text.Append("  No units\r\n");
            foreach (var u in mine)
                text.Append("  ").Append(u.Label).Append(u.Room is { Length: > 0 } room ? $" · {room}" : "")
                    .Append(u.Window is { Length: > 0 } window ? $" ({window})" : "").Append(" · ").Append(u.DueText).Append("\r\n");
        }
        return text.ToString();
    }
}
