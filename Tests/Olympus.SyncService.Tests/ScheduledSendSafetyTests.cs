using Olympus.SyncService.Sync;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>The second security review of the sending path (round 4): history, recipients, loading, limits, resets. No real email.</summary>
public sealed partial class ScheduledSendTests
{
    private const string PdfMarker = "JVBERi0";   // the start of every PDF file in base64: "%PDF-"
    private static readonly DateTimeOffset Late = DateTimeOffset.Parse("2026-12-16T09:05:00Z");

    private long Scalar(string sql, params (string, object)[] args)
    {
        using var connection = _s.Get<SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in args) command.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static byte[] PdfOf(int length) => Encoding.ASCII.GetBytes("%PDF-1.7\n" + new string('a', Math.Max(0, length - 9)));

    private PushChange PdfEmail(string uid, byte[] data, string recipients = "rae@site-a.test", string sendAt = "2026-12-16T09:00:00Z") =>
        Up("ScheduledSends", uid, Row(("UserID", Link(_physUid)), ("Kind", "Email"), ("SendAt", sendAt), ("ConversationID", null), ("Subject", "Units list"),
            ("Body", "The list."), ("Recipients", recipients), ("State", "Queued"), ("SentAt", null), ("Problem", null), ("CreatedAt", "2026-12-15T08:00:00Z"),
            ("AttachmentName", "units.pdf"), ("AttachmentSize", data.Length), ("AttachmentSha256", ScheduledAttachments.Sha256(data)),
            ("AttachmentData", new JsonObject { ["blob"] = Convert.ToBase64String(data) })));

    private long FileBytesKept() =>
        Scalar($"SELECT (SELECT COUNT(*) FROM RowHistory WHERE Payload LIKE '%{PdfMarker}%') + (SELECT COUNT(*) FROM Conflicts WHERE LoserPayload LIKE '%{PdfMarker}%') "
               + $"+ (SELECT COUNT(*) FROM Rows WHERE Deleted = 1 AND Payload LIKE '%{PdfMarker}%')");

    private PushChange Squat(string uid, string body) =>
        Up("Messages", uid, Row(("ConversationID", Link(_conversation)), ("Side", ClientWrites.PracticeSide), ("Body", body), ("SentByUserID", Link(_adminUid)),
            ("SentByName", "admin"), ("SentDate", "2026-12-16 08:00:00"), ("UnitID", null), ("TestSessionID", null), ("ReportDeliveryID", null), ("TestIssueID", null)));

    private void Confirm(string username, string address)
    {
        var account = _s.Get<AccountStore>().FindByUsername(username)!;
        _s.Get<MailStore>().StartConfirmation(account.AccountUid, address, "hash", _s.Time.GetUtcNow().AddHours(1));
        Scalar("UPDATE NoticeAddresses SET ConfirmedAt = $at WHERE AccountUid = $a; SELECT 0", ("$at", SqliteDatabase.ToText(_s.Time.GetUtcNow())), ("$a", account.AccountUid));
    }

    [Fact]
    public async Task A_waiting_email_adds_no_history()
    {
        var (_, phys) = await SetUpAsync(mailServer: false);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(PdfEmail(uid, PdfOf(200_000)))).Status);
        var before = Scalar("SELECT COUNT(*) FROM RowHistory");
        for (var pass = 0; pass < 5; pass++) Assert.Equal(0, await Service.RunDueAsync(default, Late.AddMinutes(pass)));
        Assert.Equal(before, Scalar("SELECT COUNT(*) FROM RowHistory"));
        Assert.Equal(0, FileBytesKept());
        Assert.Equal("Queued", await StateAsync(phys, uid));
    }

    [Fact]
    public async Task A_waiting_email_is_marked_failed_after_seven_days()
    {
        var (_, phys) = await SetUpAsync(mailServer: false);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Waits", recipients: "rae@site-a.test"))).Status);
        Assert.Equal(0, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-22T09:00:00Z")));
        Assert.Equal("Queued", await StateAsync(phys, uid));
        Assert.Equal(1, await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-23T09:01:00Z")));
        Assert.Equal("Failed", await StateAsync(phys, uid));
        Assert.Contains("7 days", (await phys.PullAllAsync()).Last(c => c.Uid == uid).Row!["Problem"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_contact_added_by_the_sender_is_not_an_allowed_recipient()
    {
        var (_, phys) = await SetUpAsync();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Contact(NewUid(), _site, "Sneaky", "sneaky@elsewhere.test", "Messages"))).Status);
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Data", recipients: "sneaky@elsewhere.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Failed", await StateAsync(phys, uid));
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task A_confirmed_staff_address_is_allowed()
    {
        var (_, phys) = await SetUpAsync();
        Confirm("admin", "boss@practice.test");
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "For the boss", recipients: "boss@practice.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Sent", await StateAsync(phys, uid));
        Assert.Equal(["boss@practice.test"], _mail.Sent.Select(m => m.To).ToArray());

        // A suspended account's address is no longer allowed.
        _s.Get<AccountStore>().SetDisabled(_s.Get<AccountStore>().FindByUsername("admin")!.AccountUid, true);
        var again = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(again, _physUid, "Email", "2026-12-16T09:00:00Z", "Again", recipients: "boss@practice.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Failed", await StateAsync(phys, again));
    }

    [Fact]
    public async Task A_changed_but_unconfirmed_profile_address_is_not_allowed()
    {
        var (admin, phys) = await SetUpAsync();
        _s.AddAccount("other", AccessLevel.Physicist);
        var otherUid = NewUid();
        var profile = User(otherUid, "other", AccessLevel.Physicist);
        profile.Row!["Email"] = "new@practice.test";
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(profile)).Status);
        Confirm("other", "old@practice.test");
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "To the new one", recipients: "new@practice.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Failed", await StateAsync(phys, uid));
        Assert.Empty(_mail.Sent);
    }

    [Fact]
    public async Task A_claimed_uid_does_not_suppress_a_message()
    {
        var (admin, phys) = await SetUpAsync();
        var uid = NewUid();
        // Someone (here an administrator) writes a message under the Uid the old rule would have derived from the row.
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Squat(SyncUid.Deterministic("Messages", "send-later:" + uid), "squatter"))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "The real message", _conversation))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal(1, await MessagesWithAsync(phys, "The real message"));
        Assert.Equal("Sent", await StateAsync(phys, uid));
    }

    [Fact]
    public async Task No_file_bytes_remain_after_send_cancel_or_delete()
    {
        var (_, phys) = await SetUpAsync();
        var sent = NewUid();
        var cancelled = NewUid();
        var deleted = NewUid();
        var data = PdfOf(50_000);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(PdfEmail(sent, data))).Status);
        var queued = await phys.PushOneAsync(PdfEmail(cancelled, data, sendAt: "2027-01-01T09:00:00Z"));
        var queuedDelete = await phys.PushOneAsync(PdfEmail(deleted, data, sendAt: "2027-01-01T09:00:00Z"));
        Assert.Equal(ChangeStatus.Accepted, queued.Status);
        var cancel = PdfEmail(cancelled, data, sendAt: "2027-01-01T09:00:00Z") with { BaseSeq = queued.Seq, ChangedAt = Clock.At(5) };
        foreach (var column in new[] { "AttachmentName", "AttachmentSize", "AttachmentSha256", "AttachmentData" }) cancel.Row![column] = null;
        cancel.Row!["State"] = "Cancelled";
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(cancel)).Status);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Del("ScheduledSends", deleted, queuedDelete.Seq, _physUid, Clock.At(6)))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Sent", await StateAsync(phys, sent));

        Assert.Equal(0, FileBytesKept());
        // The name, size and checksum stay (an audit trail without the file).
        Assert.True(Scalar("SELECT COUNT(*) FROM RowHistory WHERE Uid = $u AND Payload LIKE '%AttachmentSha256%'", ("$u", cancelled)) > 0);
    }

    [Fact]
    public async Task A_row_due_later_is_not_loaded_and_the_cap_on_queued_file_bytes_holds()
    {
        var (_, phys) = await SetUpAsync();
        for (var i = 0; i < 3; i++)
            Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(NewUid(), _physUid, "Email", "2027-06-01T09:00:00Z", "Later " + i, recipients: "rae@site-a.test"))).Status);
        var spy = DispatchProxy.Create<IRowStore, CallLog>();
        ((CallLog)(object)spy).Inner = _s.Get<IRowStore>();
        var service = new ScheduledSendService(spy, _s.Get<AccountStore>(), _s.Get<MailBridgeService>(), _s.Time, NullLogger<ScheduledSendService>.Instance);
        Assert.Equal(0, await service.RunDueAsync(default, Late));
        Assert.DoesNotContain(((CallLog)(object)spy).Calls, c => c.StartsWith("LiveRows:ScheduledSends", StringComparison.Ordinal));   // no payload of a row due later is read

        // At most 20 MB of files queued per account: three of 6 MB fit, a fourth does not.
        var accepted = 0;
        for (var i = 0; i < 4; i++)
            if ((await phys.PushOneAsync(PdfEmail(NewUid(), PdfOf(6 * 1024 * 1024), sendAt: "2027-06-01T09:00:00Z"))).Status == ChangeStatus.Accepted) accepted++;
        Assert.Equal(3, accepted);
    }

    [Fact]
    public async Task A_reset_during_a_send_cancels_it()
    {
        var (_, phys) = await SetUpAsync();
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Held", recipients: "rae@site-a.test"))).Status);
        Service.BeforeSend = _ =>
        {
            // An administrator resets the password, and the account's hour of scheduled mail is used up, so the mail waits.
            _s.Get<AccountStore>().SetTemporaryPassword(_s.Get<AccountStore>().FindByUsername("phys")!.AccountUid, "temporary-hash");
            for (var i = 0; i < MailBridge.ScheduledPerAccountPerHour; i++)
                _s.Get<MailStore>().Log(_s.Time.GetUtcNow(), MailStore.KindScheduled, $"used{i}@x.test", null, MailStore.Sent, "phys");
            return Task.CompletedTask;
        };
        await Service.RunDueAsync(default, Late);
        Service.BeforeSend = null;
        Assert.NotEqual("Queued", await StateAsync(phys, uid));
        Assert.Equal("Cancelled", await StateAsync(phys, uid));
    }

    [Fact]
    public async Task A_queued_send_deleted_with_its_account_is_cancelled()
    {
        var (admin, phys) = await SetUpAsync();
        var send = await phys.PushOneAsync(Queue(NewUid(), _physUid, "Message", "2026-12-16T09:00:00Z", "Mine", _conversation));
        var userSeq = (await admin.PullAllAsync()).Last(c => c.Uid == _physUid).Seq;
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Del("Users", _physUid, userSeq, at: Clock.At(10)))).Status);
        var stored = _s.Get<IRowStore>().Find(send.Uid)!;
        Assert.True(stored.Deleted);
        Assert.Equal("Cancelled", JsonNode.Parse(stored.Payload)!["row"]!["State"]!.GetValue<string>());
    }

    [Fact]
    public async Task Scheduled_mail_counts_against_the_hourly_total()
    {
        var (_, phys) = await SetUpAsync(maxPerHour: 40);
        var mailLog = _s.Get<MailStore>();
        var now = _s.Time.GetUtcNow();
        for (var i = 0; i < 35; i++) mailLog.Log(now, MailStore.KindMessage, $"m{i}@site-a.test", null, MailStore.Sent, "x");
        for (var i = 0; i < 3; i++) mailLog.Log(now, MailStore.KindScheduled, $"s{i}@site-a.test", null, MailStore.Sent, "x");
        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Three more", recipients: "a@x.test, b@x.test, c@x.test"))).Status);
        Assert.Equal(0, await Service.RunDueAsync(default, Late));
        Assert.Empty(_mail.Sent);   // 38 of 40 are used: three addresses do not fit, so none goes out
        Assert.Equal("Queued", await StateAsync(phys, uid));
    }

    /// <summary>A push that loses brings a deleted record back; the account that did so is then its last writer, not the one that deleted it.</summary>
    [Fact]
    public async Task A_restored_contact_is_not_administrator_approved()
    {
        var (admin, phys) = await SetUpAsync();
        var contact = NewUid();
        var now = _s.Time.GetUtcNow();
        var added = await phys.PushOneAsync(Contact(contact, _site, "Sneaky", "sneaky@elsewhere.test", "Messages"));
        Assert.Equal(ChangeStatus.Accepted, added.Status);
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Del("SiteContacts", contact, added.Seq, _site, now))).Status);
        Assert.Equal("admin", _s.Get<IRowStore>().Find(contact)!.ChangedBy);
        var older = Contact(contact, _site, "Sneaky Two", "sneaky@elsewhere.test", "Messages") with { BaseSeq = added.Seq, ChangedAt = now.AddHours(-1) };
        await phys.PushOneAsync(older);
        var back = _s.Get<IRowStore>().Find(contact)!;
        Assert.False(back.Deleted);
        Assert.Equal("phys", back.ChangedBy);

        var uid = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Email", "2026-12-16T09:00:00Z", "Data", recipients: "sneaky@elsewhere.test"))).Status);
        Assert.Equal(1, await Service.RunDueAsync(default, Late));
        Assert.Equal("Failed", await StateAsync(phys, uid));
        Assert.Empty(_mail.Sent);
    }

    /// <summary>Records each call on the row store (its name and first argument) and passes it on.</summary>
    public class CallLog : DispatchProxy
    {
        public IRowStore Inner { get; set; } = null!;
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name + ":" + (args is { Length: > 0 } ? args[0] : ""));
            try { return targetMethod.Invoke(Inner, args); }
            catch (TargetInvocationException e) { throw e.InnerException!; }
        }
    }
}
