using System.Globalization;

namespace Olympus.Sync.Contracts;

/// <summary>
/// <c>GET /client/conversations</c> answer: the conversations of the account's sites, latest activity first, and how many messages
/// the account has not read in all of them.
/// </summary>
public sealed record ClientConversationsResponse(int Unread, IReadOnlyList<ClientConversation> Conversations);

/// <summary>
/// One conversation. <see cref="Unread"/> counts the messages that another person sent and the account has no read mark for (the
/// desktop app's count for a client). <see cref="LastActivity"/> is the latest message's sent time, else the start time.
/// </summary>
public sealed record ClientConversation(string ConversationUid, string SiteUid, string SiteName, string Subject, string? Kind,
    string? StartedByName, string? StartedDate, string? LastActivity, string? LastPreview, int MessageCount, int Unread)
{
    public const int PreviewLength = 120;
}

/// <summary>
/// <c>GET /client/conversations/{uid}</c> answer: the conversation and its messages, oldest first, at most the latest
/// <see cref="MaxMessages"/>.
/// </summary>
public sealed record ClientConversationDetail(ClientConversation Conversation, IReadOnlyList<ClientMessage> Messages)
{
    public const int MaxMessages = 200;
}

/// <summary>
/// One message. <see cref="Side"/> is <see cref="ClientWrites.SiteSide"/> (the site's people) or <see cref="ClientWrites.PracticeSide"/>
/// (the physics practice). <see cref="Mine"/>: the account sent it. <see cref="ReadByMe"/>: the account has a read mark for it (always
/// true for its own messages). <see cref="ReadBy"/>: the names on the read marks of other people.
/// </summary>
public sealed record ClientMessage(string MessageUid, string Side, string Body, string? SentByName, string? SentDate, bool Mine, bool ReadByMe,
    IReadOnlyList<string> ReadBy);

/// <summary>
/// <c>POST /client/conversations/{uid}/messages</c> body. <see cref="LocalTime"/> is the sender's own clock
/// (<see cref="ClientTime"/>); empty: the service's UTC time.
/// </summary>
public sealed record ClientSendMessage(string? Body, string? LocalTime = null);

/// <summary><c>POST /client/conversations</c> body: a new conversation on one of the account's sites, with its first message.</summary>
public sealed record ClientStartConversation(string? SiteUid, string? Subject, string? Body, string? LocalTime = null);

/// <summary><c>POST /client/conversations/{uid}/read</c> body.</summary>
public sealed record ClientMarkRead(string? LocalTime = null);

/// <summary>
/// The answer to a send, a start or a read mark. <see cref="Uid"/> is the new message (or conversation); <see cref="Marked"/> is the
/// number of read marks added.
/// </summary>
public sealed record ClientWriteAnswer(string? Uid, int Marked = 0);

/// <summary>
/// A time stamp a browser client sends: its own local clock as <c>yyyy-MM-dd HH:mm:ss</c>, the form the desktop app writes in
/// <c>SentDate</c>, <c>StartedDate</c> and <c>ReadDate</c>. It must be within <see cref="MaxSkewHours"/> of the service's UTC time
/// (every time zone, plus a slow clock).
/// </summary>
public static class ClientTime
{
    public const string Format = "yyyy-MM-dd HH:mm:ss";
    public const int MaxSkewHours = 15;

    /// <summary>The stamp to write, or null when <paramref name="sent"/> is not a stamp within <see cref="MaxSkewHours"/> of <paramref name="utcNow"/>.</summary>
    public static string? Resolve(string? sent, DateTimeOffset utcNow)
    {
        if (string.IsNullOrEmpty(sent)) return utcNow.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture);
        if (!DateTime.TryParseExact(sent, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return null;
        return Math.Abs((local - utcNow.UtcDateTime).TotalHours) <= MaxSkewHours ? local.ToString(Format, CultureInfo.InvariantCulture) : null;
    }
}
