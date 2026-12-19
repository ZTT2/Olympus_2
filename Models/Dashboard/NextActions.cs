using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dashboard;

/// <summary>What a Do next line is about; it decides what its button opens (DSH.06).</summary>
public enum NextActionKind
{
    ClientRequest,
    VisitReadiness,
    RegulatoryDeadline,
    Review,
    ReportToSign,
    StaleDraft,
    ApproveTasks,
    OverdueSite,
    OverloadedWeek,
    WaitingOnSite,
    Compliance,

    /// <summary>A key, badge or fob of a site that is past its due-back day (B3.01).</summary>
    KeyOverdue,

    /// <summary>A unit that its site marked down or back in use (Q76).</summary>
    UnitDown
}

/// <summary>
/// One line of Do next (DSH.06): what to do, why now, how urgent (its score and tone), the button's words and the record it opens
/// (<see cref="Id"/> by kind: request, review session, draft session, follow-up; <see cref="SiteId"/>, <see cref="UnitId"/>, <see cref="Day"/>).
/// </summary>
public sealed record NextAction(NextActionKind Kind, string Title, string Reason, double Score, string ActionText, int? Id = null,
    int? SiteId = null, int? UnitId = null, DateTime? Day = null)
{
    /// <summary>Bad from <see cref="NextActions.UrgentScore"/>, Warn from <see cref="NextActions.SoonScore"/>, Info below.</summary>
    public string Tone => Score >= NextActions.UrgentScore ? "Bad" : Score >= NextActions.SoonScore ? "Warn" : "Info";

    /// <summary>The pill's word for the kind: Request, Visit, Deadline, Review, Sign, Draft, Approve, Overdue, Week, Waiting.</summary>
    public string KindText => Kind switch
    {
        NextActionKind.ClientRequest => "Request",
        NextActionKind.VisitReadiness => "Visit",
        NextActionKind.RegulatoryDeadline => "Deadline",
        NextActionKind.Review => "Review",
        NextActionKind.ReportToSign => "Sign",
        NextActionKind.StaleDraft => "Draft",
        NextActionKind.ApproveTasks => "Approve",
        NextActionKind.OverdueSite => "Overdue",
        NextActionKind.OverloadedWeek => "Week",
        NextActionKind.Compliance => "Compliance",
        NextActionKind.UnitDown => "Unit",
        NextActionKind.KeyOverdue => "Key",
        _ => "Waiting"
    };

    public string AccessibleName => $"{Title}: {Reason}. {ActionText}.";
}

/// <summary>
/// The Next best actions queue (DSH.06): one ranked list mixing what waits on the physicist from every card of the page (client
/// requests, visit readiness problems, regulatory deadlines, reviews, unsigned reports, stale drafts, tasks to approve, overdue sites,
/// overloaded weeks, follow-ups waiting long on a site), each with its reason and a one-click action. Each kind has a base score; the
/// age or size of the item adds to it; the list is the highest scores first. Pure.
/// </summary>
public static class NextActions
{
    public const double UrgentScore = 80, SoonScore = 50;

    /// <summary>Lines shown before Show all.</summary>
    public const int Shown = 6;

    /// <summary>The candidates, highest score first (the title breaks ties), one line per kind and record.</summary>
    public static IReadOnlyList<NextAction> Rank(IEnumerable<NextAction> candidates) =>
        candidates.GroupBy(a => (a.Kind, a.Id, a.SiteId, a.UnitId, a.Day)).Select(g => g.MaxBy(a => a.Score)!)
            .OrderByDescending(a => a.Score).ThenBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    private static string Days(int days) => days switch { 0 => "today", 1 => "1 day", _ => $"{days} days" };

    public static NextAction ClientRequest(int requestId, string title, string site, int daysWaiting, int? siteId) =>
        new(NextActionKind.ClientRequest, "Answer the request: " + title, $"{site}, waiting {Days(daysWaiting)}", 90 + Math.Min(daysWaiting, 30),
            "Open", requestId, siteId);

    public static NextAction UnitDown(int markId, string title, string site, int daysWaiting, int? siteId, int? unitId) =>
        new(NextActionKind.UnitDown, title, $"{site}, waiting {Days(daysWaiting)}", 100 + Math.Min(daysWaiting, 30), "Answer…", markId, siteId, unitId);

    /// <summary>A key or badge past its due-back day (B3.01): the title names it and who has it, the line opens the site.</summary>
    public static NextAction KeyOverdue(int keyId, string label, string? holder, string site, int daysOverdue, int siteId) =>
        new(NextActionKind.KeyOverdue, $"Get back the {label}", $"{site}, with {(string.IsNullOrWhiteSpace(holder) ? "someone" : holder)}, {Days(daysOverdue)} overdue",
            50 + Math.Min(daysOverdue * 2, 25), "Open Site", keyId, siteId);

    public static NextAction Readiness(UpcomingVisit visit, ReadinessLine line, DateTime today)
    {
        var daysAway = Math.Max(0, (visit.StartAt.Date - today.Date).Days);
        return new NextAction(NextActionKind.VisitReadiness, $"Before the {visit.WhenText(today)} visit: {line.Text}", visit.SiteName,
            (line.Tone == "Bad" ? 85 : 60) + Math.Max(0, VisitReadiness.DaysAhead - daysAway), "Open Site", visit.TaskId, visit.SiteId);
    }

    /// <summary>The Compliance page has things to look at: counts only, no names or doses (QoL D4).</summary>
    public static NextAction Compliance(Models.Compliance.ComplianceAttention attention) =>
        new(NextActionKind.Compliance, $"Compliance: {attention.Total} to look at", attention.Text, 55, "Open Compliance");

    public static NextAction Regulatory(RegulatoryDeadline deadline) =>
        new(NextActionKind.RegulatoryDeadline, $"Regulatory: {deadline.Text}", deadline.DaysLeft < 0 ? $"{-deadline.DaysLeft} days late" : $"due in {Days(deadline.DaysLeft)}",
            80 + Math.Max(0, RegulatoryClock.SoonDays - deadline.DaysLeft), "Open Site", deadline.DocumentId, deadline.SiteId, deadline.UnitId);

    public static NextAction Review(int sessionId, string unit, int daysWaiting, int? siteId, int unitId) =>
        new(NextActionKind.Review, "Review the test: " + unit, $"asked {Days(daysWaiting)} ago", 70 + Math.Min(daysWaiting, 20), "Review",
            sessionId, siteId, unitId);

    public static NextAction ReportToSign(WaitingReport report, int targetDays) =>
        new(NextActionKind.ReportToSign, "Sign the report: " + report.UnitLabel,
            $"{report.SiteName}, {report.DaysWaiting} d since the visit (target {targetDays} d)", 60 + Math.Min(report.DaysWaiting - targetDays, 20),
            "Sign…", report.SessionId, report.SiteId, report.UnitId);

    public static NextAction StaleDraft(int sessionId, string unit, string? site, int daysSinceEdit, int? siteId, int unitId) =>
        new(NextActionKind.StaleDraft, "Finish the draft: " + unit, $"{site}, last edited {Days(daysSinceEdit)} ago", 55 + Math.Min(daysSinceEdit / 2, 20),
            "Open Draft", sessionId, siteId, unitId);

    public static NextAction ApproveTasks(int count) =>
        new(NextActionKind.ApproveTasks, $"Approve {count.Plural("finished task")}", "they wait for an administrator", 50 + Math.Min(count, 20),
            "Open Boards");

    public static NextAction OverdueSite(int siteId, string site, int overdue) =>
        new(NextActionKind.OverdueSite, "Plan a visit: " + site, $"{overdue.Plural("unit")} overdue", 40 + Math.Min(overdue, 30), "Open Site",
            SiteId: siteId);

    public static NextAction OverloadedWeek(WeekCapacity week) =>
        new(NextActionKind.OverloadedWeek, "Plan the week of " + week.WeekStart.ToString("d MMM", CultureInfo.CurrentCulture),
            $"{week.OverBy.Plural("unit")} more due than the team can test", 35 + Math.Min(week.OverBy, 20), "Open Boards", Day: week.WeekStart);

    public static NextAction WaitingOnSite(SiteWaitingItem item, string unit, string? site) =>
        new(NextActionKind.WaitingOnSite, $"Chase {(string.IsNullOrWhiteSpace(site) ? "the site" : site)}: {unit}",
            $"{item.Reason}, {Days(item.DaysWaiting)}", 30 + Math.Min(item.DaysWaiting / 10, 15), "Open Follow-up", item.Issue.Id, null, item.Issue.UnitId);
}
