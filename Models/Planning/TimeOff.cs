using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Planning;

/// <summary>Days an account is away (glossary: time off, Q14), first and last day included. <see cref="Note"/> is filled only for the person and administrators.</summary>
public sealed record TimeOffEntry(int Id, int UserId, string Person, DateTime From, DateTime To, string? Note = null)
{
    public bool Covers(DateTime day) => day.Date >= From.Date && day.Date <= To.Date;

    /// <summary>"Mon 21 Dec – Fri 25 Dec", or one day.</summary>
    public string DaysText => PlanningText.Range(From, To);
}

/// <summary>
/// Time off (table <c>TimeOff</c>, synced, staff only): who is away on which days. Every staff account sees the days; the optional
/// note is in <c>TimeOffNotes</c> and is read only for the person it belongs to and administrators, here and on the sync service
/// (<c>PlanningWriteCheck</c>, the schema's private rows). An account marks its own days; an administrator marks anybody's. The audit
/// trail names the person and the days and says only that a note changed, never its text.
/// </summary>
public static class TimeOffStore
{
    public const string Entity = "TimeOff";

    /// <summary>The longest note kept (the sync service's limit too).</summary>
    public const int MaxNoteLength = 500;

    public const string OthersRefusal = "You can mark only your own time off. An administrator can mark it for a colleague.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TimeOff (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER,
                                   FromDate  TEXT NOT NULL,
                                   ToDate  TEXT NOT NULL,
                                   CreatedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_TimeOff_User ON TimeOff(UserID, ToDate);
                               CREATE TABLE IF NOT EXISTS TimeOffNotes (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   TimeOffID  INTEGER NOT NULL,
                                   UserID  INTEGER,
                                   Body  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_TimeOffNotes_TimeOff ON TimeOffNotes(TimeOffID);
                               """);
    }

    /// <summary>True when <paramref name="viewer"/> may read the note of a time off of <paramref name="userId"/>.</summary>
    public static bool MayReadNote(User? viewer, int userId) => viewer is not null && (viewer.IsAdministrator || viewer.UserId == userId);

    /// <summary>Every time off that touches the days from <paramref name="from"/> to <paramref name="to"/>, by first day. Notes only as <see cref="MayReadNote"/> allows.</summary>
    public static List<TimeOffEntry> Between(DateTime from, DateTime to, User? viewer) =>
        Db.Query("""
                 SELECT t.ID, t.UserID, u.FirstName, u.LastName, u.Username, t.FromDate, t.ToDate,
                        (SELECT n.Body FROM TimeOffNotes n WHERE n.TimeOffID = t.ID AND ($admin = 1 OR t.UserID = $me) LIMIT 1)
                 FROM TimeOff t JOIN Users u ON u.ID = t.UserID
                 WHERE t.ToDate >= $from AND t.FromDate <= $to
                 ORDER BY t.FromDate, t.ID
                 """,
            r => new TimeOffEntry(r.Int(0) ?? 0, r.Int(1) ?? 0, PlanningText.Name(r.Str(2), r.Str(3), r.Str(4)),
                r.Date(5) ?? DateTime.MinValue, r.Date(6) ?? DateTime.MinValue, r.Str(7)),
            ("$from", from.ToIsoDay()), ("$to", to.ToIsoDay()), ("$admin", viewer?.IsAdministrator == true), ("$me", viewer?.UserId ?? -1));

    /// <summary>Why the time off can't be saved, or null.</summary>
    public static string? Problem(DateTime? from, DateTime? to, string? note) =>
        from is null || to is null ? "Enter the first and the last day."
        : to.Value.Date < from.Value.Date ? "The last day can't be before the first day."
        : (to.Value.Date - from.Value.Date).Days > 366 ? "Time off can't be longer than a year."
        : note?.Trim().Length > MaxNoteLength ? $"Keep the note to {MaxNoteLength} characters."
        : null;

    /// <summary>Adds (<paramref name="id"/> 0) or changes a time off of <paramref name="userId"/>: the actor's own, or anybody's for an administrator.</summary>
    public static int Save(int id, int userId, DateTime from, DateTime to, string? note, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!actor.IsAdministrator && actor.UserId != userId) throw new UnauthorizedAccessException(OthersRefusal);
        if (Problem(from, to, note) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var person = PlanningText.PersonName(transaction, userId) ?? throw new InvalidOperationException("That account no longer exists.");
        var old = Read(transaction, id);
        if (id != 0 && old is null) throw new InvalidOperationException("That time off no longer exists.");
        if (old is not null && old.UserId != userId) throw new InvalidOperationException("Time off can't move to another person. Delete it and add a new one.");
        if (old is null)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO TimeOff (UserID, FromDate, ToDate, CreatedDate) VALUES ($u, $f, $t, $now)",
                ("$u", userId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay()), ("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Days", null, $"{person}: {Days(from, to)}");
        }
        else if (old.From != from.ToIsoDay() || old.To != to.ToIsoDay())
        {
            Db.Execute(transaction, "UPDATE TimeOff SET FromDate = $f, ToDate = $t WHERE ID = $id", ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay()), ("$id", id));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Days", $"{person}: {old.From} to {old.To}", $"{person}: {Days(from, to)}");
        }

        SaveNote(transaction, id, userId, note.NullIfBlank());
        transaction.Commit();
        return id;
    }

    private static void SaveNote(SqliteTransaction transaction, int id, int userId, string? note)
    {
        var before = Db.Query(transaction, "SELECT Body FROM TimeOffNotes WHERE TimeOffID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();
        if (before == note) return;
        if (note is null) Db.Execute(transaction, "DELETE FROM TimeOffNotes WHERE TimeOffID = $id", ("$id", id));
        else if (before is null) Db.Execute(transaction, "INSERT INTO TimeOffNotes (TimeOffID, UserID, Body) VALUES ($id, $u, $b)", ("$id", id), ("$u", userId), ("$b", note));
        else Db.Execute(transaction, "UPDATE TimeOffNotes SET Body = $b WHERE TimeOffID = $id", ("$b", note), ("$id", id));
        // Never the text: the audit trail reaches every staff account.
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Note", before is null ? null : "(set)", note is null ? null : before is null ? "(set)" : "(changed)");
    }

    /// <summary>Removes a time off and its note: the actor's own, or anybody's for an administrator.</summary>
    public static void Delete(int id, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Read(transaction, id) is not { } old) return;
        if (!actor.IsAdministrator && actor.UserId != old.UserId) throw new UnauthorizedAccessException(OthersRefusal);
        var person = (old.UserId is { } u ? PlanningText.PersonName(transaction, u) : null) ?? "(no account)";
        Db.Execute(transaction, "DELETE FROM TimeOffNotes WHERE TimeOffID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Days", $"{person}: {old.From} to {old.To}", null);
        Db.Execute(transaction, "DELETE FROM TimeOff WHERE ID = $id", ("$id", id));
        transaction.Commit();
    }

    /// <summary>Deletes an account's time off, in the transaction that deletes the account.</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId)
    {
        Db.Execute(transaction, "DELETE FROM TimeOffNotes WHERE UserID = $u OR TimeOffID IN (SELECT ID FROM TimeOff WHERE UserID = $u)", ("$u", userId));
        Db.Execute(transaction, "DELETE FROM TimeOff WHERE UserID = $u", ("$u", userId));
    }

    private sealed record Stored(int? UserId, string From, string To);

    private static Stored? Read(SqliteTransaction transaction, int id) =>
        Db.Query(transaction, "SELECT UserID, FromDate, ToDate FROM TimeOff WHERE ID = $id", r => new Stored(r.Int(0), r.Str(1) ?? "", r.Str(2) ?? ""), ("$id", id)).FirstOrDefault();

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static string Days(DateTime from, DateTime to) => $"{from.ToIsoDay()} to {to.ToIsoDay()}";
}

/// <summary>The words the planning features share: a person's display name and a range of days.</summary>
public static class PlanningText
{
    public static string Name(string? first, string? last, string? username) => Olympus.Sync.Contracts.ClientWrites.DisplayName(first, last, username);

    /// <summary>The display name of an account, or null when it is gone.</summary>
    public static string? PersonName(SqliteTransaction transaction, int userId) =>
        Db.Query(transaction, "SELECT FirstName, LastName, Username FROM Users WHERE ID = $id", r => Name(r.Str(0), r.Str(1), r.Str(2)), ("$id", userId)).FirstOrDefault();

    public static string Day(DateTime day) => day.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    public static string Range(DateTime from, DateTime to) => from.Date == to.Date ? Day(from) : $"{Day(from)} – {Day(to)}";
}
