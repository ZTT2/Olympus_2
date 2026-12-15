using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>A mail server in memory: what was sent, and an inbox the next fetch returns. No test opens a network connection.</summary>
internal sealed class FakeMailTransport : IMailTransport
{
    private readonly Lock _gate = new();
    public List<OutgoingMail> Sent { get; } = [];
    public Queue<IncomingMail> Inbox { get; } = new();
    public bool Fail { get; set; }
    public MailConfig? LastConfig { get; private set; }

    /// <summary>The next fetch fails before it hands over the email at this place (a mailbox that drops the connection).</summary>
    public int? FailAt { get; set; }

    public async Task SendAsync(MailConfig config, OutgoingMail mail, CancellationToken cancel)
    {
        await Task.Delay(SendDelayMs, cancel);
        if (Fail) throw new IOException("550 refused");
        lock (_gate)
        {
            LastConfig = config;
            Sent.Add(mail);
        }
    }

    public int SendDelayMs { get; set; }

    /// <summary>Like the IMAP mailbox: an email leaves the inbox (is marked read) only after it was handled.</summary>
    public Task<int> ReceiveAsync(MailConfig config, int max, Action<IncomingMail> handle, CancellationToken cancel)
    {
        var handled = 0;
        while (handled < max && Inbox.TryPeek(out var mail))
        {
            if (FailAt == handled)
            {
                FailAt = null;
                throw new IOException("connection dropped");
            }
            handle(mail);
            Inbox.Dequeue();
            handled++;
        }
        return Task.FromResult(handled);
    }
}

/// <summary>
/// The email bridge on the sync service (MSG.20, SET.03, D330): administrator-only settings whose passwords never come back
/// or sit in clear on disk, practice messages emailed to the site contacts who receive Messages, replies posted back by their code
/// only from the site's contacts, everything else held for staff, notices to the account's own address once, the hourly limit and
/// the mail log.
/// </summary>
public sealed class MailBridgeTests : IDisposable
{
    private readonly FakeMailTransport _mail = new();
    private readonly ServiceFixture _s;

    public MailBridgeTests() =>
        _s = new ServiceFixture(settings => settings["Sync:MailPollSeconds"] = "0", services => services.AddSingleton<IMailTransport>(_mail));

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private Session _adminSession = null!;
    private readonly string _adminUid = NewUid(), _patUid = NewUid(), _siteA = NewUid(), _siteB = NewUid(), _conversation = NewUid();
    private readonly string _rae = NewUid(), _bo = NewUid(), _other = NewUid();

    private MailBridgeService Bridge => _s.Get<MailBridgeService>();
    private IRowStore Store => _s.Get<IRowStore>();

    private static MailServerUpdate Settings(int perHour = 60, string? imapHost = "imap.practice.test") =>
        new("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus", imapHost, 993, MailSecurity.Tls,
            "olympus", "imap-secret-2", "olympus@practice.test", perHour);

    private async Task SetUpAsync(bool mail = true, int perHour = 60)
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _adminSession = await _s.SignInAsync("admin");
        _admin = new SyncDriver(_s, _adminSession);
        var me = User(_adminUid, "admin", AccessLevel.Administrator);
        me.Row!["Email"] = "admin@practice.test";
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(me)).Status);
        var response = await _admin.PushAsync(Site(_siteA, "A"), Site(_siteB, "B"),
            Contact(_rae, _siteA, "Rae", "rae@site-a.test", "Reports; Messages"),
            Contact(_bo, _siteA, "Bo", "bo@site-a.test", "Billing"),
            Contact(_other, _siteB, "Ola", "ola@site-b.test", "Messages"),
            Up("Conversations", _conversation, Row(("SiteID", Link(_siteA)), ("Subject", "Room 2 door"), ("Kind", ClientWrites.MessageConversation),
                ("StartedByUserID", Link(_adminUid)), ("StartedByName", "admin"), ("StartedDate", "2026-11-08 10:00:00"))));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        if (mail) Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession, JsonContent.Create(Settings(perHour)))).StatusCode);
    }

    private static PushChange Contact(string uid, string site, string name, string email, string receives) =>
        Up("SiteContacts", uid, Row(("SiteID", Link(site)), ("Name", name), ("Email", email), ("Receives", receives), ("IsPrimary", 0)));

    private static PushChange PracticeMessage(string uid, string conversation, string by, string body = "We come on Monday.") =>
        Up("Messages", uid, Row(("ConversationID", Link(conversation)), ("Side", ClientWrites.PracticeSide), ("Body", body), ("SentByUserID", Link(by)),
            ("SentByName", "admin"), ("SentDate", "2026-11-08 10:05:00")));

    private List<StoredRow> MessagesIn(string conversation) =>
        Store.ReadAfter(0, 1000, null).Where(r => r is { Table: "Messages", Deleted: false }
                                                  && SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(r.Payload)!.AsObject()), "ConversationID") == conversation)
            .ToList();

    private static string Column(StoredRow row, string column) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject())[column]!.GetValue<string>();

    [Fact]
    public async Task Only_an_administrator_sets_the_mail_server_and_its_passwords_never_come_back_or_sit_in_clear()
    {
        await SetUpAsync();
        _s.AddAccount("pat", AccessLevel.Physicist);
        var pat = await _s.SignInAsync("pat");
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.GetAsync("/admin/mail", pat)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", pat, JsonContent.Create(Settings()))).StatusCode);

        var answer = await _s.GetAsync("/admin/mail", _adminSession);
        var text = await answer.Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret", text);
        var settings = (await answer.Content.ReadFromJsonAsync<MailServerSettings>(SyncDriver.Json))!;
        Assert.True(settings.HasSmtpPassword && settings.HasImapPassword);
        Assert.Equal("smtp.practice.test", settings.SmtpHost);

        var file = File.ReadAllText(Path.Combine(_s.Folder, MailSettingsStore.FileName));
        Assert.DoesNotContain("smtp-secret-1", file);
        Assert.DoesNotContain("imap-secret-2", file);

        // A null password keeps the stored one; the status says what works.
        var keep = Settings() with { SmtpPassword = null, ImapPassword = null, FromName = "Practice" };
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession, JsonContent.Create(keep))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/admin/mail/test", _adminSession,
            JsonContent.Create(new MailTestRequest("admin@practice.test")))).StatusCode);
        Assert.Equal("smtp-secret-1", _mail.LastConfig!.SmtpPassword);
        Assert.Equal(new MailStatus(true, true), await (await _s.GetAsync("/mail/status", pat)).Content.ReadFromJsonAsync<MailStatus>(SyncDriver.Json));

        // A bad change is refused; removing the settings turns email off.
        Assert.Equal(HttpStatusCode.BadRequest, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession,
            JsonContent.Create(Settings() with { FromAddress = "not an address" }))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Delete, "/admin/mail", _adminSession)).StatusCode);
        Assert.False(File.Exists(Path.Combine(_s.Folder, MailSettingsStore.FileName)));
        Assert.Contains(Bridge.Log(10), l => l is { Kind: MailStore.KindSettings, Outcome: "Removed", By: "admin" });
    }

    [Fact]
    public async Task A_changed_server_never_gets_the_stored_password_and_none_never_carries_one()
    {
        await SetUpAsync();
        var elsewhere = Settings() with { SmtpHost = "smtp.elsewhere.test", SmtpPassword = null, ImapPassword = null };
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession, JsonContent.Create(elsewhere))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/admin/mail/test", _adminSession,
            JsonContent.Create(new MailTestRequest("admin@practice.test")))).StatusCode);
        Assert.Null(_mail.LastConfig!.SmtpPassword);
        Assert.Equal("imap-secret-2", _s.Get<MailSettingsStore>().Load().ImapPassword);     // the same IMAP server keeps its password

        Assert.Equal(HttpStatusCode.BadRequest, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession,
            JsonContent.Create(Settings() with { SmtpSecurity = MailSecurity.None }))).StatusCode);
    }

    [Fact]
    public async Task A_contact_whose_account_sees_only_ct_gets_no_email_about_the_rest_of_the_site()
    {
        await SetUpAsync();
        var rae = User(NewUid(), "rae", AccessLevel.Client, _siteA);
        rae.Row!["Email"] = "RAE@site-a.test";
        rae.Row[ClientAreas.Column] = ClientArea.Store(["CT"]);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(rae)).Status);
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        Assert.Equal(0, await Bridge.SendPendingAsync(CancellationToken.None));   // about the whole site

        await _admin.PushOneAsync(Up("Conversations", _conversation, Row(("Modality", "CT")), Store.Find(_conversation)!.Seq, Clock.At(1)));
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        Assert.Equal(1, await Bridge.SendPendingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_practice_message_goes_once_to_the_site_contacts_who_receive_messages_with_its_reply_code()
    {
        await SetUpAsync();
        var message = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(PracticeMessage(message, _conversation, _adminUid))).Status);

        Assert.Equal(1, await Bridge.SendPendingAsync(CancellationToken.None));
        var sent = Assert.Single(_mail.Sent);
        Assert.Equal("rae@site-a.test", sent.To);                        // not Bo (Billing only), not site B's contact
        var token = MailBridge.FindToken([sent.ReplyTo], sent.Subject);
        Assert.NotNull(token);
        Assert.Equal($"olympus+{token}@practice.test", sent.ReplyTo);
        Assert.Equal($"Room 2 door [Olympus #{token}]", sent.Subject);
        Assert.StartsWith("We come on Monday.", sent.Body);
        Assert.Contains(Bridge.Log(10), l => l is { Kind: MailStore.KindMessage, Outcome: MailStore.Sent, Recipient: "rae@site-a.test" });

        // Sent once: another pass, or the same push again, sends nothing.
        await _admin.PushOneAsync(PracticeMessage(message, _conversation, _adminUid));
        Assert.Equal(0, await Bridge.SendPendingAsync(CancellationToken.None));
        Assert.Single(_mail.Sent);
    }

    [Fact]
    public async Task Without_a_mail_server_nothing_is_queued_and_a_later_server_never_mails_old_messages()
    {
        await SetUpAsync(mail: false);
        Assert.Equal(new MailStatus(false, false), Bridge.Status());
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid))).Status);
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession, JsonContent.Create(Settings()))).StatusCode);
        Assert.Equal(0, await Bridge.SendPendingAsync(CancellationToken.None));
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task A_reply_from_a_contact_comes_back_as_a_site_message_by_email_and_anything_else_is_held_for_staff()
    {
        await SetUpAsync();
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        await Bridge.SendPendingAsync(CancellationToken.None);
        var reply = _mail.Sent.Single().ReplyTo!;
        var subject = _mail.Sent.Single().Subject;

        _mail.Inbox.Enqueue(new IncomingMail("Rae@Site-A.test", "Rae R", [reply], "Re: " + subject,
            "Monday works.\n\nOn Mon, Olympus wrote:\n> We come on Monday.", false) { SenderVerified = true });
        _mail.Inbox.Enqueue(new IncomingMail("stranger@elsewhere.test", null, [reply], "Re: " + subject, "Let me in", false));      // not a contact
        _mail.Inbox.Enqueue(new IncomingMail("ola@site-b.test", null, [reply], "Re: " + subject, "Wrong site", false));            // another site's contact
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", null, ["olympus@practice.test"], "Hello", "No code", false));      // no reply code
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", null, [reply], "Out of office", "Away", true));                    // automatic
        Assert.Equal(5, await Bridge.ReceiveAsync(CancellationToken.None));

        var posted = Assert.Single(MessagesIn(_conversation), r => Column(r, "Side") == ClientWrites.SiteSide);
        Assert.Equal("Monday works.", Column(posted, "Body"));
        Assert.Equal("Rae", Column(posted, "SentByName"));
        Assert.Equal(MailBridge.ViaEmail, Column(posted, "Via"));
        Assert.True(posted.ClientVisible);
        Assert.Equal(_siteA, posted.SiteUid);
        Assert.Equal(MailBridgeService.ChangedBy, posted.ChangedBy);

        // The held ones are for staff only; a client account can't list them.
        var held = Bridge.Held();
        Assert.Equal(4, held.Count);
        Assert.Contains(held, h => h.Reason == MailBridgeService.ReasonUnknownSender && h.FromAddress == "stranger@elsewhere.test");
        Assert.Contains(held, h => h.Reason == MailBridgeService.ReasonNoCode);
        Assert.Contains(held, h => h.Reason == MailBridgeService.ReasonAutomatic);
        _s.AddAccount("cli", AccessLevel.Client);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, _siteA))).Status);
        var client = await _s.SignInAsync("cli", device: "Site PC");
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.GetAsync("/mail/held", client)).StatusCode);
        var pulled = await new SyncDriver(_s, client).PullAllAsync();
        Assert.DoesNotContain(pulled, c => c.Table == "Messages" && c.Row?["Body"]?.GetValue<string>() is "Let me in" or "Wrong site");

        // Staff post a held email into its conversation after they agree (the sender is not a contact); it is then a Site message
        // by email, named by its address.
        var stranger = held.Single(h => h.FromAddress == "stranger@elsewhere.test");
        Assert.Equal("confirm_needed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, $"/mail/held/{stranger.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(null)))));
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, $"/mail/held/{stranger.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(null, Confirm: true)))).StatusCode);
        Assert.Contains(MessagesIn(_conversation), r => Column(r, "Body") == "Let me in" && Column(r, "Via") == MailBridge.ViaEmail
                                                       && Column(r, "SentByName") == "stranger@elsewhere.test (not a site contact)");
        var noCode = held.Single(h => h.Reason == MailBridgeService.ReasonNoCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _s.SendAsync(HttpMethod.Post, $"/mail/held/{noCode.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(null)))).StatusCode);                                         // no conversation named
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Delete, $"/mail/held/{noCode.Id}", _adminSession)).StatusCode);
        Assert.Equal(2, Bridge.Held().Count);
        Assert.Contains(Bridge.Log(20), l => l is { Kind: MailStore.KindHeldPosted, By: "admin" });
    }

    [Fact]
    public async Task A_notice_goes_to_the_account_own_address_once_and_needs_a_mail_server_and_an_address()
    {
        await SetUpAsync(mail: false);
        var notice = new NoticeMailRequest("qc:1", "QC out of limit", "CT 2 · Failed");
        Assert.Equal("mail_not_set", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))));
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", _adminSession, JsonContent.Create(Settings()))).StatusCode);

        Assert.Equal("email_not_confirmed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))));
        await ConfirmAddressAsync(_adminSession);
        _mail.Sent.Clear();

        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))).StatusCode);
        var sent = Assert.Single(_mail.Sent);
        Assert.Equal("admin@practice.test", sent.To);
        Assert.Equal("Olympus: QC out of limit", sent.Subject);
        Assert.True(sent.Automatic);

        // An account without an address, and a client account, get no notice email.
        _s.AddAccount("pat", AccessLevel.Physicist);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(_patUid, "pat", AccessLevel.Physicist))).Status);
        var pat = await _s.SignInAsync("pat");
        Assert.Equal("no_email", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice", pat, JsonContent.Create(notice))));
        _s.AddAccount("cli", AccessLevel.Client);
        var client = await _s.SignInAsync("cli", device: "Site PC");
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.SendAsync(HttpMethod.Post, "/mail/notice", client, JsonContent.Create(notice))).StatusCode);
    }

    /// <summary>Send Code, read the code from the email the fake server got, Confirm.</summary>
    private async Task ConfirmAddressAsync(Session session)
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/code", session)).StatusCode);
        var mail = _mail.Sent.Last(m => m.Subject == "Olympus confirmation code");
        var code = System.Text.RegularExpressions.Regex.Match(mail.Body, @"\d{6}").Value;
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/confirm", session,
            JsonContent.Create(new NoticeAddressConfirm(code)))).StatusCode);
    }

    [Fact]
    public async Task A_notice_goes_only_to_a_confirmed_address()
    {
        await SetUpAsync();
        var notice = new NoticeMailRequest(null, "QC out of limit", "CT 2");
        var address = await (await _s.GetAsync("/mail/notice/address", _adminSession)).Content.ReadFromJsonAsync<NoticeAddress>(SyncDriver.Json);
        Assert.Equal(new NoticeAddress("admin@practice.test", false), address);

        // A wrong code counts as a try; the right one confirms.
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/code", _adminSession)).StatusCode);
        Assert.Equal("invalid_code", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/confirm", _adminSession,
            JsonContent.Create(new NoticeAddressConfirm("12345x")))));
        await ConfirmAddressAsync(_adminSession);
        Assert.True((await (await _s.GetAsync("/mail/notice/address", _adminSession)).Content.ReadFromJsonAsync<NoticeAddress>(SyncDriver.Json))!.Confirmed);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))).StatusCode);

        // The account changes its own profile address to someone else's: no notice goes there until that address is confirmed.
        var me = User(_adminUid, "admin", AccessLevel.Administrator);
        me.Row!["Email"] = "victim@elsewhere.test";
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(me)).Status);
        _mail.Sent.Clear();
        Assert.Equal("email_not_confirmed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(notice))));
        Assert.Empty(_mail.Sent);

        // Codes are limited per hour; out of tries, even the right code fails.
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/code", _adminSession)).StatusCode);
        var code = System.Text.RegularExpressions.Regex.Match(_mail.Sent.Last().Body, @"\d{6}").Value;
        var wrong = code == "000000" ? "000001" : "000000";
        for (var i = 0; i < MailBridge.AddressCodeTries; i++)
            await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/confirm", _adminSession, JsonContent.Create(new NoticeAddressConfirm(wrong)));
        Assert.Equal("invalid_code", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/confirm", _adminSession,
            JsonContent.Create(new NoticeAddressConfirm(code)))));
        Assert.Equal("rate_limited", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/mail/notice/address/code", _adminSession)));
    }

    [Fact]
    public async Task Parallel_notices_stop_at_the_account_limit()
    {
        await SetUpAsync(perHour: 1000);
        await ConfirmAddressAsync(_adminSession);
        _mail.Sent.Clear();
        _mail.SendDelayMs = 20;   // a slow mail server: without one gate every request passes the limit before any is logged
        var answers = await Task.WhenAll(Enumerable.Range(0, MailBridge.NoticesPerAccountPerHour + 10).Select(i =>
            _s.SendAsync(HttpMethod.Post, "/mail/notice", _adminSession, JsonContent.Create(new NoticeMailRequest($"k{i}", "Notice " + i, null)))));
        Assert.Equal(MailBridge.NoticesPerAccountPerHour, answers.Count(a => a.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(10, answers.Count(a => a.StatusCode == HttpStatusCode.TooManyRequests));
        Assert.Equal(MailBridge.NoticesPerAccountPerHour, _mail.Sent.Count);
    }

    [Fact]
    public async Task A_reply_the_mail_server_did_not_verify_is_held_and_held_mail_to_another_site_needs_confirmation()
    {
        await SetUpAsync();
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        await Bridge.SendPendingAsync(CancellationToken.None);
        var reply = _mail.Sent.Single().ReplyTo!;

        // A forged From: the right contact address and code, but no DMARC or DKIM pass from the receiving server.
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", "Dr Jane Smith (RSO)", [reply], "Re: x", "Cancel the visit.", false));
        await Bridge.ReceiveAsync(CancellationToken.None);
        Assert.DoesNotContain(MessagesIn(_conversation), r => Column(r, "Side") == ClientWrites.SiteSide);
        var forged = Assert.Single(Bridge.Held());
        Assert.Equal(MailBridgeService.ReasonNotVerified, forged.Reason);

        // Staff post it only after a question, and it is marked: never under the contact's name, never the email's display name.
        Assert.Equal("confirm_needed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, $"/mail/held/{forged.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(null)))));
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, $"/mail/held/{forged.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(null, Confirm: true)))).StatusCode);
        Assert.Contains(MessagesIn(_conversation), r => Column(r, "SentByName") == "rae@site-a.test (not verified)");

        // Mail without a code, put into site B's conversation: a question first; then named by address, never by its display name.
        var other = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("Conversations", other, Row(("SiteID", Link(_siteB)), ("Subject", "B"),
            ("Kind", ClientWrites.MessageConversation), ("StartedByUserID", Link(_adminUid)), ("StartedByName", "admin"),
            ("StartedDate", "2026-11-08 10:00:00"))))).Status);
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", "Ola (site B)", ["olympus@practice.test"], "Hello", "For B", false) { SenderVerified = true });
        await Bridge.ReceiveAsync(CancellationToken.None);
        var noCode = Assert.Single(Bridge.Held());
        Assert.Equal("confirm_needed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, $"/mail/held/{noCode.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(other)))));
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, $"/mail/held/{noCode.Id}/post", _adminSession,
            JsonContent.Create(new HeldMailPost(other, Confirm: true)))).StatusCode);
        Assert.Contains(MessagesIn(other), r => Column(r, "SentByName") == "rae@site-a.test (not a site contact)");
    }

    [Fact]
    public async Task A_failure_mid_batch_loses_no_reply_and_a_reread_mail_is_not_posted_twice()
    {
        await SetUpAsync();
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        await Bridge.SendPendingAsync(CancellationToken.None);
        var reply = _mail.Sent.Single().ReplyTo!;
        IncomingMail Mail(string id, string text) => new("rae@site-a.test", null, [reply], "Re", text, false) { SenderVerified = true, MessageId = id };

        _mail.Inbox.Enqueue(Mail("<1@a>", "First"));
        _mail.Inbox.Enqueue(Mail("<2@a>", "Second"));
        _mail.FailAt = 1;
        await Assert.ThrowsAsync<IOException>(() => Bridge.ReceiveAsync(CancellationToken.None));
        Assert.Single(_mail.Inbox);                                   // the second stays unread
        Assert.Equal(1, await Bridge.ReceiveAsync(CancellationToken.None));

        _mail.Inbox.Enqueue(Mail("<2@a>", "Second"));                 // marked unread again in the mailbox
        await Bridge.ReceiveAsync(CancellationToken.None);
        Assert.Equal(["First", "Second"], MessagesIn(_conversation).Where(r => Column(r, "Side") == ClientWrites.SiteSide).Select(r => Column(r, "Body")).Order());
        Assert.Contains(Bridge.Log(20), l => l.Outcome == MailStore.Duplicate);

        // Another sender who copies a Message-ID is not skipped (held, as not a contact); a broken email is held, not stuck.
        _mail.Inbox.Enqueue(new IncomingMail("stranger@elsewhere.test", null, [reply], "Re", "Copy", false) { SenderVerified = true, MessageId = "<1@a>" });
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", null, [reply], "Re", "", false) { Unreadable = true });
        Assert.Equal(2, await Bridge.ReceiveAsync(CancellationToken.None));
        Assert.Equal([MailBridgeService.ReasonUnreadable, MailBridgeService.ReasonUnknownSender], Bridge.Held().Select(h => h.Reason).Order());
    }

    [Fact]
    public async Task An_oversized_reply_is_held_attachments_get_a_line_and_held_mail_is_capped_and_expires()
    {
        await SetUpAsync();
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        await Bridge.SendPendingAsync(CancellationToken.None);
        var reply = _mail.Sent.Single().ReplyTo!;
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", null, [reply], "Re", "", false) { SenderVerified = true, TooLarge = true, Attachments = 1 });
        _mail.Inbox.Enqueue(new IncomingMail("rae@site-a.test", null, [reply], "Re", "Plan attached.", false) { SenderVerified = true, Attachments = 2 });
        await Bridge.ReceiveAsync(CancellationToken.None);
        Assert.Equal(MailBridgeService.ReasonTooLarge, Assert.Single(Bridge.Held()).Reason);
        var posted = Assert.Single(MessagesIn(_conversation), r => Column(r, "Side") == ClientWrites.SiteSide);
        Assert.Equal("(2 attachments were not added. Ask the site to send them another way.)\n\nPlan attached.", Column(posted, "Body"));

        var store = _s.Get<MailStore>();
        for (var i = 0; i < MailStore.MaxHeld + 5; i++) store.Hold(_s.Time.GetUtcNow(), new IncomingMail("x@y.test", null, [], "s", "b", false), null, "test");
        store.Purge(_s.Time.GetUtcNow());
        Assert.Equal(MailStore.MaxHeld, store.HeldCount());
        _s.Time.Advance(TimeSpan.FromDays(MailStore.HeldDays + 1));
        store.Purge(_s.Time.GetUtcNow());
        Assert.Equal(0, store.HeldCount());
    }

    [Fact]
    public async Task Sends_stop_at_the_hourly_limit_and_a_failure_is_logged_without_the_password()
    {
        await SetUpAsync(perHour: 1);
        var test = JsonContent.Create(new MailTestRequest("admin@practice.test"));
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, "/admin/mail/test", _adminSession, test)).StatusCode);
        Assert.Equal("rate_limited", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/admin/mail/test", _adminSession,
            JsonContent.Create(new MailTestRequest("admin@practice.test")))));

        // A queued message waits for the hour to pass, then goes.
        await _admin.PushOneAsync(PracticeMessage(NewUid(), _conversation, _adminUid));
        Assert.Equal(0, await Bridge.SendPendingAsync(CancellationToken.None));
        _s.Time.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(1, await Bridge.SendPendingAsync(CancellationToken.None));

        _mail.Fail = true;
        _s.Time.Advance(TimeSpan.FromMinutes(61));
        _adminSession = await _s.SignInAsync("admin");   // the access token ran out with the two hours
        Assert.Equal("mail_failed", await _s.ErrorOf(await _s.SendAsync(HttpMethod.Post, "/admin/mail/test", _adminSession,
            JsonContent.Create(new MailTestRequest("admin@practice.test")))));
        Assert.Contains(Bridge.Log(10), l => l is { Kind: MailStore.KindTest, Outcome: MailStore.Failed });
        Assert.DoesNotContain(Bridge.Log(50), l => (l.Outcome + l.Recipient + l.By).Contains("secret", StringComparison.Ordinal));
    }
}
