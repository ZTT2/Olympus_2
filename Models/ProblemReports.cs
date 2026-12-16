using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>One reported problem as an administrator reads it.</summary>
public sealed record ProblemReport(int Id, string Sender, DateTime CreatedAt, string Page, string Body, string? Details, string? LogLines, bool HasPicture, DateTime? DoneAt, string? DoneBy)
{
    public bool IsOpen => DoneAt is null;
}

/// <summary>
/// Report a Problem (Q23): a staff account tells its administrators what went wrong. The row (table <c>ProblemReports</c>, synced) holds
/// only what the person saw and left in. The sender and administrators alone receive it, here and on the sync service
/// (<c>ProblemReportWriteCheck</c>); nobody changes it afterwards but an administrator, who marks it done. Nothing goes to an outside
/// service and nothing is sent by itself. The audit trail says that a report was sent, never what is in it.
/// </summary>
public static class ProblemReports
{
    public const string Entity = "ProblemReport";

    /// <summary>The errors offered with a report: the newest few of the last days.</summary>
    public const int LogErrors = 5, LogDays = 2;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS ProblemReports (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  UserID  INTEGER,
                                  CreatedAt  TEXT NOT NULL,
                                  Page  TEXT,
                                  Details  TEXT,
                                  Body  TEXT NOT NULL,
                                  LogLines  TEXT,
                                  Picture  BLOB,
                                  DoneAt  TEXT,
                                  DoneBy  TEXT);
                              """);
    }

    /// <summary>An account that can report to the administrators in Olympus; others have the email draft.</summary>
    public static bool CanSend(User? user) => user is not null && AccessLevels.CanUsePhysicistApplications(user.AccessLevel);

    /// <summary>"Olympus 2.100.0, Windows 11 (X64), page Dashboard": no computer name and no user name.</summary>
    public static string DetailsText(string page) =>
        $"Olympus {typeof(ProblemReports).Assembly.GetName().Version?.ToString(3)}, {RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture}), page {page}";

    /// <summary>The newest errors of the log with personal data cut out (<see cref="ProblemScrub"/>); empty without errors. Off the UI thread.</summary>
    public static string ReadLog(DateTime now, string? folder = null)
    {
        var errors = LogReader.RecentErrors(now.AddDays(-LogDays), LogErrors, folder);
        if (errors.Count == 0) return string.Empty;
        var text = ProblemScrub.Clean(string.Join("\n\n", errors.Select(e => e.FullText)), ProblemScrub.KnownNames(), ProblemScrub.KnownPhrases());
        return text.Length <= ProblemReportRules.MaxLogLength ? text : text[..ProblemReportRules.MaxLogLength];
    }

    /// <param name="page">The page it was reported from; null when the person left it out.</param>
    public static int Send(User user, string? page, string body, string? details, string? log, byte[]? picture)
    {
        if (!CanSend(user)) throw new UnauthorizedAccessException("Only a staff account can report to the administrators here.");
        // A dialog that stayed open over a sign-out sends nothing in the name of the account that left.
        if (GlobalConfig.currentUser?.UserId != user.UserId) throw new UnauthorizedAccessException("The account that wrote this report is not signed in any more.");
        if (ProblemReportRules.Problem(body, details, log, picture) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var open = Db.Query(transaction, "SELECT COUNT(*) FROM ProblemReports WHERE UserID = $u AND DoneAt IS NULL", r => r.GetInt32(0), ("$u", user.UserId))[0];
        if (open >= ProblemReportRules.MaxOpenPerAccount) throw new InvalidOperationException($"You have {open} reports that nobody has read yet. Ask an administrator.");
        var id = (int)Db.Insert(transaction, "INSERT INTO ProblemReports (UserID, CreatedAt, Page, Details, Body, LogLines, Picture) VALUES ($u, $at, $p, $d, $b, $l, $pic)",
            ("$u", user.UserId), ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)), ("$p", page.NullIfBlank()), ("$d", details.NullIfBlank()),
            ("$b", body.Trim()), ("$l", log.NullIfBlank()), ("$pic", picture));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Report", null, "(sent)");
        transaction.Commit();
        return id;
    }

    /// <summary>All reports, the open ones first, then the newest (administrators only). Pictures are read one at a time (<see cref="Picture"/>).</summary>
    public static List<ProblemReport> All()
    {
        ClientAccess.EnsureAdministrator("Only an administrator can read the problem reports.");
        return Db.Query("""
                        SELECT p.ID, u.FirstName, u.LastName, u.Username, p.CreatedAt, p.Page, p.Body, p.Details, p.LogLines, p.Picture IS NOT NULL, p.DoneAt, p.DoneBy
                        FROM ProblemReports p LEFT JOIN Users u ON u.ID = p.UserID
                        ORDER BY p.DoneAt IS NOT NULL, p.CreatedAt DESC, p.ID DESC
                        """,
            r => new ProblemReport(r.GetInt32(0), SenderName(r.Str(1), r.Str(2), r.Str(3)), Time(r.Str(4)) ?? DateTime.MinValue, r.Str(5) ?? "", r.Str(6) ?? "", r.Str(7), r.Str(8),
                r.GetInt32(9) != 0, Time(r.Str(10)), r.Str(11)));
    }

    public static byte[]? Picture(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can read the problem reports.");
        return Db.Query("SELECT Picture FROM ProblemReports WHERE ID = $id", r => r.IsDBNull(0) ? null : r.GetFieldValue<byte[]>(0), ("$id", id)).FirstOrDefault();
    }

    /// <summary>Marks a report done, or open again (administrators only).</summary>
    public static void SetDone(int id, bool done)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can mark a problem report done.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "UPDATE ProblemReports SET DoneAt = $at, DoneBy = $by WHERE ID = $id",
            ("$at", done ? DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) : null), ("$by", done ? GlobalConfig.currentUser?.Username : null), ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Done", done ? "No" : "Yes", done ? "Yes" : "No");
        transaction.Commit();
    }

    /// <summary>Deletes a report with its picture and log lines, here and on every computer (administrators only).</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can delete a problem report.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Report", "(sent)", null);
        Db.Execute(transaction, "DELETE FROM ProblemReports WHERE ID = $id", ("$id", id));
        transaction.Commit();
    }

    private static string SenderName(string? first, string? last, string? username) =>
        $"{first} {last}".Trim() is { Length: > 0 } name ? name : username ?? "(no account)";

    private static DateTime? Time(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at.ToLocalTime() : null;

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
