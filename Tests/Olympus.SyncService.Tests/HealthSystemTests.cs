using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Health systems on the sync service (Q31): staff only, and an older app that knows neither them nor an archive undoes nothing.</summary>
public sealed class HealthSystemTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private static PushChange System(string uid, string name) =>
        Up("HealthSystems", uid, Row(("Name", name), ("Notes", "Confidential terms"), ("CreatedBy", "Dana"), ("CreatedDate", "2026-12-01 09:00:00")));

    [Theory]
    [InlineData(AccessLevel.Client)]
    [InlineData(AccessLevel.Trainee)]
    public async Task A_client_or_trainee_never_receives_a_health_system_or_learns_of_its_other_sites(string level)
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        string me = NewUid(), system = NewUid(), mine = NewUid(), other = NewUid();
        var grouped = Site(mine, "Mine");
        grouped.Row!["HealthSystemID"] = Link(system);
        var second = Site(other, "Other");
        second.Row!["HealthSystemID"] = Link(system);
        Assert.All((await admin.PushAsync(System(system, "Lakeside Health"), grouped, second)).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _s.AddAccount("rae", level);
        await admin.PushOneAsync(User(me, "rae", level, [mine]));
        var client = new SyncDriver(_s, await _s.SignInAsync("rae", device: "rae PC"));

        var pulled = await client.PullAllAsync();

        Assert.DoesNotContain(pulled, c => c.Table == "HealthSystems");
        Assert.Equal(mine, Assert.Single(pulled, c => c.Table == "Sites").Uid);
        Assert.DoesNotContain(pulled, c => (c.Row?.ToJsonString() ?? "").Contains(system, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(ChangeStatus.Rejected, (await client.PushOneAsync(System(NewUid(), "Mine now"))).Status);
    }

    [Fact]
    public async Task An_older_app_that_edits_a_site_keeps_its_archive_and_its_health_system()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        string system = NewUid(), site = NewUid();
        var archived = Site(site, "A");
        archived.Row!["HealthSystemID"] = Link(system);
        archived.Row!["ArchivedDate"] = "2026-12-01 09:00:00";
        Assert.All((await admin.PushAsync(System(system, "Lakeside Health"), archived)).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        var store = _s.Get<IRowStore>();

        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 66 };
        Assert.Equal(ChangeStatus.Accepted, (await older.PushOneAsync(Up("Sites", site, Site(site, "Renamed").Row!, store.Find(site)!.Seq, Clock.At(5)))).Status);

        var payload = store.Find(site)!.Payload!;
        Assert.Contains("Renamed", payload);
        Assert.Contains(system, payload);
        Assert.Contains("2026-12-01 09:00:00", payload);
    }
}
