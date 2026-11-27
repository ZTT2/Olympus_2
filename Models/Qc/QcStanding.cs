using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Qc;

/// <summary>
/// The due and missed rules of QC checks in one place (WP-23): a check's standing on a day, worked out from the days it was
/// recorded, with no database read. <see cref="QualityControl.DueFor"/>, <see cref="QualityControl.Summary"/> and the QC
/// page's site read (<see cref="QualityControl.StandingFor"/>) all use it. Daily checks are due on their working days and
/// missed when their previous working day (on or after the day the check was added) had no record; weekly checks are due
/// each Monday-to-Sunday week and missed when last week (from the check's first week) had no record.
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
}
