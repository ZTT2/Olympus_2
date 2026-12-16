using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Messages;

/// <summary>
/// The Messages data (item 30, D309): conversations between a site and the practice, their messages, read receipts and files
/// (tables <c>Conversations</c>, <c>Messages</c>, <c>MessageReads</c>, <c>MessageAttachments</c>; synced). Staff (administrators
/// and physicists) write in any conversation; a client account writes only on its assigned sites, under the allow-list in
/// <see cref="ClientWrites"/> (checked here by <see cref="ClientAccess"/> and again by the sync service): it starts a
/// conversation, sends a Site message with at most a unit or report card, marks its own reads and attaches files to its own
/// messages. Nobody edits or deletes a sent message; a site's conversations go only with the site. Starting a conversation and
/// sending a message are in the audit trail (entities Conversation, Message).
/// </summary>
public static partial class Conversations
{
    private const string ConversationEntity = "Conversation";
    private const string MessageEntity = "Message";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS Conversations (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Subject  TEXT NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   RequestID  INTEGER,
                                   TestIssueID  INTEGER,
                                   StartedByUserID  INTEGER,
                                   StartedByName  TEXT,
                                   StartedDate  TEXT NOT NULL,
                                   AssignedUserID  INTEGER);
                               CREATE INDEX IF NOT EXISTS IX_Conversations_Site ON Conversations(SiteID);
                               CREATE TABLE IF NOT EXISTS Messages (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ConversationID  INTEGER NOT NULL,
                                   Side  TEXT NOT NULL,
                                   Body  TEXT NOT NULL,
                                   SentByUserID  INTEGER,
                                   SentByName  TEXT,
                                   SentDate  TEXT NOT NULL,
                                   UnitID  INTEGER,
                                   TestSessionID  INTEGER,
                                   ReportDeliveryID  INTEGER,
                                   TestIssueID  INTEGER);
                               CREATE INDEX IF NOT EXISTS IX_Messages_Conversation ON Messages(ConversationID);
                               CREATE TABLE IF NOT EXISTS MessageReads (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   MessageID  INTEGER NOT NULL,
                                   UserID  INTEGER,
                                   ReaderName  TEXT,
                                   ReadDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_MessageReads_Message ON MessageReads(MessageID);
                               CREATE TABLE IF NOT EXISTS MessageAttachments (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   MessageID  INTEGER NOT NULL,
                                   FileName  TEXT NOT NULL,
                                   Data  BLOB NOT NULL,
                                   AddedDate  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_MessageAttachments_Message ON MessageAttachments(MessageID);
                               CREATE TABLE IF NOT EXISTS QuickReplies (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Body  TEXT NOT NULL,
                                   SortOrder  INTEGER NOT NULL DEFAULT 0,
                                   CreatedDate  TEXT NOT NULL);
                               """);
        // The ideas wave (MSG.03, MSG.05): the Boards task a conversation was turned into (staff only), and a practice message's notice kind.
        if (!Db.HasColumn(connection, "Conversations", "TaskID")) Db.Execute(connection, "ALTER TABLE Conversations ADD COLUMN TaskID INTEGER");
        if (!Db.HasColumn(connection, "Messages", "Notice")) Db.Execute(connection, "ALTER TABLE Messages ADD COLUMN Notice TEXT");
        // The email bridge (MSG.20): Email on a Site message the sync service posted from a contact's emailed reply.
        if (!Db.HasColumn(connection, "Messages", "Via")) Db.Execute(connection, "ALTER TABLE Messages ADD COLUMN Via TEXT");
        // Q77: the modality staff say a conversation is about; a contact limited to other modalities does not get it.
        Db.EnsureColumns(connection, "Conversations", ("Modality", "TEXT"));
        TeamChannels.CreateTables(connection);
        RequestedDocuments.CreateTables(connection);   // documents asked of a site (MSG.04)
    }

    // ------------------------------------------------------------------ reads

    private const string ConversationColumns =
        "ID, SiteID, Subject, Kind, RequestID, TestIssueID, StartedByUserID, StartedByName, StartedDate, AssignedUserID, TaskID, Modality";

    private static Conversation ReadConversation(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Str(3) ?? ClientWrites.MessageConversation, r.Int(4), r.Int(5), r.Int(6),
        r.Str(7), r.Date(8) ?? DateTime.MinValue, r.Int(9), r.Int(10), r.Str(11));

    private const string MessageColumns =
        "m.ID, m.ConversationID, m.Side, m.Body, m.SentByUserID, m.SentByName, m.SentDate, m.UnitID, m.TestSessionID, m.ReportDeliveryID, m.TestIssueID, m.Notice, m.Via";

    private static ConversationMessage ReadMessage(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? ClientWrites.SiteSide, r.Str(3) ?? string.Empty, r.Int(4), r.Str(5), r.Date(6) ?? DateTime.MinValue,
        r.Int(7), r.Int(8), r.Int(9), r.Int(10), r.Str(11), r.Str(12));

    /// <summary>
    /// The conversations of the given sites (every site when null) with their messages, read receipts and the files' names and
    /// sizes; empty when the tables do not exist yet (any thread). A <paramref name="viewer"/> limited to some modalities (Q77) gets
    /// only the conversations and messages of its area, as the sync service sends them.
    /// </summary>
    public static MessageData Read(IReadOnlySet<int>? siteIds, User? viewer = null)
    {
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "Conversations")) return MessageData.Empty;
        var area = ClientAccess.AreaRowsOf(viewer ?? GlobalConfig.currentUser);
        var conversations = Db.Query(connection, $"SELECT {ConversationColumns} FROM Conversations WHERE {LiveRecords.SiteId("SiteID")} ORDER BY StartedDate, ID", ReadConversation)
            .Where(c => (siteIds is null || siteIds.Contains(c.SiteId)) && (area is null || area.Shows(connection, "Conversations", c.Id))).ToList();
        var ids = conversations.Select(c => c.Id).ToHashSet();
        var messages = Db.Query(connection, $"SELECT {MessageColumns} FROM Messages m ORDER BY m.SentDate, m.ID", ReadMessage)
            .Where(m => ids.Contains(m.ConversationId) && (area is null || area.Shows(connection, "Messages", m.Id))).ToList();
        var messageIds = messages.Select(m => m.Id).ToHashSet();
        var reads = Db.Query(connection, "SELECT MessageID, UserID, ReaderName, ReadDate FROM MessageReads ORDER BY ReadDate, ID",
                r => new MessageRead(r.Int(0) ?? 0, r.Int(1), r.Str(2), r.Date(3) ?? DateTime.MinValue))
            .Where(r => messageIds.Contains(r.MessageId)).ToList();
        var files = Db.Query(connection, "SELECT ID, MessageID, FileName, length(Data), AddedDate FROM MessageAttachments ORDER BY ID",
                r => new MessageAttachment(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "file", r.IsDBNull(3) ? 0 : r.GetInt64(3), r.Date(4) ?? DateTime.MinValue))
            .Where(f => messageIds.Contains(f.MessageId)).ToList();
        return new MessageData(conversations, messages, reads, files);
    }

    public static Conversation? Get(int conversationId) =>
        Db.QueryFirst($"SELECT {ConversationColumns} FROM Conversations WHERE ID = $id", ReadConversation, ("$id", conversationId));

    /// <summary>The bytes of a file on a message the signed-in account can see; null when it is gone or on a site it can't see.</summary>
    public static byte[]? AttachmentData(int attachmentId)
    {
        using var connection = Db.Open();
        var found = Db.Query(connection, """
                                         SELECT a.Data, CAST(c.SiteID AS INTEGER) FROM MessageAttachments a
                                         JOIN Messages m ON m.ID = a.MessageID JOIN Conversations c ON c.ID = m.ConversationID
                                         WHERE a.ID = $id
                                         """, r => (Data: r.IsDBNull(0) ? null : (byte[])r.GetValue(0), Site: r.Int(1)), ("$id", attachmentId)).FirstOrDefault();
        if (found.Data is null || found.Site is not { } site) return null;
        if (ClientAccess.AreaRowsOf(GlobalConfig.currentUser) is { } area && !area.Shows(connection, "MessageAttachments", attachmentId)) return null;
        return ClientAccess.VisibleSiteIds(GlobalConfig.currentUser) is { } visible && !visible.Contains(site) ? null : found.Data;
    }

    // ------------------------------------------------------------------ writes

    /// <summary>
    /// The signed-in account starts a conversation on <paramref name="siteId"/>: a free message (a subject), or the conversation
    /// of a request or a told follow-up of that site (at most one each: the existing one is returned). Staff on any site; a client
    /// account on its own sites only, never about a follow-up its site was not told about. Returns the conversation's ID.
    /// </summary>
    public static int Start(int siteId, string subject, string kind, int? requestId, int? testIssueId, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Start(transaction, siteId, subject, kind, requestId, testIssueId, now);
        transaction.Commit();
        return id;
    }

    private static int Start(SqliteTransaction transaction, int siteId, string subject, string kind, int? requestId, int? testIssueId, DateTime now, string? uid = null,
        string? modality = null)
    {
        var user = Writer(transaction, siteId);
        if (modality is not null && ClientAccess.IsClient(user)) throw new UnauthorizedAccessException("Only the practice says what a conversation is about.");
        var title = subject.NullIfBlank() ?? throw new ArgumentException("Give the message a subject.", nameof(subject));
        if (title.Length > ClientWrites.MaxSubjectLength) throw new ArgumentException($"Keep the subject under {ClientWrites.MaxSubjectLength} characters.", nameof(subject));
        switch (kind)
        {
            case ClientWrites.MessageConversation when requestId is null && testIssueId is null:
                break;
            case ClientWrites.RequestConversation when requestId is { } request && testIssueId is null:
                if (Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM ClientRequests WHERE ID = $id", r => r.Int(0), ("$id", request)).FirstOrDefault() != siteId)
                    throw new UnauthorizedAccessException(ClientAccess.OtherSiteMessage);
                if (Existing(transaction, "RequestID", request) is { } forRequest) return forRequest;
                break;
            case ClientWrites.FollowUpConversation when testIssueId is { } issue && requestId is null:
                var told = Db.Query(transaction, """
                                                 SELECT CAST(u.SiteID AS INTEGER), i.NotifiedDate IS NOT NULL FROM TestIssues i
                                                 JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL JOIN Units u ON u.ID = s.UnitID
                                                 WHERE i.ID = $id
                                                 """, r => (Site: r.Int(0), Told: r.Bool(1) == true), ("$id", issue)).FirstOrDefault();
                if (told.Site != siteId) throw new UnauthorizedAccessException(ClientAccess.OtherSiteMessage);
                if (ClientAccess.IsClient(user) && !told.Told) throw new UnauthorizedAccessException("Your site was not told about this follow-up.");
                if (Existing(transaction, "TestIssueID", issue) is { } forIssue) return forIssue;
                break;
            default:
                throw new ArgumentException("Not a kind of conversation.", nameof(kind));
        }

        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO Conversations (SiteID, Subject, Kind, RequestID, TestIssueID, StartedByUserID, StartedByName, StartedDate, Modality, Uid)
                                             VALUES ($site, $subject, $kind, $request, $issue, $user, $name, $now, $modality, $uid)
                                             """, ("$site", siteId), ("$subject", title), ("$kind", kind), ("$request", requestId), ("$issue", testIssueId),
            ("$user", user.UserId), ("$name", user.DisplayName), ("$now", Stamp(now)), ("$modality", modality.NullIfBlank()), ("$uid", uid));
        AuditTrail.Record(transaction, ConversationEntity, Key(id), AuditTrail.Created, "Subject", null, title);
        return id;
    }

    /// <summary>Starts a free conversation inside the caller's transaction (the arrival notice, MSG.05).</summary>
    internal static int StartIn(SqliteTransaction transaction, int siteId, string subject, DateTime now, string? uid = null, string? modality = null) =>
        Start(transaction, siteId, subject, ClientWrites.MessageConversation, null, null, now, uid, modality);

    /// <summary>Sends a practice message with a notice kind inside the caller's transaction (the arrival notice, MSG.05).</summary>
    internal static int SendIn(SqliteTransaction transaction, int conversationId, string body, DateTime now, string? notice, string? uid = null) =>
        Send(transaction, conversationId, body, null, null, now, notice, uid);

    /// <summary>Sends a message with files inside the caller's transaction (a requested document, MSG.04); the same checks as Send.</summary>
    internal static int SendFilesIn(SqliteTransaction transaction, int conversationId, string body, IReadOnlyList<AttachmentFile>? files, DateTime now) =>
        Send(transaction, conversationId, body, null, files, now);

    /// <summary>
    /// The sent reports the record cards point at (MSG.16), by ReportDeliveries ID: the test session and the day the site
    /// acknowledged it (null while it has not). Empty when the table is missing.
    /// </summary>
    public static IReadOnlyDictionary<int, (int SessionId, DateTime? Acknowledged)> ReportReceipts(IEnumerable<int> deliveryIds)
    {
        var wanted = deliveryIds.ToHashSet();
        if (wanted.Count == 0) return new Dictionary<int, (int, DateTime?)>();
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "ReportDeliveries")) return new Dictionary<int, (int, DateTime?)>();
        return Db.Query(connection, "SELECT ID, SessionID, AcknowledgedDate FROM ReportDeliveries", r => (Id: r.Int(0) ?? 0, Session: r.Int(1) ?? 0, Ack: r.Date(2)))
            .Where(d => wanted.Contains(d.Id)).ToDictionary(d => d.Id, d => (d.Session, d.Ack));
    }

    private static int? Existing(SqliteTransaction transaction, string column, int id) =>
        Db.Query(transaction, $"SELECT ID FROM Conversations WHERE {column} = $id ORDER BY ID LIMIT 1", r => r.Int(0), ("$id", id)).FirstOrDefault();

    /// <summary>
    /// The signed-in account sends a message in a conversation: the text, an optional record card of the conversation's site and
    /// optional files (each at most 10 MB, any type). Staff send as the practice; a client
    /// account as its site, only in a conversation of its own sites, with a unit or report card at most. Returns the message's ID.
    /// </summary>
    public static int Send(int conversationId, string body, MessageCard? card, IReadOnlyList<AttachmentFile>? files, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Send(transaction, conversationId, body, card, files, now);
        transaction.Commit();
        return id;
    }

    /// <summary>
    /// Starts the conversation (or finds the one there is) and sends its first message, in one transaction: a new message, or the
    /// first note on a request or follow-up. Staff may say which <paramref name="modality"/> it is about (Q77). Returns the conversation's ID.
    /// </summary>
    public static int StartAndSend(int siteId, string subject, string kind, int? requestId, int? testIssueId, string body, MessageCard? card,
        IReadOnlyList<AttachmentFile>? files, DateTime now, string? modality = null)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var id = Start(transaction, siteId, subject, kind, requestId, testIssueId, now, modality: modality);
        Send(transaction, id, body, card, files, now);
        transaction.Commit();
        return id;
    }

    private static int Send(SqliteTransaction transaction, int conversationId, string body, MessageCard? card, IReadOnlyList<AttachmentFile>? files, DateTime now,
        string? notice = null, string? uid = null)
    {
        var site = Db.Query(transaction, "SELECT CAST(SiteID AS INTEGER) FROM Conversations WHERE ID = $id", r => r.Int(0), ("$id", conversationId)).FirstOrDefault();
        if (site is null) throw new InvalidOperationException("That conversation no longer exists.");
        var user = Writer(transaction, site);
        var client = ClientAccess.IsClient(user);
        if (notice is not null && client) throw new UnauthorizedAccessException("Only the practice sends notices.");
        var text = body.NullIfBlank() ?? throw new ArgumentException("Write a message.", nameof(body));
        if (text.Length > ClientWrites.MaxBodyLength) throw new ArgumentException($"Keep the message under {ClientWrites.MaxBodyLength} characters.", nameof(body));
        if (card is not null) CheckCard(transaction, card, site.Value, client);
        foreach (var file in files ?? [])
        {
            if (!ClientWrites.IsAllowedAttachment(file.FileName))
                throw new ArgumentException($"{file.FileName}: the file needs a plain file name.", nameof(files));
            if (file.Data.Length == 0) throw new ArgumentException($"{file.FileName} is empty.", nameof(files));
            if (file.Data.LongLength > SyncPayload.MaxBlobColumnBytes) throw new ArgumentException($"{file.FileName} is over 10 MB.", nameof(files));
        }

        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO Messages (ConversationID, Side, Body, SentByUserID, SentByName, SentDate, UnitID, TestSessionID,
                                                                   ReportDeliveryID, TestIssueID, Notice, Uid)
                                             VALUES ($c, $side, $body, $user, $name, $now, $unit, $session, $report, $issue, $notice, $uid)
                                             """, ("$c", conversationId), ("$side", client ? ClientWrites.SiteSide : ClientWrites.PracticeSide), ("$body", text),
            ("$notice", notice), ("$uid", uid),
            ("$user", user.UserId), ("$name", user.DisplayName), ("$now", Stamp(now)),
            ("$unit", card?.Kind == MessageCardKind.Unit ? card.RecordId : null), ("$session", card?.Kind == MessageCardKind.TestSession ? card.RecordId : null),
            ("$report", card?.Kind == MessageCardKind.Report ? card.RecordId : null), ("$issue", card?.Kind == MessageCardKind.FollowUp ? card.RecordId : null));
        foreach (var file in files ?? [])
            Db.Insert(transaction, "INSERT INTO MessageAttachments (MessageID, FileName, Data, AddedDate) VALUES ($m, $f, $d, $now)",
                ("$m", id), ("$f", file.FileName.Trim()), ("$d", file.Data), ("$now", Stamp(now)));
        AuditTrail.Record(transaction, MessageEntity, Key(id), AuditTrail.Created, "Conversation", null, Key(conversationId));
        return id;
    }

    /// <summary>
    /// A record card must be a record of the conversation's site that its client accounts can see: a unit, a signed test, a sent
    /// report or a follow-up the site was told about. A client account may attach only a unit or a report.
    /// </summary>
    private static void CheckCard(SqliteTransaction transaction, MessageCard card, int siteId, bool client)
    {
        if (client && card.Kind is not (MessageCardKind.Unit or MessageCardKind.Report))
            throw new UnauthorizedAccessException("You can attach a unit or a report.");
        var sql = card.Kind switch
        {
            MessageCardKind.Unit => "SELECT CAST(SiteID AS INTEGER) FROM Units WHERE ID = $id",
            MessageCardKind.TestSession =>
                "SELECT CAST(u.SiteID AS INTEGER) FROM TestSessions s JOIN Units u ON u.ID = s.UnitID WHERE s.ID = $id AND s.SignedDate IS NOT NULL",
            MessageCardKind.Report =>
                "SELECT CAST(u.SiteID AS INTEGER) FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID JOIN Units u ON u.ID = s.UnitID " +
                "WHERE d.ID = $id AND s.SignedDate IS NOT NULL",
            _ => "SELECT CAST(u.SiteID AS INTEGER) FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL " +
                 "JOIN Units u ON u.ID = s.UnitID WHERE i.ID = $id AND i.NotifiedDate IS NOT NULL"
        };
        if (Db.Query(transaction, sql, r => r.Int(0), ("$id", card.RecordId)).FirstOrDefault() != siteId)
            throw new UnauthorizedAccessException("That record is not one the site can see.");
        if (client && GlobalConfig.currentUser is { } user)
            ClientAccess.EnsureInArea(transaction, user, card.Kind == MessageCardKind.Unit ? card.RecordId
                : Db.Query(transaction, "SELECT s.UnitID FROM ReportDeliveries d JOIN TestSessions s ON s.ID = d.SessionID WHERE d.ID = $id", r => r.Int(0),
                    ("$id", card.RecordId)).FirstOrDefault());
    }

    /// <summary>
    /// Says which modality a conversation is about, or that it is for the whole site (null); staff only (Q77). Contacts limited to other
    /// modalities do not get the conversation, and no limited contact gets one for the whole site.
    /// </summary>
    public static void SetModality(int conversationId, string? modality, User actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ClientAccess.EnsureCanEdit(actor);
        var value = modality.NullIfBlank();
        if (value is not null && ModalityNames.Covered(value).Count == 0) throw new ArgumentException("Choose a modality.", nameof(modality));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT COALESCE(Modality, '') FROM Conversations WHERE ID = $id", r => r.Str(0), ("$id", conversationId)).FirstOrDefault()
                     ?? throw new InvalidOperationException("That conversation no longer exists.");
        if (before.NullIfBlank() == value) return;
        Db.Execute(transaction, "UPDATE Conversations SET Modality = $m WHERE ID = $id", ("$m", value), ("$id", conversationId));
        AuditTrail.Record(transaction, ConversationEntity, Key(conversationId), AuditTrail.Changed, "Modality", before.NullIfBlank(), value);
        transaction.Commit();
    }

    /// <summary>
    /// Read receipts: the signed-in account has read these messages (each once; its own messages are skipped). A client account
    /// marks only messages of its own sites. Returns how many receipts were added.
    /// </summary>
    public static int MarkRead(IEnumerable<int> messageIds, DateTime now)
    {
        var ids = messageIds.Distinct().ToList();
        if (ids.Count == 0 || GlobalConfig.currentUser is not { UserId: { } me } user) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = 0;
        foreach (var id in ids)
        {
            var message = Db.Query(transaction, """
                                                 SELECT CAST(c.SiteID AS INTEGER), m.SentByUserID,
                                                        EXISTS (SELECT 1 FROM MessageReads r WHERE r.MessageID = m.ID AND r.UserID = $me)
                                                 FROM Messages m JOIN Conversations c ON c.ID = m.ConversationID WHERE m.ID = $id
                                                 """, r => (Site: r.Int(0), By: r.Int(1), Read: r.Bool(2) == true), ("$id", id), ("$me", me)).FirstOrDefault();
            if (message.Site is null || message.Read || message.By == me) continue;
            Writer(transaction, message.Site);
            Db.Insert(transaction, "INSERT INTO MessageReads (MessageID, UserID, ReaderName, ReadDate) VALUES ($m, $u, $n, $d)",
                ("$m", id), ("$u", me), ("$n", user.DisplayName), ("$d", Stamp(now)));
            added++;
        }
        transaction.Commit();
        return added;
    }

    /// <summary>Assigns a conversation to a staff account, or clears it (administrators and physicists; option 11).</summary>
    public static void Assign(int conversationId, int? userId, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (actor is null) throw new UnauthorizedAccessException(ClientAccess.ClientMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT AssignedUserID FROM Conversations WHERE ID = $id", r => r.Int(0)?.ToString(CultureInfo.InvariantCulture) ?? "",
            ("$id", conversationId)).FirstOrDefault() ?? throw new InvalidOperationException("That conversation no longer exists.");
        if (userId is { } assignee && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Users WHERE ID = $u AND AccessLevel IN ($a, $p)",
                ("$u", assignee), ("$a", AccessLevels.Administrator), ("$p", AccessLevels.Physicist)) == 0)
            throw new ArgumentException("Assign the conversation to an administrator or physicist.", nameof(userId));
        Db.Execute(transaction, "UPDATE Conversations SET AssignedUserID = $u WHERE ID = $id", ("$u", userId), ("$id", conversationId));
        AuditTrail.Record(transaction, ConversationEntity, Key(conversationId), AuditTrail.Changed, "AssignedUserID", before.NullIfBlank(),
            userId?.ToString(CultureInfo.InvariantCulture));
        transaction.Commit();
    }

    /// <summary>Removes a site's conversations with their messages, receipts and files (only when the site itself is deleted).</summary>
    internal static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Conversations'") == 0) return;
        const string messages = "SELECT m.ID FROM Messages m JOIN Conversations c ON c.ID = m.ConversationID WHERE c.SiteID = $s";
        RequestedDocuments.DeleteForSite(transaction, siteId);
        Db.Execute(transaction, $"DELETE FROM MessageReads WHERE MessageID IN ({messages})", ("$s", siteId));
        Db.Execute(transaction, $"DELETE FROM MessageAttachments WHERE MessageID IN ({messages})", ("$s", siteId));
        Db.Execute(transaction, "DELETE FROM Messages WHERE ConversationID IN (SELECT ID FROM Conversations WHERE SiteID = $s)", ("$s", siteId));
        Db.Execute(transaction, "DELETE FROM Conversations WHERE SiteID = $s", ("$s", siteId));
        // A team channel about the site stays (its talk is the practice's), no longer tied to it (MSG.07).
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TeamChannels'") > 0)
            Db.Execute(transaction, "UPDATE TeamChannels SET SiteID = NULL WHERE SiteID = $s", ("$s", siteId));
    }

    /// <summary>
    /// Who writes on <paramref name="siteId"/>: a client account of the site (<see cref="ClientAccess.EnsureClientOfSite"/>), else an
    /// administrator or physicist. Nobody signed in, a trainee or another site's client is refused.
    /// </summary>
    private static User Writer(SqliteTransaction transaction, int? siteId)
    {
        var user = GlobalConfig.currentUser ?? throw new UnauthorizedAccessException("Sign in to write messages.");
        if (ClientAccess.IsClient(user)) return ClientAccess.EnsureClientOfSite(transaction, siteId);
        ClientAccess.EnsureCanEdit(user);
        SiteArchive.EnsureInUse(transaction, siteId);
        return user;
    }

    private static string Stamp(DateTime when) => when.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
