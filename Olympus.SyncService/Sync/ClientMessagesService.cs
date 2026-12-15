using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The client Messages endpoints, for a client with no local copy of the rows (the browser client). Reads go through
/// <see cref="PullService.ReadAll"/>, so an account sees only the conversations, messages and read marks its pull gives it (a client:
/// those of its own sites). Writes are one push batch through <see cref="PushService.Push"/>, so the same checks judge them as a push
/// from the desktop app (<see cref="ClientWriteCheck"/>, <see cref="StaffMessageCheck"/>, the daily limits). A client sends Site
/// messages; a staff account sends Practice messages.
/// </summary>
public sealed class ClientMessagesService(PullService pull, PushService push, TimeProvider time)
{
    private static readonly IReadOnlySet<string> Tables =
        new HashSet<string>(StringComparer.Ordinal) { "Sites", "Conversations", "Messages", "MessageReads" };

    /// <summary>The result of a write: the answer, or the error name for the endpoint (<c>not_found</c>, <c>forbidden</c>, …).</summary>
    public sealed record WriteOutcome(ClientWriteAnswer? Answer, string? Error = null, int Status = 200, PushRequest? Request = null,
        PushResponse? Response = null);

    public ClientConversationsResponse Conversations(Account account)
    {
        var view = Load(account);
        var list = view.Conversations.Values.Select(c => view.Summary(c, account))
            .OrderByDescending(c => c.LastActivity ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(c => c.Subject, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ClientConversationsResponse(list.Sum(c => c.Unread), list);
    }

    /// <summary>The conversation, or null when it does not exist or the account may not see it (the two look the same).</summary>
    public ClientConversationDetail? Conversation(Account account, string uid)
    {
        var view = Load(account);
        if (!view.Conversations.TryGetValue(uid, out var conversation)) return null;
        var messages = view.MessagesOf(uid).TakeLast(ClientConversationDetail.MaxMessages)
            .Select(m =>
            {
                var mine = view.IsMine(m, account);
                var reads = view.ReadsOf(m.Uid);
                return new ClientMessage(m.Uid, Text(m.Row, "Side") ?? ClientWrites.SiteSide, Text(m.Row, "Body") ?? string.Empty,
                    Text(m.Row, "SentByName"), Text(m.Row, "SentDate"), mine,
                    mine || reads.Any(r => r.User == account.UserUid),
                    reads.Where(r => r.User != account.UserUid).Select(r => r.Name ?? "Someone").Distinct().ToList());
            })
            .ToList();
        return new ClientConversationDetail(view.Summary(conversation, account), messages);
    }

    /// <summary>Sends <paramref name="body"/> in the conversation. A conversation the account may not see answers <c>not_found</c>.</summary>
    public WriteOutcome Send(AuthContext auth, string conversationUid, ClientSendMessage request)
    {
        if (Problem(auth.Account, request.Body, request.LocalTime, out var stamp) is { } problem) return problem;
        var view = Load(auth.Account);
        if (!view.Conversations.ContainsKey(conversationUid)) return new WriteOutcome(null, "not_found", 404);
        var uid = SyncUid.New();
        return Write(auth, uid, MessageChange(auth.Account, uid, conversationUid, request.Body!.Trim(), stamp!));
    }

    /// <summary>Starts a conversation on one of the account's sites with its first message, in one batch.</summary>
    public WriteOutcome Start(AuthContext auth, ClientStartConversation request)
    {
        if (Problem(auth.Account, request.Body, request.LocalTime, out var stamp) is { } problem) return problem;
        var subject = request.Subject?.Trim();
        if (string.IsNullOrEmpty(subject) || string.IsNullOrWhiteSpace(request.SiteUid)) return new WriteOutcome(null, "invalid_request", 400);
        var view = Load(auth.Account);
        if (!view.Sites.ContainsKey(request.SiteUid)) return new WriteOutcome(null, "not_found", 404);
        var conversation = SyncUid.New();
        var row = new JsonObject
        {
            ["SiteID"] = Link(request.SiteUid), ["Subject"] = subject, ["Kind"] = ClientWrites.MessageConversation, ["RequestID"] = null,
            ["TestIssueID"] = null, ["StartedByUserID"] = Link(auth.Account.UserUid!), ["StartedByName"] = auth.Account.Username,
            ["StartedDate"] = stamp
        };
        return Write(auth, conversation, Change("Conversations", conversation, row),
            MessageChange(auth.Account, SyncUid.New(), conversation, request.Body!.Trim(), stamp!));
    }

    /// <summary>Adds the account's read marks for every message of the conversation that another person sent and it has not read yet.</summary>
    public WriteOutcome MarkRead(AuthContext auth, string conversationUid, ClientMarkRead request)
    {
        var account = auth.Account;
        if (account.UserUid is null) return new WriteOutcome(null, "no_user", 403);
        if (ClientTime.Resolve(request.LocalTime, time.GetUtcNow()) is not { } stamp) return new WriteOutcome(null, "invalid_time", 400);
        var view = Load(account);
        if (!view.Conversations.ContainsKey(conversationUid)) return new WriteOutcome(null, "not_found", 404);
        var unread = view.MessagesOf(conversationUid).Where(m => !view.IsMine(m, account) && view.ReadsOf(m.Uid).All(r => r.User != account.UserUid))
            .Take(PushRequest.MaxUpserts).ToList();
        if (unread.Count == 0) return new WriteOutcome(new ClientWriteAnswer(null));
        var changes = unread.Select(m =>
        {
            var uid = SyncUid.New();
            return Change("MessageReads", uid, new JsonObject
            {
                ["MessageID"] = Link(m.Uid), ["UserID"] = Link(account.UserUid!), ["ReaderName"] = account.Username, ["ReadDate"] = stamp
            });
        }).ToArray();
        var outcome = Write(auth, null, changes);
        return outcome.Answer is null ? outcome
            : outcome with { Answer = new ClientWriteAnswer(null, outcome.Response!.Results.Count(r => r.Status == ChangeStatus.Accepted)) };
    }

    private WriteOutcome? Problem(Account account, string? body, string? localTime, out string? stamp)
    {
        stamp = null;
        if (account.UserUid is null) return new WriteOutcome(null, "no_user", 403);
        if (string.IsNullOrWhiteSpace(body)) return new WriteOutcome(null, "invalid_request", 400);
        stamp = ClientTime.Resolve(localTime, time.GetUtcNow());
        return stamp is null ? new WriteOutcome(null, "invalid_time", 400) : null;
    }

    private PushChange MessageChange(Account account, string uid, string conversation, string body, string stamp) =>
        Change("Messages", uid, new JsonObject
        {
            ["ConversationID"] = Link(conversation),
            ["Side"] = AccessLevel.IsStaff(account.AccessLevel) ? ClientWrites.PracticeSide : ClientWrites.SiteSide,
            ["Body"] = body, ["SentByUserID"] = Link(account.UserUid!), ["SentByName"] = account.Username, ["SentDate"] = stamp,
            ["UnitID"] = null, ["TestSessionID"] = null, ["ReportDeliveryID"] = null, ["TestIssueID"] = null
        });

    private PushChange Change(string table, string uid, JsonObject row) =>
        new(table, uid, SyncOp.Upsert, null, time.GetUtcNow(), row, null, null, InsertOnly: true);

    /// <summary>
    /// Pushes <paramref name="changes"/> as one batch of the caller's device. Every change must be accepted: a refused one answers
    /// <c>forbidden</c> (403) or <c>refused</c> (409). The rows of the batch that were accepted stay (a push is not all or nothing).
    /// </summary>
    private WriteOutcome Write(AuthContext auth, string? answerUid, params PushChange[] changes)
    {
        var request = new PushRequest($"{auth.DeviceUid}:web-{SyncUid.New()}", SyncSchema.Version, changes);
        var outcome = push.Push(auth, request);
        if (outcome.Response is not { } response) return new WriteOutcome(null, outcome.Error ?? "invalid_request", 400, request);
        if (response.Results.FirstOrDefault(r => r.Status != ChangeStatus.Accepted) is { } refused)
            return new WriteOutcome(null, refused.Reason == ChangeReason.Forbidden ? "forbidden" : "refused",
                refused.Reason == ChangeReason.Forbidden ? 403 : 409, request, response);
        return new WriteOutcome(new ClientWriteAnswer(answerUid ?? changes[0].Uid), Request: request, Response: response);
    }

    private static JsonObject Link(string uid) => new() { ["uid"] = uid };

    private ClientMessagesView Load(Account account)
    {
        var view = new ClientMessagesView();
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var change in pull.ReadAll(account, Tables))
        {
            var row = change.Row!;
            switch (change.Table)
            {
                case "Sites":
                    if (MergedRecords.TargetOf(row) is { } kept) merged[change.Uid] = kept;
                    else if (!ArchivedSites.IsArchived(row)) view.Sites[change.Uid] =   // no messages for an archived site (Q75)
                        Text(row, "SiteName") ?? "Unnamed site";
                    break;
                case "Conversations":
                    if (SyncPayload.LinkUid(row, "SiteID") is { } site) view.Conversations[change.Uid] = new Item(change.Uid, site, row);
                    break;
                case "Messages":
                    if (SyncPayload.LinkUid(row, "ConversationID") is { } conversation) view.Messages.Add(new Item(change.Uid, conversation, row));
                    break;
                case "MessageReads":
                    if (SyncPayload.LinkUid(row, "MessageID") is { } message)
                        view.Reads.Add((message, SyncPayload.LinkUid(row, "UserID"), Text(row, "ReaderName")));
                    break;
            }
        }

        // A conversation of a duplicate site stands under the site it was merged into (Q72).
        foreach (var (uid, item) in view.Conversations.Where(c => merged.ContainsKey(c.Value.Parent)).ToList())
            view.Conversations[uid] = item with { Parent = MergedRecords.Follow(merged, item.Parent) };

        // A conversation whose site the account cannot see is left out (a staff account sees every site, so none is).
        foreach (var uid in view.Conversations.Where(c => !view.Sites.ContainsKey(c.Value.Parent)).Select(c => c.Key).ToList())
            view.Conversations.Remove(uid);
        return view;
    }

    /// <summary>A record and the record it hangs under: a conversation's site, a message's conversation.</summary>
    private sealed record Item(string Uid, string Parent, JsonObject Row);

    private sealed class ClientMessagesView
    {
        public Dictionary<string, string> Sites { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Item> Conversations { get; } = new(StringComparer.Ordinal);
        public List<Item> Messages { get; } = [];
        public List<(string Message, string? User, string? Name)> Reads { get; } = [];

        private ILookup<string, (string Message, string? User, string? Name)>? _readsByMessage;

        public IEnumerable<Item> MessagesOf(string conversation) =>
            Messages.Where(m => m.Parent == conversation)
                .OrderBy(m => Text(m.Row, "SentDate") ?? string.Empty, StringComparer.Ordinal).ThenBy(m => m.Uid, StringComparer.Ordinal);

        public IEnumerable<(string Message, string? User, string? Name)> ReadsOf(string message) =>
            (_readsByMessage ??= Reads.ToLookup(r => r.Message, StringComparer.Ordinal))[message];

        public bool IsMine(Item message, Account account) =>
            account.UserUid is not null && SyncPayload.LinkUid(message.Row, "SentByUserID") == account.UserUid;

        public ClientConversation Summary(Item conversation, Account account)
        {
            var messages = MessagesOf(conversation.Uid).ToList();
            var last = messages.LastOrDefault();
            var preview = last is null ? null : Text(last.Row, "Body");
            if (preview is { Length: > ClientConversation.PreviewLength }) preview = preview[..ClientConversation.PreviewLength] + "…";
            var unread = messages.Count(m => !IsMine(m, account) && ReadsOf(m.Uid).All(r => r.User != account.UserUid));
            return new ClientConversation(conversation.Uid, conversation.Parent, Sites.GetValueOrDefault(conversation.Parent, "Unnamed site"),
                Text(conversation.Row, "Subject") ?? "(no subject)", Text(conversation.Row, "Kind"), Text(conversation.Row, "StartedByName"),
                Text(conversation.Row, "StartedDate"), last is null ? Text(conversation.Row, "StartedDate") : Text(last.Row, "SentDate"), preview,
                messages.Count, unread);
        }
    }

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
}
