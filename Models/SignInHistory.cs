using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>One sign-in attempt on this computer (ADM.09): when, the username typed, the computer, and how it ended.</summary>
public sealed record SignInAttempt(long Id, DateTime At, string Username, string Computer, string Result)
{
    public bool Succeeded => Result == SignInHistory.SignedIn;
    public bool Failed => !Succeeded;

    /// <summary>"2026-12-09 08:14" in local time.</summary>
    public string AtDisplay => At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
}

/// <summary>
/// Sign-in history (ADM.09): every sign-in and failed attempt on this computer, for the privacy officer's question "who signed
/// in, from where, and what failed". Table <c>SignInHistory</c>, local only (never synced: a synced history would need a client
/// write permission). Kept for <see cref="KeepDays"/> days. The username is stored as typed; a failed attempt with an unknown
/// name is listed as <see cref="UnknownUsername"/> (the name typed may be a password); a deleted account's history stays under
/// its name, like the audit trail.
/// </summary>
public static class SignInHistory
{
    public const string SignedIn = "Signed in";
    public const string WrongPassword = "Wrong password";
    public const string Refused = "Suspended or ended";
    public const string PasswordChange = "Must change password";

    /// <summary>Stored in place of the name typed for a failed attempt when no account has that name.</summary>
    public const string UnknownUsername = "(unknown username)";

    /// <summary>Attempts older than this many days are removed when a new one is recorded.</summary>
    public const int KeepDays = 400;

    public static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SignInHistory (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   At  TEXT NOT NULL,
                                   Username  TEXT NOT NULL,
                                   Computer  TEXT NOT NULL,
                                   Result  TEXT NOT NULL);
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_SignInHistory_At ON SignInHistory(At)");
    }

    /// <summary>The word stored for a sign-in result.</summary>
    public static string ResultText(SignInResult result) => result switch
    {
        SignInResult.Succeeded => SignedIn,
        SignInResult.Disabled => Refused,
        SignInResult.PasswordChangeRequired => PasswordChange,
        _ => WrongPassword
    };

    /// <summary>
    /// Records an attempt (nobody need be signed in). A database that can't be written right now loses the row, never the
    /// sign-in: the problem is logged. An Unavailable result (busy database) is not an attempt and is not recorded.
    /// </summary>
    public static void TryRecord(string? username, SignInResult result, DateTime nowUtc, string? computer = null)
    {
        if (result == SignInResult.Unavailable || string.IsNullOrWhiteSpace(username)) return;
        try
        {
            using var connection = Db.Open();
            using var transaction = Db.BeginWrite(connection);
            // A failed attempt under a name no account has is often a password typed into the username box: not kept as typed.
            var name = username.Trim();
            if (result == SignInResult.Failed
                && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Users WHERE Username = $user COLLATE NOCASE", ("$user", name)) == 0)
                name = UnknownUsername;
            Db.Execute(transaction, "INSERT INTO SignInHistory (At, Username, Computer, Result) VALUES ($at, $user, $computer, $result)",
                ("$at", nowUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)), ("$user", name),
                ("$computer", computer ?? Environment.MachineName), ("$result", ResultText(result)));
            Db.Execute(transaction, "DELETE FROM SignInHistory WHERE At < $cut",
                ("$cut", nowUtc.ToUniversalTime().AddDays(-KeepDays).ToString("O", CultureInfo.InvariantCulture)));
            transaction.Commit();
        }
        catch (SqliteException e)
        {
            LogService.Warn("The sign-in could not be added to the sign-in history", e);
        }
    }

    /// <summary>The attempts at or after <paramref name="sinceUtc"/>, newest first; one username's only when given (case ignored).</summary>
    public static List<SignInAttempt> Read(DateTime sinceUtc, string? username = null) =>
        Db.Query("""
                 SELECT ID, At, Username, Computer, Result FROM SignInHistory
                 WHERE At >= $since AND ($user IS NULL OR Username = $user COLLATE NOCASE)
                 ORDER BY At DESC, ID DESC
                 """,
            r => new SignInAttempt(r.GetInt64(0), r.Date(1) ?? DateTime.MinValue, r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty, r.Str(4) ?? string.Empty),
            ("$since", sinceUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)), ("$user", username));

    /// <summary>How many attempts failed at or after <paramref name="sinceUtc"/> (the weekly digest, ADM.15).</summary>
    public static long FailedSince(DateTime sinceUtc)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM SignInHistory WHERE At >= $since AND Result <> $ok",
            ("$since", sinceUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)), ("$ok", SignedIn));
    }
}
