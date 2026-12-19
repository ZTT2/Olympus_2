using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>One line of the on-call rota (B3.03): the physician on call in one week, the phone to ring and the hours they answer.</summary>
public sealed record OnCallWeek(int Id, DateTime WeekStart, int? UserId, string Person, string? Phone, string? Hours, string? Notes)
{
    public DateTime WeekEnd => WeekStart.AddDays(6);

    /// <summary>"Dana Reyes, 555-0100, 24 hours".</summary>
    public string Text => string.Join(", ", new[] { Person, Phone, Hours }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>"Mon 14 Dec to Sun 20 Dec".</summary>
    public string WeekText => $"{WeekStart.ToString("ddd d MMM", CultureInfo.CurrentCulture)} to {WeekEnd.ToString("ddd d MMM", CultureInfo.CurrentCulture)}";
}

/// <summary>
/// The weekly on-call rota (B3.03; table <c>OnCallRota</c>, synced). An administrator keeps it: who is on call each week, their phone and the hours they answer.
/// Staff read it on the Dashboard; a client account reads this week's lines on its Client Dashboard and in the web client (the account behind a name is never sent to a
/// client). A week starts on Monday; more than one line may share a week (one for each modality, say). Writes are administrator-only here and on the sync service.
/// </summary>
public static class OnCallRota
{
    public const string Table = "OnCallRota", Entity = "OnCallRota";

    public const int MaxLength = 100;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS OnCallRota (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   WeekStart  TEXT NOT NULL,
                                   UserID  INTEGER,
                                   PersonName  TEXT NOT NULL,
                                   Phone  TEXT,
                                   Hours  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_OnCallRota_Week ON OnCallRota(WeekStart);
                               """);
    }

    /// <summary>The Monday of the week that holds <paramref name="day"/>.</summary>
    public static DateTime Monday(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private const string Columns = "ID, WeekStart, UserID, PersonName, Phone, Hours, Notes";

    private static OnCallWeek Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Date(1) ?? DateTime.MinValue, r.Int(2), r.Str(3) ?? "", r.Str(4), r.Str(5), r.Str(6));

    /// <summary>The lines of the week that holds <paramref name="day"/> (empty before the table exists).</summary>
    public static List<OnCallWeek> ForWeek(DateTime day)
    {
        try
        {
            return Db.Query($"SELECT {Columns} FROM OnCallRota WHERE WeekStart = $w ORDER BY Hours, PersonName COLLATE NOCASE, ID", Read, ("$w", Monday(day).ToIsoDay()));
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>The lines from the week before <paramref name="today"/>'s week on, soonest first (what the administrator edits).</summary>
    public static List<OnCallWeek> Upcoming(DateTime today, int weeks = 12)
    {
        try
        {
            var from = Monday(today).AddDays(-7).ToIsoDay();
            var to = Monday(today).AddDays(7 * weeks).ToIsoDay();
            return Db.Query($"SELECT {Columns} FROM OnCallRota WHERE WeekStart >= $f AND WeekStart <= $t ORDER BY WeekStart, Hours, PersonName COLLATE NOCASE, ID", Read, ("$f", from), ("$t", to));
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    public static string? Problem(DateTime? week, string? person, string? phone, string? hours, string? notes) =>
        week is null ? "Choose the week."
        : string.IsNullOrWhiteSpace(person) ? "Choose who is on call."
        : string.IsNullOrWhiteSpace(phone) ? "Enter the phone number to ring."
        : new[] { person, phone, hours, notes }.Any(t => t?.Trim().Length > MaxLength) ? $"Keep each field to {MaxLength} characters."
        : null;

    /// <summary>Adds (<paramref name="id"/> 0) or changes a line; <paramref name="week"/> is moved to its Monday. Administrators only.</summary>
    public static int Save(int id, DateTime? week, int? userId, string? person, string? phone, string? hours, string? notes)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the on-call rota.");
        if (Problem(week, person, phone, hours, notes) is { } problem) throw new ArgumentException(problem);
        var monday = Monday(week!.Value).ToIsoDay();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = new (string, object?)[] { ("$w", monday), ("$u", userId), ("$p", person!.Trim()), ("$ph", phone.NullIfBlank()), ("$h", hours.NullIfBlank()), ("$n", notes.NullIfBlank()) };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO OnCallRota (WeekStart, UserID, PersonName, Phone, Hours, Notes) VALUES ($w, $u, $p, $ph, $h, $n)", parameters);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Week", null, $"{monday}: {person.Trim()}");
        }
        else
        {
            if (Db.Execute(transaction, "UPDATE OnCallRota SET WeekStart = $w, UserID = $u, PersonName = $p, Phone = $ph, Hours = $h, Notes = $n WHERE ID = $id", [.. parameters, ("$id", id)]) == 0)
                throw new InvalidOperationException("That line no longer exists.");
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Week", null, $"{monday}: {person.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the on-call rota.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var line = Db.QueryFirst(transaction, $"SELECT {Columns} FROM OnCallRota WHERE ID = $id", Read, ("$id", id));
        if (line is null) return;
        Db.Execute(transaction, "DELETE FROM OnCallRota WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Week", $"{line.WeekStart.ToIsoDay()}: {line.Person}", null);
        transaction.Commit();
    }

    /// <summary>"On call this week: Dana Reyes, 555-0100, 24 hours", or null when no one is entered for the week.</summary>
    public static string? SummaryFor(IReadOnlyList<OnCallWeek> lines) =>
        lines.Count == 0 ? null : "On call this week: " + string.Join("; ", lines.Select(l => l.Text));
}
