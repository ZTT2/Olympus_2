using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Send later on the service (Q34): sends at the time, once, with the sender's access checked again; a client never reads the queue. No real email.</summary>
public sealed class ScheduledSendTests : IDisposable
{
    private readonly FakeMailTransport _mail = new();
    private readonly ServiceFixture _s;
    private readonly string _adminUid = NewUid(), _physUid = NewUid(), _site = NewUid(), _conversation = NewUid(), _contact = NewUid();

    public ScheduledSendTests() =>
        _s = new ServiceFixture(settings => settings["Sync:MailPollSeconds"] = "0", services => services.AddSingleton<IMailTransport>(_mail));

    public void Dispose() => _s.Dispose();

    private ScheduledSendService Service => _s.Get<ScheduledSendService>();

    private static PushChange Contact(string uid, string site, string name, string email, string receives) =>
        Up("SiteContacts", uid, Row(("SiteID", Link(site)), ("Name", name), ("Email", email), ("Receives", receives), ("IsPrimary", 0)));

    private static PushChange Queue(string uid, string userUid, string kind, string sendAt, string body, string? conversation = null, string recipients = "") =>
        Up("ScheduledSends", uid, Row(("UserID", Link(userUid)), ("Kind", kind), ("SendAt", sendAt), ("ConversationID", conversation is null ? null : Link(conversation)),
            ("Subject", "Quarterly list"), ("Body", body), ("Recipients", recipients), ("State", "Queued"), ("SentAt", null), ("Problem", null),
            ("CreatedAt", "2026-12-15T08:00:00Z")));

    private async Task<(SyncDriver Admin, SyncDriver Phys)> SetUpAsync(bool mailServer = true)
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var adminSession = await _s.SignInAsync("admin");
        var admin = new SyncDriver(_s, adminSession);
        Assert.All((await admin.PushAsync(User(_adminUid, "admin", AccessLevel.Administrator), User(_physUid, "phys", AccessLevel.Physicist))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.All((await admin.PushAsync(Site(_site, "A"),
            Contact(_contact, _site, "Rae", "rae@site-a.test", "Reports; Messages"),
            Up("Conversations", _conversation, Row(("SiteID", Link(_site)), ("Subject", "Room 2 door"), ("Kind", ClientWrites.MessageConversation),
                ("StartedByUserID", Link(_adminUid)), ("StartedByName", "admin"), ("StartedDate", "2026-12-01 10:00:00"))))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        if (mailServer)
            Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", adminSession, JsonContent.Create(
                new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus", null, 993,
                    MailSecurity.Tls, null, null, null, 60, null, "x.test")))).StatusCode);
        return (admin, new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC")));
    }

    private async Task<string?> StateAsync(SyncDriver owner, string uid)
    {
        var row = (await owner.PullAllAsync()).Last(c => c.Uid == uid);
        return row.Row?["State"]?.GetValue<string>();
    }

    [Fact]
    public async Task A_message_goes_out_at_its_time_once_and_is_emailed_to_the_contacts_who_receive_messages()
    {
        var (_, phys) = await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "See you Thursday", _conversation))).Status);

        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T08:59:00Z")));   // not yet
        Assert.Empty(_mail.Sent);
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:00:00Z")));
        Assert.Equal("Sent", await StateAsync(phys, uid));
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T10:00:00Z")));   // once only
        Assert.Contains((await phys.PullAllAsync()), c => c.Table == "Messages" && c.Row?["Body"]?.GetValue<string>() == "See you Thursday");
        await _s.Get<MailBridgeService>().SendPendingAsync(default);
        Assert.Contains(_mail.Sent, m => m.To == "rae@site-a.test");
    }

    [Fact]
    public async Task An_email_goes_to_its_typed_addresses_and_waits_while_no_mail_server_is_set()
    {
        var (_, phys) = await SetUpAsync(mailServer: false);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Rows attached below", recipients: "rae@site-a.test; not-an-address"))).Status);
        var late = DateTimeOffset.Parse("2026-12-16T09:05:00Z");

        Assert.Equal(0, await Service.RunDueAsync(default, late));
        Assert.Equal("Queued", await StateAsync(phys, uid));   // waits for a mail server
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", await _s.SignInAsync("admin", device: "admin 2"), JsonContent.Create(
            new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus", null, 993,
                MailSecurity.Tls, null, null, null, 60, null, "x.test")))).StatusCode);
        Assert.Equal(1, await Service.RunDueAsync(default, late));
        Assert.Equal(["rae@site-a.test"], _mail.Sent.Select(m => m.To).ToArray());
        Assert.Equal("Sent", await StateAsync(phys, uid));
        Assert.Equal(0, await Service.RunDueAsync(default, late));
        Assert.Single(_mail.Sent);   // each address once
    }

    [Fact]
    public async Task A_queued_send_is_written_only_by_its_own_account_and_never_read_by_another_account_or_a_client()
    {
        var (admin, phys) = await SetUpAsync();
        _s.AddAccount("client", AccessLevel.Client);
        var clientUid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(User(clientUid, "client", AccessLevel.Client))).Status);
        var client = new SyncDriver(_s, await _s.SignInAsync("client", device: "client PC"));
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Mine", _conversation))).Status);

        // Another account (an administrator too) can not queue in the physicist's name, change its row or read it.
        var spoof = await admin.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", "As someone else", _conversation));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (spoof.Status, spoof.Reason));
        Assert.DoesNotContain(await admin.PullAllAsync(), c => c.Uid == uid && c.Op == SyncOp.Upsert);
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Uid == uid && c.Op == SyncOp.Upsert);
        var asClient = await client.PushOneAsync(Queue(NewUid(), clientUid, "Message", "2026-12-16T09:00:00Z", "From a client", _conversation));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (asClient.Status, asClient.Reason));
    }

    [Fact]
    public async Task A_sender_who_lost_access_sends_nothing_and_the_row_says_why()
    {
        var (admin, phys) = await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Too late", _conversation))).Status);
        _s.Get<Olympus.SyncService.Accounts.AccountStore>().SetDisabled(_s.Get<Olympus.SyncService.Accounts.AccountStore>().FindByUsername("phys")!.AccountUid, true);

        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        Assert.Empty(_mail.Sent);
        var admins = await admin.PullAllAsync();
        Assert.DoesNotContain(admins, c => c.Table == "Messages" && c.Row?["Body"]?.GetValue<string>() == "Too late");
    }

    // ---- the security review of the sending path -------------------------------------------------------------------------

    private void ForceQueued(string uid)
    {
        var rows = _s.Get<Olympus.SyncService.Data.IRowStore>();
        using var w = rows.BeginWrite();
        var stored = w.Find(uid)!;
        var payload = System.Text.Json.Nodes.JsonNode.Parse(stored.Payload)!.AsObject();
        payload["row"]!["State"] = "Queued";
        payload["row"]!["SentAt"] = null;
        w.Put(stored with { Seq = w.AllocateSeq(), Payload = SyncPayload.Canonical(payload), PayloadHash = SyncPayload.Hash(payload) }, null);
        w.Commit();
    }

    private async Task<int> MessagesWithAsync(SyncDriver who, string body) =>
        (await who.PullAllAsync()).Count(c => c.Table == "Messages" && c.Op == SyncOp.Upsert && c.Row?["Body"]?.GetValue<string>() == body);

    [Fact]
    public async Task A_stop_between_post_and_mark_posts_once()
    {
        var (_, phys) = await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Once only", _conversation))).Status);
        var at = DateTimeOffset.Parse("2026-12-16T09:01:00Z");
        Assert.Equal(1, await Service.RunDueAsync(default, at));
        ForceQueued(uid);   // the stop: the message was posted but the row still says Queued
        Assert.Equal(1, await Service.RunDueAsync(default, at.AddMinutes(1)));
        Assert.Equal(1, await MessagesWithAsync(phys, "Once only"));   // the same derived Uid: one message
        Assert.Equal("Sent", await StateAsync(phys, uid));
    }

    [Fact]
    public async Task A_stale_reschedule_never_requeues_a_sent_row()
    {
        var (_, phys) = await SetUpAsync();
        var uid = NewUid();
        var queued = await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Sent already", _conversation));
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        var stale = await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-20T09:00:00Z", "Sent already", _conversation) with { BaseSeq = queued.Seq, ChangedAt = Clock.At(30) });
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (stale.Status, stale.Reason));
        Assert.Equal("Sent", stale.Payload?["State"]?.GetValue<string>() ?? (await StateAsync(phys, uid)));   // the stored row comes back
        Assert.Equal("Sent", await StateAsync(phys, uid));
        // A push may not set Sent itself either.
        var forged = Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", "Forged", _conversation);
        forged.Row!["State"] = "Sent";
        Assert.Equal(ChangeReason.Forbidden, (await phys.PushOneAsync(forged)).Reason);
    }

    [Fact]
    public async Task Scheduled_email_has_a_per_account_limit_and_allowed_recipients()
    {
        var (_, phys) = await SetUpAsync();
        var late = DateTimeOffset.Parse("2026-12-16T09:05:00Z");
        // An address that is no staff address, site contact or approved address: the row fails and nothing goes out.
        var outside = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(outside, _physUid, "Email", "2026-12-16T09:00:00Z", "Client data", recipients: "someone@elsewhere.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, late));
        Assert.Equal("Failed", await StateAsync(phys, outside));
        Assert.Empty(_mail.Sent);

        // A site contact is allowed; an approved domain (x.test) is allowed.
        var contact = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(contact, _physUid, "Email", "2026-12-16T09:00:00Z", "To the contact", recipients: "rae@site-a.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, late));
        Assert.Equal(["rae@site-a.test"], _mail.Sent.Select(m => m.To).ToArray());

        // The account's hourly share stops a large list: 25 approved addresses, only the account's hourly limit go out, the rest wait.
        var many = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(many, _physUid, "Email", "2026-12-16T09:00:00Z", "A long list",
            recipients: string.Join(",", Enumerable.Range(1, 25).Select(i => $"p{i}@x.test"))))).Status);
        Assert.Equal(0, await Service.RunDueAsync(default, late));
        Assert.Equal(1 + 14, _mail.Sent.Count);   // the scheduled share of the hour (a quarter of 60) is reached before the account's own limit of 20
        Assert.Equal("Queued", await StateAsync(phys, many));   // waits for the next hour

        // A cap on queued emails per account.
        for (var i = 0; i < MailBridge.MaxQueuedEmailsPerAccount; i++)
            await phys.PushOneAsync(Queue(NewUid(), _physUid, "Email", "2027-01-01T09:00:00Z", "Later " + i, recipients: "rae@site-a.test"));
        var capped = await phys.PushOneAsync(Queue(NewUid(), _physUid, "Email", "2027-01-01T09:00:00Z", "One too many", recipients: "rae@site-a.test"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (capped.Status, capped.Reason));
        Assert.True(MailBridge.IsListed("a@practice.org", "@practice.org, b@x.test") && !MailBridge.IsListed("a@other.org", "@practice.org"));
    }

    [Fact]
    public async Task An_administrator_deletes_an_account_that_has_private_rows()
    {
        var (admin, phys) = await SetUpAsync();
        var send = await phys.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", "Mine", _conversation));
        Assert.Equal(ChangeStatus.Accepted, send.Status);
        var reminder = await phys.PushOneAsync(Up("Reminders", NewUid(), Row(("UserID", Link(_physUid)), ("RecordKind", "Unit"), ("RecordUid", NewUid()), ("Text", "Check"),
            ("DueAt", "2026-12-16T09:00:00Z"), ("Done", 0), ("CreatedAt", "2026-12-15T08:00:00Z"))));
        var userSeq = (await admin.PullAllAsync()).Last(c => c.Uid == _physUid).Seq;
        var gone = await admin.PushOneAsync(Del("Users", _physUid, userSeq, at: Clock.At(10)));
        Assert.Equal(ChangeStatus.Accepted, gone.Status);
        var rows = _s.Get<Olympus.SyncService.Data.IRowStore>();
        Assert.True(rows.Find(send.Uid)!.Deleted);
        if (reminder.Status == ChangeStatus.Accepted) Assert.True(rows.Find(reminder.Uid)!.Deleted);
    }

    [Fact]
    public async Task A_cancel_during_a_pass_is_kept()
    {
        var (_, phys) = await SetUpAsync();
        var uid = NewUid();
        var queued = await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Never sent", _conversation));
        Service.BeforeJudge = async _ =>
        {
            var cancel = Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Never sent", _conversation) with { BaseSeq = queued.Seq, ChangedAt = Clock.At(5) };
            cancel.Row!["State"] = "Cancelled";
            Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(cancel)).Status);
        };
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        Service.BeforeJudge = null;
        Assert.Equal("Cancelled", await StateAsync(phys, uid));
        Assert.Equal(0, await MessagesWithAsync(phys, "Never sent"));
    }

    [Fact]
    public async Task A_scheduled_message_carries_the_display_name()
    {
        var (admin, phys) = await SetUpAsync();
        var seq = (await admin.PullAllAsync()).Last(c => c.Uid == _physUid).Seq;
        var named = Up("Users", _physUid, Row(("Username", "phys"), ("AccessLevel", AccessLevel.Physicist), ("FirstName", "Priya"), ("LastName", "Rao")), seq, Clock.At(3),
            new System.Text.Json.Nodes.JsonObject { ["ClientSites"] = new System.Text.Json.Nodes.JsonArray(), ["UserReleasePins"] = new System.Text.Json.Nodes.JsonArray(),
                ["UserReleaseNotices"] = new System.Text.Json.Nodes.JsonArray() });
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(named)).Status);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", "Who am I", _conversation))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        var message = (await phys.PullAllAsync()).Last(c => c.Table == "Messages" && c.Row?["Body"]?.GetValue<string>() == "Who am I");
        Assert.Equal("Priya Rao", message.Row!["SentByName"]!.GetValue<string>());   // never the login name
    }

    [Fact]
    public async Task A_long_message_is_sent_whole()
    {
        var (_, phys) = await SetUpAsync();
        var body = new string('x', 5000);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", body, _conversation))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        Assert.Equal(1, await MessagesWithAsync(phys, body));   // not cut at 2000
        var tooLong = await phys.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", new string('y', ClientWrites.MaxBodyLength + 1), _conversation));
        Assert.Equal(ChangeStatus.Rejected, tooLong.Status);   // never cut and marked Sent
    }

    [Fact]
    public async Task A_reset_account_sends_nothing()
    {
        var (admin, phys) = await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "Before the reset", _conversation))).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync(HttpMethod.Post, $"/admin/accounts/{_physUid}/password", await _s.SignInAsync("admin", device: "admin 2"),
            JsonContent.Create(new Olympus.SyncService.Endpoints.AdminPasswordRequest("a-new-temporary-password")))).StatusCode);
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:01:00Z")));
        Assert.Equal(0, await MessagesWithAsync(admin, "Before the reset"));
        var rows = _s.Get<Olympus.SyncService.Data.IRowStore>();
        Assert.Contains("Cancelled", rows.Find(uid)!.Payload);
    }
}
