using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Messages;

/// <summary>
/// What the context rail beside an open conversation shows (MSG.01, staff only): the site's open follow-ups, next planned visit
/// and last sent report, and, when the conversation is about one unit, that unit's context (shared block 10,
/// <see cref="UnitContextSummary"/>), and what changed on the site and its units in the last
/// <see cref="ConversationContext.ChangeDays"/> days (shared block 26, <see cref="ChangeFeed"/>).
/// </summary>
public sealed record ConversationContextSummary(
    int SiteId,
    int SiteOpenFollowUps,
    DateTime? SiteNextVisit,
    DateTime? SiteLastReport,
    int? UnitId,
    UnitContextSummary? Unit,
    IReadOnlyList<ChangeFeedLine>? Changes = null)
{
    /// <summary>The "What changed" lines, newest first (empty when nothing changed).</summary>
    public IReadOnlyList<string> ChangeLines => Changes?.Select(c => c.Text).ToList() ?? [];

    public bool HasChanges => Changes is { Count: > 0 };

    public string FollowUpsText => SiteOpenFollowUps == 0 ? "No open follow-ups" : SiteOpenFollowUps.Plural("open follow-up");

    public string NextVisitText => SiteNextVisit is { } day ? "Next visit: " + day.ToString("ddd d MMM", System.Globalization.CultureInfo.CurrentCulture)
        : "No visit planned";

    public string LastReportText => SiteLastReport is { } day ? "Last report sent: " + day.ToIsoDay() : "No report sent yet";
}

/// <summary>Reads a <see cref="ConversationContextSummary"/> (any thread; call it off the UI thread).</summary>
public static class ConversationContext
{
    /// <summary>How many days back the rail's "What changed" list reads.</summary>
    public const int ChangeDays = 30;

    /// <summary>At most this many "What changed" lines.</summary>
    public const int ChangeLimit = 10;

    /// <summary>The audit entity of a site (as <c>SiteAccess</c> and <c>EquipmentManager</c> write it).</summary>
    private const string SiteEntity = "Site";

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
        var records = Db.Query(connection, "SELECT ID, Make, Model, Room FROM Units WHERE SiteID = $s",
                r => new ChangeFeedRecord(UnitNotes.Entity, r.GetInt64(0).ToString(CultureInfo.InvariantCulture), UnitLabel(r.Str(1), r.Str(2), r.Str(3))),
                ("$s", siteId))
            .Prepend(new ChangeFeedRecord(SiteEntity, siteId.ToString(CultureInfo.InvariantCulture), "Site")).ToList();
        var changes = ChangeFeed.Read(records, day.AddDays(-ChangeDays).ToUniversalTime(), limit: ChangeLimit);
        return new ConversationContextSummary(siteId, openFollowUps, nextVisit, lastReport, unitId, unit, changes);
    }

    /// <summary>"GE Optima (room 3)": the label of a unit's line in "What changed".</summary>
    private static string UnitLabel(string? make, string? model, string? room) =>
        string.Join(" ", new[] { make, model }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim())).TextOr("Unit")
        + (string.IsNullOrWhiteSpace(room) ? "" : $" (room {room.Trim()})");
}
