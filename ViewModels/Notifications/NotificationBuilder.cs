using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>
/// Builds the notification centre's items from what <see cref="NotificationSources"/> read (pure: no database, no clock). The
/// units, calibrations, follow-ups and site documents take their texts from the Dashboard's worklist rows (<see cref="WorkItem"/>),
/// so both say the same thing.
/// </summary>
public static class NotificationBuilder
{
    /// <summary>Units due within this many days are listed (the Dashboard's "Due soon" reaches further).</summary>
    public const int UnitDueDays = 7;

    /// <summary>Every notification, grouped by kind in <see cref="NotificationKind"/> order, newest first in each group.</summary>
    public static IReadOnlyList<NotificationItem> Build(NotificationSources sources, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var today = now.Date;
        var items = new List<NotificationItem>();
        if (sources.Mail is { } mail) items.AddRange(MessageNotifications.Build(mail, now));
        items.AddRange(DownMarks(sources));
        items.AddRange(EngineerAnswers(sources));
        items.AddRange(Units(sources, today));
        items.AddRange(sources.Calibrations.Select(c =>
        {
            var row = WorkItem.For(c);
            return new NotificationItem(NotificationKind.Calibration,
                $"calibration:{c.Instrument.Id}:{c.State}:{Day(c.Instrument.CalibrationDue)}", row.Title, row.Detail, row.StateText,
                row.IsFail, c.Instrument.CalibrationDue ?? today, row.Destination);
        }));
        items.AddRange(FollowUps(sources, today));
        items.AddRange(sources.Documents.Select(d =>
        {
            var row = WorkItem.For(d);
            return new NotificationItem(NotificationKind.SiteDocument,
                $"document:{d.Document.Id}:{d.State}:{Day(d.Document.ExpiryDate)}", row.Title, row.Detail, row.StateText,
                row.IsFail, d.Document.ExpiryDate ?? today, row.Destination);
        }));
        items.AddRange(AgreementRenewals.Items(sources.Agreements, today));
        items.AddRange(Tasks(sources, now));
        // Q8: the account's own reminders, due now; each is its own notice, keyed by the reminder
        items.AddRange(sources.Reminders.Select(r => new NotificationItem(NotificationKind.Reminder, $"reminder:{r.Id}", r.Text,
            string.Join(" · ", new[] { r.KindLabel, r.Where }.Where(p => !string.IsNullOrWhiteSpace(p))), "Reminder", false, r.DueLocal,
            r.Destination ?? new DashboardDestination(ApplicationPageNames.Dashboard))));
        // Q22: changes by others at watched units and sites; one notice per change
        items.AddRange(sources.Watched.Select(w => new NotificationItem(NotificationKind.Watch, w.Key, w.Title, w.Detail, w.StateText, false, w.When,
            w.Destination)));
        items.AddRange(Mentions(sources));
        items.AddRange(NotificationCover.MentionItems(sources));
        items.AddRange(CbtAnswers(sources));
        items.AddRange(sources.QcFailures.Select(f =>
        {
            var unit = sources.Units.GetValueOrDefault(f.Record.UnitId);
            var performed = f.Record.Performed.ToString("d", CultureInfo.CurrentCulture);
            var detail = unit is null ? performed : $"{ExportService.UnitLabel(unit)} · {performed}";
            return new NotificationItem(NotificationKind.QcOutOfLimit, $"qc:{f.Record.Id}", f.CheckName, detail, "Out of limit", true,
                f.Record.Performed, new DashboardDestination(ApplicationPageNames.QualityControl));
        }));
        // QC.03: a daily check missed three working days running; a new missed day makes it unread again.
        items.AddRange(sources.QcStreaks.Select(s =>
        {
            var unit = sources.Units.GetValueOrDefault(s.UnitId);
            var text = QcMissedStreaks.Text(s);
            return new NotificationItem(NotificationKind.QcMissedStreak, $"qcstreak:{s.CheckId}:{s.Days}:{Day(s.Since)}", s.CheckName,
                unit is null ? text : $"{ExportService.UnitLabel(unit)} · {text}", "Missed", false, today,
                new DashboardDestination(ApplicationPageNames.QualityControl));
        }));
        // QC.12: last week's digest of each site, once a week; Open shows the QC page, where Weekly Digest… prints it.
        items.AddRange(sources.QcDigests.Select(d => new NotificationItem(NotificationKind.QcWeeklyDigest,
            $"qcdigest:{d.SiteId}:{Day(d.WeekStart)}", $"Weekly QC digest · {d.SiteName}", d.Summary, "Ready to print",
            false, d.WeekEnd, new DashboardDestination(ApplicationPageNames.QualityControl))));
        if (LostMoveNotice(sources.LostMoves, now) is { } lost) items.Add(lost);
        if (sources.Compliance.Total > 0)
            items.Add(new NotificationItem(NotificationKind.Compliance, $"compliance:{sources.Compliance.Text}", $"Compliance: {sources.Compliance.Total} to look at", sources.Compliance.Text, "Needs review", false, now,
                new DashboardDestination(ApplicationPageNames.Compliance), sources.Compliance.Total));
        items.AddRange(LoneWorkers(sources, now));
        if (sources.SyncConflicts > 0)
            items.Add(new NotificationItem(NotificationKind.SyncConflict, $"sync:{sources.SyncConflicts}",
                sources.SyncConflicts.Plural("sync conflict"), "Review them in the sync status at the foot of the sidebar",
                "Needs review", false, now, null, sources.SyncConflicts));

        return items.OrderBy(i => i.Kind).ThenByDescending(i => i.When).ThenBy(i => i.Title, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>
    /// Lone-worker check-ins that ran out (B3.02). The person is asked to check out; the buddy is told that the person has not, with the place and the time they gave. Each is
    /// keyed by its expected end, so adding time and running out again is unread again.
    /// </summary>
    private static IEnumerable<NotificationItem> LoneWorkers(NotificationSources sources, DateTime now)
    {
        foreach (var check in sources.LoneWorkers)
        {
            var key = $"lone:{check.Id}:{check.ExpectedEndUtc:yyyyMMddHHmm}";
            var destination = new DashboardDestination(ApplicationPageNames.Dashboard);
            yield return check.UserId == sources.ForUserId
                ? new NotificationItem(NotificationKind.LoneWorker, key, "Check out: your lone-worker time has run out", $"{check.Place} · you expected to be out by {check.ExpectedText}. Your buddy {check.BuddyName} is told.",
                    "Overdue", true, check.ExpectedEndLocal, destination)
                : new NotificationItem(NotificationKind.LoneWorker, key, $"{check.UserName} has not checked out", $"{check.Place} · expected out by {check.ExpectedText}. Try to reach them.",
                    "Not checked out", true, check.ExpectedEndLocal, destination);
        }
    }

    /// <summary>One notice for every moved visit or task that another computer's change put elsewhere (Q15), with where each one is now.</summary>
    private static NotificationItem? LostMoveNotice(IReadOnlyList<Services.Sync.LostMove> lost, DateTime now)
    {
        if (lost.Count == 0) return null;
        var names = string.Join(", ", lost.Select(m => $"{m.Name} ({Models.Planning.PlanningText.Day(m.StartAt)}, {m.Person})"));
        var what = lost.All(m => m.IsVisit) ? "visit" : "task";
        return new NotificationItem(NotificationKind.SyncConflict, "lostmoves:" + string.Join(",", lost.Select(m => m.ConflictUid).Order(StringComparer.Ordinal)),
            $"{lost.Count.Plural(what)} did not move", $"Another computer changed {(lost.Count == 1 ? "it" : "them")} later: {names}. The messages drafted for the sites may show the wrong date.",
            "Check the date", true, now, new DashboardDestination(ApplicationPageNames.Boards));
    }

    /// <summary>Units that their site marked (Q76), for the physicist the site's other notices go to; a new mark is unread again.</summary>
    private static IEnumerable<NotificationItem> DownMarks(NotificationSources sources)
    {
        if (sources.Mail is not { IsClient: false } mail) yield break;
        foreach (var down in sources.DownMarks.Where(d => d.NeedsAnswer))
        {
            if (sources.Units.GetValueOrDefault(down.Mark.UnitId) is not { id: { } unitId, SiteID: { } siteId } unit || !mail.IsForMe(siteId)) continue;
            yield return new NotificationItem(NotificationKind.UnitDown, $"down:{down.Mark.Id}", Olympus_2.Models.Units.MakeModelLabel(unit), $"{mail.SiteName(siteId)} · {down.Mark.Text}",
                down.Short, down.State == UnitDownState.ReportedDown, down.Mark.MarkedDate, DashboardDestination.Hub(SiteWorkspaceRequest.Unit(siteId, unitId)));
        }
    }

    /// <summary>
    /// Answers of service engineers (Q91), for every staff account, so one is not missed while the person who asked is away. The name and the
    /// text in it are from outside: the bell shows them as plain text.
    /// </summary>
    private static IEnumerable<NotificationItem> EngineerAnswers(NotificationSources sources) => sources.EngineerAnswers.Where(a => a.IssueId != 0).Select(a =>
        new NotificationItem(NotificationKind.EngineerAnswer, $"engineer:{a.Id}", a.FollowUp, $"{a.UnitLabel} · {a.Who}", "Not checked", false, a.Received,
            a.SiteId > 0 && a.UnitId > 0 ? DashboardDestination.Hub(SiteWorkspaceRequest.FollowUp(a.SiteId, a.UnitId, a.IssueId)) : new DashboardDestination(ApplicationPageNames.FollowUps)));

    /// <summary>Overdue (or never tested) units, and units due within <see cref="UnitDueDays"/> days; Open shows the unit's Test Results.</summary>
    private static IEnumerable<NotificationItem> Units(NotificationSources sources, DateTime today)
    {
        foreach (var due in sources.Schedule)
        {
            var kind = due.IsOverdue ? NotificationKind.UnitOverdue
                : due.IsDueSoon && due.DaysUntilDue <= UnitDueDays ? NotificationKind.UnitDueThisWeek
                : (NotificationKind?)null;
            if (kind is null) continue;
            var row = WorkItem.For(due);
            yield return new NotificationItem(kind.Value, $"unit:{kind}:{due.Unit.id}:{Day(due.NextDue)}", row.Title, NotificationCover.Mark(row.Detail, sources.Cover.MarkFor(due.Unit.Owner)),
                row.StateText, row.IsFail, due.NextDue ?? today, UnitDestination(due.Unit));
        }
    }

    /// <summary>Open follow-ups that are escalated (site not told, or Critical and open too long); Open goes to Follow-ups.</summary>
    private static IEnumerable<NotificationItem> FollowUps(NotificationSources sources, DateTime today)
    {
        foreach (var issue in sources.FollowUps)
        {
            var unit = sources.Units.GetValueOrDefault(issue.UnitId);
            var row = WorkItem.For(issue, unit, today);
            if (row.Escalation is not { } escalation) continue;
            var destination = unit?.SiteID is { } siteId
                ? DashboardDestination.Hub(SiteWorkspaceRequest.FollowUp(siteId, issue.UnitId, issue.Id))
                : row.Destination;
            yield return new NotificationItem(NotificationKind.FollowUp,
                $"followup:{issue.Id}:{(escalation.SiteNotTold ? "nottold" : "")}{(escalation.CriticalOpenTooLong ? "critical" : "")}",
                row.Title, NotificationCover.Mark(row.Detail, sources.Cover.MarkFor(unit?.Owner)), row.StateText, true, issue.OpenedDate, destination);
        }
    }

    /// <summary>
    /// Where a unit's notification opens (DSH-18, as the Dashboard's rows, DSH-07): the unit on its Overview in the Site Workspace;
    /// the Equipment Manager's Test Results for a unit with no site.
    /// </summary>
    private static DashboardDestination UnitDestination(Units unit) =>
        unit is { SiteID: { } siteId, id: { } unitId }
            ? DashboardDestination.Hub(SiteWorkspaceRequest.Unit(siteId, unitId, WorkspaceTabKind.Overview))
            : new DashboardDestination(ApplicationPageNames.EquipmentManager, unit.SiteID, unit.id, DashboardDestination.TestResultsTab);

    /// <summary>The account's scheduled tasks not completed that end by the end of today (overdue ones too); Open goes to the Dashboard.</summary>
    private static IEnumerable<NotificationItem> Tasks(NotificationSources sources, DateTime now)
    {
        var endOfToday = now.Date.AddDays(1);
        foreach (var task in sources.MyTasks.Where(t => t.IsScheduled && !t.IsCompleted && t.EndAt <= endOfToday))
        {
            var overdue = task.EndAt < now;
            var when = task.StartAt.Date == now.Date ? "Today" : task.StartAt.ToString("d", CultureInfo.CurrentCulture);
            var detail = string.Join(" · ", new[] { task.CoverMark, when, task.ScheduleText, task.LinkText }.Where(p => !string.IsNullOrWhiteSpace(p)));
            yield return new NotificationItem(NotificationKind.Task, $"task:{task.Id}:{Day(task.EndAt)}:{(overdue ? "overdue" : "today")}",
                task.Name, detail, overdue ? "Overdue" : "Due today", overdue, task.EndAt,
                new DashboardDestination(ApplicationPageNames.Dashboard));
        }
    }

    /// <summary>
    /// Comments that mention the account (shared block #2): one notice per comment, keyed by the comment, so each is read once.
    /// Open goes to the page of the record the comment is on (a board task: the Boards page).
    /// </summary>
    private static IEnumerable<NotificationItem> Mentions(NotificationSources sources)
    {
        foreach (var comment in sources.Mentions ?? Array.Empty<Models.Records.RecordComment>())
        {
            var body = comment.Body.Length > 120 ? comment.Body[..120] + "…" : comment.Body;
            yield return new NotificationItem(NotificationKind.Mention, $"mention:{comment.Id}", $"{comment.AuthorName} mentioned you",
                body, "Mention", false, comment.CreatedAt, MentionDestination(comment.Entity, comment.EntityId));
        }
    }

    /// <summary>
    /// Answers to the account's CBT questions (CBT.11): one notice per answer, keyed by the comment, so each is read once; a comment
    /// that also mentions the account shows once, as the mention. Open goes to the CBT page.
    /// </summary>
    private static IEnumerable<NotificationItem> CbtAnswers(NotificationSources sources)
    {
        var mentioned = (sources.Mentions ?? Array.Empty<Models.Records.RecordComment>()).Select(m => m.Id).ToHashSet();
        foreach (var comment in sources.CbtAnswers.Where(c => !mentioned.Contains(c.Id)))
        {
            var body = comment.Body.Length > 120 ? comment.Body[..120] + "…" : comment.Body;
            yield return new NotificationItem(NotificationKind.Mention, $"mention:{comment.Id}", $"{comment.AuthorName} answered your CBT question",
                body, "Mention", false, comment.CreatedAt, new DashboardDestination(ApplicationPageNames.Cbt));
        }
    }


    /// <summary>
    /// Where a mention opens: a staff note opens its Messages row (MSG.02), a team channel post the Messages page (MSG.07), a board
    /// task the Boards page; the Dashboard for an entity without a page yet.
    /// </summary>
    internal static DashboardDestination MentionDestination(string entity, int entityId) => entity switch
    {
        Models.Boards.TaskLabels.Entity => new DashboardDestination(ApplicationPageNames.Boards),
        "Conversation" => DashboardDestination.Conversation(Models.Messages.ConversationList.MessageKey(entityId)),
        "ClientRequest" => DashboardDestination.Conversation(Models.Messages.ConversationList.RequestKey(entityId)),
        "TestIssue" => DashboardDestination.Conversation(Models.Messages.ConversationList.FollowUpKey(entityId)),
        Models.Messages.TeamChannels.Entity => new DashboardDestination(ApplicationPageNames.Messages),
        Models.Cbt.CbtLibrary.Entity => new DashboardDestination(ApplicationPageNames.Cbt),
        _ => new DashboardDestination(ApplicationPageNames.Dashboard)
    };

    private static string Day(DateTime? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "none";
}
