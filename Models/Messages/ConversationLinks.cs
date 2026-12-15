using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Boards;
using Olympus_2.Services;

namespace Olympus_2.Models.Messages;

/// <summary>What a visit's arrival notice has got so far (MSG.05): when it was sent and the site's newest answer after it.</summary>
public sealed record ArrivalNoticeState(string ConversationKey, DateTime SentDate, string? ReplyBy, string? Reply, DateTime? ReplyDate)
{
    public string Text => Reply is null
        ? $"Arrival notice sent {SentDate.ToIsoDay()} · no answer yet"
        : $"Arrival notice sent {SentDate.ToIsoDay()} · {ReplyBy ?? "The site"} answered {ReplyDate?.ToIsoDay()}: {Short(Reply)}";

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 70 ? line : line[..67].TrimEnd() + "…";
    }
}

/// <summary>
/// Links between conversations and Boards tasks, staff only (MSG.03, MSG.05; <c>Conversations.TaskID</c>, hidden from clients): a
/// conversation turned into a task or visit with its site and unit filled in, the row a task came from, and a visit's arrival
/// notice to the site (a practice message with <see cref="ConversationMessage.ArrivalNotice"/>), which the site confirms or asks
/// to move with an ordinary message.
/// </summary>
public static class ConversationLinks
{
    /// <summary>The arrival notice's text (block 9 tokens: {site}, {day}, {time}, {units}; [[…]] drops a part with an empty token).</summary>
    public const string ArrivalTemplate =
        "We plan to arrive at {site} on {day} at {time}[[ to test {units}]]. Please free the rooms and units for the visit, and let us know " +
        "of any access needs (badges, escorts, parking). Use Confirm below, or Ask to Move if the day does not suit you.";

    /// <summary>
    /// Turns a row into a Boards task (or a visit, <paramref name="kind"/>) assigned to <paramref name="actor"/>, undated in its
    /// board's first To do column, with the site and unit filled in, and links the row's conversation to it (started when the row
    /// has none). Returns the task's ID.
    /// </summary>
    public static int CreateTask(ConversationEntry entry, TaskKind kind, string siteName, User actor, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ClientAccess.EnsureCanEdit(actor);
        var unitId = MessageTriage.UnitOf(entry);
        var conversationId = entry.Conversation?.Id ?? entry.Kind switch
        {
            ConversationEntryKind.Request => Conversations.Start(entry.SiteId, entry.Title, ClientWrites.RequestConversation, entry.Request!.Id, null, now),
            ConversationEntryKind.FollowUp => Conversations.Start(entry.SiteId, entry.Title, ClientWrites.FollowUpConversation, null, entry.Issue!.Id, now),
            _ => throw new InvalidOperationException("That conversation no longer exists.")
        };
        var last = entry.LastMessage;
        var start = now.Date.AddHours(9);
        var task = new CalendarTask
        {
            Kind = kind,
            Name = kind == TaskKind.Visit ? $"Visit {siteName}" : entry.Title,
            Description = string.Join(Environment.NewLine, new[]
            {
                $"From the conversation \"{entry.Title}\" with {siteName} on the Messages page.",
                last is null ? null : $"{last.SentByName ?? (last.FromPractice ? "Practice" : siteName)} on {last.SentDate.ToIsoDay()}: {last.Body}"
            }.Where(s => s is not null)),
            IsScheduled = false,
            StartAt = start,
            EndAt = start.AddHours(1),
            AssignedUserId = actor.UserId ?? 0,
            AssignedUserName = actor.DisplayName,
            SiteId = entry.SiteId,
            UnitId = unitId,
            FollowUpId = entry.Issue?.Id,
            VisitUnitIds = kind == TaskKind.Visit && unitId is { } u ? [u] : null,
        };
        var taskId = CalendarTaskRepository.SaveTask(task, [], [], actor);
        Link(conversationId, taskId);
        return taskId;
    }

    /// <summary>Links a conversation to a Boards task (audited; staff only).</summary>
    public static void Link(int conversationId, int? taskId)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT TaskID FROM Conversations WHERE ID = $id", r => r.Int(0)?.ToString(CultureInfo.InvariantCulture) ?? "",
            ("$id", conversationId)).FirstOrDefault() ?? throw new InvalidOperationException("That conversation no longer exists.");
        Db.Execute(transaction, "UPDATE Conversations SET TaskID = $t WHERE ID = $id", ("$t", taskId), ("$id", conversationId));
        AuditTrail.Record(transaction, "Conversation", conversationId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "TaskID",
            before.NullIfBlank(), taskId?.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>
    /// The Messages row a task belongs to (MSG.03, linked both ways): the conversation linked to it, else the client request it
    /// schedules, else the told follow-up it is for. Null when none; staff only.
    /// </summary>
    public static string? KeyForTask(int taskId)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return null;
        using var connection = Db.Open();
        if (Db.TableExists(connection, "Conversations") && Db.HasColumn(connection, "Conversations", "TaskID")
                                                        && Db.Query(connection, "SELECT ID, Kind, RequestID, TestIssueID FROM Conversations WHERE TaskID = $t ORDER BY ID DESC LIMIT 1",
                                                            r => (Id: r.Int(0) ?? 0, Kind: r.Str(1), Request: r.Int(2), Issue: r.Int(3)), ("$t", taskId)).FirstOrDefault() is { Id: > 0 } c)
            return c.Request is { } r ? ConversationList.RequestKey(r) : c.Issue is { } i ? ConversationList.FollowUpKey(i) : ConversationList.MessageKey(c.Id);
        if (Db.TableExists(connection, "ClientRequests")
            && Db.Query(connection, "SELECT ID FROM ClientRequests WHERE TaskID = $t ORDER BY ID DESC LIMIT 1", r => r.Int(0), ("$t", taskId)).FirstOrDefault() is { } request)
            return ConversationList.RequestKey(request);
        if (Db.TableExists(connection, "CalendarTasks")
            && Db.Query(connection, """
                                    SELECT t.FollowUpID FROM CalendarTasks t JOIN TestIssues i ON i.ID = t.FollowUpID
                                    WHERE t.ID = $t AND i.NotifiedDate IS NOT NULL AND i.SessionID <> 0
                                    """, r => r.Int(0), ("$t", taskId)).FirstOrDefault() is { } issue)
            return ConversationList.FollowUpKey(issue);
        return null;
    }

    /// <summary>The arrival notice's text for a visit, from <see cref="ArrivalTemplate"/>.</summary>
    public static string ArrivalText(string siteName, DateTime start, IEnumerable<string> unitNames, bool hasTime)
    {
        var units = unitNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        return LetterDrafts.Fill(ArrivalTemplate, new Dictionary<string, string?>
        {
            ["site"] = siteName,
            ["day"] = start.ToString("dddd d MMMM", CultureInfo.CurrentCulture),
            ["time"] = hasTime ? start.ToString("HH:mm", CultureInfo.CurrentCulture) : "the start of the day",
            ["units"] = units.Count == 0 ? null : string.Join(", ", units),
        });
    }

    /// <summary>
    /// Sends a visit's arrival notice to its site (staff only): in the conversation linked to the task, else a new one "Visit on …"
    /// linked to it. Returns the conversation's ID.
    /// </summary>
    public static int SendArrivalNotice(int taskId, int siteId, string subject, string text, DateTime now, string? reminderKey = null,
        Action<SqliteTransaction>? alsoInTransaction = null)
    {
        ClientAccess.EnsureCanEdit(GlobalConfig.currentUser);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        // A visit reminder (Q65) gives the conversation and the message Uids worked out from the visit and its day, so two computers that
        // both send it write the same two records, which sync joins into one.
        var conversationUid = reminderKey is null ? null : SyncUid.Deterministic("Conversations", "visit-reminder:" + reminderKey);
        var messageUid = reminderKey is null ? null : SyncUid.Deterministic("Messages", "visit-reminder:" + reminderKey);
        // A Uid someone else already holds (a client or an older record claimed it) is never shared: the reminder then takes a random one, so it still goes out.
        if (conversationUid is not null && UidTaken(transaction, "Conversations", conversationUid)) conversationUid = SyncUid.New();
        if (messageUid is not null && UidTaken(transaction, "Messages", messageUid)) messageUid = SyncUid.New();
        var conversationId = Db.Query(transaction, "SELECT ID FROM Conversations WHERE TaskID = $t AND SiteID = $s ORDER BY ID DESC LIMIT 1", r => r.Int(0),
            ("$t", taskId), ("$s", siteId)).FirstOrDefault();
        if (conversationId is null)
        {
            conversationId = Conversations.StartIn(transaction, siteId, subject, now, conversationUid);
            Db.Execute(transaction, "UPDATE Conversations SET TaskID = $t WHERE ID = $id", ("$t", taskId), ("$id", conversationId));
        }
        Conversations.SendIn(transaction, conversationId.Value, text, now, ConversationMessage.ArrivalNotice, messageUid);
        alsoInTransaction?.Invoke(transaction);
        transaction.Commit();
        return conversationId.Value;
    }

    private static bool UidTaken(SqliteTransaction transaction, string table, string uid) =>
        (Db.Query(transaction, $"SELECT COUNT(*) FROM {table} WHERE Uid = $u", r => r.GetInt32(0), ("$u", uid)).FirstOrDefault()) > 0;

    /// <summary>The newest arrival notice of a task and the site's newest answer after it (null when none was sent; staff only).</summary>
    public static ArrivalNoticeState? ArrivalState(int taskId)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return null;
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "Conversations") || !Db.HasColumn(connection, "Conversations", "TaskID")) return null;
        var notice = Db.Query(connection, """
                                          SELECT m.ID, m.ConversationID, m.SentDate FROM Messages m JOIN Conversations c ON c.ID = m.ConversationID
                                          WHERE c.TaskID = $t AND m.Notice = $n ORDER BY m.SentDate DESC, m.ID DESC LIMIT 1
                                          """, r => (Id: r.Int(0) ?? 0, Conversation: r.Int(1) ?? 0, Sent: r.Date(2) ?? DateTime.MinValue),
            ("$t", taskId), ("$n", ConversationMessage.ArrivalNotice)).FirstOrDefault();
        if (notice.Id == 0) return null;
        var reply = Db.Query(connection, """
                                         SELECT SentByName, Body, SentDate FROM Messages
                                         WHERE ConversationID = $c AND Side = $site AND (SentDate > $at OR (SentDate = $at AND ID > $id))
                                         ORDER BY SentDate DESC, ID DESC LIMIT 1
                                         """, r => (By: r.Str(0), Body: r.Str(1), At: r.Date(2)),
            ("$c", notice.Conversation), ("$site", ClientWrites.SiteSide), ("$at", notice.Sent.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            ("$id", notice.Id)).FirstOrDefault();
        return new ArrivalNoticeState(ConversationList.MessageKey(notice.Conversation), notice.Sent, reply.By, reply.Body, reply.At);
    }

    /// <summary>What Confirm sends for the site (MSG.05).</summary>
    public const string ConfirmText = "Confirmed. We will be ready for your visit.";

    /// <summary>What Ask to Move puts in the site's message box to finish.</summary>
    public const string AskToMoveText = "Could we move the visit to another day? These days suit us: ";

    /// <summary>What Confirm Receipt sends for the site with the report's card (MSG.16).</summary>
    public const string ReceiptText = "Report received. Thank you.";
}
