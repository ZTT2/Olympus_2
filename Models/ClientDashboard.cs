using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One unit on the Client Dashboard: its due item, its work state as a client reads it and what involves it.</summary>
public sealed record ClientUnitRow(DueItem Due, WorkState Work, DateTime? NextVisit, int OpenFollowUps, UnitDownStatus? Down = null)
{
    /// <summary>The site's own mark waits for the practice (Q76): "Reported down by the site" beside the state.</summary>
    public bool HasDownMark => Down?.NeedsAnswer == true;
    public string? DownText => HasDownMark ? Down!.State == UnitDownState.ReportedDown ? "Reported down" : "Reported back in use" : null;
    public string DownTone => Down?.Tone ?? "Neutral";
    public string? DownTip => Down?.Mark.Text;

    /// <summary>The row's button: "Mark Back" for a unit that is down or out of service, else "Mark Down".</summary>
    public bool MarksBack => UnitDownMarks.MarksBack(Unit, Down);
    public string MarkText => MarksBack ? "Mark Back" : "Mark Down";

    public Units Unit => Due.Unit;

    /// <summary>The status pill: the work state in a client's words (<see cref="ClientDashboard.StateText"/>).</summary>
    public string StateText => ClientDashboard.StateText(Work, Due);

    /// <summary>The pill's tone (standard S5): overdue Bad, due soon Warn, up to date Ok, waiting on something Info.</summary>
    public string StateTone => IsOverdue ? "Bad" : IsDueSoon ? "Warn" : Work == WorkState.Done ? "Ok" : IsPaused ? "Neutral" : "Info";

    /// <summary>The practice set the unit Out of service: its due date waits (Q76).</summary>
    public bool IsPaused => Due.State == DueState.Paused;

    /// <summary>True when a planned visit covers the unit (CDB-07: an overdue unit that is already handled).</summary>
    public bool HasPlannedVisit => NextVisit is not null;

    /// <summary>"Visit booked Tue 14 Jan", the pill beside the state, or null.</summary>
    public string? VisitText => NextVisit is { } day ? $"Visit booked {day.ToString("ddd d MMM", CultureInfo.CurrentCulture)}" : null;

    public string SiteName => Due.SiteName ?? string.Empty;

    public bool IsOverdue => Due.IsOverdue;
    public bool IsDueSoon => Due.IsDueSoon;

    /// <summary>The unit's make and model (the row's title).</summary>
    public string Title => Due.UnitLabel;

    /// <summary>Modality, room and serial number under the title (the site is the group's heading).</summary>
    public string Detail => string.Join(" · ", new[]
    {
        Modalities.Normalize(Unit.Modality),
        string.IsNullOrWhiteSpace(Unit.Room) ? null : $"Room {Unit.Room}",
        string.IsNullOrWhiteSpace(Unit.SerialNumber) ? null : $"S/N {Unit.SerialNumber}"
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>"Last tested 3/2/2026 · next due 3/2/2027", or "Never tested".</summary>
    public string DueText => IsPaused
        ? Due.PausedDue is { } was ? $"Out of service · the test due {was.ToString("d", CultureInfo.CurrentCulture)} waits" : "Out of service"
        : Due.LastTested is { } last
        ? $"Last tested {last.ToString("d", CultureInfo.CurrentCulture)} · next due {Due.NextDueDisplay}"
        : Due.State == DueState.NotScheduled ? "Not tested yet" : "Never tested";
}

/// <summary>
/// A planned visit: the day, the site and the units that one or more open scheduled calendar tasks cover. Nothing else
/// of a task (name, notes, assignee, attachments) is part of it (the client-dashboard decision). <see cref="TaskIds"/> are the
/// tasks the visit stands for (a Confirm or Ask to Move answers each, BRD.17); <see cref="Answer"/> is the site's newest answer.
/// </summary>
public sealed record PlannedVisit(DateTime Day, int SiteId, string SiteName, IReadOnlyList<Units> Units, IReadOnlyList<int>? TaskIds = null,
    VisitAnswer? Answer = null)
{
    /// <summary>The site answered this visit (BRD.17).</summary>
    public bool HasAnswer => Answer is not null;

    /// <summary>"You confirmed" or "You asked to move it", for the row's pill.</summary>
    public string? AnswerText => Answer?.ClientText;

    public string AnswerTone => Answer?.Tone ?? "Neutral";

    /// <summary>Who answered, when, and the preferred days and note (the pill's tooltip).</summary>
    public string? AnswerTip => Answer?.Text;

    /// <summary>"Tue", over the day number.</summary>
    public string Weekday => Day.ToString("ddd", CultureInfo.CurrentCulture);

    public string DayNumber => Day.ToString("%d", CultureInfo.CurrentCulture);

    /// <summary>"December 15, 2026" (tooltip and screen-reader name).</summary>
    public string DateText => Day.ToString("D", CultureInfo.CurrentCulture);

    /// <summary>"Whole site" for a visit to the site as a whole; else the units' make and model.</summary>
    public string UnitsText => Units.Count == 0 ? "Whole site" : string.Join(", ", Units.Select(Models.Units.MakeModelLabel));
}

/// <summary>An open follow-up the site was told about, without who is responsible or how it was resolved.</summary>
public sealed record ClientFollowUp(int Id, string TestName, string Severity, DateTime OpenedDate, DateTime NotifiedDate, Units Unit,
    string SiteName, FollowUpResponse? Response = null)
{
    /// <summary>The site's answer, if it gave one (#40, D305): "Service booked on 2026-12-10".</summary>
    public string? ResponseText => Response is { } r ? $"Your response: {r.Text}" : null;
    public bool HasResponse => Response is not null;

    public string Detail => $"Found {OpenedDate.ToString("d", CultureInfo.CurrentCulture)} · {Units.MakeModelLabel(Unit)} · {SiteName}";
    public bool IsCritical => Severity == TestIssues.Critical;
    public bool IsMajor => Severity == TestIssues.Major;
    public bool IsMinor => !IsCritical && !IsMajor;

    /// <summary>The severity pill's tone: critical Bad, major Warn, minor Neutral.</summary>
    public string SeverityTone => IsCritical ? "Bad" : IsMajor ? "Warn" : "Neutral";

    /// <summary>Not answered yet: it is on the Waiting on you list (CDB-02).</summary>
    public bool NeedsAnswer => Response is null;

    /// <summary>"Answered" once the site responded, else "Needs your answer".</summary>
    public string AnswerText => NeedsAnswer ? "Needs your answer" : "Answered";
}

/// <summary>A signed test report of a client's unit, with when it was sent and acknowledged.</summary>
public sealed record ClientReport(int SessionId, Units Unit, string SiteName, DateTime TestDate, string? OverallResult, DateTime? SentDate,
    DateTime? AcknowledgedDate, VisitRating? Rating = null)
{
    /// <summary>The contact may rate the visit once its report is acknowledged, and change the rating for 7 days (Q48).</summary>
    public bool CanRate => AcknowledgedDate is not null && Rating?.CanChange(DateTime.Now) != false;

    /// <summary>The button: "Rate the Visit", or "Change Rating".</summary>
    public string RateText => Rating is null ? "Rate the Visit" : "Change Rating";

    /// <summary>" · You rated the visit 4 of 5", after the delivery text.</summary>
    public string DeliveryAndRatingText => Rating is null ? DeliveryText : $"{DeliveryText} · You rated the visit {Rating.StarsText}";

    public string Title => Units.MakeModelLabel(Unit);
    public string Detail => $"Tested {TestDate.ToString("d", CultureInfo.CurrentCulture)} · {SiteName}";
    public string ResultText => string.IsNullOrWhiteSpace(OverallResult) ? "No result" : OverallResult;
    public bool IsPass => string.Equals(OverallResult, TestStatus.Pass, StringComparison.OrdinalIgnoreCase);
    public bool IsFail => string.Equals(OverallResult, TestStatus.Fail, StringComparison.OrdinalIgnoreCase);
    public bool IsOther => !IsPass && !IsFail;

    /// <summary>The result pill's tone: pass Ok, fail Bad, anything else Neutral.</summary>
    public string ResultTone => IsPass ? "Ok" : IsFail ? "Bad" : "Neutral";

    /// <summary>A sent report not acknowledged yet: a client account may acknowledge it (#18, D305).</summary>
    public bool CanAcknowledge => SentDate is not null && AcknowledgedDate is null && !IsArchived;

    /// <summary>A report of an archived site (Q75): it can be read, not answered.</summary>
    public bool IsArchived { get; init; }

    /// <summary>"Acknowledged 3/4/2026", "Sent 3/2/2026", or "Not sent yet".</summary>
    public string DeliveryText => AcknowledgedDate is { } ack ? $"Acknowledged {ack.ToString("d", CultureInfo.CurrentCulture)}"
        : SentDate is { } sent ? $"Sent {sent.ToString("d", CultureInfo.CurrentCulture)}"
        : "Not sent yet";
}

/// <summary>Everything the Client Dashboard shows, for the sites it was asked for.</summary>
public sealed record ClientDashboardData(
    IReadOnlyList<Sites> Sites,
    IReadOnlyList<ClientUnitRow> Units,
    IReadOnlyList<PlannedVisit> Visits,
    IReadOnlyList<ClientFollowUp> FollowUps,
    IReadOnlyList<ClientReport> Reports,
    IReadOnlyList<ClientRequest>? Requests = null)
{
    /// <summary>The account's archived sites by name (Q75): only their signed reports are in the data.</summary>
    public IReadOnlyList<string> ArchivedSites { get; init; } = [];

    public static readonly ClientDashboardData Empty = new([], [], [], [], []);

    /// <summary>
    /// The rows of one site (null: all of them), filtered in memory (CDB-06): a change of site reads nothing again. The site list
    /// stays whole, for the site chip.
    /// </summary>
    public ClientDashboardData ForSite(int? siteId) => siteId is not { } id
        ? this
        : this with
        {
            Units = Units.Where(r => r.Unit.SiteID == id).ToList(),
            Visits = Visits.Where(v => v.SiteId == id).ToList(),
            FollowUps = FollowUps.Where(f => f.Unit.SiteID == id).ToList(),
            Reports = Reports.Where(r => r.Unit.SiteID == id).ToList(),
            Requests = (Requests ?? []).Where(r => r.SiteId == id).ToList()
        };
}

/// <summary>
/// The Client Dashboard's reads (the client-dashboard decision): a client's units with their due and work states, the planned
/// visits, the follow-ups its sites were told about, the signed reports and a few charts, all limited to the sites asked for.
/// <para>
/// The two client rules here are copied into the sync catalogue's client row filters (<c>CalendarTasks</c>, <c>TestIssues</c>), so
/// a client installation holds exactly what this page shows; <c>ClientRowFilterTests</c> keeps them equal. The planned web
/// portal reads the same queries.
/// </para>
/// </summary>
public static class ClientDashboard
{
    /// <summary>How far ahead planned visits are listed.</summary>
    public const int VisitDays = 90;

    /// <summary>How far back signed reports are listed.</summary>
    public const int ReportMonths = 12;

    /// <summary>A calendar task a client sees as a planned visit: on the schedule and not completed (the catalogue's filter).</summary>
    public static bool IsPlannedVisit(bool isScheduled, bool isCompleted) => isScheduled && !isCompleted;

    /// <summary>
    /// A follow-up a client sees: the site was told about it, and it is about a test session the client sees (Complete). A
    /// shielding verification's follow-up is not shown: clients don't get verifications (the catalogue's filter).
    /// </summary>
    public static bool IsToldFollowUp(DateTime? notifiedDate, string? sessionStatus) =>
        notifiedDate is not null && string.Equals(sessionStatus, TestSession.Complete, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A work state in a client's words. Awaiting service and Awaiting retest keep their names: the unit is waiting, not in
    /// progress (Zack, 2026-12-08). An overdue unit says by how much ("12 days overdue").
    /// </summary>
    public static string StateText(WorkState state, DueItem due) => state switch
    {
        WorkState.Done => "Up to date",
        WorkState.Overdue => due.StateText,
        WorkState.DueSoon => due.StateText,
        WorkState.NotScheduled when due.State == DueState.Paused => UnitServiceStatus.OutOfService,
        _ => UnitWork.Text(state)
    };

    /// <summary>
    /// Reads the dashboard for the sites in <paramref name="visibleSiteIds"/> (null: every site, for administrators and
    /// physicists checking what clients see), narrowed to <paramref name="siteId"/> when one is picked. A <paramref name="viewer"/> (the
    /// signed-in account, or the one a preview shows) limited to some modalities gets its area only (Q77).
    /// </summary>
    public static ClientDashboardData Load(IReadOnlySet<int>? visibleSiteIds, int? siteId, DateTime today, User? viewer = null)
    {
        viewer ??= GlobalConfig.currentUser;
        today = today.Date;
        var sites = EquipmentManager.GetSites()
            .Where(s => s.SiteID is { } id && (visibleSiteIds is null || visibleSiteIds.Contains(id)))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var inScope = sites.Select(s => s.SiteID!.Value).Where(id => siteId is null || id == siteId).ToHashSet();
        var archived = SiteArchive.ForClient(visibleSiteIds);
        archived.Units.RemoveAll(u => !ClientAccess.InArea(viewer, u.Modality));   // Q77
        var names = archived.Sites.Select(s => (s.Name ?? string.Empty)[..^SiteArchive.NameSuffix.Length]).ToList();
        if (siteId is not null) archived.Units.RemoveAll(u => u.SiteID != siteId);
        if (inScope.Count == 0 && archived.Units.Count == 0) return ClientDashboardData.Empty with { Sites = sites, ArchivedSites = names };

        var siteNames = sites.ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        var units = EquipmentManager.GetUnits().Where(u => u.id is not null && u.SiteID is { } s && inScope.Contains(s) && ClientAccess.InArea(viewer, u.Modality)).ToList();
        var unitsById = units.ToDictionary(u => u.id!.Value);
        string SiteOf(Units u) => u.SiteID is { } s && siteNames.TryGetValue(s, out var n) ? n : string.Empty;

        var schedule = TestSchedule.GetSchedule(units.Where(u => !u.IsRetired), sites, today);   // retired units have no work to show
        var work = UnitWork.For(schedule);
        var visits = Visits(unitsById, inScope, siteNames, today, viewer);
        var followUps = FollowUps(unitsById, SiteOf);
        // Each unit's first planned visit (visits are in day order); a whole-site visit covers every unit of the site.
        var nextVisit = new Dictionary<int, DateTime>();
        foreach (var v in visits)
            foreach (var id in v.Units.Count == 0
                         ? units.Where(u => u.SiteID == v.SiteId).Select(u => u.id!.Value)
                         : v.Units.Select(u => u.id!.Value))
                nextVisit.TryAdd(id, v.Day);
        var followUpCounts = followUps.GroupBy(f => f.Unit.id!.Value).ToDictionary(g => g.Key, g => g.Count());

        var down = UnitDownMarks.Current(answeredSince: today.AddDays(-UnitDownMarks.AnswerDays));
        var rows = schedule.Select(item => new ClientUnitRow(item, work.GetValueOrDefault(item.Unit.id!.Value, WorkState.Done),
            nextVisit.TryGetValue(item.Unit.id!.Value, out var day) ? day : null,
            followUpCounts.GetValueOrDefault(item.Unit.id!.Value), down.GetValueOrDefault(item.Unit.id!.Value))).ToList();
        var sessions = CompleteSessions(unitsById, DashboardCharts.FirstMonth(today));
        // Q48: a client's own ratings on the reports of the visit they are about; staff read ratings on the site's Overview.
        var ratings = ClientAccess.IsClient(viewer) ? VisitRatings.Visible(viewer).ToLookup(r => (r.SiteId, r.VisitDate.Date)) : null;
        var reports = Reports(sessions, unitsById, SiteOf, today);
        if (archived.Units.Count > 0)
        {
            var past = archived.Units.Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var pastNames = archived.Sites.ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
            reports = reports.Concat(Reports(CompleteSessions(past, DashboardCharts.FirstMonth(today)), past, u => pastNames.GetValueOrDefault(u.SiteID ?? 0, string.Empty), today)
                .Select(r => r with { IsArchived = true })).OrderByDescending(r => r.TestDate).ThenByDescending(r => r.SessionId).ToList();
        }

        if (ratings is not null)
            reports = reports.Select(r => ratings[(r.Unit.SiteID!.Value, r.TestDate.Date)].FirstOrDefault() is { } rating ? r with { Rating = rating } : r).ToList();
        return new ClientDashboardData(sites, rows, visits, followUps, reports, Requests: ClientRequests.ForSites(inScope, viewer)) { ArchivedSites = names };
    }

    /// <summary>
    /// The At a glance charts for the same sites as <see cref="Load"/> (read only when that tab is opened, CDB-05).
    /// </summary>
    public static IReadOnlyList<DashboardChart> LoadCharts(IReadOnlySet<int>? visibleSiteIds, int? siteId, DateTime today, User? viewer = null)
    {
        viewer ??= GlobalConfig.currentUser;
        today = today.Date;
        var inScope = EquipmentManager.GetSites()
            .Where(s => s.SiteID is { } id && (visibleSiteIds is null || visibleSiteIds.Contains(id)) && (siteId is null || id == siteId))
            .Select(s => s.SiteID!.Value).ToHashSet();
        if (inScope.Count == 0) return [];
        var units = EquipmentManager.GetUnits().Where(u => u.id is not null && u.SiteID is { } s && inScope.Contains(s) && ClientAccess.InArea(viewer, u.Modality)).ToList();
        var unitsById = units.ToDictionary(u => u.id!.Value);
        var live = units.Where(u => !u.IsRetired).ToList();
        var schedule = TestSchedule.GetSchedule(live, EquipmentManager.GetSites().Where(s => s.SiteID is { } id && inScope.Contains(id)), today);
        var sessions = CompleteSessions(unitsById, DashboardCharts.FirstMonth(today));
        var followUps = FollowUps(unitsById, _ => string.Empty);
        var doseReports = DoseReports.ForSites(inScope, viewer).Where(r => r.ExamDate.Date >= DashboardCharts.FirstMonth(today)).ToList();
        return Charts(live, schedule, sessions, followUps, doseReports, today);
    }

    /// <summary>
    /// The charts a client sees, about its own units only: due states, due dates ahead, time since the last test, modalities,
    /// tests completed, their results, the told follow-ups and the dose reports. No QC, test equipment, shielding status or
    /// physicist workload: those are the practice's own work.
    /// </summary>
    private static IReadOnlyList<DashboardChart> Charts(IReadOnlyList<Units> units, IReadOnlyList<DueItem> schedule,
        IReadOnlyList<SessionRow> sessions, IReadOnlyList<ClientFollowUp> followUps, IReadOnlyList<DoseReport> doseReports, DateTime today)
    {
        static DashboardChart Yours(DashboardChart chart) =>
            chart.Note == "All units" ? chart with { Note = "Your units" } : chart;

        return new[]
        {
            Yours(DashboardCharts.DueStates(schedule.Select(i => i.State))),
            DashboardCharts.DueMonths(schedule.Select(i => i.NextDue), today),
            DashboardCharts.SinceLastTested(schedule.Where(i => i.State != DueState.NotScheduled).Select(i => i.LastTested), today),
            Yours(DashboardCharts.Modality(units)),
            DashboardCharts.CompletedPerMonth(DashboardCharts.CountByMonth(sessions.Select(s => s.TestDate)), today),
            DashboardCharts.OverallResults(sessions.Select(s => s.OverallResult)),
            DashboardCharts.FollowUps(followUps.Select(f => f.Severity)) with { Note = "Open follow-ups your sites were told about" },
            DashboardCharts.ExamTypes(doseReports.Select(r => r.ExamType)),
        };
    }

    // ------------------------------------------------------------------ reads

    private sealed record SessionRow(int Id, int UnitId, DateTime TestDate, string? OverallResult, bool IsSigned);

    /// <summary>The rows <paramref name="read"/> returns, or none when <paramref name="table"/> does not exist yet.</summary>
    private static List<T> Rows<T>(string table, Func<SqliteConnection, List<T>> read)
    {
        using var connection = Db.Open();
        return Db.TableExists(connection, table) ? read(connection) : new List<T>();
    }

    /// <summary>
    /// Open scheduled tasks linked to a unit or a site in scope, from today to <see cref="VisitDays"/> ahead, one visit per day
    /// and site. Tasks linked only by name are not counted: on a client installation a task's name never arrives.
    /// </summary>
    private static List<PlannedVisit> Visits(IReadOnlyDictionary<int, Units> units, IReadOnlySet<int> sites,
        IReadOnlyDictionary<int, string> siteNames, DateTime today, User? viewer)
    {
        var last = today.AddDays(VisitDays + 1);
        var area = ClientAccess.AreaRowsOf(viewer);
        var tasks = Rows("CalendarTasks", c => Db.Query(c, Db.HasColumn(c, "CalendarTasks", "UnitID")
                ? "SELECT StartAt, UnitID, SiteID, IsScheduled, IsCompleted, ID FROM CalendarTasks WHERE UnitID IS NOT NULL OR SiteID IS NOT NULL"
                : "SELECT StartAt, NULL, NULL, 1, IsCompleted, ID FROM CalendarTasks WHERE 0 = 1",
            r => (Start: r.Date(0), Unit: r.Int(1), Site: r.Int(2), Scheduled: r.Bool(3) ?? true, Completed: r.Bool(4) ?? false, Id: r.Int(5) ?? 0)));
        if (area is not null)   // Q77: a limited contact gets no visit to the whole site, as the sync service sends it none
            tasks = Rows("CalendarTasks", c => tasks.Where(t => area.Shows(c, "CalendarTasks", t.Id)).ToList());
        var visits = new List<(DateTime Day, int Site, Units? Unit, int Task)>();
        foreach (var task in tasks)
        {
            if (!IsPlannedVisit(task.Scheduled, task.Completed) || task.Start is not { } start) continue;
            if (start.Date < today || start.Date >= last) continue;
            if (task.Unit is { } unitId)
            {
                // A task for a unit outside the scope says nothing to this client, even when its site is in scope.
                if (units.TryGetValue(unitId, out var unit)) visits.Add((start.Date, unit.SiteID!.Value, unit, task.Id));
            }
            else if (task.Site is { } siteId && sites.Contains(siteId))
            {
                visits.Add((start.Date, siteId, null, task.Id));
            }
        }

        // The site's answers to these visits (BRD.17): the newest of a day's tasks is the visit's.
        var answers = VisitAnswers.Latest(visits.Select(v => v.Task));
        return visits.GroupBy(v => (v.Day, v.Site))
            .Select(g =>
            {
                // A whole-site task that day covers every unit: the visit lists none, which reads "Whole site".
                var whole = g.Any(v => v.Unit is null);
                var listed = whole
                    ? (IReadOnlyList<Units>)[]
                    : g.Select(v => v.Unit!).DistinctBy(u => u.id).OrderBy(u => Units.MakeModelLabel(u), StringComparer.CurrentCultureIgnoreCase).ToList();
                var taskIds = g.Select(v => v.Task).Distinct().ToList();
                return new PlannedVisit(g.Key.Day, g.Key.Site, siteNames.GetValueOrDefault(g.Key.Site, string.Empty), listed, taskIds,
                    VisitAnswers.NewestOf(answers, taskIds));
            })
            .OrderBy(v => v.Day).ThenBy(v => v.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Open follow-ups of units in scope that the site was told about and whose test session the client sees. Who is responsible
    /// and the resolution are never read.
    /// </summary>
    private static List<ClientFollowUp> FollowUps(IReadOnlyDictionary<int, Units> units, Func<Units, string> siteOf) =>
        Rows("TestIssues", c => Db.Query(c, $"""
                                            SELECT i.ID, i.TestName, i.Severity, i.OpenedDate, i.NotifiedDate, s.UnitID, s.Status,
                                                   {TestIssues.ResponseColumns}
                                            FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID
                                            WHERE i.ResolvedDate IS NULL AND i.VerificationID IS NULL
                                            ORDER BY i.OpenedDate, i.ID
                                            """,
                r => (Id: r.Int(0) ?? 0, Test: r.Str(1) ?? string.Empty, Severity: r.Str(2) ?? TestIssues.Major, Opened: r.Date(3),
                    Notified: r.Date(4), Unit: r.Int(5), Status: r.Str(6), Response: TestIssues.ReadResponse(r, 7))))
            .Where(f => IsToldFollowUp(f.Notified, f.Status) && f.Unit is { } u && units.ContainsKey(u))
            .Select(f => new ClientFollowUp(f.Id, f.Test, f.Severity, f.Opened ?? f.Notified!.Value, f.Notified!.Value, units[f.Unit!.Value],
                siteOf(units[f.Unit!.Value]), f.Response))
            .OrderBy(f => Array.IndexOf(new[] { TestIssues.Critical, TestIssues.Major, TestIssues.Minor }, f.Severity) is var i and >= 0 ? i : 3)
            .ThenBy(f => f.OpenedDate)
            .ToList();

    /// <summary>Complete test sessions of units in scope since <paramref name="from"/> (what a client installation holds).</summary>
    private static List<SessionRow> CompleteSessions(IReadOnlyDictionary<int, Units> units, DateTime from) =>
        Rows("TestSessions", c => Db.Query(c, "SELECT ID, UnitID, TestDate, OverallResult, SignedDate FROM TestSessions WHERE Status = $s",
                r => (Id: r.Int(0) ?? 0, Unit: r.Int(1), Date: r.Date(2), Result: r.Str(3), Signed: r.Str(4)),
                ("$s", TestSession.Complete)))
            .Where(s => s.Unit is { } u && units.ContainsKey(u) && s.Date is { } d && d.Date >= from)
            .Select(s => new SessionRow(s.Id, s.Unit!.Value, s.Date!.Value.Date, s.Result, !string.IsNullOrWhiteSpace(s.Signed)))
            .ToList();

    /// <summary>Signed reports of the last <see cref="ReportMonths"/> months, newest first, with their delivery dates.</summary>
    private static List<ClientReport> Reports(IReadOnlyList<SessionRow> sessions, IReadOnlyDictionary<int, Units> units,
        Func<Units, string> siteOf, DateTime today)
    {
        var from = today.AddMonths(-ReportMonths);
        using var connection = Db.Open();
        var deliveries = Db.TableExists(connection, "ReportDeliveries") ? ReportDeliveries.All() : new Dictionary<int, ReportDelivery>();
        return sessions.Where(s => s.IsSigned && s.TestDate >= from)
            .OrderByDescending(s => s.TestDate).ThenByDescending(s => s.Id)
            .Select(s =>
            {
                deliveries.TryGetValue(s.Id, out var delivery);
                return new ClientReport(s.Id, units[s.UnitId], siteOf(units[s.UnitId]), s.TestDate, s.OverallResult, delivery?.SentDate,
                    delivery?.AcknowledgedDate);
            })
            .ToList();
    }
}
