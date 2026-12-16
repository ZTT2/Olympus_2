using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;

namespace Olympus_2.Models.Messages;

/// <summary>
/// A conversation between a site and the practice (item 30, D309; table <c>Conversations</c>, synced): a free message with a
/// subject, the notes of a client request, or the case of a follow-up the site was told about. <see cref="AssignedUserId"/> is
/// the staff member who answers it (hidden from client accounts).
/// </summary>
public sealed record Conversation(
    int Id,
    int SiteId,
    string Subject,
    string Kind,
    int? RequestId,
    int? TestIssueId,
    int? StartedByUserId,
    string? StartedByName,
    DateTime StartedDate,
    int? AssignedUserId,
    int? TaskId = null,
    string? Modality = null)
{
    public bool IsRequest => Kind == ClientWrites.RequestConversation;
    public bool IsFollowUp => Kind == ClientWrites.FollowUpConversation;
}

/// <summary>
/// One message of a conversation (table <c>Messages</c>, synced, append-only: nobody edits or deletes a sent message).
/// <see cref="Side"/> says whether the practice or the site wrote it. The four record links are its record card (option 9).
/// </summary>
public sealed record ConversationMessage(
    int Id,
    int ConversationId,
    string Side,
    string Body,
    int? SentByUserId,
    string? SentByName,
    DateTime SentDate,
    int? UnitId = null,
    int? TestSessionId = null,
    int? ReportDeliveryId = null,
    int? TestIssueId = null,
    string? Notice = null,
    string? Via = null)
{
    /// <summary><see cref="Notice"/> of a visit arrival notice (MSG.05): the site answers it with Confirm or Ask to Move.</summary>
    public const string ArrivalNotice = "Arrival";

    public bool FromPractice => Side == ClientWrites.PracticeSide;

    public bool IsArrivalNotice => Notice == ArrivalNotice && FromPractice;

    /// <summary>A site contact's reply that came in by email (MSG.20): the sync service posted it; it has no sending account.</summary>
    public bool CameByEmail => Via == Olympus.Sync.Contracts.MailBridge.ViaEmail && !FromPractice;

    /// <summary>The record card the message carries, or null.</summary>
    public MessageCard? Card => (UnitId, TestSessionId, ReportDeliveryId, TestIssueId) switch
    {
        (_, _, { } report, _) => new MessageCard(MessageCardKind.Report, report),
        (_, _, _, { } issue) => new MessageCard(MessageCardKind.FollowUp, issue),
        (_, { } session, _, _) => new MessageCard(MessageCardKind.TestSession, session),
        ({ } unit, _, _, _) => new MessageCard(MessageCardKind.Unit, unit),
        _ => null
    };

    /// <summary>"2026-12-11 10:42".</summary>
    public string SentText => SentDate.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>What a record card points at.</summary>
public enum MessageCardKind
{
    Unit,
    TestSession,
    Report,
    FollowUp
}

/// <summary>A record card on a message (option 9): a link to one record of the conversation's site that the client may see.</summary>
public sealed record MessageCard(MessageCardKind Kind, int RecordId)
{
    /// <summary>"Unit", "Test", "Report", "Follow-up".</summary>
    public string KindText => Kind switch
    {
        MessageCardKind.Unit => "Unit",
        MessageCardKind.TestSession => "Test",
        MessageCardKind.Report => "Report",
        _ => "Follow-up"
    };
}

/// <summary>A read receipt (table <c>MessageReads</c>, synced): who read a message and when.</summary>
public sealed record MessageRead(int MessageId, int? UserId, string? ReaderName, DateTime ReadDate);

/// <summary>A file on a message (table <c>MessageAttachments</c>, synced inside the row); the bytes are read when opened.</summary>
public sealed record MessageAttachment(int Id, int MessageId, string FileName, long SizeBytes, DateTime AddedDate)
{
    /// <summary>"report.pdf · 1.2 MB".</summary>
    public string Text => $"{FileName} · {SizeText(SizeBytes)}";

    public static string SizeText(long bytes) => bytes switch
    {
        >= 1024 * 1024 => (bytes / 1024d / 1024d).ToString("0.0", CultureInfo.CurrentCulture) + " MB",
        >= 1024 => (bytes / 1024d).ToString("0", CultureInfo.CurrentCulture) + " KB",
        _ => bytes.ToString(CultureInfo.CurrentCulture) + " bytes"
    };
}

/// <summary>A file chosen to go with a new message: its name and bytes.</summary>
public sealed record AttachmentFile(string FileName, byte[] Data);

/// <summary>A quick reply (table <c>QuickReplies</c>, synced, staff only): a name and a text with {site}, {unit} and {date}.</summary>
public sealed record QuickReply(int Id, string Name, string Body, int SortOrder);

/// <summary>Everything the Messages page and the bell read about conversations, for the account's visible sites.</summary>
public sealed record MessageData(
    IReadOnlyList<Conversation> Conversations,
    IReadOnlyList<ConversationMessage> Messages,
    IReadOnlyList<MessageRead> Reads,
    IReadOnlyList<MessageAttachment> Attachments)
{
    public static MessageData Empty { get; } = new([], [], [], []);

    /// <summary>The messages of a conversation, oldest first.</summary>
    public IEnumerable<ConversationMessage> MessagesOf(int conversationId) =>
        Messages.Where(m => m.ConversationId == conversationId).OrderBy(m => m.SentDate).ThenBy(m => m.Id);
}
