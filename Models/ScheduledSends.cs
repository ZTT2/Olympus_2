using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Messages;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.Models;

/// <summary>One queued, sent or cancelled send of an account (table <c>ScheduledSends</c>); times are stored in UTC.</summary>
public sealed record ScheduledSend(int Id, int UserId, string Kind, DateTime SendAtUtc, int? ConversationId, string Subject, string Body, string Recipients,
    string State, DateTime? SentAtUtc, string? Problem)
{
    public bool IsQueued => State == ScheduledSends.Queued;

    /// <summary>When it goes out, in local time.</summary>
    public DateTime SendAtLocal => DateTime.SpecifyKind(SendAtUtc, DateTimeKind.Utc).ToLocalTime();
}

/// <summary>
/// Send later (Q34): a message (or an email to typed addresses, Q80) goes out at a set time. The item is the account's own row of
/// <c>ScheduledSends</c> (staff only, synced, never read by a client). With a sync service the service sends it at the time, even
/// with this computer off (<c>ScheduledSendService</c>), after checking the sender's access again. Without one, this computer sends
/// a message at the first start after the time (<see cref="RunDue"/>); an email needs the service. The sender can move the time,
/// send now or cancel while it is queued.
/// </summary>
public static class ScheduledSends
{
    public const string Table = "ScheduledSends";
    public const string KindMessage = "Message", KindEmail = "Email";
    public const string Queued = "Queued", Sent = "Sent", Failed = "Failed", Cancelled = "Cancelled";

    /// <summary>
    /// True unless this computer is on its own: a sync service address is saved, or this database ever founded or joined one, or any of it
    /// can not be read now. The service then does the sending; only a database with no service sends a message itself (and nothing
    /// else, so a send never goes out twice).
    /// </summary>
    public static Func<bool> HasService { get; set; } = () =>
    {
        try
        {
            var connectionString = GlobalConfig.ConnectionString;
            if (SyncSettings.ServerAddress(connectionString) is not null) return true;
            using var connection = Db.Open(connectionString);
            return SyncStore.IsJoined(connection);
        }
        catch (Exception e) when (e is SqliteException or System.IO.IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            return true;
        }
    };

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                              CREATE TABLE IF NOT EXISTS ScheduledSends (
                                  ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                  UserID  INTEGER NOT NULL,
                                  Kind  TEXT NOT NULL,
                                  SendAt  TEXT NOT NULL,
                                  ConversationID  INTEGER,
                                  Subject  TEXT NOT NULL DEFAULT '',
                                  Body  TEXT NOT NULL,
                                  Recipients  TEXT NOT NULL DEFAULT '',
                                  State  TEXT NOT NULL,
                                  SentAt  TEXT,
                                  Problem  TEXT,
                                  CreatedAt  TEXT NOT NULL);
                              CREATE INDEX IF NOT EXISTS IX_ScheduledSends_User ON ScheduledSends(UserID, State);
                              """);
        // Q80: the one PDF or CSV an email carries, inside its row (checked on the service; emptied once the email is out).
        Db.EnsureColumns(connection, "ScheduledSends", ("AttachmentName", "TEXT"), ("AttachmentSize", "INTEGER"), ("AttachmentSha256", "TEXT"), ("AttachmentData", "BLOB"));
    }

    /// <summary>What the dialog tells the sender before they confirm, for the two ways a send goes out.</summary>
    public static string WhoSends(bool service, string kind = KindMessage) =>
        service
            ? "The sync service sends it at that time, even when this computer is off. It checks again then that you may still send it."
            : kind == KindEmail
                ? "Email needs a sync service with a mail server. It can not be scheduled on this computer alone."
                : "This computer sends it the next time Olympus starts after that time. No sync service is set up, so nothing goes out while Olympus is closed.";

    /// <summary>What stops a send with this text at this time, or null.</summary>
    public static string? Problem(string? body, DateTime? sendAtLocal, DateTime nowLocal) =>
        string.IsNullOrWhiteSpace(body) ? "Type the message first."
        : body.Length > Olympus.Sync.Contracts.ClientWrites.MaxBodyLength ? $"Keep the message to {Olympus.Sync.Contracts.ClientWrites.MaxBodyLength} characters."
        : sendAtLocal is null ? "Choose a day and a time."
        : sendAtLocal.Value <= nowLocal ? "Choose a time in the future."
        : null;

    /// <summary>The day in plain words (<see cref="DateWords"/>) and a time (08:30) as a local time, or null when either is not understood.</summary>
    public static DateTime? Parse(string? day, string? time, DateTime nowLocal) =>
        Reminders.ParseDate(day, nowLocal) is { } date && ParseTime(time) is { } t ? date + t : null;

    private static TimeSpan? ParseTime(string? text)
    {
        var parts = (text ?? "").Trim().Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var h) && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
               && parts[1].Length == 2 && h < 24 && m < 60
            ? new TimeSpan(h, m, 0)
            : null;
    }

    /// <summary>Queues a message in a conversation for the signed-in staff account.</summary>
    public static int AddMessage(int conversationId, string body, DateTime sendAtLocal, DateTime? nowLocal = null) =>
        Add(KindMessage, conversationId, "", body, "", sendAtLocal, nowLocal);

    /// <summary>Queues an email to typed addresses (it needs the service); the export schedules of Q80 use it.</summary>
    public static int AddEmail(string subject, string body, IEnumerable<string> addresses, DateTime sendAtLocal, DateTime? nowLocal = null, (string Name, byte[] Data)? file = null) =>
        Add(KindEmail, null, subject, body, string.Join("; ", addresses), sendAtLocal, nowLocal, file);

    private static int Add(string kind, int? conversationId, string subject, string body, string recipients, DateTime sendAtLocal, DateTime? nowLocal, (string Name, byte[] Data)? file = null)
    {
        var user = GlobalConfig.currentUser;
        if (user is null || ClientAccess.IsClient(user) || !user.CanUsePhysicistApplications) throw new UnauthorizedAccessException("Only a staff account can send later.");
        if (Problem(body, sendAtLocal, nowLocal ?? DateTime.Now) is { } problem) throw new ArgumentException(problem);
        if (file is { } attached && Olympus.Sync.Contracts.ScheduledAttachments.Check(attached.Name, attached.Data.Length, Olympus.Sync.Contracts.ScheduledAttachments.Sha256(attached.Data), attached.Data) is { } fileProblem)
            throw new ArgumentException(fileProblem);
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        Db.Execute(tx, """
                       INSERT INTO ScheduledSends (UserID, Kind, SendAt, ConversationID, Subject, Body, Recipients, State, CreatedAt, AttachmentName, AttachmentSize, AttachmentSha256, AttachmentData)
                       VALUES ($u, $k, $at, $c, $s, $b, $r, 'Queued', $now, $an, $az, $ah, $ad)
                       """, ("$u", user.UserId), ("$k", kind), ("$at", Iso(sendAtLocal.ToUniversalTime())), ("$c", conversationId), ("$s", subject.Trim()), ("$b", body.Trim()),
            ("$r", recipients), ("$now", Iso(DateTime.UtcNow)), ("$an", file?.Name), ("$az", file?.Data.Length), ("$ah", file is { } f ? Olympus.Sync.Contracts.ScheduledAttachments.Sha256(f.Data) : null), ("$ad", file?.Data));
        var id = Db.Query(tx, "SELECT last_insert_rowid()", r => r.GetInt32(0)).First();
        tx.Commit();
        return id;
    }

    private static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);

    private const string Select = "SELECT ID, UserID, Kind, SendAt, ConversationID, Subject, Body, Recipients, State, SentAt, Problem FROM ScheduledSends";

    private static ScheduledSend Read(SqliteDataReader r) =>
        new(r.GetInt32(0), r.GetInt32(1), r.GetString(2), DateTime.Parse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime(),
            r.IsDBNull(4) ? null : r.GetInt32(4), r.GetString(5), r.GetString(6), r.GetString(7), r.GetString(8),
            r.IsDBNull(9) ? null : DateTime.Parse(r.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime(), r.IsDBNull(10) ? null : r.GetString(10));

    /// <summary>The account's own queued sends, soonest first (empty before the table exists).</summary>
    public static List<ScheduledSend> Queue(int userId) => Safe(() => Db.Query($"{Select} WHERE UserID = $u AND State = 'Queued' ORDER BY SendAt", Read, ("$u", userId)));

    /// <summary>The account's recent sends that are done or failed, newest first.</summary>
    public static List<ScheduledSend> Recent(int userId, int limit = 10) =>
        Safe(() => Db.Query($"{Select} WHERE UserID = $u AND State <> 'Queued' ORDER BY SendAt DESC LIMIT {limit}", Read, ("$u", userId)));

    private static List<ScheduledSend> Safe(Func<List<ScheduledSend>> read)
    {
        try
        {
            return read();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    /// <summary>Moves a queued send to another time.</summary>
    public static string? Reschedule(int userId, int id, DateTime sendAtLocal, DateTime? nowLocal = null)
    {
        if (sendAtLocal <= (nowLocal ?? DateTime.Now)) return "Choose a time in the future.";
        Db.Execute("UPDATE ScheduledSends SET SendAt = $at WHERE ID = $id AND UserID = $u AND State = 'Queued'", ("$at", Iso(sendAtLocal.ToUniversalTime())), ("$id", id), ("$u", userId));
        return null;
    }

    /// <summary>Cancels a queued send; it never goes out.</summary>
    public static void Cancel(int userId, int id) =>
        Db.Execute("UPDATE ScheduledSends SET State = 'Cancelled', AttachmentData = NULL WHERE ID = $id AND UserID = $u AND State = 'Queued'", ("$id", id), ("$u", userId));

    /// <summary>Makes a queued send due now: the service (or this computer at its next check) sends it.</summary>
    public static void SendNow(int userId, int id, DateTime? nowLocal = null) =>
        Db.Execute("UPDATE ScheduledSends SET SendAt = $at WHERE ID = $id AND UserID = $u AND State = 'Queued'", ("$at", Iso((nowLocal ?? DateTime.Now).ToUniversalTime())), ("$id", id), ("$u", userId));

    private static readonly HashSet<int> CheckedAtStart = [];

    /// <summary>The first check after an account signs in on this computer (once per run): sends what is due when there is no service.</summary>
    public static int RunDueOnce(int userId, DateTime nowLocal) => FirstCheck(userId) ? RunDue(userId, nowLocal) : 0;

    /// <summary>True the first time it is asked for this account in this run (the start-up checks then run once).</summary>
    public static bool FirstCheck(int userId)
    {
        lock (CheckedAtStart) return CheckedAtStart.Add(userId);
    }

    /// <summary>
    /// A computer without a sync service sends the account's due messages (the first check after sign-in). With a service this does
    /// nothing, so a send never goes out twice. Emails are left to the service. Returns how many went out.
    /// </summary>
    public static int RunDue(int userId, DateTime nowLocal, Func<SqliteTransaction, int, string, int>? post = null)
    {
        if (HasService()) return 0;
        post ??= (transaction, conversation, body) => Conversations.SendIn(transaction, conversation, body, nowLocal, null);
        var sent = 0;
        foreach (var item in Queue(userId).Where(i => i.Kind == KindMessage && i.SendAtUtc <= nowLocal.ToUniversalTime()))
        {
            try
            {
                if (item.ConversationId is not { } conversation) throw new InvalidOperationException("The conversation is gone.");
                // The post and the mark are one transaction: a stop between them can not post it again.
                using var connection = Db.Open();
                using var transaction = Db.BeginWrite(connection);
                var marked = Db.Execute(transaction, "UPDATE ScheduledSends SET State = 'Sent', SentAt = $at WHERE ID = $id AND State = 'Queued'", ("$at", Iso(DateTime.UtcNow)), ("$id", item.Id));
                if (marked != 1) continue;
                post(transaction, conversation, item.Body);
                transaction.Commit();
                sent++;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Db.Execute("UPDATE ScheduledSends SET State = 'Failed', Problem = $p WHERE ID = $id AND State = 'Queued'", ("$p", e.Message), ("$id", item.Id));
            }
        }

        return sent;
    }
}
