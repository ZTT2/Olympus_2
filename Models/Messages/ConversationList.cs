using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Messages;

/// <summary>What a row of the Messages page is about.</summary>
public enum ConversationEntryKind
{
    /// <summary>A free message with a subject.</summary>
    Message,

    /// <summary>A visit or retest request with its notes (options 2 and 3).</summary>
    Request,

    /// <summary>A follow-up the site was told about, as a case with its steps (option 12).</summary>
    FollowUp
}

/// <summary>
/// One row of the Messages page (pure): a free conversation, a client request or a told follow-up, with every message of the
/// conversations about it (two computers can each start one for the same request; their messages are shown together), how many
/// are unread for the account, and since when the site has waited for the practice (option 11). <see cref="CaseChangedAt"/> is the
/// last step of its request or follow-up (null for a free message): a muted row speaks again after it (MSG.13).
/// </summary>
public sealed record ConversationEntry(
    string Key,
    ConversationEntryKind Kind,
    int SiteId,
    string Title,
    IReadOnlyList<Conversation> Conversations,
    ClientRequest? Request,
    TestIssue? Issue,
    IReadOnlyList<ConversationMessage> Messages,
    DateTime LastActivity,
    int UnreadCount,
    DateTime? WaitingSince,
    DateTime? CaseChangedAt = null)
{
    /// <summary>The first conversation (the one new messages go to); null for a request or follow-up nobody has written about.</summary>
    public Conversation? Conversation => Conversations.Count > 0 ? Conversations[0] : null;

    /// <summary>The staff account the conversation is assigned to (option 11), or null.</summary>
    public int? AssignedUserId => Conversations.Select(c => c.AssignedUserId).FirstOrDefault(a => a is not null);

    public ConversationMessage? LastMessage => Messages.Count > 0 ? Messages[^1] : null;

    public bool IsUnread => UnreadCount > 0;

    /// <summary>A request that is open or acknowledged, or a follow-up not resolved yet: the conversation is still about something.</summary>
    public bool IsOpenCase => Kind switch
    {
        ConversationEntryKind.Request => Request?.IsOpen == true,
        ConversationEntryKind.FollowUp => Issue?.IsOpen == true,
        _ => true
    };

    /// <summary>A withdrawn request is closed: nobody writes on it.</summary>
    public bool CanWrite => Request?.Status != ClientWrites.Withdrawn;
}

/// <summary>Builds the Messages page's rows and the read state from what <see cref="Conversations.Read"/> and the requests give (pure).</summary>
public static class ConversationList
{
    /// <summary>The key of a row: "c:12" (a free conversation), "r:7" (a request), "f:31" (a follow-up).</summary>
    public static string MessageKey(int conversationId) => "c:" + conversationId.ToString(CultureInfo.InvariantCulture);

    public static string RequestKey(int requestId) => "r:" + requestId.ToString(CultureInfo.InvariantCulture);

    public static string FollowUpKey(int issueId) => "f:" + issueId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Every row, newest activity first: each free conversation, each request (with its conversations' messages) and each told
    /// follow-up in <paramref name="followUps"/> (with its conversations' messages). Unread counts are for <paramref name="userId"/>:
    /// for staff (<paramref name="isClient"/> false) the site's messages it has not read, for a client account every message of
    /// someone else it has not read.
    /// </summary>
    public static IReadOnlyList<ConversationEntry> Build(MessageData data, IReadOnlyList<ClientRequest> requests, IReadOnlyList<TestIssue> followUps,
        IReadOnlyDictionary<int, int> followUpSites, int? userId, bool isClient)
    {
        ArgumentNullException.ThrowIfNull(data);
        var readByMe = data.Reads.Where(r => r.UserId == userId).Select(r => r.MessageId).ToHashSet();
        var byConversation = data.Messages.GroupBy(m => m.ConversationId).ToDictionary(g => g.Key, g => g.ToList());
        var entries = new List<ConversationEntry>();

        IReadOnlyList<ConversationMessage> MessagesOf(IEnumerable<Conversation> conversations) =>
            conversations.SelectMany(c => byConversation.GetValueOrDefault(c.Id) ?? []).OrderBy(m => m.SentDate).ThenBy(m => m.Id).ToList();

        int Unread(IEnumerable<ConversationMessage> messages) =>
            messages.Count(m => m.SentByUserId != userId && !readByMe.Contains(m.Id) && (isClient || !m.FromPractice));

        foreach (var c in data.Conversations.Where(c => c.Kind == ClientWrites.MessageConversation))
        {
            var messages = MessagesOf([c]);
            entries.Add(new ConversationEntry(MessageKey(c.Id), ConversationEntryKind.Message, c.SiteId, c.Subject, [c], null, null, messages,
                Last(c.StartedDate, messages), Unread(messages), WaitingSince(messages, null)));
        }

        var byRequest = data.Conversations.Where(c => c.RequestId is not null).GroupBy(c => c.RequestId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var r in requests)
        {
            var conversations = byRequest.GetValueOrDefault(r.Id) ?? [];
            var messages = MessagesOf(conversations);
            var last = new[] { r.CreatedDate, r.AcknowledgedDate ?? DateTime.MinValue, r.DecidedDate ?? DateTime.MinValue }.Max();
            entries.Add(new ConversationEntry(RequestKey(r.Id), ConversationEntryKind.Request, r.SiteId, r.Title, conversations, r, null, messages,
                Last(last, messages), Unread(messages), r.IsOpen ? WaitingSince(messages, r) : null, last));
        }

        var byIssue = data.Conversations.Where(c => c.TestIssueId is not null).GroupBy(c => c.TestIssueId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var issue in followUps)
        {
            if (!followUpSites.TryGetValue(issue.Id, out var site)) continue;
            var conversations = byIssue.GetValueOrDefault(issue.Id) ?? [];
            if (!issue.IsOpen && conversations.Count == 0) continue;   // a resolved follow-up nobody wrote about stays on the Follow-ups page
            var messages = MessagesOf(conversations);
            var last = new[] { issue.NotifiedDate ?? issue.OpenedDate, issue.Response?.Date ?? DateTime.MinValue, issue.ResolvedDate ?? DateTime.MinValue }.Max();
            entries.Add(new ConversationEntry(FollowUpKey(issue.Id), ConversationEntryKind.FollowUp, site, issue.TestName, conversations, null, issue,
                messages, Last(last, messages), Unread(messages), issue.IsOpen ? WaitingSince(messages, null) : null, last));
        }

        return entries.OrderByDescending(e => e.LastActivity).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
    }

    private static DateTime Last(DateTime start, IReadOnlyList<ConversationMessage> messages) =>
        messages.Count > 0 && messages[^1].SentDate > start ? messages[^1].SentDate : start;

    /// <summary>
    /// Since when the site has waited for the practice (option 11): from its first message after the practice's last one; for an
    /// open request nobody acknowledged or answered, from the request itself. Null when the practice spoke last.
    /// </summary>
    public static DateTime? WaitingSince(IReadOnlyList<ConversationMessage> messages, ClientRequest? request)
    {
        var lastPractice = messages.LastOrDefault(m => m.FromPractice);
        var siteAfter = messages.FirstOrDefault(m => !m.FromPractice && (lastPractice is null || m.SentDate > lastPractice.SentDate
                                                                         || (m.SentDate == lastPractice.SentDate && m.Id > lastPractice.Id)));
        if (siteAfter is not null) return siteAfter.SentDate;
        if (request is { Status: ClientWrites.Open } && lastPractice is null) return request.CreatedDate;
        return null;
    }

    /// <summary>Working days (Monday to Friday) from <paramref name="since"/> to <paramref name="now"/>, not counting the first day.</summary>
    public static int WorkingDaysBetween(DateTime since, DateTime now)
    {
        var days = 0;
        for (var d = since.Date.AddDays(1); d <= now.Date; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days++;
        return days;
    }

    /// <summary>
    /// True when a staff account gets the bell for a row (D309): the row is assigned to it; or nobody is assigned and the site's
    /// primary physicist (<paramref name="primaryPhysicist"/>, as text) is this account, or names no staff account at all (then every
    /// physicist gets it).
    /// </summary>
    public static bool IsForStaff(int? assignedUserId, string? primaryPhysicist, User me, IReadOnlyCollection<User> staff)
    {
        if (assignedUserId is { } assigned) return assigned == me.UserId;
        var owner = primaryPhysicist.NullIfBlank();
        if (owner is null) return true;
        bool Names(User u) => string.Equals(u.DisplayName, owner, StringComparison.CurrentCultureIgnoreCase)
                              || string.Equals(u.Username, owner, StringComparison.CurrentCultureIgnoreCase);
        return Names(me) || !staff.Any(Names);
    }

    /// <summary>The unread messages of a row for the account (to mark read when it is opened).</summary>
    public static IReadOnlyList<int> UnreadIds(ConversationEntry entry, MessageData data, int? userId, bool isClient)
    {
        var readByMe = data.Reads.Where(r => r.UserId == userId).Select(r => r.MessageId).ToHashSet();
        return entry.Messages.Where(m => m.SentByUserId != userId && !readByMe.Contains(m.Id) && (isClient || !m.FromPractice))
            .Select(m => m.Id).ToList();
    }
}
