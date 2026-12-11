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
    Requests,
    Messages,
    FollowUps
}

/// <summary>One row of the conversation list (or a card of the request board), with what it shows.</summary>
public sealed partial class ConversationRow : ObservableObject
{
    public ConversationRow(ConversationEntry entry, string siteName, bool isClient, DateTime now, int answerDays, string? assignee)
    {
        Entry = entry;
        SiteName = siteName;
        IsClient = isClient;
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
    public int UnreadCount => Entry.UnreadCount;
    public bool IsUnread => Entry.IsUnread;
    public string UnreadText => UnreadCount.ToString(CultureInfo.CurrentCulture);

    /// <summary>"Message", "Visit request", "Retest request", "Follow-up".</summary>
    public string KindText => Entry.Kind switch
    {
        ConversationEntryKind.Request => Entry.Request!.IsRetest ? "Retest request" : "Visit request",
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

/// <summary>One message in the open conversation: who, when, its record card, its files and who has seen it (option 10).</summary>
public sealed class MessageBubble
{
    public MessageBubble(ConversationMessage message, bool isMine, string fromText, DateTime now, string? cardText,
        IReadOnlyList<MessageAttachment> files, IReadOnlyList<MessageRead> reads)
    {
        Message = message;
        IsMine = isMine;
        FromText = fromText;
        WhenText = message.SentDate.Date == now.Date
            ? message.SentDate.ToString("HH:mm", CultureInfo.CurrentCulture)
            : message.SentDate.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture);
        CardText = cardText;
        Files = files;
        var seen = reads.Where(r => r.UserId != message.SentByUserId).OrderBy(r => r.ReadDate).ToList();
        SeenText = seen.Count == 0 ? null
            : "Seen by " + string.Join(", ", seen.Select(r => $"{r.ReaderName ?? "someone"} · {ConversationRow.When(r.ReadDate, now)}"));
    }

    public ConversationMessage Message { get; }
    public string Body => Message.Body;
    public bool IsMine { get; }
    public bool FromPractice => Message.FromPractice;
    public string FromText { get; }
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
