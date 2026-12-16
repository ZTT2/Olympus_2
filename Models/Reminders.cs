using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Models;

/// <summary>The kinds of record a reminder can point at (QoL Q8); each is stored by name with the record's sync Uid.</summary>
public enum ReminderKind
{
    Unit,
    Site,
    Test,
    FollowUp,
    Document,
    Task
}

/// <summary>One reminder of an account (table <c>Reminders</c>).</summary>
public sealed record Reminder(int Id, int UserId, ReminderKind Kind, string RecordUid, string Text, DateTime DueAtUtc, DateTime? DoneAtUtc)
{
    public bool IsDone => DoneAtUtc is not null;

    /// <summary>When it is due, in local time.</summary>
    public DateTime DueLocal => DateTime.SpecifyKind(DueAtUtc, DateTimeKind.Utc).ToLocalTime();
}

/// <summary>A due reminder as the bell shows it: what to remember, where it points, and the record's name.</summary>
public sealed record ReminderNotice(int Id, string Text, string KindLabel, string Where, DateTime DueLocal, DashboardDestination? Destination);

/// <summary>
/// Remind me (Q8): a line of text on any unit, site, test, follow-up, document or board task that comes back in the bell at a time.
/// Own rows only, like <c>CbtSaved</c>: a reminder is read, written and synced for its account alone (staff; client accounts have
/// none), so it follows the person to their other computers. A reminder is done when its bell item is opened or dismissed.
/// </summary>
public static class Reminders
{
    public const string Table = "Reminders";

    /// <summary>The longest reminder text kept.</summary>
    public const int MaxLength = 300;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS Reminders (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  UserID  INTEGER NOT NULL,
                                  RecordKind  TEXT NOT NULL,
                                  RecordUid  TEXT NOT NULL,
                                  Text  TEXT NOT NULL,
                                  DueAt  TEXT NOT NULL,
                                  DoneAt  TEXT,
                                  CreatedAt  TEXT NOT NULL);
                              CREATE INDEX IF NOT EXISTS IX_Reminders_User ON Reminders(UserID, DoneAt);
                              """);
    }

    /// <summary>What the dialog offers: tomorrow and next week at the start of the work day (08:00).</summary>
    public static DateTime Tomorrow(DateTime now) => NextWeekday(now) + TimeSpan.FromHours(8);

    /// <summary>Next Monday, 08:00 ("Next week").</summary>
    public static DateTime NextWeek(DateTime now)
    {
        var day = now.Date.AddDays(1);
        while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
        return day + TimeSpan.FromHours(8);
    }

    private static DateTime NextWeekday(DateTime now)
    {
        var day = now.Date.AddDays(1);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return day;
    }

    /// <summary>A typed date ("fri", "in 3 days", "2026-12-20") at 08:00, or null when it is not a date (the plain-word dates of <see cref="DateWords"/>).</summary>
    public static DateTime? ParseDay(string? text, DateTime now) => ParseDate(text, now) is { } day ? day + TimeSpan.FromHours(8) : null;

    /// <summary>A day typed as 2026-12-20 or in plain words (<see cref="DateWords"/>), without a time; null when it is not a date.</summary>
    public static DateTime? ParseDate(string? text, DateTime now) =>
        DateTime.TryParseExact(text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso) ? iso.Date
        : DateWords.TryParse(text, now, CultureInfo.CurrentCulture, out var day) ? day.Date
        : null;

    /// <summary>What problem stops a reminder with this text and time, or null.</summary>
    public static string? Problem(string? text, DateTime? dueLocal, DateTime now) =>
        string.IsNullOrWhiteSpace(text) ? "Enter what to remember."
        : text.Trim().Length > MaxLength ? $"Keep the text to {MaxLength} characters."
        : dueLocal is null ? "Choose when, or type a date."
        : dueLocal.Value <= now ? "Choose a time in the future."
        : null;

    /// <summary>Adds a reminder for the signed-in account (<paramref name="userId"/> must be it). Throws for another account.</summary>
    public static int Add(int userId, ReminderKind kind, string recordUid, string text, DateTime dueLocal)
    {
        if (GlobalConfig.currentUser?.UserId != userId || ClientAccess.IsClient(GlobalConfig.currentUser))
            throw new UnauthorizedAccessException("A reminder can be added only for the signed-in staff account.");
        if (string.IsNullOrWhiteSpace(recordUid)) throw new ArgumentException("The record has no sync identity yet.", nameof(recordUid));
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        Db.Execute(tx, "INSERT INTO Reminders (UserID, RecordKind, RecordUid, Text, DueAt, CreatedAt) VALUES ($u, $k, $r, $t, $d, $now)",
            ("$u", userId), ("$k", kind.ToString()), ("$r", recordUid), ("$t", text.Trim()), ("$d", Iso(dueLocal.ToUniversalTime())), ("$now", Iso(DateTime.UtcNow)));
        var id = Db.Query(tx, "SELECT last_insert_rowid()", r => r.GetInt32(0)).First();
        tx.Commit();
        return id;
    }

    private static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);

    private static Reminder Read(SqliteDataReader r) =>
        new(r.GetInt32(0), r.GetInt32(1), Enum.TryParse<ReminderKind>(r.GetString(2), out var k) ? k : ReminderKind.Site, r.GetString(3), r.GetString(4),
            DateTime.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime(),
            r.IsDBNull(6) ? null : DateTime.Parse(r.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime());

    private const string Select = "SELECT ID, UserID, RecordKind, RecordUid, Text, DueAt, DoneAt FROM Reminders";

    /// <summary>The account's reminders not done yet, soonest first (its own rows only).</summary>
    public static List<Reminder> Pending(int userId) =>
        Db.Query($"{Select} WHERE UserID = $u AND DoneAt IS NULL ORDER BY DueAt", Read, ("$u", userId));

    /// <summary>The account's reminders due at <paramref name="nowUtc"/> or earlier and not done.</summary>
    public static List<Reminder> Due(int userId, DateTime nowUtc) => Pending(userId).Where(r => r.DueAtUtc <= nowUtc).ToList();

    /// <summary>Marks a reminder of <paramref name="userId"/> done (another account's id changes nothing).</summary>
    public static void Done(int userId, int id) =>
        Db.Execute("UPDATE Reminders SET DoneAt = $now WHERE ID = $id AND UserID = $u AND DoneAt IS NULL", ("$now", Iso(DateTime.UtcNow)), ("$id", id), ("$u", userId));

    /// <summary>Takes a reminder away.</summary>
    public static void Delete(int userId, int id) => Db.Execute("DELETE FROM Reminders WHERE ID = $id AND UserID = $u", ("$id", id), ("$u", userId));

    /// <summary>The reminders of the account that are due now, as the bell shows them (the notification centre reads these).</summary>
    public static List<ReminderNotice> Notices(int userId, DateTime nowLocal)
    {
        try
        {
            return Due(userId, nowLocal.ToUniversalTime()).Where(r => !SiteArchive.Hides(r.Kind, r.RecordUid)).Select(r =>
            {
                var (where, destination) = Resolve(r.Kind, r.RecordUid);
                return new ReminderNotice(r.Id, r.Text, KindLabel(r.Kind), where, r.DueLocal, destination);
            }).ToList();
        }
        catch (SqliteException)
        {
            return new List<ReminderNotice>();   // an older database without the table
        }
    }

    public static string KindLabel(ReminderKind kind) => kind switch
    {
        ReminderKind.FollowUp => "Follow-up",
        ReminderKind.Task => "Board task",
        _ => kind.ToString()
    };

    /// <summary>The Uid of a row of <paramref name="table"/> by its local ID, or null.</summary>
    public static string? UidOf(string table, int id) =>
        Db.Query($"SELECT Uid FROM {table} WHERE ID = $id", r => r.IsDBNull(0) ? null : r.GetString(0), ("$id", id)).FirstOrDefault();

    /// <summary>The record's name and where opening it goes; the name is empty and the destination null when the record is gone (or not on this computer yet).</summary>
    public static (string Where, DashboardDestination? Destination) Resolve(ReminderKind kind, string uid)
    {
        var u = uid.ToLowerInvariant();
        switch (kind)
        {
            case ReminderKind.Unit:
            {
                var row = Db.Query("SELECT ID, SiteID, Make, Model FROM Units WHERE lower(Uid) = $u",
                    r => (Id: r.GetInt32(0), Site: r.IsDBNull(1) ? (int?)null : r.GetInt32(1), Name: $"{(r.IsDBNull(2) ? "" : r.GetString(2))} {(r.IsDBNull(3) ? "" : r.GetString(3))}".Trim()), ("$u", u)).FirstOrDefault();
                if (row == default) return ("", null);
                return (row.Name, row.Site is { } s
                    ? DashboardDestination.Hub(SiteWorkspaceRequest.Unit(s, row.Id, WorkspaceTabKind.Overview))
                    : new DashboardDestination(ApplicationPageNames.EquipmentManager, null, row.Id, DashboardDestination.TestResultsTab));
            }
            case ReminderKind.Site:
            {
                var row = Db.Query("SELECT ID, SiteName FROM Sites WHERE lower(Uid) = $u", r => (Id: r.GetInt32(0), Name: r.IsDBNull(1) ? "" : r.GetString(1)), ("$u", u)).FirstOrDefault();
                return row == default ? ("", null) : (row.Name, DashboardDestination.Hub(SiteWorkspaceRequest.Site(row.Id)));
            }
            case ReminderKind.Test:
            {
                var row = Db.Query("SELECT s.ID, s.UnitID, u.SiteID, s.TestDate FROM TestSessions s JOIN Units u ON u.ID = s.UnitID WHERE lower(s.Uid) = $u",
                    r => (Id: r.GetInt32(0), Unit: r.GetInt32(1), Site: r.IsDBNull(2) ? (int?)null : r.GetInt32(2), Date: r.IsDBNull(3) ? "" : r.GetString(3)), ("$u", u)).FirstOrDefault();
                if (row == default) return ("", null);
                var label = $"Test of {row.Date}";
                return (label, row.Site is { } s ? DashboardDestination.Hub(SiteWorkspaceRequest.Test(s, row.Unit, row.Id))
                    : new DashboardDestination(ApplicationPageNames.EquipmentManager, null, row.Unit, DashboardDestination.TestResultsTab));
            }
            case ReminderKind.FollowUp:
            {
                var row = Db.Query("SELECT i.ID, s.UnitID, un.SiteID, i.TestName FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID JOIN Units un ON un.ID = s.UnitID WHERE lower(i.Uid) = $u",
                    r => (Id: r.GetInt32(0), Unit: r.GetInt32(1), Site: r.IsDBNull(2) ? (int?)null : r.GetInt32(2), Name: r.IsDBNull(3) ? "" : r.GetString(3)), ("$u", u)).FirstOrDefault();
                if (row == default) return ("", null);
                return (row.Name, row.Site is { } s ? DashboardDestination.Hub(SiteWorkspaceRequest.FollowUp(s, row.Unit, row.Id))
                    : new DashboardDestination(ApplicationPageNames.FollowUps));
            }
            case ReminderKind.Document:
            {
                var row = Db.Query("SELECT ID, SiteID, Title FROM SiteDocuments WHERE lower(Uid) = $u",
                    r => (Id: r.GetInt32(0), Site: r.GetInt32(1), Name: r.GetString(2)), ("$u", u)).FirstOrDefault();
                return row == default ? ("", null) : (row.Name, DashboardDestination.Hub(SiteWorkspaceRequest.Document(row.Site, row.Id)));
            }
            default:
            {
                var name = Db.Query("SELECT Name FROM CalendarTasks WHERE lower(Uid) = $u", r => r.IsDBNull(0) ? "" : r.GetString(0), ("$u", u)).FirstOrDefault();
                return name is null ? ("", null) : (name, new DashboardDestination(ApplicationPageNames.Boards));
            }
        }
    }
}
