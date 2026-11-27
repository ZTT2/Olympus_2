using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>What one cell of the QC page's day grid shows. Each mark has its own icon, so none depends on colour alone.</summary>
public enum QcMark
{
    /// <summary>A record within the check's limits.</summary>
    Pass,

    /// <summary>A record outside the check's limits (out of limit).</summary>
    Fail,

    /// <summary>A record of a check that is not judged.</summary>
    Recorded,

    /// <summary>The last period passed with no record: the previous working day for a daily check, last week for a weekly one.</summary>
    Missed,

    /// <summary>Today (daily) or this week (weekly), not recorded yet.</summary>
    Due,

    /// <summary>An older day or week with no record. The app does not know whether it was missed (the unit may have been out of service).</summary>
    NoRecord,

    /// <summary>A day or week after today: nothing to show.</summary>
    Future,

    /// <summary>A day, up to today, that is not one of the daily check's working days and has no record: nothing to show (N5).</summary>
    NotWorkingDay
}

/// <summary>
/// One cell of a check's row in the day grid: a day of a daily check, or a whole week of a weekly check
/// (<see cref="Span"/> 7). <see cref="Column"/> counts days from the grid's first day.
/// </summary>
public sealed record QcDayCell(int Column, int Span, DateTime Day, QcMark Mark, QcRecord? Record, string ToolTip, string? Caption)
{
    /// <summary>The cell shows a record (Pass, Fail or Recorded): selecting it opens that record.</summary>
    public bool HasRecord => Record is not null;

    /// <summary>A day that is not one of the daily check's working days (the strip shades it).</summary>
    public bool IsOffDay { get; init; }
}

/// <summary>
/// Builds the QC page's day grid (pure): the days shown (whole Monday-to-Sunday weeks ending with this week, as
/// <see cref="QualityControl.StartOfWeek"/>) and, for each check, one cell per day (daily) or per week (weekly) with
/// the mark for its record. Only the two states the app knows are called missed: the previous working day for a daily
/// check and last week for a weekly one (<see cref="QualityControl.DueFor"/>); older gaps are "No record", and a day that
/// is not one of a daily check's working days is never due or missed.
/// </summary>
public static class QcDayGrid
{
    /// <summary>Days in the all-units view: last week and this week.</summary>
    public const int TwoWeeks = 14;

    /// <summary>Days in the single-unit view: the last four weeks.</summary>
    public const int FourWeeks = 28;

    /// <summary>Whole weeks in a grid of <paramref name="dayCount"/> days (at least one).</summary>
    public static int Weeks(int dayCount) => Math.Max(1, dayCount / 7);

    /// <summary>The Monday the grid starts on: this week's Monday, less the earlier weeks shown.</summary>
    public static DateTime FirstDay(DateTime today, int dayCount) =>
        QualityControl.StartOfWeek(today).AddDays(-7 * (Weeks(dayCount) - 1));

    /// <summary>Every day of the grid, Monday first, ending with this week's Sunday.</summary>
    public static IReadOnlyList<DateTime> Days(DateTime today, int dayCount)
    {
        var first = FirstDay(today, dayCount);
        return Enumerable.Range(0, Weeks(dayCount) * 7).Select(i => first.AddDays(i)).ToArray();
    }

    /// <summary>The heading over a week's columns: "This week · from 2026-11-09", "Last week · from …", "2 weeks ago · from …".</summary>
    public static string WeekTitle(DateTime weekStart, DateTime today)
    {
        var back = (int)Math.Round((QualityControl.StartOfWeek(today) - weekStart.Date).TotalDays / 7);
        var name = back switch
        {
            0 => "This week",
            1 => "Last week",
            _ => $"{back} weeks ago"
        };
        return $"{name} · from {weekStart.ToIsoDay()}";
    }

    /// <summary>The mark of a record: Pass, Fail, or Recorded for any other status.</summary>
    public static QcMark MarkOf(QcRecord record) => record.Status switch
    {
        QualityControl.Pass => QcMark.Pass,
        QualityControl.Fail => QcMark.Fail,
        _ => QcMark.Recorded
    };

    /// <summary>A record's value as shown in the grid and its tooltips ("—" when it has none).</summary>
    public static string ValueText(double? value) => value?.ToString(CultureInfo.CurrentCulture) ?? "—";

    /// <summary>
    /// The check's cells for the grid's <paramref name="dayCount"/> days. <paramref name="records"/> may hold other
    /// checks' records (they are skipped); where a day or week has several, the latest is shown.
    /// </summary>
    public static IReadOnlyList<QcDayCell> Cells(QcCheck check, QcDueState state, IEnumerable<QcRecord> records, DateTime today, int dayCount)
    {
        var day0 = today.Date;
        var first = FirstDay(day0, dayCount);
        var weeks = Weeks(dayCount);
        var mine = records.Where(r => r.CheckId == check.Id).OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        var cells = new List<QcDayCell>();
        if (check.Frequency == QcCheck.Weekly)
        {
            var thisWeek = QualityControl.StartOfWeek(day0);
            for (var w = 0; w < weeks; w++)
            {
                var start = first.AddDays(7 * w);
                var end = start.AddDays(7);
                var record = mine.LastOrDefault(r => r.Performed.Date >= start && r.Performed.Date < end);
                var week = $"Week from {start.ToIsoDay()}";
                var column = 7 * w;
                cells.Add(record is not null ? RecordCell(column, 7, record, check, caption: true)
                    : start > day0 ? new QcDayCell(column, 7, start, QcMark.Future, null, week, null)
                    : start == thisWeek ? new QcDayCell(column, 7, start, QcMark.Due, null, $"{week} · Due this week", "Due this week")
                    : start == thisWeek.AddDays(-7) && state == QcDueState.Missed
                        ? new QcDayCell(column, 7, start, QcMark.Missed, null, $"{week} · Missed", "Missed")
                        : new QcDayCell(column, 7, start, QcMark.NoRecord, null, $"{week} · No record", "No record"));
            }

            return cells;
        }

        // The state says whether the check was missed; the mark goes on the day the missed rule looked at.
        var missedDay = state == QcDueState.Missed ? QcWorkingDays.PreviousWorkingDay(check.StoredWorkingDays, day0) : null;
        for (var i = 0; i < weeks * 7; i++)
        {
            var day = first.AddDays(i);
            var iso = day.ToIsoDay();
            var record = mine.LastOrDefault(r => r.Performed.Date == day);
            var cell = record is not null ? RecordCell(i, 1, record, check, caption: false)
                : day > day0 ? new QcDayCell(i, 1, day, QcMark.Future, null, iso, null)
                : !check.IsWorkingDay(day) ? new QcDayCell(i, 1, day, QcMark.NotWorkingDay, null, $"{iso} · Not a working day", null)
                : day == day0 ? new QcDayCell(i, 1, day, QcMark.Due, null, $"{iso} · Due today", null)
                : day == missedDay
                    ? new QcDayCell(i, 1, day, QcMark.Missed, null, $"{iso} · Missed", null)
                    : new QcDayCell(i, 1, day, QcMark.NoRecord, null, $"{iso} · No record", null);
            cells.Add(cell with { IsOffDay = !check.IsWorkingDay(day) });
        }

        return cells;
    }

    private static QcDayCell RecordCell(int column, int span, QcRecord record, QcCheck check, bool caption)
    {
        var day = record.Performed.Date.ToIsoDay();
        var value = ValueText(record.Value);
        var withUnits = record.Value is not null && check.Units is { Length: > 0 } u ? $"{value} {u}" : value;
        return new QcDayCell(column, span, record.Performed.Date, MarkOf(record), record, $"{day} · {withUnits} · {record.Status}",
            caption ? $"{day} · {value}" : null);
    }

    /// <summary>
    /// True when the check's latest record in its current period (today, or this week for a weekly check) is out of
    /// limit: the check is done, but its status reads "Out of limit today" or "Out of limit this week".
    /// </summary>
    public static bool IsOutOfLimit(QcCheck check, IEnumerable<QcRecord> records, DateTime today)
    {
        var day = today.Date;
        var from = check.Frequency == QcCheck.Weekly ? QualityControl.StartOfWeek(day) : day;
        var to = check.Frequency == QcCheck.Weekly ? from.AddDays(7) : day.AddDays(1);
        var latest = records.Where(r => r.CheckId == check.Id && r.Performed.Date >= from && r.Performed.Date < to)
            .OrderBy(r => r.Performed).ThenBy(r => r.Id).LastOrDefault();
        return latest?.Status == QualityControl.Fail;
    }

    /// <summary>
    /// A check's status line: Done, Out of limit (done, but the latest value failed), Due or Missed, today or this week, or
    /// Not due today (a daily check on a day that is not one of its working days).
    /// </summary>
    public static string StateText(QcCheck check, QcDueState state, bool outOfLimit)
    {
        var daily = check.Frequency == QcCheck.Daily;
        return state switch
        {
            QcDueState.Done when outOfLimit => daily ? "Out of limit today" : "Out of limit this week",
            QcDueState.Done => daily ? "Done today" : "Done this week",
            QcDueState.Missed => daily ? "Missed last working day" : "Missed last week",
            QcDueState.NotDue => "Not due today",
            _ => daily ? "Due today" : "Due this week"
        };
    }
}
