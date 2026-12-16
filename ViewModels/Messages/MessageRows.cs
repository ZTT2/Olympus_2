using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels.Messages;

/// <summary>Which rows the Messages page lists.</summary>
public enum MessageFilter
{
    All,
    Unread,

    /// <summary>Rows the account flagged for later (MSG.12).</summary>
    Flagged,

    /// <summary>Rows where the site waits for the practice, most urgent first (MSG.06, staff).</summary>
    NeedsReply,
    Requests,
    Messages,
    FollowUps
}

/// <summary>One row of the conversation list (or a card of the request board), with what it shows.</summary>
public sealed partial class ConversationRow : ObservableObject
{
    public ConversationRow(ConversationEntry entry, string siteName, bool isClient, DateTime now, int answerDays, string? assignee,
        MessageMarks? marks = null)
    {
        Entry = entry;
        SiteName = siteName;
        IsClient = isClient;
        IsFlagged = marks?.IsFlagged(entry.Key) == true;
        IsMarkedUnread = marks?.IsMarkedUnread(entry.Key) == true;
        IsMuted = marks?.IsMutedRow(entry.Key) == true;
        HasDraft = marks?.DraftOf(entry.Key) is not null;
        AssigneeText = assignee is null ? null : "Assigned to " + assignee;
        var last = entry.LastMessage;
        Preview = last is not null ? $"{last.SentByName ?? (last.FromPractice ? "Practice" : siteName)}: {Line(last.Body)}"
            : entry.Request?.Note.NullIfBlank() is { } note ? Line(note)
            : entry.Issue is { } issue ? $"{issue.Severity} · opened {Day(issue.OpenedDate)}"
            : "No messages yet";
        WhenText = When(entry.LastActivity, now);
        (StatusText, StatusTone) = Status(entry, isClient);
        if (!isClient && entry.WaitingSince is { } since)
        {
            var days = ConversationList.WorkingDaysBetween(since, now);
            WaitingText = days == 0 ? "Waiting on practice · today" : $"Waiting on practice · {days} working day{(days == 1 ? "" : "s")}";
            IsWaitingTooLong = days > answerDays;
        }
    }

    public ConversationEntry Entry { get; }
    public string Key => Entry.Key;
    public string Title => Entry.Title;
    public string SiteName { get; }
    public bool IsClient { get; }
    public string Preview { get; }
    public string WhenText { get; }
    public string? StatusText { get; }
    public string StatusTone { get; }
    public bool HasStatus => StatusText is not null;
    public string? WaitingText { get; }
    public bool HasWaiting => WaitingText is not null;
    public bool IsWaitingTooLong { get; }
    public string? AssigneeText { get; }
    public bool HasAssignee => AssigneeText is not null;
    /// <summary>Unread messages for the account; at least 1 when the account marked the row unread (MSG.12).</summary>
    public int UnreadCount => IsMarkedUnread ? Math.Max(1, Entry.UnreadCount) : Entry.UnreadCount;
    public bool IsUnread => Entry.IsUnread || IsMarkedUnread;
    public string UnreadText => UnreadCount.ToString(CultureInfo.CurrentCulture);

    /// <summary>The account flagged the row for later (MSG.12).</summary>
    public bool IsFlagged { get; }

    /// <summary>The account marked the row unread (MSG.12); opening it clears the mark.</summary>
    public bool IsMarkedUnread { get; }

    /// <summary>The account muted the row (MSG.13): no bell for its messages until a new request or follow-up step.</summary>
    public bool IsMuted { get; }

    /// <summary>The account has an unsent draft in this row (MSG.08).</summary>
    [ObservableProperty] private bool _hasDraft;

    /// <summary>The text around a search match (MSG.09), shown instead of the preview while searching.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PreviewText))] private string? _searchSnippet;

    public string PreviewText => SearchSnippet ?? Preview;

    /// <summary>The Needs reply view's urgency (MSG.06): how long the site has waited, and why it ranks high.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTriage))] private TriageItem? _triage;

    public bool HasTriage => Triage is not null;

    /// <summary>"Message", "Visit request", "Retest request", "Follow-up".</summary>
    public string KindText => Entry.Kind switch
    {
        ConversationEntryKind.Request => Entry.Request!.IsUnitChange ? "Unit change" : Entry.Request!.IsRetest ? "Retest request" : "Visit request",
        ConversationEntryKind.FollowUp => "Follow-up",
        _ => "Message"
    };

    /// <summary>"North Clinic · Visit request" under the title (a client sees no site name when it has one site).</summary>
    public string Subline => $"{SiteName} · {KindText}";

    /// <summary>The request board's column (option 8): Open, Acknowledged, Scheduled or Closed.</summary>
    public string BoardColumn => Entry.Request?.Status switch
    {
        ClientWrites.Open => ClientWrites.Open,
        ClientWrites.Acknowledged => ClientWrites.Acknowledged,
        ClientWrites.Scheduled => ClientWrites.Scheduled,
        _ => "Closed"
    };

    [ObservableProperty] private bool _isSelected;

    public static (string? Text, string Tone) Status(ConversationEntry entry, bool isClient) => entry switch
    {
        { Request: { } r } => r.Status switch
        {
            ClientWrites.Open => (isClient ? "Waiting for your physicist" : "Not acknowledged", isClient ? "Info" : "Warn"),
            ClientWrites.Acknowledged => ("Acknowledged", "Info"),
            ClientWrites.Scheduled => ("Scheduled", "Ok"),
            SiteReportWrites.Accepted => ("Accepted", "Ok"),
            ClientWrites.Declined => ("Declined", "Warn"),
            _ => (r.Status, "Neutral")
        },
        { Issue: { } i } => i.IsOpen ? (i.Response?.Kind ?? "Open", i.Response is null ? "Warn" : "Info") : ("Resolved", "Ok"),
        _ => (null, "Neutral")
    };

    internal static string Line(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 90 ? line : line[..87].TrimEnd() + "…";
    }

    internal static string Day(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>"14:02" today, "Mon" this week, "3 Dec" this year, else "3 Dec 2025".</summary>
    internal static string When(DateTime at, DateTime now) =>
        at.Date == now.Date ? at.ToString("HH:mm", CultureInfo.CurrentCulture)
        : at.Date > now.Date.AddDays(-7) ? at.ToString("ddd", CultureInfo.CurrentCulture)
        : at.Year == now.Year ? at.ToString("d MMM", CultureInfo.CurrentCulture)
        : at.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
}

/// <summary>
/// One entry in the open conversation: a message (who, when, its record card, its files and who has seen it, option 10), or a staff
/// note (MSG.02: a record comment on the row, never shown to the site, drawn with another tint).
/// </summary>
public sealed class MessageBubble
{
    public MessageBubble(ConversationMessage message, bool isMine, string fromText, DateTime now, string? cardText,
        IReadOnlyList<MessageAttachment> files, IReadOnlyList<MessageRead> reads)
    {
        Message = message;
        Body = message.Body;
        At = message.SentDate;
        IsMine = isMine;
        FromText = message.CameByEmail ? fromText + " · by email" : fromText;   // a reply that came by email (MSG.20)
        WhenText = WhenOf(message.SentDate, now);
        CardText = cardText;
        Files = files;
        var seen = reads.Where(r => r.UserId != message.SentByUserId).OrderBy(r => r.ReadDate).ToList();
        SeenText = seen.Count == 0 ? null
            : "Seen by " + string.Join(", ", seen.Select(r => $"{r.ReaderName ?? "someone"} · {ConversationRow.When(r.ReadDate, now)}"));
    }

    /// <summary>A staff note (MSG.02).</summary>
    public MessageBubble(Models.Records.RecordComment note, bool isMine, DateTime now)
    {
        Note = note;
        Body = note.Body;
        At = note.CreatedAt;
        IsMine = isMine;
        FromText = "Staff only · " + note.AuthorName;
        WhenText = WhenOf(note.CreatedAt, now);
        Files = [];
    }

    private static string WhenOf(DateTime at, DateTime now) => at.Date == now.Date
        ? at.ToString("HH:mm", CultureInfo.CurrentCulture)
        : at.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);

    /// <summary>The message (null for a staff note).</summary>
    public ConversationMessage? Message { get; }

    /// <summary>The staff note (null for a message).</summary>
    public Models.Records.RecordComment? Note { get; }

    public bool IsStaffNote => Note is not null;
    public bool IsMessage => Note is null;
    public string Body { get; }

    /// <summary>When it was written: the conversation shows messages and notes in this order.</summary>
    public DateTime At { get; }

    public bool IsMine { get; }
    public bool FromPractice => Message?.FromPractice ?? true;
    public string FromText { get; }

    /// <summary>The site may answer this message with Confirm or Ask to Move (a visit arrival notice, MSG.05; client accounts).</summary>
    public bool CanAnswerArrival { get; init; }

    /// <summary>The site may confirm it received the report this message carries (MSG.16; client accounts).</summary>
    public bool CanConfirmReceipt { get; init; }

    /// <summary>"Receipt confirmed 2026-12-11 by Jo" under a report card (MSG.16), or null.</summary>
    public string? ReceiptText { get; init; }

    public bool HasReceiptText => ReceiptText is not null;

    /// <summary>"Arrival notice" on a visit arrival notice (MSG.05).</summary>
    public bool IsArrivalNotice => Message?.IsArrivalNotice == true;
    public string WhenText { get; }
    public string Header => $"{FromText} · {WhenText}";
    public string? CardText { get; }
    public bool HasCard => CardText is not null;
    public IReadOnlyList<MessageAttachment> Files { get; }
    public bool HasFiles => Files.Count > 0;

    /// <summary>"Seen by Jo · 14:05" (read receipts, option 10); only on the account's own messages.</summary>
    public string? SeenText { get; }

    public bool HasSeenText => IsMine && SeenText is not null;
    public HorizontalAlignment Alignment => IsMine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
}

/// <summary>One step of a follow-up's case (option 12): Told, Service booked, Fixed, Retest requested, Retest scheduled, Resolved.</summary>
public sealed record CaseStep(string Name, bool IsDone, string? When)
{
    public string Text => When is null ? Name : $"{Name} · {When}";

    public string Tone => IsDone ? "Ok" : "Neutral";

    /// <summary>The steps of a follow-up from its answer, its retest request (if any) and whether it is resolved.</summary>
    public static IReadOnlyList<CaseStep> Of(TestIssue issue, ClientRequest? retest)
    {
        string? Day(DateTime? d) => d is { } day ? ConversationRow.Day(day) : null;
        var booked = issue.Response is { Kind: ClientWrites.ServiceBooked or ClientWrites.Fixed };
        var isFixed = issue.Response is { Kind: ClientWrites.Fixed };
        return
        [
            new("Told", issue.NotifiedDate is not null, Day(issue.NotifiedDate)),
            new("Service booked", booked, issue.Response is { Kind: ClientWrites.ServiceBooked } r ? Day(r.Date) : null),
            new("Fixed", isFixed, isFixed ? Day(issue.Response!.Date) : null),
            new("Retest requested", retest is not null, Day(retest?.CreatedDate)),
            new("Retest scheduled", retest?.Status == ClientWrites.Scheduled, retest?.Status == ClientWrites.Scheduled ? Day(retest.DecidedDate) : null),
            new("Resolved", issue.ResolvedDate is not null, Day(issue.ResolvedDate))
        ];
    }
}

/// <summary>A choice of the site filter or of a new message's site ("All sites" has no ID).</summary>
public sealed record SiteOption(int? SiteId, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A column of the request board (option 8): Open, Acknowledged, Scheduled or Closed, with its requests.</summary>
public sealed record BoardColumn(string Name, IReadOnlyList<ConversationRow> Cards)
{
    public string Header => $"{Name} ({Cards.Count})";
    public bool IsEmpty => Cards.Count == 0;
}
