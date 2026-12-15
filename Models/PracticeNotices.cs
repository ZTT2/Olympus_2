using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>The practice-wide line an administrator posts (Q83): its text, the last day it shows (null: until removed) and who posted it.</summary>
public sealed record PracticeNotice(int Id, string Uid, string Text, DateTime? EndsOn, string PostedBy, DateTime PostedAt);

/// <summary>
/// The practice notice banner (Q83): an administrator posts one line with an optional end day; every staff member sees it as a bar at
/// the top of the shell until they press Got it (kept per account on this computer, see <c>PracticeNoticeBannerViewModel</c>). Table
/// <c>PracticeNotices</c> is synced and administrator-only for writes (<c>AdministratorTables</c>); client accounts never pull it. Only
/// the newest line that has not ended shows.
/// </summary>
public static class PracticeNotices
{
    public const string Table = "PracticeNotices";

    /// <summary>The longest line kept: it must fit a bar.</summary>
    public const int MaxLength = 200;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS PracticeNotices (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  Text  TEXT NOT NULL,
                                  EndsOn  TEXT,
                                  PostedBy  TEXT NOT NULL,
                                  PostedAt  TEXT NOT NULL);
                              """);
    }

    /// <summary>What is wrong with this line and end day, or null.</summary>
    public static string? Problem(string? text, DateTime? endsOn, DateTime today) =>
        string.IsNullOrWhiteSpace(text) ? "Enter the line to show."
        : text.Trim().Length > MaxLength ? $"Keep the line to {MaxLength} characters."
        : endsOn is { } end && end.Date < today.Date ? "The last day can not be in the past."
        : null;

    /// <summary>Posts a line (administrators only). A new line replaces the one showing: older lines are taken away.</summary>
    public static void Post(string text, DateTime? endsOn, DateTime? today = null)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can post a practice notice.");
        if (Problem(text, endsOn, today ?? DateTime.Today) is { } problem) throw new ArgumentException(problem);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        Db.Execute(tx, "DELETE FROM PracticeNotices");
        Db.Execute(tx, "INSERT INTO PracticeNotices (Text, EndsOn, PostedBy, PostedAt) VALUES ($t, $e, $by, $at)",
            ("$t", text.Trim()), ("$e", endsOn?.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$by", AuditUser()),
            ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
        tx.Commit();
    }

    /// <summary>Takes the notice away for everyone (administrators only).</summary>
    public static void Clear()
    {
        ClientAccess.EnsureAdministrator("Only an administrator can remove a practice notice.");
        Db.Execute("DELETE FROM PracticeNotices");
    }

    private static string AuditUser() => GlobalConfig.currentUser?.Username ?? "(not signed in)";

    /// <summary>The newest notice that has not ended on <paramref name="today"/>, or null (also null before the table exists).</summary>
    public static PracticeNotice? Current(DateTime today)
    {
        try
        {
            return Db.Query("SELECT ID, Uid, Text, EndsOn, PostedBy, PostedAt FROM PracticeNotices ORDER BY ID DESC",
                    r => new PracticeNotice(r.GetInt32(0), r.IsDBNull(1) ? $"local-{r.GetInt32(0)}" : r.GetString(1), r.GetString(2),
                        r.IsDBNull(3) ? null : DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture),
                        r.GetString(4), DateTime.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)))
                .FirstOrDefault(n => n.EndsOn is null || n.EndsOn.Value.Date >= today.Date);
        }
        catch (SqliteException)
        {
            return null;
        }
    }
}
