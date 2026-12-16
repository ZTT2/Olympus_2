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
    DueTests,
    Sites,
    EquipmentRegister,
    CalibrationDue,
    QcStatus,
    // Reports (a PDF of one site, or of all sites): they need only a site and a period.
    SiteAnnualSummary,
    DoseYearSummary,
    QcWeeklyDigest
}

/// <summary>The file a scheduled export sends (Q80): a list as PDF or CSV, a report as PDF.</summary>
public enum ExportFormat
{
    Pdf,
    Csv
}

/// <summary>How often a scheduled export runs (Q80).</summary>
public enum ExportFrequency
{
    Daily,
    Weekly,
    MonthlyFirstMonday,
    MonthlyOnDate
}

/// <summary>One scheduled export of an account on this computer (Q80).</summary>
public sealed class ExportSchedule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ExportSource Source { get; set; }
    public ExportFrequency Frequency { get; set; } = ExportFrequency.MonthlyFirstMonday;

    /// <summary>The time of day, "HH:mm" local.</summary>
    public string TimeOfDay { get; set; } = "08:00";

    /// <summary>The day of the week of a weekly schedule, and of the first-weekday monthly one (Monday by default).</summary>
    public DayOfWeek Weekday { get; set; } = DayOfWeek.Monday;

    /// <summary>The day of the month (1 to 28) of a schedule that runs on a date.</summary>
    public int MonthDay { get; set; } = 1;

    public ExportFormat Format { get; set; } = ExportFormat.Pdf;

    /// <summary>The site a report is of (null: every site, for the weekly QC digest), and its name as it was when scheduled.</summary>
    public int? SiteId { get; set; }

    public string? SiteName { get; set; }

    /// <summary>The site group a report is of (<see cref="HealthSystemNode.Key"/>) instead of one site, with its name in <see cref="SiteName"/>: the sites in it at each run.</summary>
    public string? GroupKey { get; set; }

    /// <summary>The list's name as it was shown when scheduled (a list the page names, such as "Units"); empty for a report.</summary>
    public string? ListName { get; set; }

    /// <summary>The typed addresses, each one email address.</summary>
    public List<string> Recipients { get; set; } = [];

    public bool Active { get; set; } = true;

    /// <summary>The period (see <see cref="ExportSchedules.PeriodKey"/>) the export last ran for; a period runs once.</summary>
    public string? LastPeriod { get; set; }

    public string? LastProblem { get; set; }

    /// <summary>The list's own words as it was shown when scheduled: its search text, column filters ("Status: Overdue, Due soon") and sort levels ("Site|asc"). Applied again to the rows read fresh at each run; never the old rows.</summary>
    public string? Search { get; set; }

    public List<string> ColumnFilters { get; set; } = [];

    /// <summary>True when the schedule holds every filter its list had. One of an older version of Olympus may not: it stops until it is saved again.</summary>
    public bool NamesFilters { get; set; }

    public List<string> Sort { get; set; } = [];

    /// <summary>Mileage only (Q47): the visit expenses too. False until a person chooses it, so a schedule from before the expenses never starts to send them.</summary>
    public bool IncludeExpenses { get; set; }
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
/// schedule, when Olympus is open at or after the time, and once for each period (a day, a week, or a month). The file (a PDF or CSV,
/// made from the data as it is then) is queued as an email (Send later, Q34) for the sync service, which needs a mail server to send it. Recipients are typed addresses; an address that is
/// not an account or a site contact of the practice is named in a warning first, since the export holds client data.
/// </summary>
public static partial class ExportSchedules
{
    public const int MaxSchedules = 20;

    public static string SourceLabel(ExportSource source) => source switch
    {
        ExportSource.Billing => "Billing (last month)",
        ExportSource.Mileage => "Mileage (last month)",
        ExportSource.Units => "Units",
        ExportSource.DueTests => "Tests due and overdue",
        ExportSource.Sites => "Sites",
        ExportSource.EquipmentRegister => "Equipment Register",
        ExportSource.CalibrationDue => "Test equipment with calibration due",
        ExportSource.QcStatus => "QC status",
        ExportSource.SiteAnnualSummary => "Site summary",
        ExportSource.DoseYearSummary => "Dose year summary",
        ExportSource.QcWeeklyDigest => "Weekly QC digest",
        _ => "Open follow-ups"
    };

    /// <summary>True for an export that is a report (a PDF of one site), false for a list.</summary>
    public static bool IsReport(ExportSource source) => source is ExportSource.SiteAnnualSummary or ExportSource.DoseYearSummary or ExportSource.QcWeeklyDigest;

    /// <summary>True for a report that is of one site (the weekly QC digest may be of every site).</summary>
    /// <summary>True for a report that can be of a site group.</summary>
    public static bool TakesGroup(ExportSource source) => source is ExportSource.SiteAnnualSummary or ExportSource.QcWeeklyDigest;

    public static bool NeedsSite(ExportSource source) => source is ExportSource.SiteAnnualSummary or ExportSource.DoseYearSummary;

    public static string FrequencyLabel(ExportFrequency frequency) => frequency switch
    {
        ExportFrequency.Daily => "Every day",
        ExportFrequency.Weekly => "Every week",
        ExportFrequency.MonthlyOnDate => "Every month on a date",
        _ => "Every month on the first weekday"
    };

    /// <summary>The schedule in words: "Every Monday", "The first Friday of the month", "On the 5th of each month", "Every day".</summary>
    public static string When(ExportSchedule s) => s.Frequency switch
    {
        ExportFrequency.Daily => "Every day",
        ExportFrequency.Weekly => $"Every {s.Weekday}",
        ExportFrequency.MonthlyOnDate => $"On day {s.MonthDay} of each month",
        _ => $"The first {s.Weekday} of each month"
    };

    /// <summary>What the dialog says before the user saves, so the schedule is not a surprise.</summary>
    public static string WhereItRuns(bool hasService) =>
        (hasService
            ? "It runs on this computer, when Olympus is open at or after the time, once for each period. The sync service then emails it. "
            : "A sync service with a mail server is needed to email it; until then nothing is sent. ")
        + "If Olympus is closed at the time, it runs the next time you open it. " + Olympus.Sync.Contracts.MailBridge.WaitText;

    /// <summary>The first Monday of the month of <paramref name="day"/>.</summary>
    public static DateTime FirstMonday(DateTime day)
    {
        var first = new DateTime(day.Year, day.Month, 1);
        return first.AddDays((DayOfWeek.Monday - first.DayOfWeek + 7) % 7);
    }

    /// <summary>The first <paramref name="weekday"/> of the month of <paramref name="day"/>.</summary>
    public static DateTime FirstWeekday(DateTime day, DayOfWeek weekday)
    {
        var first = new DateTime(day.Year, day.Month, 1);
        return first.AddDays(((int)weekday - (int)first.DayOfWeek + 7) % 7);
    }

    /// <summary>The moment this period's run is due (local).</summary>
    public static DateTime DueMoment(ExportSchedule schedule, DateTime now)
    {
        var time = TimeSpan.TryParseExact(schedule.TimeOfDay, @"hh\:mm", CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.FromHours(8);
        var day = schedule.Frequency switch
        {
            ExportFrequency.Daily => now.Date,
            ExportFrequency.Weekly => now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7) + (((int)schedule.Weekday + 6) % 7)),
            ExportFrequency.MonthlyOnDate => new DateTime(now.Year, now.Month, Math.Min(Math.Clamp(schedule.MonthDay, 1, 28), DateTime.DaysInMonth(now.Year, now.Month))),
            _ => FirstWeekday(now, schedule.Weekday)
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
        if (IsReport(schedule.Source) && schedule.Format == ExportFormat.Csv) return "A report is sent as a PDF.";
        if (NeedsSite(schedule.Source) && schedule.SiteId is null && !(TakesGroup(schedule.Source) && schedule.GroupKey is not null)) return "Choose the site the report is of.";
        if (schedule.Frequency == ExportFrequency.MonthlyOnDate && schedule.MonthDay is < 1 or > 28) return "Choose a day of the month from 1 to 28.";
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
            ? $"This export holds client data. {string.Join(", ", outside)} {(outside.Count == 1 ? "is" : "are")} not an account or a site contact of your practice, so the sync service sends it only if an administrator approved the address or its domain (Administration > Multi-user sync > Mail); otherwise the send fails. Tick the box to try to send it there anyway."
            : null;

    /// <summary>The same for a report of a site group: it names the group and shows each of its sites, so also a site contact is outside.</summary>
    public static string? GroupWarning(IEnumerable<string> recipients, IReadOnlyCollection<string> groupReaders) =>
        OutsideAddresses(recipients, groupReaders) is { Count: > 0 } outside
            ? $"This report names the site group and shows all its sites. {string.Join(", ", outside)} {(outside.Count == 1 ? "is" : "are")} not an account of a physicist or administrator. Tick the box to send it there anyway."
            : null;

    /// <param name="includeExpenses">Mileage only: the visit expenses too (<see cref="ExportSchedule.IncludeExpenses"/>).</param>
    /// <summary>The export as a plain list for the last full month (or all open follow-ups).</summary>
    public static ListSnapshot Build(ExportSource source, DateTime now, bool includeExpenses = false)
    {
        var lastMonth = new DateTime(now.Year, now.Month, 1).AddMonths(-1);
        switch (source)
        {
            case ExportSource.Billing:
                var billing = BillingRecords.Read(lastMonth, lastMonth, signedOnly: true);
                var table = BillingCsv.Build(billing);
                return FromCsv("Billing " + lastMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture), table);
            case ExportSource.Mileage:
                return MileageList(lastMonth, includeExpenses);
            case ExportSource.Units:
                return UnitsList();
            case ExportSource.DueTests:
                return DueList(now);
            case ExportSource.Sites:
                return SitesList();
            case ExportSource.EquipmentRegister:
                return RegisterList(now);
            case ExportSource.CalibrationDue:
                return CalibrationList(now);
            case ExportSource.QcStatus:
                return QcStatusList(now);
            case ExportSource.SiteAnnualSummary or ExportSource.DoseYearSummary or ExportSource.QcWeeklyDigest:
                throw new ArgumentException("A report is a PDF, not a list.");
            default:
                var rows = Db.Query($"""
                                    SELECT COALESCE(st.SiteName, ''), TRIM(COALESCE(u.Make, '') || ' ' || COALESCE(u.Model, '')), i.TestName, i.Severity, i.OpenedDate, COALESCE(i.Responsible, '')
                                    FROM TestIssues i LEFT JOIN TestSessions s ON s.ID = i.SessionID LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites st ON st.ID = CAST(u.SiteID AS INTEGER)
                                    WHERE i.ResolvedDate IS NULL AND {LiveRecords.UnitId("u.ID")} ORDER BY st.SiteName COLLATE NOCASE, i.OpenedDate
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

    /// <summary>
    /// Runs one schedule now: builds the list and queues it as an email (Send later). Returns null when queued, else the sentence to
    /// show. Needs a sync service; without one nothing is queued and the schedule is not marked as run.
    /// </summary>
    public static string? Run(ExportSchedule schedule, DateTime now)
    {
        if (!ScheduledSends.HasService()) return "Email needs a sync service with a mail server. Nothing was sent.";
        try
        {
            var file = MakeFile(schedule, now);
            ScheduledSends.AddEmail($"Olympus: {file.Title}", Body(file, now), schedule.Recipients, now.AddMinutes(1), now, (file.FileName, file.Data));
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
        foreach (var schedule in state.Schedules.Where(s => IsDue(s, now)).ToList())
        {
            // Each schedule on its own: one that fails is noted and the others still run, and each is saved as soon as it ran, so a stop (or a failure of the
            // next one) never makes a finished export run again at the next start.
            string? problem;
            try
            {
                problem = AccessProblem(userId, schedule.Source) ?? Run(schedule, now);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogService.Warn("A scheduled export failed.", e);
                problem = "The export failed: " + e.Message;
            }

            if (problem is not null && schedule.LastProblem != problem) UserNotices.Warn("Scheduled export", $"{SourceLabel(schedule.Source)} was skipped: {problem}");
            schedule.LastProblem = problem;
            if (problem is null)
            {
                schedule.LastPeriod = PeriodKey(schedule, now);
                queued++;
            }

            store.Save(userId, state);
        }

        return queued;
    }
}
