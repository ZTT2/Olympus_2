using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;

namespace Olympus.SyncService.Mail;

/// <summary>An answer of the email bridge to an app: the HTTP status and, when refused, the error code.</summary>
public readonly record struct MailOutcome(int Status, string? Error = null)
{
    public static MailOutcome Ok { get; } = new(204);
}

/// <summary>
/// The email bridge (MSG.20, SET.03 email channel, D-NEW-W6MAIL). Out: a practice message in a site's conversation goes by
/// SMTP to the site's contacts who receive Messages, with the conversation's reply code in the reply address and the subject;
/// a notice an account routed to email goes to that account's own address. In: the reply mailbox is read by IMAP; a reply
/// with a known code from a contact of the conversation's site becomes a Site message (<c>Via</c> Email); anything else is held
/// for staff and never reaches a client. Every send and every reply is in the mail log; sends stop at the hourly limit.
/// </summary>
public sealed class MailBridgeService(MailSettingsStore settings, MailStore store, IRowStore rows, IMailTransport transport, TimeProvider time,
    ILogger<MailBridgeService> log)
{
    /// <summary>The <c>ChangedBy</c> of a message the bridge posts.</summary>
    public const string ChangedBy = "Email bridge";

    /// <summary>Tries per queued message before it is given up (each failure is in the mail log).</summary>
    public const int MaxAttempts = 5;

    public const string ReasonAutomatic = "Automatic reply", ReasonOwn = "Sent by Olympus", ReasonNoCode = "No reply code",
        ReasonNoConversation = "Conversation not found", ReasonUnknownSender = "Sender is not a contact of the site", ReasonEmpty = "No text";

    private readonly SemaphoreSlim _turn = new(1, 1);

    private DateTimeOffset Now => time.GetUtcNow();

    public MailStatus Status()
    {
        var config = settings.Load();
        return new MailStatus(config.Sends, config.Receives);
    }

    // ------------------------------------------------------------------ settings (administrator)

    public MailServerSettings Settings() => settings.Load().ToSettings();

    /// <summary>Saves an administrator's change; the reason when refused.</summary>
    public string? SaveSettings(MailServerUpdate update, Account by)
    {
        var (config, problem) = MailConfig.From(update, settings.Load());
        if (config is null) return problem;
        settings.Save(config);
        store.Log(Now, MailStore.KindSettings, null, null, config.Sends ? "Saved" : "Saved, sending off", by.Username);
        return null;
    }

    public void ClearSettings(Account by)
    {
        settings.Clear();
        store.Log(Now, MailStore.KindSettings, null, null, "Removed", by.Username);
    }

    public IReadOnlyList<MailLogItem> Log(int limit) => store.Recent(Math.Clamp(limit, 1, 500));

    /// <summary>An administrator's test email to an address it typed.</summary>
    public async Task<MailOutcome> SendTestAsync(Account by, string? to, CancellationToken cancel)
    {
        var config = settings.Load();
        if (!config.Sends) return new MailOutcome(409, "mail_not_set");
        if (!MailBridge.IsAddress(to)) return new MailOutcome(400, "invalid_request");
        if (!UnderLimit(config)) return new MailOutcome(429, "rate_limited");
        var mail = new OutgoingMail(to!, null, "Olympus test email", "This is a test email from the Olympus sync service. Email from Olympus works.", null);
        return await SendOneAsync(config, mail, MailStore.KindTest, null, by.Username, null, cancel).ConfigureAwait(false)
            ? MailOutcome.Ok
            : new MailOutcome(502, "mail_failed");
    }

    // ------------------------------------------------------------------ practice messages out (MSG.20)

    /// <summary>
    /// After a push: queues the accepted practice messages for email. Nothing is queued while the service does not send, so a
    /// mail server set later never mails old messages.
    /// </summary>
    public void QueueSent(IEnumerable<string> messageUids)
    {
        if (!settings.Load().Sends) return;
        foreach (var uid in messageUids)
        {
            if (rows.Find(uid) is not { Table: "Messages", Deleted: false } message) continue;
            var row = Row(message);
            if (Text(row, "Side") != ClientWrites.PracticeSide || Text(row, "Via") == MailBridge.ViaEmail) continue;
            store.Queue(uid, Now);
        }
    }

    /// <summary>Emails the queued practice messages to their sites' contacts who receive Messages; returns the emails sent.</summary>
    public async Task<int> SendPendingAsync(CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var config = settings.Load();
            if (!config.Sends) return 0;
            var sent = 0;
            foreach (var item in store.Pending(50))
            {
                if (rows.Find(item.MessageUid) is not { Table: "Messages", Deleted: false } message
                    || SyncPayload.LinkUid(Row(message), "ConversationID") is not { } conversationUid
                    || rows.Find(conversationUid) is not { Table: "Conversations", Deleted: false, SiteUid: { } siteUid } conversation)
                {
                    store.Dequeue(item.Id);
                    continue;
                }

                var recipients = Contacts(siteUid).Where(c => c.ReceivesMessages).ToList();
                if (recipients.Count == 0)
                {
                    store.Dequeue(item.Id);
                    continue;
                }

                var m = Row(message);
                var token = store.TokenFor(conversationUid);
                var reply = config.Receives ? MailBridge.ReplyAddress(config.ReplyAddress, token) : null;
                var subject = MailBridge.Subject((Text(Row(conversation), "Subject") ?? "Message from your physicist").ReplaceLineEndings(" "), token);
                var body = MailBridge.MessageBody(Text(m, "Body") ?? "", Text(m, "SentByName"), reply is not null);
                var failed = false;
                foreach (var contact in recipients)
                {
                    if (store.WasSent(MailStore.KindMessage, item.MessageUid, contact.Address)) continue;
                    if (!UnderLimit(config)) return sent;   // stays queued: the next pass carries on after the hour
                    if (await SendOneAsync(config, new OutgoingMail(contact.Address, contact.Name, subject, body, reply), MailStore.KindMessage, conversationUid,
                            Text(m, "SentByName"), item.MessageUid, cancel).ConfigureAwait(false))
                        sent++;
                    else
                        failed = true;
                }

                if (!failed || item.Attempts + 1 >= MaxAttempts) store.Dequeue(item.Id);
                else store.CountAttempt(item.Id);
            }

            return sent;
        }
        finally
        {
            _turn.Release();
        }
    }

    // ------------------------------------------------------------------ notices out (SET.03)

    /// <summary>A notice the account routed to email, to the account's own address (never another one); each key once.</summary>
    public async Task<MailOutcome> SendNoticeAsync(Account account, NoticeMailRequest request, CancellationToken cancel)
    {
        var config = settings.Load();
        if (!config.Sends) return new MailOutcome(409, "mail_not_set");
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > ClientWrites.MaxSubjectLength
            || request.Text is { Length: > ClientWrites.MaxNoteLength } || request.Key is { Length: > 300 })
            return new MailOutcome(400, "invalid_request");
        var address = account.UserUid is { } userUid && rows.Find(userUid) is { Table: "Users", Deleted: false } user ? Text(Row(user), "Email")?.Trim() : null;
        if (!MailBridge.IsAddress(address)) return new MailOutcome(409, "no_email");
        var reference = request.Key is { Length: > 0 } key ? account.AccountUid + ":" + key : null;
        if (reference is not null && store.WasSent(MailStore.KindNotice, reference, address!)) return MailOutcome.Ok;
        if (store.NoticesSince(account.Username, Now.AddHours(-1)) >= MailBridge.NoticesPerAccountPerHour || !UnderLimit(config))
            return new MailOutcome(429, "rate_limited");
        var title = request.Title.ReplaceLineEndings(" ").Trim();
        var body = (string.IsNullOrWhiteSpace(request.Text) ? title : request.Text.Trim())
                   + "\n\n-- \nA notice from Olympus. Choose which notices come by email in Settings › Notifications.";
        return await SendOneAsync(config, new OutgoingMail(address!, null, "Olympus: " + title, body, null), MailStore.KindNotice, null, account.Username,
            reference, cancel).ConfigureAwait(false)
            ? MailOutcome.Ok
            : new MailOutcome(502, "mail_failed");
    }

    // ------------------------------------------------------------------ replies in

    /// <summary>Reads the reply mailbox once: posts the replies it can, holds the rest. Returns the emails read.</summary>
    public async Task<int> ReceiveAsync(CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var config = settings.Load();
            if (!config.Receives) return 0;
            var mails = await transport.FetchAsync(config, 50, cancel).ConfigureAwait(false);
            foreach (var mail in mails) Handle(mail, config);
            return mails.Count;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>One email from the reply mailbox: posted into its conversation, or held for staff with the reason.</summary>
    internal void Handle(IncomingMail mail, MailConfig config)
    {
        var token = MailBridge.FindToken(mail.To, mail.Subject);
        var conversationUid = token is null ? null : store.ConversationOf(token);
        var conversation = conversationUid is null ? null : rows.Find(conversationUid);
        var text = MailBridge.ReplyText(mail.Body);
        Contact? sender = null;
        var reason = mail.IsAutomatic ? ReasonAutomatic
            : MailBridge.SameAddress(mail.FromAddress, config.FromAddress) || MailBridge.SameAddress(mail.FromAddress, config.ReplyAddress) ? ReasonOwn
            : token is null ? ReasonNoCode
            : conversation is not { Table: "Conversations", Deleted: false, SiteUid: { } siteUid } ? ReasonNoConversation
            : (sender = Contacts(siteUid).FirstOrDefault(c => MailBridge.SameAddress(c.Address, mail.FromAddress))) is null ? ReasonUnknownSender
            : text.Length == 0 ? ReasonEmpty
            : null;
        if (reason is not null)
        {
            store.Hold(Now, mail, conversation is { Deleted: false } ? conversationUid : null, reason);
            store.Log(Now, MailStore.KindReply, mail.FromAddress, conversationUid, MailStore.Held, null);
            return;
        }

        Post(conversationUid!, text, sender!.Name ?? mail.FromName ?? mail.FromAddress);
        store.Log(Now, MailStore.KindReply, mail.FromAddress, conversationUid, MailStore.Posted, null);
    }

    // ------------------------------------------------------------------ held email (staff)

    public IReadOnlyList<HeldMailItem> Held() => store.HeldMail();

    /// <summary>A staff member posts a held email into a conversation (the one its code names, or the one given) as a Site message by email.</summary>
    public MailOutcome PostHeld(long id, string? conversationUid, Account by)
    {
        if (store.FindHeld(id) is not { } held) return new MailOutcome(404, "not_found");
        var target = conversationUid ?? held.ConversationUid;
        if (target is null || rows.Find(target) is not { Table: "Conversations", Deleted: false }) return new MailOutcome(400, "invalid_request");
        var text = MailBridge.ReplyText(held.Body);
        if (text.Length == 0) return new MailOutcome(400, "invalid_request");
        if (!store.RemoveHeld(id)) return new MailOutcome(404, "not_found");
        Post(target, text, held.FromName ?? held.FromAddress);
        store.Log(Now, MailStore.KindHeldPosted, held.FromAddress, target, MailStore.Posted, by.Username);
        return MailOutcome.Ok;
    }

    public MailOutcome DiscardHeld(long id, Account by)
    {
        if (store.FindHeld(id) is not { } held || !store.RemoveHeld(id)) return new MailOutcome(404, "not_found");
        store.Log(Now, MailStore.KindHeldDiscarded, held.FromAddress, held.ConversationUid, MailStore.Done, by.Username);
        return MailOutcome.Ok;
    }

    // ------------------------------------------------------------------ helpers

    private sealed record Contact(string Address, string? Name, bool ReceivesMessages);

    /// <summary>The site's contacts with an email address (one per address).</summary>
    private List<Contact> Contacts(string siteUid) =>
        rows.LiveOfSite("SiteContacts", siteUid)
            .Select(r => Row(r))
            .Select(r => new Contact(Text(r, "Email")?.Trim() ?? "", Text(r, "Name"), MailBridge.ReceivesMessages(Text(r, "Receives"))))
            .Where(c => MailBridge.IsAddress(c.Address))
            .GroupBy(c => c.Address, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(c => c.ReceivesMessages).First())
            .ToList();

    private bool UnderLimit(MailConfig config) => store.SentSince(Now.AddHours(-1)) < config.MaxPerHour;

    private async Task<bool> SendOneAsync(MailConfig config, OutgoingMail mail, string kind, string? conversationUid, string? by, string? reference,
        CancellationToken cancel)
    {
        try
        {
            await transport.SendAsync(config, mail, cancel).ConfigureAwait(false);
            store.Log(Now, kind, mail.To, conversationUid, MailStore.Sent, by, reference);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The error's type only: a server's answer can quote the account name, and the mail log keeps who it was for.
            store.Log(Now, kind, mail.To, conversationUid, MailStore.Failed, by, reference);
            log.LogWarning("An email ({Kind}) could not be sent: {Error}.", kind, e.GetType().Name);
            return false;
        }
    }

    /// <summary>Writes a Site message the bridge received into the conversation, as a push would (derived columns, a new Seq).</summary>
    private void Post(string conversationUid, string body, string senderName)
    {
        var table = SyncSchema.Find("Messages")!;
        var uid = SyncUid.New();
        var row = new JsonObject
        {
            ["ConversationID"] = new JsonObject { ["uid"] = conversationUid },
            ["Side"] = ClientWrites.SiteSide,
            ["Body"] = body,
            ["SentByUserID"] = null,
            ["SentByName"] = senderName.Length <= 200 ? senderName : senderName[..200],
            ["SentDate"] = time.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ["UnitID"] = null,
            ["TestSessionID"] = null,
            ["ReportDeliveryID"] = null,
            ["TestIssueID"] = null,
            ["Notice"] = null,
            ["Via"] = MailBridge.ViaEmail
        };
        var payload = SyncPayload.Compose(table, row, null);
        var now = Now;
        using var w = rows.BeginWrite();
        var stored = new StoredRow(table.Name, uid, w.AllocateSeq(), RowDerivation.SiteUid(w, table, uid, row), RowDerivation.ParentUid(table, row),
            AccessRules.OwnerOf(table, uid, row), RowDerivation.VisibleVia(table, row), RowDerivation.NaturalKey(table, row),
            RowDerivation.ClientVisible(w, table, row), false, null, SyncPayload.Hash(payload), SyncPayload.Canonical(payload), now, now, ChangedBy, "mail");
        w.Put(stored, null);
        w.Commit();
    }

    private static JsonObject Row(StoredRow row) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());

    private static string? Text(JsonObject row, string column) =>
        row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
