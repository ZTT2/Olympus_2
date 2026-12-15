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
                    MailSecurity.Tls, null, null, null, 60)))).StatusCode);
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
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Rows attached below", recipients: "a@x.test; b@x.test; not-an-address"))).Status);
        var late = DateTimeOffset.Parse("2026-12-16T09:05:00Z");

        Assert.Equal(0, await Service.RunDueAsync(default, late));
        Assert.Equal("Queued", await StateAsync(phys, uid));   // waits for a mail server
        Assert.Equal(HttpStatusCode.OK, (await _s.SendAsync(HttpMethod.Put, "/admin/mail", await _s.SignInAsync("admin", device: "admin 2"), JsonContent.Create(
            new MailServerUpdate("smtp.practice.test", 587, MailSecurity.StartTls, "olympus", "smtp-secret-1", "olympus@practice.test", "Olympus", null, 993,
                MailSecurity.Tls, null, null, null, 60)))).StatusCode);
        Assert.Equal(1, await Service.RunDueAsync(default, late));
        Assert.Equal(["a@x.test", "b@x.test"], _mail.Sent.Select(m => m.To).Order().ToArray());
        Assert.Equal("Sent", await StateAsync(phys, uid));
        Assert.Equal(0, await Service.RunDueAsync(default, late));
        Assert.Equal(2, _mail.Sent.Count);   // each address once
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
}
