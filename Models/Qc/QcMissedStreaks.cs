using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>A daily check missed on its last <see cref="Days"/> working days running, the first of them <see cref="Since"/> (QC.03).</summary>
public sealed record QcMissedStreak(int CheckId, int UnitId, string CheckName, int Days, DateTime Since);

/// <summary>
/// Missed-check streaks (QC.03): a daily check with no record on its last <see cref="Threshold"/> or more working days running
/// (before today, from the day it was added) is a silent site. The bell's QC group lists each one (through the notification
/// builder); a new missed day makes the notice new again.
/// </summary>
public static class QcMissedStreaks
{
    /// <summary>Working days missed running that make a notice.</summary>
    public const int Threshold = 3;

    /// <summary>The longest streak counted (the notice says "10 or more" past it).</summary>
    public const int MaxDays = 10;

    /// <summary>The check's missed working days running before <paramref name="today"/> and the first of them (pure).</summary>
    public static (int Days, DateTime? Since) StreakOf(QcCheck check, IReadOnlySet<DateTime> recordedDays, DateTime today)
    {
        if (check.Frequency != QcCheck.Daily) return (0, null);
        var days = 0;
        DateTime? since = null;
        var day = today.Date;
        while (days < MaxDays && QualityControl.PreviousDay(check, day) is { } previous && !recordedDays.Contains(previous))
        {
            days++;
            since = previous;
            day = previous;
        }

        return (days, since);
    }

    /// <summary>Every active daily check of a unit in service missed <see cref="Threshold"/> or more working days running (two queries).</summary>
    public static List<QcMissedStreak> Read(DateTime today)
    {
        var day = today.Date;
        var from = day.AddDays(-3 * MaxDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var checks = Db.Query($"""
                              SELECT c.ID, c.UnitID, c.Name, c.CreatedDate, c.WorkingDays FROM QcChecks c JOIN Units u ON u.ID = c.UnitID
                              WHERE c.Active = 1 AND c.Frequency = 'Daily' AND u.RetiredDate IS NULL AND {LiveRecords.Unit("u")}
                              """,
            r => new QcCheck
            {
                Id = r.Int(0), UnitId = r.Int(1) ?? 0, Name = r.Str(2) ?? string.Empty, Frequency = QcCheck.Daily,
                CreatedDate = r.Date(3) ?? day, WorkingDays = r.Int(4) is { } m && (m & QcWorkingDays.EveryDay) != 0 ? m : QcWorkingDays.MondayToFriday
            });
        if (checks.Count == 0) return [];
        var recorded = Db.Query("SELECT CheckID, PerformedDate FROM QcRecords WHERE PerformedDate >= $from",
                r => (Check: r.Int(0) ?? 0, Day: r.Date(1)), ("$from", from))
            .Where(x => x.Day is not null).ToLookup(x => x.Check, x => x.Day!.Value.Date);
        var fromDay = day.AddDays(-3 * MaxDays);
        var closed = QcUnitStatus.ClosedFor(checks.Select(c => c.UnitId).Distinct().ToList(), fromDay);   // QC.08: closed days end a streak
        var streaks = new List<QcMissedStreak>();
        foreach (var check in checks)
        {
            var (days, since) = StreakOf(check, QualityControl.WithClosed(recorded[check.Id ?? 0], closed[check.UnitId], fromDay, day), day);
            if (days >= Threshold && since is { } s) streaks.Add(new QcMissedStreak(check.Id ?? 0, check.UnitId, check.Name, days, s));
        }

        return streaks;
    }

    /// <summary>"Missed 3 working days running, since 2026-12-08" ("10 or more" at the cap).</summary>
    public static string Text(QcMissedStreak s) =>
        $"Missed {(s.Days >= MaxDays ? $"{MaxDays} or more" : s.Days.ToString(CultureInfo.CurrentCulture))} working days running, since {s.Since.ToIsoDay()}";
}
