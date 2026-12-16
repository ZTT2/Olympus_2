using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
/// The email bridge (MSG.20, SET.03 email channel, D330). Out: a practice message in a site's conversation goes by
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
        ReasonNoConversation = "Conversation not found", ReasonUnknownSender = "Sender is not a contact of the site", ReasonEmpty = "No text",
        ReasonNotVerified = "Sender not verified by the mail server", ReasonTooLarge = "Too large to read", ReasonUnreadable = "Could not read",
        ReasonArchived = "The site is archived";

    private readonly SemaphoreSlim _turn = new(1, 1);

    // Every send goes through this gate with its limit checks: parallel requests can't all pass a limit before one of them is logged.
    private readonly SemaphoreSlim _send = new(1, 1);

    private enum SendResult { Sent, Failed, Limited }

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
        var mail = new OutgoingMail(to!, null, "Olympus test email", "This is a test email from the Olympus sync service. Email from Olympus works.", null,
            Automatic: true);
        return Answer(await SendOneAsync(config, mail, MailStore.KindTest, null, by.Username, null, null, cancel).ConfigureAwait(false));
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

                // An archived site (Q75) gets no email. Where an account of the site has an area (Q77), a message outside it goes only to an
                // address that surely belongs to an account that may see it.
                var contacts = ArchivedSites.Is(rows.Find, siteUid) ? [] : Contacts(siteUid).Where(c => c.ReceivesMessages).ToList();
                var maySee = contacts.Count == 0 ? _ => false : MaySee(siteUid, conversation, message);
                var recipients = contacts.Where(c => maySee(c.Address)).ToList();
                void LogLeftOut()   // once, when the message leaves the queue
                {
                    foreach (var left in contacts.Except(recipients)) store.Log(Now, MailStore.KindMessage, left.Address, conversationUid, MailStore.OutsideLimit, null);
                }

                if (recipients.Count == 0)
                {
                    LogLeftOut();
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
                    var result = await SendOneAsync(config, new OutgoingMail(contact.Address, contact.Name, subject, body, reply), MailStore.KindMessage,
                        conversationUid, Text(m, "SentByName"), item.MessageUid, null, cancel).ConfigureAwait(false);
                    if (result == SendResult.Limited) return sent;   // stays queued: the next pass carries on after the hour
                    if (result == SendResult.Sent) sent++;
                    else failed = true;
                }

                if (failed && item.Attempts + 1 < MaxAttempts)
                {
                    store.CountAttempt(item.Id);
                    continue;
                }

                LogLeftOut();
                store.Dequeue(item.Id);
            }

            return sent;
        }
        finally
        {
            _turn.Release();
        }
    }

    // ------------------------------------------------------------------ notices out (SET.03)

    /// <summary>
    /// A notice the account routed to email, to the account's own address (never another one) once the account confirmed it with
    /// a code sent there; each key once.
    /// </summary>
    public async Task<MailOutcome> SendNoticeAsync(Account account, NoticeMailRequest request, CancellationToken cancel)
    {
        var config = settings.Load();
        if (!config.Sends) return new MailOutcome(409, "mail_not_set");
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > ClientWrites.MaxSubjectLength
            || request.Text is { Length: > ClientWrites.MaxNoteLength } || request.Key is { Length: > 300 })
            return new MailOutcome(400, "invalid_request");
        var address = ProfileAddress(account);
        if (!MailBridge.IsAddress(address)) return new MailOutcome(409, "no_email");
        // A profile address the account can change by itself gets notices only after a code sent there came back.
        if (!MailBridge.SameAddress(store.ConfirmedAddress(account.AccountUid), address)) return new MailOutcome(409, "email_not_confirmed");
        var reference = request.Key is { Length: > 0 } key ? account.AccountUid + ":" + key : null;
        var title = request.Title.ReplaceLineEndings(" ").Trim();
        var body = (string.IsNullOrWhiteSpace(request.Text) ? title : request.Text.Trim())
                   + "\n\n-- \nA notice from Olympus. Choose which notices come by email in Settings › Notifications.";
        return Answer(await SendOneAsync(config, new OutgoingMail(address!, null, "Olympus: " + title, body, null, Automatic: true), MailStore.KindNotice, null,
            account.Username, reference, () => reference is not null && store.WasSent(MailStore.KindNotice, reference, address!)
                ? null
                : store.SentByAccountSince(MailStore.KindNotice, account.Username, Now.AddHours(-1)) < MailBridge.NoticesPerAccountPerHour, cancel).ConfigureAwait(false));
    }

    /// <summary>Where notices to the account go, and whether the account confirmed that address.</summary>
    public NoticeAddress NoticeAddressOf(Account account)
    {
        var address = ProfileAddress(account);
        return MailBridge.IsAddress(address)
            ? new NoticeAddress(address, MailBridge.SameAddress(store.ConfirmedAddress(account.AccountUid), address))
            : new NoticeAddress(null, false);
    }

    /// <summary>Emails a confirmation code to the account's profile address (a fixed text, never one the app sent).</summary>
    public async Task<MailOutcome> SendAddressCodeAsync(Account account, CancellationToken cancel)
    {
        var config = settings.Load();
        if (!config.Sends) return new MailOutcome(409, "mail_not_set");
        var address = ProfileAddress(account);
        if (!MailBridge.IsAddress(address)) return new MailOutcome(409, "no_email");
        var code = MailBridge.NewAddressCode();
        var body = $"Your Olympus confirmation code is {code}.\n\nType it in Settings › Notifications to get notices by email at this address. "
                   + $"The code works for {MailBridge.AddressCodeMinutes} minutes.\n\nIf you did not ask for this code, do nothing: no notice comes to this address.";
        return Answer(await SendOneAsync(config, new OutgoingMail(address!, null, "Olympus confirmation code", body, null, Automatic: true),
            MailStore.KindAddressCode, null, account.Username, null, () =>
            {
                if (store.SentByAccountSince(MailStore.KindAddressCode, account.Username, Now.AddHours(-1)) >= MailBridge.AddressCodesPerAccountPerHour) return false;
                store.StartConfirmation(account.AccountUid, address!, CodeHash(account.AccountUid, code), Now.AddMinutes(MailBridge.AddressCodeMinutes));
                return true;
            }, cancel).ConfigureAwait(false));
    }

    /// <summary>Confirms the profile address with the code from the email; <c>invalid_code</c> when it is wrong, expired or out of tries.</summary>
    public MailOutcome ConfirmAddress(Account account, string? code)
    {
        var address = ProfileAddress(account);
        if (!MailBridge.IsAddress(address)) return new MailOutcome(409, "no_email");
        var plain = code?.Trim() ?? "";
        if (plain.Length != MailBridge.AddressCodeLength || !plain.All(char.IsAsciiDigit)) return new MailOutcome(400, "invalid_code");
        if (!store.TryConfirm(account.AccountUid, address!, CodeHash(account.AccountUid, plain), Now, MailBridge.AddressCodeTries))
            return new MailOutcome(400, "invalid_code");
        store.Log(Now, MailStore.KindAddressConfirmed, address, null, MailStore.Done, account.Username);
        return MailOutcome.Ok;
    }

    private string? ProfileAddress(Account account) =>
        account.UserUid is { } userUid && rows.Find(userUid) is { Table: "Users", Deleted: false } user ? Text(Row(user), "Email")?.Trim() : null;

    private static string CodeHash(string accountUid, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accountUid + ":" + code)));

    // ------------------------------------------------------------------ replies in

    /// <summary>Reads the reply mailbox once: posts the replies it can, holds the rest. Returns the emails read.</summary>
    public async Task<int> ReceiveAsync(CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var config = settings.Load();
            if (!config.Receives) return 0;
            store.Purge(Now);
            return await transport.ReceiveAsync(config, 50, mail => Handle(mail, config), cancel).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// One email from the reply mailbox: posted into its conversation, or held for staff with the reason. Posted only when it has
    /// a known reply code, comes from a contact of the conversation's site, has new text and the mail server verified the sender
    /// (DMARC or aligned DKIM): a From header alone is easy to fake. An email read before (same Message-ID) is skipped.
    /// </summary>
    internal void Handle(IncomingMail mail, MailConfig config)
    {
        // The Message-ID with the sender: a sender can't make the bridge skip someone else's email by copying its Message-ID.
        var readKey = mail.MessageId is { } messageId ? messageId + "|" + mail.FromAddress.Trim().ToLowerInvariant() : null;
        if (readKey is not null && store.WasRead(readKey))
        {
            store.Log(Now, MailStore.KindReply, mail.FromAddress, null, MailStore.Duplicate, null);
            return;
        }
        var token = MailBridge.FindToken(mail.To, mail.Subject);
        var conversationUid = token is null ? null : store.ConversationOf(token);
        var conversation = conversationUid is null ? null : rows.Find(conversationUid);
        var reply = MailBridge.ReplyText(mail.Body);
        Contact? sender = null;
        var reason = mail.IsAutomatic ? ReasonAutomatic
            : MailBridge.SameAddress(mail.FromAddress, config.FromAddress) || MailBridge.SameAddress(mail.FromAddress, config.ReplyAddress) ? ReasonOwn
            : mail.Unreadable ? ReasonUnreadable
            : mail.TooLarge ? ReasonTooLarge
            : token is null ? ReasonNoCode
            : conversation is not { Table: "Conversations", Deleted: false, SiteUid: { } siteUid } ? ReasonNoConversation
            : ArchivedSites.Is(rows.Find, siteUid) ? ReasonArchived
            : (sender = Contacts(siteUid).FirstOrDefault(c => MailBridge.SameAddress(c.Address, mail.FromAddress))) is null
              || !MaySee(siteUid, conversation)(sender.Address) ? ReasonUnknownSender
            : reply.Length == 0 ? ReasonEmpty
            : !mail.SenderVerified ? ReasonNotVerified
            : null;
        // Attachments are not brought in: a line at the top says so, so the site's file is not thought to have arrived.
        var note = MailBridge.AttachmentNote(mail.Attachments).Trim();
        var body = note.Length == 0 ? mail.Body : note + "\n\n" + mail.Body;
        if (reason is not null)
        {
            store.Hold(Now, mail with { Body = body }, conversation is { Deleted: false } ? conversationUid : null, reason);
            store.Log(Now, MailStore.KindReply, mail.FromAddress, conversationUid, MailStore.Held, null);
        }
        else
        {
            Post(conversationUid!, MailBridge.ReplyText(body), sender!.Name ?? mail.FromAddress);
            store.Log(Now, MailStore.KindReply, mail.FromAddress, conversationUid, MailStore.Posted, null);
        }

        if (readKey is not null) store.MarkRead(readKey, Now);
    }

    // ------------------------------------------------------------------ held email (staff)

    public IReadOnlyList<HeldMailItem> Held() => store.HeldMail();

    /// <summary>
    /// A staff member posts a held email into a conversation (the one its code names, or the one given) as a Site message by
    /// email. When the sender is not a contact of that conversation's site, or the conversation is not the one the code names,
    /// it needs <paramref name="confirm"/> (<c>confirm_needed</c>): the site then reads it. A sender who is not a contact is
    /// named by address with "(not a site contact)", never by the display name the email gave itself.
    /// </summary>
    public MailOutcome PostHeld(long id, string? conversationUid, bool confirm, Account by)
    {
        if (store.FindHeld(id) is not { } held) return new MailOutcome(404, "not_found");
        var target = conversationUid ?? held.ConversationUid;
        if (target is null || rows.Find(target) is not { Table: "Conversations", Deleted: false, SiteUid: { } siteUid } || ArchivedSites.Is(rows.Find, siteUid))
            return new MailOutcome(400, "invalid_request");
        var text = MailBridge.ReplyText(held.Body);
        if (text.Length == 0) return new MailOutcome(400, "invalid_request");
        var contact = Contacts(siteUid).FirstOrDefault(c => MailBridge.SameAddress(c.Address, held.FromAddress));
        var notVerified = held.Reason is ReasonNotVerified;
        if ((contact is null || held.ConversationUid != target || notVerified) && !confirm) return new MailOutcome(409, "confirm_needed");
        if (!store.RemoveHeld(id)) return new MailOutcome(404, "not_found");
        Post(target, text, contact is null ? MailBridge.NotContactName(held.FromAddress)
            : notVerified ? MailBridge.NotVerifiedName(held.FromAddress)
            : contact.Name ?? held.FromAddress);
        store.Log(Now, MailStore.KindHeldPosted, held.FromAddress, target, MailStore.Posted, by.Username);
        return MailOutcome.Ok;
    }

    public MailOutcome DiscardHeld(long id, Account by)
    {
        if (store.FindHeld(id) is not { } held || !store.RemoveHeld(id)) return new MailOutcome(404, "not_found");
        store.Log(Now, MailStore.KindHeldDiscarded, held.FromAddress, held.ConversationUid, MailStore.Done, by.Username);
        return MailOutcome.Ok;
    }

    // ------------------------------------------------------------------ send later (Q34)

    /// <summary>Whether a scheduled email can go out now, decided before its row is marked Sending: a server, and room in all three limits for every address still to go.</summary>
    public ScheduledRoom RoomFor(string account, string reference, IReadOnlyList<string> addresses)
    {
        var config = settings.Load();
        if (!config.Sends) return ScheduledRoom.NoServer;
        var unsent = addresses.Count(a => !store.WasSent(MailStore.KindScheduled, reference, a));
        var share = Math.Max(5, config.MaxPerHour / 4);
        if (unsent > Math.Min(MailBridge.ScheduledPerAccountPerHour, Math.Min(share, config.MaxPerHour))) return ScheduledRoom.NeverFits;
        var since = Now.AddHours(-1);
        var room = Math.Min(MailBridge.ScheduledPerAccountPerHour - store.SentByAccountSince(MailStore.KindScheduled, account, since),
            Math.Min(share - store.ScheduledSince(since), config.MaxPerHour - store.SentSince(since)));
        return unsent <= room ? ScheduledRoom.Yes : ScheduledRoom.NoRoomNow;
    }

    /// <summary>The accounts that confirmed this address by a code (the rule for who a scheduled email may go to, part 1).</summary>
    public IReadOnlyList<string> AccountsConfirmedFor(string address) => store.AccountsConfirmedFor(address);

    /// <summary>
    /// Emails a scheduled email to its typed addresses, each once (the row's Uid is the reference, so a pass that stops halfway never
    /// repeats an address). Waiting when no mail server is set or the hourly limit is reached.
    /// </summary>
    public async Task<ScheduledMailOutcome> SendScheduledAsync(string account, string senderName, string reference, IReadOnlyList<string> addresses, string subject,
        string body, CancellationToken cancel, MailAttachment? attachment = null)
    {
        var config = settings.Load();
        if (!config.Sends) return ScheduledMailOutcome.Waiting;
        var text = body.TrimEnd() + $"\n\n-- \nSent from Olympus by {senderName}.";
        var failed = false;
        foreach (var address in addresses)
        {
            if (store.WasSent(MailStore.KindScheduled, reference, address)) continue;
            var result = await SendOneAsync(config, new OutgoingMail(address, null, subject, text, null, false, attachment), MailStore.KindScheduled, null, account, reference,
                () => store.SentByAccountSince(MailStore.KindScheduled, account, Now.AddHours(-1)) < MailBridge.ScheduledPerAccountPerHour
                      && store.ScheduledSince(Now.AddHours(-1)) < Math.Max(5, config.MaxPerHour / 4), cancel).ConfigureAwait(false);
            if (result == SendResult.Limited) return ScheduledMailOutcome.Waiting;
            if (result != SendResult.Sent) failed = true;
        }

        return failed ? ScheduledMailOutcome.Failed : ScheduledMailOutcome.Sent;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The administrator's approved recipients (addresses and domains); empty by default.</summary>
    public string? ApprovedRecipients => settings.Load().AllowedRecipients;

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

    /// <summary>
    /// Which addresses may get or answer <paramref name="records"/> of the site (Q77). A contact changes its own address, and the site's contact list
    /// is not the account list, so an address without an account proves nothing: as soon as one account of the site may not see a record, only the
    /// address of an account that may see it passes, and not when a second account with the same address may not. Only the accounts of this site
    /// (and staff) count: an account of another site can type any address as its own and must not stop this site's mail.
    /// </summary>
    private Func<string, bool> MaySee(string siteUid, params StoredRow[] records)
    {
        var accounts = new List<(string? Email, bool Allowed)>();
        foreach (var stub in rows.LiveStubs("Users", "Email"))
        {
            if (rows.Find(stub.Uid) is not { Deleted: false } user) continue;
            var level = AccessLevel.FromPayload(Row(user)["AccessLevel"]);
            var staff = AccessLevel.IsStaff(level);
            var area = level is null or AccessLevel.Client ? ClientAreaFilter.Of(user, stub.Uid, rows.FindHead, rows.Find) : null;
            if (staff || ClientScopes.SitesOf(user, rows.Find).Contains(siteUid)) accounts.Add((stub[0]?.Trim(), area is null || records.All(area.Allows)));
        }

        if (accounts.All(a => a.Allowed)) return _ => true;
        return address => accounts.Where(a => MailBridge.SameAddress(a.Email, address)).ToList() is { Count: > 0 } owners && owners.All(a => a.Allowed);
    }

    private bool UnderLimit(MailConfig config) => store.SentSince(Now.AddHours(-1)) < config.MaxPerHour;

    private static MailOutcome Answer(SendResult? result) => result switch
    {
        null or SendResult.Sent => MailOutcome.Ok,
        SendResult.Limited => new MailOutcome(429, "rate_limited"),
        _ => new MailOutcome(502, "mail_failed")
    };

    /// <summary>
    /// Sends one email if the hourly limit and <paramref name="check"/> allow it, all under one gate, and logs it: the limit
    /// counts every email logged before. <paramref name="check"/> answers false for "over a limit" and null for "already sent"
    /// (the result is then null).
    /// </summary>
    private async Task<SendResult?> SendOneAsync(MailConfig config, OutgoingMail mail, string kind, string? conversationUid, string? by, string? reference,
        Func<bool?>? check, CancellationToken cancel)
    {
        await _send.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (!UnderLimit(config)) return SendResult.Limited;
            switch (check?.Invoke())
            {
                case null when check is not null: return null;
                case false: return SendResult.Limited;
            }

            try
            {
                await transport.SendAsync(config, mail, cancel).ConfigureAwait(false);
                store.Log(Now, kind, mail.To, conversationUid, MailStore.Sent, by, reference);
                return SendResult.Sent;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The error's type only: a server's answer can quote the account name, and the mail log keeps who it was for.
                store.Log(Now, kind, mail.To, conversationUid, MailStore.Failed, by, reference);
                log.LogWarning("An email ({Kind}) could not be sent: {Error}.", kind, e.GetType().Name);
                return SendResult.Failed;
            }
        }
        finally
        {
            _send.Release();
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
