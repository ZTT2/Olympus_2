using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Qc;

/// <summary>
/// The due, missed and out-of-limit rules of QC checks in one place (WP-23, WP-34b): a check's standing on a day, worked out
/// from its records, with no database read. <see cref="QualityControl.DueFor"/>, <see cref="QualityControl.Summary"/> (the
/// Dashboard), the QC page's site read (<see cref="QualityControl.StandingFor"/>, its per-unit counts) and its day grid all
/// use it. Daily checks are due on their working days and missed when their previous working day (on or after the day the
/// check was added) had no record; weekly checks are due each Monday-to-Sunday week and missed when last week (from the
/// check's first week) had no record. A check is out of limit (Q18) only when it is done in its current period (today, or
/// this week for a weekly check) and the latest record of that period failed: a fail re-checked and passed in the same
/// period no longer counts, and only active checks have a standing at all.
/// </summary>
public static class QcStanding
{
    /// <summary>
    /// The first day the rules look at for <paramref name="today"/>: last week's Monday (a weekly check's last period; a
    /// daily check's previous working day is at most a week back, never before it).
    /// </summary>
    public static DateTime WindowStart(DateTime today) => QualityControl.StartOfWeek(today).AddDays(-7);

    /// <summary>
    /// The check's standing on <paramref name="today"/>. <paramref name="recordedDays"/> are the days (date part) of the
    /// check's records; days before <see cref="WindowStart"/> are ignored, so they may be left out.
    /// </summary>
    public static QcDueState Evaluate(QcCheck check, IReadOnlyCollection<DateTime> recordedDays, DateTime today)
    {
        var day = today.Date;
        bool done, missed;
        if (check.Frequency == QcCheck.Weekly)
        {
            var weekStart = QualityControl.StartOfWeek(day);
            var previousStart = weekStart.AddDays(-7);
            done = recordedDays.Any(d => d >= weekStart && d < weekStart.AddDays(7));
            missed = previousStart >= QualityControl.StartOfWeek(check.CreatedDate)
                     && !recordedDays.Any(d => d >= previousStart && d < weekStart);
        }
        else
        {
            done = recordedDays.Contains(day);
            missed = QualityControl.PreviousDay(check, day) is { } previous && !recordedDays.Contains(previous);
        }

        // Missed wins, then done; otherwise due on a working day and not due on any other day.
        return missed ? QcDueState.Missed : done ? QcDueState.Done : check.IsWorkingDay(day) ? QcDueState.Due : QcDueState.NotDue;
    }

    /// <summary>
    /// True when the check's latest record in its current period (today, or this week for a weekly check) failed its limits.
    /// <paramref name="records"/> may hold other checks' records; only the check's own are looked at.
    /// </summary>
    public static bool LatestInPeriodFailed(QcCheck check, IEnumerable<QcRecord> records, DateTime today)
    {
        var day = today.Date;
        var from = check.Frequency == QcCheck.Weekly ? QualityControl.StartOfWeek(day) : day;
        var to = check.Frequency == QcCheck.Weekly ? from.AddDays(7) : day.AddDays(1);
        var latest = records.Where(r => r.CheckId == check.Id && r.Performed.Date >= from && r.Performed.Date < to)
            .OrderBy(r => r.Performed).ThenBy(r => r.Id).LastOrDefault();
        return latest?.Status == QualityControl.Fail;
    }

    /// <summary>
    /// Q18's one "out of limit" rule: the check is done in its current period (<see cref="Evaluate"/>) and the latest record
    /// of that period failed (<see cref="LatestInPeriodFailed"/>). A missed check stays missed, even when today's value failed.
    /// </summary>
    public static bool IsOutOfLimit(QcDueItem item, IEnumerable<QcRecord> records, DateTime today) =>
        item.State == QcDueState.Done && LatestInPeriodFailed(item.Check, records, today);
}
