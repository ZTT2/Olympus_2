using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Messages;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>A planned visit that is due its reminder: the task, the site and when the visit starts.</summary>
public sealed record VisitReminderCandidate(int TaskId, int SiteId, string SiteName, DateTime Start);

/// <summary>
/// The visit reminder with a prep list (Q65). Two days before a planned visit the site gets an arrival notice in the visit's
/// conversation with what to have ready: rooms free (with the hours), the phantom out, the QC log, a contact on site. The site's
/// one-click Confirm or Ask to Move is the arrival notice's own (MSG.05) and the client dashboard's visit answer (VisitAnswers,
/// BRD.17, D325); who is emailed follows <c>SiteContacts.Receives</c> (Messages) through the email bridge. OFF by default, because
/// it writes to clients: a practice setting, switched on in Settings. One reminder per visit date (a visit moved to a new date
/// gets a new one), and none when an arrival notice was sent by hand. The prep list is the practice's default, a site's own list
/// or the visit's own list (the most specific wins). Rows live in the synced staff-only table <c>VisitReminders</c>.
/// </summary>
public static class VisitReminders
{
    public const string Table = "VisitReminders";
    public const string ScopePractice = "Practice", ScopeSite = "Site", ScopeVisit = "Visit";

    /// <summary>How many days before the visit the reminder goes.</summary>
    public const int DaysBefore = 2;

    /// <summary>The prep list when nothing was written.</summary>
    public static IReadOnlyList<string> DefaultPrep { get; } =
    [
        "The rooms free for testing, with the hours they are free",
        "The phantom and test tools out and ready",
        "The QC log for the period, to hand",
        "A contact on site who can let us in"
    ];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS VisitReminders (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  Scope  TEXT NOT NULL,
                                  SiteID  INTEGER,
                                  TaskID  INTEGER,
                                  Enabled  INTEGER NOT NULL DEFAULT 0,
                                  PrepList  TEXT,
                                  VisitDate  TEXT,
                                  SentAt  TEXT);
                              """);
    }

    private static List<string> Lines(string? text) =>
        (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.TrimStart('-', '*', ' ')).Where(l => l.Length > 0).ToList();

    private static string? Practice(string column) =>
        Db.Query($"SELECT {column} FROM VisitReminders WHERE Scope = 'Practice' ORDER BY ID LIMIT 1", r => r.IsDBNull(0) ? null : r.GetValue(0).ToString()).FirstOrDefault();

    /// <summary>Whether the practice sends visit reminders (OFF until someone switches it on).</summary>
    public static bool IsEnabled()
    {
        try
        {
            return Practice("Enabled") == "1";
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    /// <summary>The practice's default prep list (the built-in one until it is changed).</summary>
    public static IReadOnlyList<string> PracticePrep()
    {
        try
        {
            return Lines(Practice("PrepList")) is { Count: > 0 } lines ? lines : DefaultPrep;
        }
        catch (SqliteException)
        {
            return DefaultPrep;
        }
    }

    /// <summary>Switches the practice's visit reminders on or off, with its default prep list (staff who may edit).</summary>
    public static void SetPractice(bool enabled, IEnumerable<string>? prep)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        var text = string.Join("\n", (prep ?? []).Select(l => l.Trim()).Where(l => l.Length > 0));
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var id = Db.Query(tx, "SELECT ID FROM VisitReminders WHERE Scope = 'Practice' ORDER BY ID LIMIT 1", r => r.GetInt32(0)).FirstOrDefault();
        if (id == 0) Db.Execute(tx, "INSERT INTO VisitReminders (Scope, Enabled, PrepList) VALUES ('Practice', $e, $p)", ("$e", enabled ? 1 : 0), ("$p", text.Length == 0 ? null : text));
        else Db.Execute(tx, "UPDATE VisitReminders SET Enabled = $e, PrepList = $p WHERE ID = $id", ("$e", enabled ? 1 : 0), ("$p", text.Length == 0 ? null : text), ("$id", id));
        tx.Commit();
    }

    /// <summary>A site's own prep list, or null; a visit's own list, or null.</summary>
    public static IReadOnlyList<string>? PrepOf(string scope, int id)
    {
        try
        {
            var column = scope == ScopeSite ? "SiteID" : "TaskID";
            var text = Db.Query($"SELECT PrepList FROM VisitReminders WHERE Scope = $s AND {column} = $id ORDER BY ID DESC LIMIT 1", r => r.IsDBNull(0) ? null : r.GetString(0),
                ("$s", scope), ("$id", id)).FirstOrDefault();
            return Lines(text) is { Count: > 0 } lines ? lines : null;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>Sets (or, with an empty list, clears) a site's or a visit's own prep list.</summary>
    public static void SetPrep(string scope, int id, IEnumerable<string> prep)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        if (scope is not (ScopeSite or ScopeVisit)) throw new ArgumentException("A prep list belongs to a site or a visit.", nameof(scope));
        var column = scope == ScopeSite ? "SiteID" : "TaskID";
        var text = string.Join("\n", prep.Select(l => l.Trim()).Where(l => l.Length > 0));
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var row = Db.Query(tx, $"SELECT ID FROM VisitReminders WHERE Scope = $s AND {column} = $id ORDER BY ID LIMIT 1", r => r.GetInt32(0), ("$s", scope), ("$id", id)).FirstOrDefault();
        if (row == 0)
            Db.Execute(tx, $"INSERT INTO VisitReminders (Scope, {column}, Enabled, PrepList) VALUES ($s, $id, 0, $p)", ("$s", scope), ("$id", id), ("$p", text.Length == 0 ? null : text));
        else Db.Execute(tx, "UPDATE VisitReminders SET PrepList = $p WHERE ID = $row", ("$p", text.Length == 0 ? null : text), ("$row", row));
        tx.Commit();
    }

    /// <summary>The prep list a visit's reminder uses: the visit's own, else its site's, else the practice's.</summary>
    public static IReadOnlyList<string> PrepFor(int taskId, int siteId) => PrepOf(ScopeVisit, taskId) ?? PrepOf(ScopeSite, siteId) ?? PracticePrep();

    /// <summary>The reminder's text: the arrival notice for the visit, then "What to have ready" with the list.</summary>
    public static string Text(string siteName, DateTime start, IEnumerable<string> unitNames, IReadOnlyList<string> prep) =>
        ConversationLinks.ArrivalText(siteName, start, unitNames, hasTime: start.TimeOfDay != TimeSpan.Zero)
        + "\n\nWhat to have ready:\n" + string.Join("\n", prep.Select(l => "- " + l))
        + "\n\nPlease press Confirm if this suits you, or ask to move the visit.";

    /// <summary>The planned, open visits that start within <see cref="DaysBefore"/> days (and not before now), with no reminder sent for their date and no arrival notice yet.</summary>
    public static List<VisitReminderCandidate> Due(DateTime now)
    {
        List<VisitReminderCandidate> visits;
        try
        {
            visits = Db.Query($"""
                              SELECT t.ID, t.SiteID, COALESCE(s.SiteName, ''), t.StartAt FROM CalendarTasks t JOIN Sites s ON s.ID = t.SiteID
                              WHERE t.Kind = $kind AND t.IsScheduled = 1 AND t.IsCompleted = 0 AND t.SiteID IS NOT NULL AND {LiveRecords.Site("s")}
                              """, r => new VisitReminderCandidate(r.GetInt32(0), r.GetInt32(1), r.GetString(2),
                    DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)), ("$kind", TaskKinds.Store(TaskKind.Visit)));
        }
        catch (SqliteException)
        {
            return [];
        }

        return visits.Where(v => v.Start > now && v.Start.Date <= now.Date.AddDays(DaysBefore) && !WasSent(v.TaskId, v.Start) && ConversationLinks.ArrivalState(v.TaskId) is null).ToList();
    }

    private static bool WasSent(int taskId, DateTime start) =>
        Db.Query("SELECT COUNT(*) FROM VisitReminders WHERE Scope = 'Visit' AND TaskID = $t AND VisitDate = $d AND SentAt IS NOT NULL", r => r.GetInt32(0),
            ("$t", taskId), ("$d", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).FirstOrDefault() > 0;

    private static readonly object Gate = new();

    /// <summary>
    /// Sends every reminder that is due, when the practice switched them on and the signed-in account may write to clients. Returns
    /// how many went out. A visit is marked sent only after its notice was written, in the same run, so it is never sent twice.
    /// </summary>
    public static int SendDue(DateTime now, Func<VisitReminderCandidate, IReadOnlyList<string>>? unitNames = null)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser) || !IsEnabled()) return 0;
        var sent = 0;
        lock (Gate)
        {
            foreach (var visit in Due(now))
            {
                // Each visit on its own: one that cannot be written is logged and the others still go out (and are marked sent).
                try
                {
                    var units = unitNames?.Invoke(visit) ?? UnitNames(visit.TaskId);
                    var text = Text(visit.SiteName, visit.Start, units, PrepFor(visit.TaskId, visit.SiteId));
                    var day = visit.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    // The task's Uid and the day name the reminder: its message, its conversation and its marker get Uids worked out from them, and the notice and the
                    // marker are written in one transaction, so two computers that both send it write the same records (sync joins them) and never two.
                    var key = (Db.Query("SELECT Uid FROM CalendarTasks WHERE ID = $t", r => r.IsDBNull(0) ? null : r.GetString(0), ("$t", visit.TaskId)).FirstOrDefault() ?? visit.TaskId.ToString(CultureInfo.InvariantCulture)) + ":" + day;
                    ConversationLinks.SendArrivalNotice(visit.TaskId, visit.SiteId, $"Visit on {day}", text, now, key, transaction =>
                        Db.Execute(transaction, """
                                   INSERT OR IGNORE INTO VisitReminders (Scope, TaskID, SiteID, Enabled, VisitDate, SentAt, Uid) VALUES ('Visit', $t, $s, 0, $d, $at, $uid)
                                   """, ("$t", visit.TaskId), ("$s", visit.SiteId), ("$d", day), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)),
                            ("$uid", SyncUid.Deterministic("VisitReminders", key))));
                    sent++;
                }
                catch (Exception e) when (e is SqliteException or InvalidOperationException or ArgumentException)
                {
                    LogService.Warn($"The visit reminder of task {visit.TaskId} could not be written.", e);
                }
            }
        }

        return sent;
    }

    private static IReadOnlyList<string> UnitNames(int taskId)
    {
        var ids = CalendarTaskRepository.GetVisitUnits(taskId);
        if (ids.Count == 0) return [];
        return Db.Query($"SELECT TRIM(Make || ' ' || Model) FROM Units WHERE ID IN ({string.Join(",", ids)})", r => r.GetString(0));
    }
}
