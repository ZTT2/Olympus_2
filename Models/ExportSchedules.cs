using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Lists;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;

namespace Olympus_2.Models;

/// <summary>What a scheduled export carries (Q80). Each is a plain list built without opening a page.</summary>
public enum ExportSource
{
    Billing,
    Mileage,
    OpenFollowUps,
    Units,
    DueTests
}

/// <summary>How often a scheduled export runs (Q80).</summary>
public enum ExportFrequency
{
    Daily,
    Weekly,
    MonthlyFirstMonday
}

/// <summary>One scheduled export of an account on this computer (Q80).</summary>
public sealed class ExportSchedule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ExportSource Source { get; set; }
    public ExportFrequency Frequency { get; set; } = ExportFrequency.MonthlyFirstMonday;

    /// <summary>The time of day, "HH:mm" local.</summary>
    public string TimeOfDay { get; set; } = "08:00";

    /// <summary>The typed addresses, each one email address.</summary>
    public List<string> Recipients { get; set; } = [];

    public bool Active { get; set; } = true;

    /// <summary>The period (see <see cref="ExportSchedules.PeriodKey"/>) the export last ran for; a period runs once.</summary>
    public string? LastPeriod { get; set; }

    public string? LastProblem { get; set; }

    /// <summary>The list's own words as it was shown when scheduled: its search text, column filters ("Status: Overdue, Due soon") and sort levels ("Site|asc"). Applied again to the rows read fresh at each run; never the old rows.</summary>
    public string? Search { get; set; }

    public List<string> ColumnFilters { get; set; } = [];

    public List<string> Sort { get; set; } = [];
}

/// <summary>The schedules of one account (file <c>export-schedules.json</c>; on this computer, never synced).</summary>
public sealed class ExportScheduleState
{
    public List<ExportSchedule> Schedules { get; set; } = [];
}

public sealed class ExportScheduleStore(Func<string> path) : AccountStateStore<ExportScheduleState>(path, FileName)
{
    public const string FileName = "export-schedules.json";

    public static ExportScheduleStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}

/// <summary>
/// Schedule any export by email (Q80). An export needs the app's data, so it runs in Olympus, on the computer that made the
/// schedule, when Olympus is open at or after the time, and once for each period (a day, a week starting Monday, or the month's
/// first Monday). It is then queued as an email (Send later, Q34) for the sync service, which needs a mail server to send it.
/// The table is in the body as text, cut at <see cref="MaxBody"/> characters. Recipients are typed addresses; an address that is
/// not an account or a site contact of the practice is named in a warning first, since the export holds client data.
/// </summary>
public static partial class ExportSchedules
{
    /// <summary>The most characters of an export sent in one email (under the 10,000 a message may carry, with its heading).</summary>
    public const int MaxBody = 9500;

    public const int MaxSchedules = 20;

    public static string SourceLabel(ExportSource source) => source switch
    {
        ExportSource.Billing => "Billing (last month)",
        ExportSource.Mileage => "Mileage (last month)",
        ExportSource.Units => "Units",
        ExportSource.DueTests => "Tests due and overdue",
        _ => "Open follow-ups"
    };

    public static string FrequencyLabel(ExportFrequency frequency) => frequency switch
    {
        ExportFrequency.Daily => "Every day",
        ExportFrequency.Weekly => "Every Monday",
        _ => "First Monday of the month"
    };

    /// <summary>What the dialog says before the user saves, so the schedule is not a surprise.</summary>
    public static string WhereItRuns(bool hasService) =>
        (hasService
            ? "It runs on this computer, when Olympus is open at or after the time, once for each period. The sync service then emails it. "
            : "A sync service with a mail server is needed to email it; until then nothing is sent. ")
        + "If Olympus is closed at the time, it runs the next time you open it.";

    /// <summary>The first Monday of the month of <paramref name="day"/>.</summary>
    public static DateTime FirstMonday(DateTime day)
    {
        var first = new DateTime(day.Year, day.Month, 1);
        return first.AddDays((DayOfWeek.Monday - first.DayOfWeek + 7) % 7);
    }

    /// <summary>The moment this period's run is due (local).</summary>
    public static DateTime DueMoment(ExportSchedule schedule, DateTime now)
    {
        var time = TimeSpan.TryParseExact(schedule.TimeOfDay, @"hh\:mm", CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.FromHours(8);
        var day = schedule.Frequency switch
        {
            ExportFrequency.Daily => now.Date,
            ExportFrequency.Weekly => now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7)),
            _ => FirstMonday(now)
        };
        return day + time;
    }

    /// <summary>A name for the current period: the day, the week's Monday or the month; a schedule runs once for it.</summary>
    public static string PeriodKey(ExportSchedule schedule, DateTime now) => schedule.Frequency switch
    {
        ExportFrequency.Daily => now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ExportFrequency.Weekly => now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => now.ToString("yyyy-MM", CultureInfo.InvariantCulture)
    };

    /// <summary>True when the schedule is on, its time for this period has come and it has not run for it.</summary>
    public static bool IsDue(ExportSchedule schedule, DateTime now) =>
        schedule.Active && now >= DueMoment(schedule, now) && schedule.LastPeriod != PeriodKey(schedule, now);

    /// <summary>What stops a schedule from being saved, or null.</summary>
    public static string? Problem(ExportSchedule schedule, int existing)
    {
        if (existing >= MaxSchedules) return $"Keep to {MaxSchedules} schedules.";
        if (!TimeSpan.TryParseExact(schedule.TimeOfDay, @"hh\:mm", CultureInfo.InvariantCulture, out var t) || t >= TimeSpan.FromDays(1)) return "Type the time as 08:00.";
        if (schedule.Recipients.Count == 0) return "Type at least one email address.";
        return schedule.Recipients.FirstOrDefault(a => !Olympus.Sync.Contracts.MailBridge.IsAddress(a)) is { } bad ? $"\"{bad}\" is not an email address." : null;
    }

    /// <summary>Splits typed text into addresses (commas, semicolons, spaces and line breaks).</summary>
    public static List<string> ParseAddresses(string? text) =>
        (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The addresses that are neither a staff account of the practice nor a site contact (the export holds client data).</summary>
    public static List<string> OutsideAddresses(IEnumerable<string> recipients, IReadOnlyCollection<string> practiceAddresses) =>
        recipients.Where(a => !practiceAddresses.Contains(a, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>The addresses of the practice: every account's email and every site contact's.</summary>
    public static List<string> PracticeAddresses()
    {
        try
        {
            return Db.Query("SELECT Email FROM SiteContacts WHERE Email IS NOT NULL AND TRIM(Email) <> ''", r => r.GetString(0).Trim())
                .Concat(UserManager.GetUsers().Select(u => u.EMail?.Trim()).OfType<string>().Where(e => e.Length > 0)).ToList();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>The warning the dialog shows for addresses outside the practice, or null when there are none.</summary>
    public static string? OutsideWarning(IEnumerable<string> recipients, IReadOnlyCollection<string> practiceAddresses) =>
        OutsideAddresses(recipients, practiceAddresses) is { Count: > 0 } outside
            ? $"This export holds client data. {string.Join(", ", outside)} {(outside.Count == 1 ? "is" : "are")} not an account or a site contact of your practice, so the sync service sends it only if an administrator approved the address (Administration > Multi-user sync > Mail); otherwise the send fails. Tick the box to try to send it there anyway."
            : null;

    /// <summary>The export as a plain list for the last full month (or all open follow-ups).</summary>
    public static ListSnapshot Build(ExportSource source, DateTime now)
    {
        var lastMonth = new DateTime(now.Year, now.Month, 1).AddMonths(-1);
        switch (source)
        {
            case ExportSource.Billing:
                var billing = BillingRecords.Read(lastMonth, lastMonth, signedOnly: true);
                var table = BillingCsv.Build(billing);
                return FromCsv("Billing " + lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture), table);
            case ExportSource.Mileage:
                return FromCsv("Mileage " + lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture), MileageCsv.Build(MileageCsv.Read(lastMonth, lastMonth)));
            case ExportSource.Units:
                return UnitsList();
            case ExportSource.DueTests:
                return DueList(now);
            default:
                var rows = Db.Query("""
                                    SELECT COALESCE(st.SiteName, ''), TRIM(COALESCE(u.Make, '') || ' ' || COALESCE(u.Model, '')), i.TestName, i.Severity, i.OpenedDate, COALESCE(i.Responsible, '')
                                    FROM TestIssues i LEFT JOIN TestSessions s ON s.ID = i.SessionID LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites st ON st.ID = CAST(u.SiteID AS INTEGER)
                                    WHERE i.ResolvedDate IS NULL ORDER BY st.SiteName COLLATE NOCASE, i.OpenedDate
                                    """, r => (IReadOnlyList<string>)[r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)]);
                return new ListSnapshot("Open follow-ups", ["Site", "Unit", "Test", "Severity", "Opened", "Responsible"], rows);
        }
    }

    private static ListSnapshot FromCsv(string title, string csv)
    {
        var lines = csv.Split(["\r\n", "\n"], StringSplitOptions.None).Where(l => l.Length > 0).ToList();
        var headers = lines.Count > 0 ? SplitCsv(lines[0]) : [];
        return new ListSnapshot(title, headers, lines.Skip(1).Select(SplitCsv).ToList());
    }

    /// <summary>One CSV line as cells (quoted cells may hold commas and doubled quotes).</summary>
    public static IReadOnlyList<string> SplitCsv(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }

        cells.Add(cell.ToString());
        return cells;
    }

    /// <summary>The email's body: the list as tab-separated text, cut at <see cref="MaxBody"/> characters with a note.</summary>
    public static string Body(ListSnapshot list, DateTime now)
    {
        var text = new StringBuilder();
        text.Append(list.Title).Append(" · ").Append(list.RowCountText).Append(" · made ").Append(now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append("\n\n");
        text.Append(ListClipboardText.Tsv(list).Replace("\r\n", "\n"));
        if (text.Length <= MaxBody) return text.ToString();
        return text.ToString(0, MaxBody) + "\n… (cut here: open Olympus for the whole list)";
    }

    /// <summary>
    /// Runs one schedule now: builds the list and queues it as an email (Send later). Returns null when queued, else the sentence to
    /// show. Needs a sync service; without one nothing is queued and the schedule is not marked as run.
    /// </summary>
    public static string? Run(ExportSchedule schedule, DateTime now)
    {
        if (!ScheduledSends.HasService()) return "Email needs a sync service with a mail server. Nothing was sent.";
        try
        {
            var list = Refine(Build(schedule.Source, now), schedule);
            ScheduledSends.AddEmail($"Olympus: {list.Title}", Body(list, now), schedule.Recipients, now.AddMinutes(1), now);
            return null;
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException or IOException)
        {
            return "The export could not be made: " + e.Message;
        }
    }

    /// <summary>Runs the account's due schedules; each is marked as run for its period (or with the problem). Returns how many were queued.</summary>
    public static int RunDue(int userId, DateTime now, ExportScheduleStore? store = null)
    {
        store ??= ExportScheduleStore.Default;
        var state = store.Load(userId);
        var queued = 0;
        foreach (var schedule in state.Schedules.Where(s => IsDue(s, now)))
        {
            var problem = AccessProblem(userId, schedule.Source) ?? Run(schedule, now);
            if (problem is not null && schedule.LastProblem != problem) UserNotices.Warn("Scheduled export", $"{SourceLabel(schedule.Source)} was skipped: {problem}");
            schedule.LastProblem = problem;
            if (problem is null)
            {
                schedule.LastPeriod = PeriodKey(schedule, now);
                queued++;
            }
        }

        if (state.Schedules.Any(s => s.LastProblem is not null || s.LastPeriod == PeriodKey(s, now))) store.Save(userId, state);
        return queued;
    }
}
