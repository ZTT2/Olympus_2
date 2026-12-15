using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Mail;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

public sealed partial class ScheduledSendTests
{
    [Fact]
    public async Task Nothing_is_sent_about_an_archived_site()
    {
        var (admin, phys) = await SetUpAsync();
        var store = _s.Get<IRowStore>();
        string uid = NewUid(), message = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(uid, _physUid, "Message", "2026-12-16T09:00:00Z", "See you Thursday", _conversation))).Status);
        // A message written just before the archive waits for its email.
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Up("Messages", message, Row(("ConversationID", Link(_conversation)), ("Side", "Practice"), ("Body", "Hello"),
            ("SentByUserID", Link(_physUid)), ("SentByName", "phys"), ("SentDate", "2026-12-15 10:00:00"))))).Status);
        var archived = Site(_site, "A");
        archived.Row!["ArchivedDate"] = "2026-12-15 11:00:00";
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Up("Sites", _site, archived.Row, store.Find(_site)!.Seq, Clock.At(9)))).Status);

        await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:00:00Z"));
        await _s.Get<MailBridgeService>().SendPendingAsync(default);
        Assert.Equal("Failed", await StateAsync(phys, uid));
        Assert.Contains("archived", (await phys.PullAllAsync()).Last(c => c.Uid == uid).Row!["Problem"]!.GetValue<string>());
        Assert.Empty(_mail.Sent);
        Assert.DoesNotContain(await phys.PullAllAsync(), c => c.Table == "Messages" && c.Row?["Body"]?.GetValue<string>() == "See you Thursday");
    }
}
