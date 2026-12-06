using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Qc;

/// <summary>A unit's QC on one day, as a room tile of the QC page's floor plan shows it (worst first).</summary>
public enum QcDayStatus
{
    /// <summary>The unit has no checklist.</summary>
    NoChecklist,

    /// <summary>The unit has checks, but none was scheduled that day (not a working day, or a future day).</summary>
    NothingScheduled,

    /// <summary>Every check scheduled that day was recorded within its limits (or is not judged).</summary>
    Done,

    /// <summary>A check is due today (or this week) and not recorded yet.</summary>
    Due,

    /// <summary>An older working day with a check not recorded (the app cannot tell whether it was missed).</summary>
    NotRecorded,

    /// <summary>A check was missed in its last period (the previous working day, or last week).</summary>
    Missed,

    /// <summary>A record that day was out of limit.</summary>
    OutOfLimit
}

/// <summary>One check's cells over the site read's four weeks, with the day the grid starts on.</summary>
public sealed record QcCheckCells(QcCheck Check, IReadOnlyList<QcDayCell> Cells, DateTime FirstDay)
{
    /// <summary>The cell covering <paramref name="day"/> (a weekly check's cell spans its week); null outside the grid.</summary>
    public QcDayCell? CellOn(DateTime day)
    {
        var column = (int)(day.Date - FirstDay.Date).TotalDays;
        return Cells.FirstOrDefault(c => column >= c.Column && column < c.Column + c.Span);
    }
}

/// <summary>How a day went across a site: the marks of its daily checks that day, and its weekly checks recorded that day.</summary>
public sealed record QcDayCounts(DateTime Day, int Done, int OutOfLimit, int Missed, int Due, int NotRecorded)
{
    /// <summary>Checks that count for the day.</summary>
    public int Scheduled => Done + OutOfLimit + Missed + Due + NotRecorded;

    /// <summary>Checks recorded that day, in limit or not.</summary>
    public int Recorded => Done + OutOfLimit;
}

/// <summary>
/// The QC page's site overview (pure): each unit's status on a day for the floor plan, each day's counts for the week and
/// month calendars, and the share of checks recorded on time for the health rings. All of it comes from the day grid's
/// cells (<see cref="QcDayGrid.Cells"/>), so the overview and the grid never disagree.
/// </summary>
public static class QcSiteOverview
{
    /// <summary>The days the health rings look back over: the seven days before today.</summary>
    public const int HealthDays = 7;

    /// <summary>
    /// A unit's status on <paramref name="day"/>: out of limit, missed, due, not recorded, done or nothing scheduled, the
    /// worst of its checks' marks that day (<see cref="MarkOn"/>).
    /// </summary>
    public static QcDayStatus StatusOn(IReadOnlyList<QcCheckCells> checks, DateTime day, DateTime today)
    {
        if (checks.Count == 0) return QcDayStatus.NoChecklist;
        var worst = QcDayStatus.NothingScheduled;
        foreach (var check in checks)
        {
            var status = MarkOn(check, day, today) switch
            {
                QcMark.Fail => QcDayStatus.OutOfLimit,
                QcMark.Missed => QcDayStatus.Missed,
                QcMark.Due => QcDayStatus.Due,
                QcMark.NoRecord => QcDayStatus.NotRecorded,
                QcMark.Pass or QcMark.Recorded => QcDayStatus.Done,
                _ => QcDayStatus.NothingScheduled
            };
            if (status > worst) worst = status;
        }

        return worst;
    }

    /// <summary>How many of the unit's checks are due on <paramref name="day"/> (today, or this week for a weekly check).</summary>
    public static int DueOn(IReadOnlyList<QcCheckCells> checks, DateTime day, DateTime today) =>
        checks.Count(c => MarkOn(c, day, today) == QcMark.Due);

    /// <summary>
    /// A check's mark as it stood on <paramref name="day"/>, or null when nothing was scheduled. A daily check's cell is its
    /// day. A weekly check's cell spans its week, which is open until it is recorded: its record counts from the day it was
    /// made, and a week with no record counts on its last day shown up to today (<see cref="CountDay"/>); before that the
    /// week was simply open. Days before the check was created have nothing scheduled.
    /// </summary>
    public static QcMark? MarkOn(QcCheckCells check, DateTime day, DateTime today)
    {
        if (check.CellOn(day) is not { } cell) return null;
        if (day.Date < check.Check.CreatedDate.Date && (cell.Span == 1 || cell.Day.AddDays(cell.Span) <= check.Check.CreatedDate.Date)) return null;
        if (cell.Span == 1) return cell.Mark;
        if (cell.Record is { } record) return day.Date >= record.Performed.Date ? cell.Mark : null;
        return day.Date >= CountDay(cell, today) ? cell.Mark : null;
    }

    /// <summary>The day a weekly cell with no record counts: its week's last day, or today while the week is on.</summary>
    private static DateTime CountDay(QcDayCell cell, DateTime today)
    {
        var weekEnd = cell.Day.AddDays(cell.Span - 1);
        return weekEnd < today.Date ? weekEnd : today.Date;
    }

    /// <summary>
    /// The site's counts for <paramref name="day"/>: every daily check's mark that day, and the weekly checks recorded that
    /// day. A weekly check that is due, missed or not recorded counts only on its week's last day shown up to today, so a
    /// week is not counted seven times.
    /// </summary>
    public static QcDayCounts CountsOn(IEnumerable<QcCheckCells> checks, DateTime day, DateTime today)
    {
        int done = 0, failed = 0, missed = 0, due = 0, notRecorded = 0;
        foreach (var check in checks)
        {
            if (MarkOn(check, day, today) is not { } mark || check.CellOn(day) is not { } cell) continue;
            // A weekly check counts once: on its record's day, or on the day its open week counts.
            if (cell.Span > 1 && day.Date != (cell.Record?.Performed.Date ?? CountDay(cell, today))) continue;

            switch (mark)
            {
                case QcMark.Pass or QcMark.Recorded: done++; break;
                case QcMark.Fail: failed++; break;
                case QcMark.Missed: missed++; break;
                case QcMark.Due: due++; break;
                case QcMark.NoRecord: notRecorded++; break;
            }
        }

        return new QcDayCounts(day.Date, done, failed, missed, due, notRecorded);
    }

    /// <summary>
    /// The share of the checks' scheduled days (and weeks) recorded over the <see cref="HealthDays"/> days before today, 0
    /// to 1; null when nothing was scheduled. A weekly check counts once, for last week. Today is left out: it is not over,
    /// and so are the days before a check was created.
    /// </summary>
    public static double? OnTimeShare(IEnumerable<QcCheckCells> checks, DateTime today)
    {
        var day0 = today.Date;
        int recorded = 0, scheduled = 0;
        foreach (var check in checks)
        {
            if (check.Check.Frequency == QcCheck.Weekly)
            {
                var lastSunday = QualityControl.StartOfWeek(day0).AddDays(-1);
                if (MarkOn(check, lastSunday, day0) is { } week && Counts(week, ref recorded)) scheduled++;
                continue;
            }

            for (var d = 1; d <= HealthDays; d++)
                if (MarkOn(check, day0.AddDays(-d), day0) is { } mark && Counts(mark, ref recorded))
                    scheduled++;
        }

        return scheduled == 0 ? null : (double)recorded / scheduled;
    }

    /// <summary>True when the mark is a scheduled period; a record adds one to <paramref name="recorded"/>.</summary>
    private static bool Counts(QcMark mark, ref int recorded)
    {
        switch (mark)
        {
            case QcMark.Pass or QcMark.Fail or QcMark.Recorded:
                recorded++;
                return true;
            case QcMark.Missed or QcMark.NoRecord:
                return true;
            default:
                return false;
        }
    }

    /// <summary>The tile's line for a status: "Out of limit", "Missed", "2 due", "Not recorded", "Done", "Nothing scheduled", "No checklist".</summary>
    public static string StatusText(QcDayStatus status, int due) => status switch
    {
        QcDayStatus.OutOfLimit => "Out of limit",
        QcDayStatus.Missed => "Missed",
        QcDayStatus.Due => due > 1 ? $"{due} due" : "Due",
        QcDayStatus.NotRecorded => "Not recorded",
        QcDayStatus.Done => "Done",
        QcDayStatus.NothingScheduled => "Nothing scheduled",
        _ => "No checklist"
    };
}
