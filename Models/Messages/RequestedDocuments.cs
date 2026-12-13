using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Messages;

/// <summary>A document the practice asked a site for in a conversation (MSG.04), and the file the site sent for it.</summary>
public sealed record RequestedDocument(int Id, int ConversationId, string Label, DateTime? DueDate, string? RequestedByName, DateTime RequestedDate,
    int? AttachmentId, int? ProvidedByUserId, string? ProvidedByName, DateTime? ProvidedDate)
{
    /// <summary>The site sent a file for it.</summary>
    public bool IsProvided => AttachmentId is not null && ProvidedDate is not null;

    /// <summary>Not sent and past its due day.</summary>
    public bool IsLate(DateTime today) => !IsProvided && DueDate is { } due && due.Date < today.Date;

    /// <summary>"Sent by Jo Bloggs on 2026-11-18", "Needed by 2026-11-20", or "Needed".</summary>
    public string StateText => IsProvided
        ? $"Sent by {ProvidedByName ?? "the site"} on {ProvidedDate!.Value.ToIsoDay()}"
        : DueDate is { } due ? $"Needed by {due.ToIsoDay()}" : "Needed";
}

/// <summary>
/// Requested documents (MSG.04, table <c>RequestedDocuments</c>, synced): staff ask a site for documents in a conversation as a
/// checklist (a floor plan, a service report, an equipment list), with an optional due day; the site sends a file for each, which
/// ticks it off. The file travels as an ordinary message file (D309) on a Site message in the same conversation. A client account
/// sends each item once, only on its own sites (the client-writes allow-list, <see cref="ClientWrites"/>, checked again by the
/// sync service); staff add items, ask again or remove one. Every change is in the audit trail (entity RequestedDocument).
/// </summary>
public static class RequestedDocuments
{
    private const string Entity = "RequestedDocument";

    /// <summary>The most items one request adds.</summary>
    public const int MaxItems = 20;

    internal static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RequestedDocuments (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   ConversationID  INTEGER NOT NULL,
                                   Label  TEXT NOT NULL,
                                   DueDate  TEXT,
                                   RequestedByName  TEXT,
                                   RequestedDate  TEXT NOT NULL,
                                   AttachmentID  INTEGER,
                                   ProvidedByUserID  INTEGER,
                                   ProvidedByName  TEXT,
                                   ProvidedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_RequestedDocuments_Conversation ON RequestedDocuments(ConversationID);
                               """);

    private const string Columns =
        "ID, ConversationID, Label, DueDate, RequestedByName, RequestedDate, AttachmentID, ProvidedByUserID, ProvidedByName, ProvidedDate";

    private static RequestedDocument Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Date(3), r.Str(4), r.Date(5) ?? DateTime.MinValue, r.Int(6), r.Int(7), r.Str(8),
        VisitAnswers.Local(r.Date(9)));

    /// <summary>The items of the given conversations, in the order they were asked; empty when the table does not exist yet.</summary>
    public static List<RequestedDocument> ForConversations(IEnumerable<int> conversationIds)
    {
        var ids = conversationIds.Distinct().ToList();
        if (ids.Count == 0) return new List<RequestedDocument>();
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "RequestedDocuments")) return new List<RequestedDocument>();
        var list = string.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return Db.Query(connection, $"SELECT {Columns} FROM RequestedDocuments WHERE ConversationID IN ({list}) ORDER BY RequestedDate, ID", Read);
    }

    /// <summary>
    /// Staff ask the site of a conversation for documents: one item per name (blank names skipped, the same name once), with an
    /// optional due day, and a practice message listing them so the site is told. Returns how many items were added.
    /// </summary>
    public static int Request(int conversationId, IEnumerable<string> labels, DateTime? dueDate, DateTime now)
    {
        var user = GlobalConfig.currentUser;
        ClientAccess.EnsureCanEdit(user);
        var names = labels.Select(l => l.NullIfBlank()).OfType<string>().Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (names.Count == 0) throw new ArgumentException("Name at least one document.", nameof(labels));
        if (names.Count > MaxItems) throw new ArgumentException($"Ask for at most {MaxItems} documents at a time.", nameof(labels));
        if (names.FirstOrDefault(n => n.Length > ClientWrites.MaxLabelLength) is { } longName)
            throw new ArgumentException($"Keep each name under {ClientWrites.MaxLabelLength} characters: {longName[..40]}…", nameof(labels));
        if (dueDate is { } due && due.Date < now.Date) throw new ArgumentException("The due day can't be in the past.", nameof(dueDate));

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Conversations WHERE ID = $c", ("$c", conversationId)) == 0)
            throw new InvalidOperationException("That conversation no longer exists.");
        foreach (var name in names)
        {
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO RequestedDocuments (ConversationID, Label, DueDate, RequestedByName, RequestedDate)
                                                 VALUES ($c, $l, $due, $by, $now)
                                                 """, ("$c", conversationId), ("$l", name), ("$due", dueDate?.ToIsoDay()), ("$by", user!.DisplayName),
                ("$now", Stamp(now)));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Label", null, name);
        }
        Conversations.SendFilesIn(transaction, conversationId, RequestText(names, dueDate), null, now);
        transaction.Commit();
        return names.Count;
    }

    /// <summary>The practice message that lists the documents asked for.</summary>
    public static string RequestText(IReadOnlyList<string> names, DateTime? dueDate) =>
        $"Please send {(names.Count == 1 ? "this document" : "these documents")}{(dueDate is { } due ? $" by {due.ToIsoDay()}" : "")}:" +
        Environment.NewLine + string.Join(Environment.NewLine, names.Select(n => "• " + n)) + Environment.NewLine +
        "Use Send File beside each one in this conversation.";

    /// <summary>
    /// The site (or staff for it) sends the file for an item that is still needed: a message in the item's conversation carries the
    /// file, and the item names that file. A client account only on its own sites. Returns the message's ID.
    /// </summary>
    public static int Provide(int itemId, AttachmentFile file, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var item = Db.Query(transaction, $"SELECT {Columns} FROM RequestedDocuments WHERE ID = $id", Read, ("$id", itemId)).FirstOrDefault()
                   ?? throw new InvalidOperationException("That document is no longer asked for.");
        if (item.IsProvided || item.AttachmentId is not null) throw new InvalidOperationException("That document was already sent.");
        // The message checks who may write in the conversation (a client account only on its own sites) and the file itself.
        var messageId = Conversations.SendFilesIn(transaction, item.ConversationId, $"Sent: {item.Label}", [file], now);
        var attachmentId = Db.Query(transaction, "SELECT ID FROM MessageAttachments WHERE MessageID = $m ORDER BY ID LIMIT 1", r => r.Int(0),
            ("$m", messageId)).FirstOrDefault() ?? throw new InvalidOperationException("The file was not saved.");
        var user = GlobalConfig.currentUser!;
        Db.Execute(transaction, """
                                UPDATE RequestedDocuments SET AttachmentID = $a, ProvidedByUserID = $u, ProvidedByName = $n, ProvidedDate = $d
                                WHERE ID = $id
                                """, ("$a", attachmentId), ("$u", user.UserId), ("$n", user.DisplayName), ("$d", ClientWrites.Stamp(now)), ("$id", itemId));
        AuditTrail.Record(transaction, Entity, Key(itemId), AuditTrail.Changed, "Provided", null, file.FileName.Trim());
        transaction.Commit();
        return messageId;
    }

    /// <summary>Staff ask again for an item that was sent (the file stays on its message). Administrators and physicists only.</summary>
    public static void AskAgain(int itemId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var item = Db.Query(transaction, $"SELECT {Columns} FROM RequestedDocuments WHERE ID = $id", Read, ("$id", itemId)).FirstOrDefault()
                   ?? throw new InvalidOperationException("That document is no longer asked for.");
        if (!item.IsProvided) return;
        Db.Execute(transaction, "UPDATE RequestedDocuments SET AttachmentID = NULL, ProvidedByUserID = NULL, ProvidedByName = NULL, ProvidedDate = NULL WHERE ID = $id",
            ("$id", itemId));
        AuditTrail.Record(transaction, Entity, Key(itemId), AuditTrail.Changed, "Provided", item.ProvidedDate?.ToIsoDay(), null);
        transaction.Commit();
    }

    /// <summary>Staff take an item off the list (a sent file stays on its message). Administrators and physicists only.</summary>
    public static void Remove(int itemId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var label = Db.Query(transaction, "SELECT Label FROM RequestedDocuments WHERE ID = $id", r => r.Str(0), ("$id", itemId)).FirstOrDefault();
        if (label is null) return;
        Db.Execute(transaction, "DELETE FROM RequestedDocuments WHERE ID = $id", ("$id", itemId));
        AuditTrail.Record(transaction, Entity, Key(itemId), AuditTrail.Deleted, "Label", label, null);
        transaction.Commit();
    }

    /// <summary>Removes the items of a site's conversations (only when the site itself is deleted), before their messages go.</summary>
    internal static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'RequestedDocuments'") == 0) return;
        Db.Execute(transaction, "DELETE FROM RequestedDocuments WHERE ConversationID IN (SELECT ID FROM Conversations WHERE SiteID = $s)", ("$s", siteId));
    }

    private static string Stamp(DateTime when) => when.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
