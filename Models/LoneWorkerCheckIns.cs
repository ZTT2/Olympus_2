using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>
/// One lone-worker check-in (B3.02): who is out on their own, where, when they expect to be out again (UTC), and the buddy who is told when the time runs out.
/// <see cref="State"/> is Active until the person checks out. It is overdue from the minute the expected end passes.
/// </summary>
public sealed record LoneWorkerCheckIn(int Id, int UserId, string UserName, int BuddyUserId, string BuddyName, int? SiteId, string Place, DateTime StartedUtc,
    DateTime ExpectedEndUtc, string State, DateTime? EndedUtc, string? SendToken)
{
    public bool IsActive => State == LoneWorkerCheckIns.Active;

    public bool IsOverdue(DateTime nowUtc) => IsActive && nowUtc >= ExpectedEndUtc;

    public DateTime ExpectedEndLocal => DateTime.SpecifyKind(ExpectedEndUtc, DateTimeKind.Utc).ToLocalTime();

    /// <summary>"15:30", the time they said they would be out, in this computer's time.</summary>
    public string ExpectedText => ExpectedEndLocal.ToString("t", CultureInfo.CurrentCulture);

    /// <summary>"42 minutes left", "5 minutes over".</summary>
    public string LeftText(DateTime nowUtc)
    {
        var minutes = (int)Math.Round((ExpectedEndUtc - nowUtc).TotalMinutes);
        var abs = Math.Abs(minutes);
        var unit = abs == 1 ? "minute" : "minutes";
        return minutes >= 0 ? $"{abs} {unit} left" : $"{abs} {unit} over";
    }
}

/// <summary>
/// Lone-worker check-in (B3.02; table <c>LoneWorkerCheckIns</c>, synced, staff only; off until a person turns it on in the Site Workspace menu). A person starts a check-in with the minutes they
/// expect to be and a named buddy. I'm Out ends it; Add 30 Minutes moves the end. When the end passes without either, the buddy's bell shows a notice on the buddy's own computer
/// (the check-in is a synced row, so it reaches them on the next sync), and the person's own bell asks them to check out. When the sync service sends email (the D330 bridge) a
/// message to the buddy's address is queued with Send later for the same time, so it goes out even when this computer is shut or asleep; I'm Out or a move of the end cancels or moves
/// it. The notice and the email say that the person has not checked out, never where they are beyond the place they typed.
/// </summary>
public static class LoneWorkerCheckIns
{
    public const string Table = "LoneWorkerCheckIns", Entity = "LoneWorkerCheckIn";
    public const string Active = "Active", Out = "Out";

    public const int MinMinutes = 5, MaxMinutes = 720, ExtendMinutes = 30;

    /// <summary>The choices the Start dialog offers, in minutes.</summary>
    public static readonly IReadOnlyList<int> MinuteChoices = [30, 60, 90, 120, 180, 240, 360];

    /// <summary>The setting key of the per-account switch (<see cref="SiteWorkspaceViewStore"/>; off unless turned on).</summary>
    public static bool IsOn() => SiteWorkspaceViewStore.LoadLoneWorker();

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS LoneWorkerCheckIns (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER NOT NULL,
                                   BuddyUserID  INTEGER,
                                   SiteID  INTEGER,
                                   Place  TEXT NOT NULL,
                                   StartedAt  TEXT NOT NULL,
                                   ExpectedEnd  TEXT NOT NULL,
                                   State  TEXT NOT NULL,
                                   EndedAt  TEXT,
                                   SendToken  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_LoneWorkerCheckIns_User ON LoneWorkerCheckIns(UserID, State);
                               CREATE INDEX IF NOT EXISTS IX_LoneWorkerCheckIns_Buddy ON LoneWorkerCheckIns(BuddyUserID, State);
                               """);
    }

    private const string Select = """
        SELECT c.ID, c.UserID, u.FirstName, u.LastName, u.Username, c.BuddyUserID, b.FirstName, b.LastName, b.Username, c.SiteID, c.Place, c.StartedAt, c.ExpectedEnd, c.State, c.EndedAt, c.SendToken
        FROM LoneWorkerCheckIns c LEFT JOIN Users u ON u.ID = c.UserID LEFT JOIN Users b ON b.ID = c.BuddyUserID
        """;

    private static LoneWorkerCheckIn Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, Olympus.Sync.Contracts.ClientWrites.DisplayName(r.Str(2), r.Str(3), r.Str(4)), r.Int(5) ?? 0,
            Olympus.Sync.Contracts.ClientWrites.DisplayName(r.Str(6), r.Str(7), r.Str(8)), r.Int(9), r.Str(10) ?? "", Utc(r.Str(11)) ?? DateTime.UtcNow, Utc(r.Str(12)) ?? DateTime.UtcNow,
            r.Str(13) ?? Active, Utc(r.Str(14)), r.Str(15));

    private static DateTime? Utc(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null;

    private static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);

    /// <summary>The account's active check-in, or null.</summary>
    public static LoneWorkerCheckIn? ActiveOf(int userId)
    {
        try
        {
            return Db.Query($"{Select} WHERE c.UserID = $u AND c.State = 'Active' ORDER BY c.ID DESC", Read, ("$u", userId)).FirstOrDefault();
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>
    /// What needs <paramref name="userId"/> now: their own active check-in whose time has run out (to check out), and the check-ins of others that name them as the buddy and have
    /// run out. Quiet before the table exists.
    /// </summary>
    public static List<LoneWorkerCheckIn> Overdue(int userId, DateTime nowUtc)
    {
        try
        {
            return Db.Query($"{Select} WHERE (c.UserID = $u OR c.BuddyUserID = $u) AND c.State = 'Active' ORDER BY c.ExpectedEnd", Read, ("$u", userId))
                .Where(c => c.IsOverdue(nowUtc)).ToList();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>The staff accounts a person may name as their buddy: any other staff member.</summary>
    public static List<User> BuddyChoices(User me) =>
        UserManager.GetUsers().Where(u => u.UserId is not null && u.UserId != me.UserId && u.CanUsePhysicistApplications).OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>What stops a check-in, or null.</summary>
    public static string? Problem(User? me, int? buddyUserId, int minutes, string? place, bool alreadyActive) =>
        me is null || !me.CanUsePhysicistApplications ? "Only physicists and administrators check in."
        : alreadyActive ? "You are already checked in. Check out first, or add time."
        : string.IsNullOrWhiteSpace(place) ? "Say where you are working."
        : buddyUserId is null ? "Choose a buddy."
        : buddyUserId == me.UserId ? "Your buddy must be someone else."
        : minutes is < MinMinutes or > MaxMinutes ? $"Choose from {MinMinutes} minutes to {MaxMinutes / 60} hours."
        : null;

    /// <summary>
    /// Starts a check-in for the signed-in staff account. With <paramref name="emailBuddy"/> (the sync service sends email and the buddy has an address) a message to the buddy is
    /// queued for the end time. Returns the check-in.
    /// </summary>
    public static LoneWorkerCheckIn Start(User me, User buddy, int? siteId, string place, int minutes, bool emailBuddy, DateTime? nowUtc = null)
    {
        ClientAccess.EnsureCanEdit(me);
        var now = nowUtc ?? DateTime.UtcNow;
        if (Problem(me, buddy.UserId, minutes, place, ActiveOf(me.UserId ?? 0) is not null) is { } problem) throw new InvalidOperationException(problem);
        var token = Guid.NewGuid().ToString("N")[..12];
        var end = now.AddMinutes(minutes);
        int id;
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            id = (int)Db.Insert(transaction, """
                                              INSERT INTO LoneWorkerCheckIns (UserID, BuddyUserID, SiteID, Place, StartedAt, ExpectedEnd, State, SendToken)
                                              VALUES ($u, $b, $s, $p, $st, $e, 'Active', $t)
                                              """, ("$u", me.UserId), ("$b", buddy.UserId), ("$s", siteId), ("$p", place.Trim()), ("$st", Iso(now)), ("$e", Iso(end)), ("$t", token));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "CheckIn", null, $"{me.DisplayName}, buddy {buddy.DisplayName}, {minutes} minutes");
            transaction.Commit();
        }

        if (emailBuddy && MailAddress(buddy) is { } address) QueueEmail(me, address, place.Trim(), end, token, now);
        return ActiveOf(me.UserId!.Value) ?? throw new InvalidOperationException("The check-in was not saved.");
    }

    /// <summary>I'm Out: ends the check-in and cancels the email that was queued for it.</summary>
    public static void CheckOut(int id, User me, DateTime? nowUtc = null)
    {
        ClientAccess.EnsureCanEdit(me);
        var check = Find(id);
        if (check is null || !check.IsActive) return;
        if (check.UserId != me.UserId) throw new UnauthorizedAccessException("Only the person who checked in can check out.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "UPDATE LoneWorkerCheckIns SET State = 'Out', EndedAt = $e WHERE ID = $id AND State = 'Active'", ("$e", Iso(nowUtc ?? DateTime.UtcNow)), ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "State", Active, Out);
        transaction.Commit();
        CancelEmail(me, check.SendToken);
    }

    /// <summary>Adds time (from the expected end, or from now when that has passed) and moves the queued email with it.</summary>
    public static void Extend(int id, User me, int minutes = ExtendMinutes, DateTime? nowUtc = null)
    {
        ClientAccess.EnsureCanEdit(me);
        var now = nowUtc ?? DateTime.UtcNow;
        var check = Find(id);
        if (check is null || !check.IsActive) return;
        if (check.UserId != me.UserId) throw new UnauthorizedAccessException("Only the person who checked in can add time.");
        if (minutes is < 1 or > MaxMinutes) throw new ArgumentOutOfRangeException(nameof(minutes));
        var end = (check.ExpectedEndUtc > now ? check.ExpectedEndUtc : now).AddMinutes(minutes);
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            Db.Execute(transaction, "UPDATE LoneWorkerCheckIns SET ExpectedEnd = $e WHERE ID = $id AND State = 'Active'", ("$e", Iso(end)), ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "ExpectedEnd", Iso(check.ExpectedEndUtc), Iso(end));
            transaction.Commit();
        }

        MoveEmail(me, check.SendToken, end);
        // The first email already went out (the buddy was told it ran out): the added time gets its own, for the new end.
        if (check.SendToken is { } token && EmailWentOut(me, token) && !HasQueuedEmail(me, token)
            && UserManager.GetUser(check.BuddyUserId) is { } buddy && MailAddress(buddy) is { } address)
            QueueEmail(me, address, check.Place, end, token, now);
    }

    private static LoneWorkerCheckIn? Find(int id)
    {
        try
        {
            return Db.Query($"{Select} WHERE c.ID = $id", Read, ("$id", id)).FirstOrDefault();
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static string? MailAddress(User buddy) => Olympus.Sync.Contracts.MailBridge.IsAddress(buddy.EMail?.Trim()) ? buddy.EMail!.Trim() : null;

    // ---- the email, through Send later (block 52): the token in the subject finds it again

    private static string Subject(string token) => $"Lone-worker check-in has run out [{token}]";

    private static void QueueEmail(User me, string address, string place, DateTime endUtc, string token, DateTime nowUtc)
    {
        if (!ScheduledSends.HasService()) return;
        var local = DateTime.SpecifyKind(endUtc, DateTimeKind.Utc).ToLocalTime();
        var body = $"{me.DisplayName} checked in as a lone worker at {place} and said they would be out by {local.ToString("t", CultureInfo.CurrentCulture)}. " +
                   "They have not checked out. Please try to reach them, and call the practice if you can not.";
        try
        {
            ScheduledSends.AddEmail(Subject(token), body, [address], local, DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc).ToLocalTime());
        }
        catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException or SqliteException)
        {
            LogService.Warn("Could not queue the lone-worker email.", e);
        }
    }

    private static void CancelEmail(User me, string? token)
    {
        if (token is null || me.UserId is not { } uid) return;
        try
        {
            Db.Execute("UPDATE ScheduledSends SET State = 'Cancelled', AttachmentData = NULL WHERE UserID = $u AND State = 'Queued' AND Subject = $s", ("$u", uid), ("$s", Subject(token)));
        }
        catch (SqliteException)
        {
            // no queue on this computer: nothing was sent
        }
    }

    private static void MoveEmail(User me, string? token, DateTime endUtc)
    {
        if (token is null || me.UserId is not { } uid) return;
        try
        {
            Db.Execute("UPDATE ScheduledSends SET SendAt = $at WHERE UserID = $u AND State = 'Queued' AND Subject = $s", ("$at", Iso(endUtc)), ("$u", uid), ("$s", Subject(token)));
        }
        catch (SqliteException)
        {
            // no queue on this computer
        }
    }

    private static bool EmailWentOut(User me, string token) =>
        me.UserId is { } uid && Db.Query("SELECT 1 FROM ScheduledSends WHERE UserID = $u AND State IN ('Sending', 'Sent') AND Subject = $s", r => r.GetInt32(0), ("$u", uid), ("$s", Subject(token))).Count > 0;

    /// <summary>True when an email is queued for this check-in (a test and the dialog use it).</summary>
    public static bool HasQueuedEmail(User me, string? token) =>
        token is not null && me.UserId is { } uid && Db.Query("SELECT 1 FROM ScheduledSends WHERE UserID = $u AND State = 'Queued' AND Subject = $s", r => r.GetInt32(0), ("$u", uid), ("$s", Subject(token))).Count > 0;
}
