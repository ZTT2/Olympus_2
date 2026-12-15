using Olympus.Sync.Contracts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

public sealed partial class ScheduledSendTests
{
    private PushChange Replaced(string name, string address, int minute)
    {
        var row = Contact(_contact, _site, name, address, "Reports; Messages").Row!;
        return Up("SiteContacts", _contact, row, _s.Get<IRowStore>().Find(_contact)!.Seq, Clock.At(minute));
    }

    /// <summary>Replace Contact (Q73) keeps D353: the contact was saved by an administrator, but the new address has that trust only when an administrator replaced the person.</summary>
    [Fact]
    public async Task A_contact_replaced_by_a_physicist_gets_no_scheduled_email_until_an_administrator_saves_it()
    {
        var (admin, phys) = await SetUpAsync();
        string refused = NewUid(), allowed = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Replaced("Sam", "sam@site-a.test", 5))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(refused, _physUid, "Email", "2026-12-16T09:00:00Z", "The list", recipients: "sam@site-a.test"))).Status);
        await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T09:00:00Z"));
        Assert.Equal("Failed", await StateAsync(phys, refused));
        Assert.DoesNotContain(_mail.Sent, m => m.To == "sam@site-a.test");

        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Replaced("Sam Ortiz", "sam@site-a.test", 9))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await phys.PushOneAsync(Queue(allowed, _physUid, "Email", "2026-12-16T10:00:00Z", "The list", recipients: "sam@site-a.test"))).Status);
        await Service.RunDueAsync(default, DateTimeOffset.Parse("2026-12-16T10:00:00Z"));
        Assert.Equal("Sent", await StateAsync(phys, allowed));
        Assert.Contains(_mail.Sent, m => m.To == "sam@site-a.test");
    }
}
