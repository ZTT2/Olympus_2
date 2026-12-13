using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;

namespace Olympus_2.Services;

/// <summary>The facts of one week's admin digest (ADM.15).</summary>
public sealed record AdminDigestFacts
{
    public DateTime? LastBackup { get; init; }
    public int NewAccounts { get; init; }

    /// <summary>Undismissed sync conflicts, or null when this computer doesn't sync.</summary>
    public int? SyncConflicts { get; init; }

    public long FailedSignIns { get; init; }

    /// <summary>Accounts that may sign in but last signed in over 90 days ago (as the accounts table's "Not signed in for 90+ days").</summary>
    public int DormantAccounts { get; init; }
}

/// <summary>One line of the digest: what, how it stands, its tone.</summary>
public sealed record AdminDigestLine(string Title, string Value, string Tone);

/// <summary>
/// The weekly admin digest (ADM.15): a short summary of the last 7 days (backup status, new accounts, sync conflicts, failed
/// sign-ins, accounts not used for 90 days) shown at the top of Administration on its first opening of each week (the week starts
/// on Monday), until dismissed. Whether it shows and the week it was last dismissed are kept per computer in
/// <c>admin-digest.json</c> in the data folder (not in the database: they are this computer's, and must not sync). Mailing it
/// waits for email sending (wave 6).
/// </summary>
public static class AdminDigest
{
    public const string FileName = "admin-digest.json";

    /// <summary>The digest's settings on this computer.</summary>
    public sealed record State(bool Enabled = true, DateTime? DismissedWeek = null);

    private static string PathOf(string? folder) => Path.Combine(folder ?? GlobalConfig.appFolder, FileName);

    /// <summary>The Monday of <paramref name="day"/>'s week.</summary>
    public static DateTime WeekOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>True when the digest should show on <paramref name="today"/>: switched on and not dismissed this week.</summary>
    public static bool IsDue(State state, DateTime today) => state.Enabled && state.DismissedWeek != WeekOf(today);

    public static State Read(string? folder = null)
    {
        try
        {
            var path = PathOf(folder);
            return File.Exists(path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State() : new State();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            LogService.Warn("Could not read the admin digest settings; the defaults are used.", e);
            return new State();
        }
    }

    /// <summary>Writes the settings; false (logged) when the file can't be written.</summary>
    public static bool Write(State state, string? folder = null)
    {
        try
        {
            File.WriteAllText(PathOf(folder), JsonSerializer.Serialize(state));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not save the admin digest settings.", e);
            return false;
        }
    }

    public static IReadOnlyList<AdminDigestLine> Lines(AdminDigestFacts f, DateTime now)
    {
        var lines = new List<AdminDigestLine>
        {
            f.LastBackup is not { } last
                ? new AdminDigestLine("Last backup", "None", Controls.StatusBadgeCell.Bad)
                : new AdminDigestLine("Last backup", last.ToString("d MMM HH:mm", CultureInfo.CurrentCulture),
                    now - last > TimeSpan.FromDays(7) ? Controls.StatusBadgeCell.Warn : Controls.StatusBadgeCell.Ok),
            new("New accounts", f.NewAccounts.ToString(CultureInfo.CurrentCulture), Controls.StatusBadgeCell.Neutral)
        };
        if (f.SyncConflicts is { } conflicts)
            lines.Add(new AdminDigestLine("Sync conflicts", conflicts.ToString(CultureInfo.CurrentCulture),
                conflicts == 0 ? Controls.StatusBadgeCell.Ok : Controls.StatusBadgeCell.Warn));
        lines.Add(new AdminDigestLine("Failed sign-ins", f.FailedSignIns.ToString(CultureInfo.CurrentCulture),
            f.FailedSignIns == 0 ? Controls.StatusBadgeCell.Ok : Controls.StatusBadgeCell.Warn));
        lines.Add(new AdminDigestLine("Not used for 90 days", f.DormantAccounts.Plural("account"),
            f.DormantAccounts == 0 ? Controls.StatusBadgeCell.Ok : Controls.StatusBadgeCell.Warn));
        return lines;
    }

    /// <summary>Reads the last 7 days' facts (off the UI thread).</summary>
    public static AdminDigestFacts Read(IReadOnlyList<User> users, string? username, DateTime now)
    {
        var since = now.AddDays(-7);
        int newAccounts;
        long failed;
        try
        {
            newAccounts = AuditTrail.Filtered(entity: "User", sinceUtc: since.ToUniversalTime())
                .Count(e => e.Action == AuditTrail.Created && e.Field is null);
            failed = SignInHistory.FailedSince(since.ToUniversalTime());
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            newAccounts = 0;
            failed = 0;
        }

        var cs = GlobalConfig.ConnectionString;
        int? conflicts = Sync.AppSyncSetup.IsSetUpFor(GlobalConfig.currentUser, cs)
            ? Sync.SyncConflictList.CountFor(cs, username, isAdministrator: true)
            : null;
        return new AdminDigestFacts
        {
            LastBackup = BackupService.GetBackups().FirstOrDefault()?.Created,
            NewAccounts = newAccounts,
            SyncConflicts = conflicts,
            FailedSignIns = failed,
            DormantAccounts = users.Count(u => u.LastLogin is { } at && now - at.ToLocalTime() > TimeSpan.FromDays(90) && u.CanSignIn(now))
        };
    }
}
