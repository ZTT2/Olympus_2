using System;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Messages;

/// <summary>
/// What the context rail beside an open conversation shows (MSG.01, staff only): the site's open follow-ups, next planned visit
/// and last sent report, and, when the conversation is about one unit, that unit's context (shared block 10,
/// <see cref="UnitContextSummary"/>). The "what changed since" part waits for the Dashboard change feed (shared block 26).
/// </summary>
public sealed record ConversationContextSummary(
    int SiteId,
    int SiteOpenFollowUps,
    DateTime? SiteNextVisit,
    DateTime? SiteLastReport,
    int? UnitId,
    UnitContextSummary? Unit)
{
    public string FollowUpsText => SiteOpenFollowUps == 0 ? "No open follow-ups" : SiteOpenFollowUps.Plural("open follow-up");

    public string NextVisitText => SiteNextVisit is { } day ? "Next visit: " + day.ToString("ddd d MMM", System.Globalization.CultureInfo.CurrentCulture)
        : "No visit planned";

    public string LastReportText => SiteLastReport is { } day ? "Last report sent: " + day.ToIsoDay() : "No report sent yet";
}

/// <summary>Reads a <see cref="ConversationContextSummary"/> (any thread; call it off the UI thread).</summary>
public static class ConversationContext
{
    public static ConversationContextSummary Read(int siteId, int? unitId, DateTime today)
    {
        var day = today.Date;
        using var connection = Db.Open();
        var openFollowUps = (int)Db.ScalarLong(connection, """
            SELECT COUNT(*) FROM TestIssues i
            JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL JOIN Units u ON u.ID = s.UnitID
            WHERE u.SiteID = $s AND i.ResolvedDate IS NULL
            """, ("$s", siteId));
        DateTime? nextVisit = null;
        if (Db.TableExists(connection, "CalendarTasks"))
            nextVisit = Db.Query(connection, $"""
                SELECT MIN(t.StartAt) FROM CalendarTasks t
                WHERE (t.SiteID = $s OR t.UnitID IN (SELECT ID FROM Units WHERE SiteID = $s)) AND t.StartAt >= $day
                  AND {CalendarTaskRepository.OnCalendarSql}
                """, r => r.Date(0), ("$s", siteId), ("$day", day)).FirstOrDefault();
        DateTime? lastReport = null;
        if (Db.TableExists(connection, "ReportDeliveries"))
            lastReport = Db.Query(connection, """
                SELECT MAX(d.SentDate) FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID JOIN Units u ON u.ID = s.UnitID
                WHERE u.SiteID = $s
                """, r => r.Date(0), ("$s", siteId)).FirstOrDefault();
        var unit = unitId is { } id ? UnitContext.Read(id, today: day) : null;
        return new ConversationContextSummary(siteId, openFollowUps, nextVisit, lastReport, unitId, unit);
    }
}
