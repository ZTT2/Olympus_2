using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>
/// The jobs that follow a sign-in (once per run and account): the send-later items that came due while Olympus was closed (on a computer with no
/// sync service), the visit reminders that are due (Q65) and the scheduled exports (Q80). Each job has its own catch that logs, so one that fails
/// never stops the next one; each visit and each schedule is also isolated inside its job.
/// </summary>
public static class QolStartupJobs
{
    public static void Run(int sender, DateTime now, Action<string, Exception>? log = null, ExportScheduleStore? exports = null)
    {
        Job("send-later items", () => ScheduledSends.RunDue(sender, now), log);
        Job("visit reminders", () => VisitReminders.SendDue(now), log);
        Job("scheduled exports", () => ExportSchedules.RunDue(sender, now, exports), log);
    }

    private static void Job(string name, Action job, Action<string, Exception>? log)
    {
        try
        {
            job();
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or ArgumentException or System.IO.IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"The start-up job \"{name}\" failed. It is tried again at the next start.", e);
            log?.Invoke(name, e);
        }
    }
}
