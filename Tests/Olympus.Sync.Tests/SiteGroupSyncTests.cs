using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;

namespace Olympus.Sync.Tests;

/// <summary>Nested site groups on two computers: what each one does offline ends as one tree, with nothing lost and nothing left unsent.</summary>
public sealed class SiteGroupSyncTests
{
    private static int Id(Installation at, string uid, string table = "HealthSystems") => (int)Fixtures.Count(at, $"SELECT ID FROM {table} WHERE Uid = $u", ("$u", uid));

    private static string Uid(Installation at, string name) => Fixtures.Scalar(at, "SELECT Uid FROM HealthSystems WHERE Name = $n", ("$n", name))!;

    private static string[] Paths(SyncHarness h, Installation at) => h.As(at, () => HealthSystemTree.Read()).Nodes.Select(n => n.Path).ToArray();

    private static int Add(SyncHarness h, Installation at, string name, int? parent = null, params int[] sites) => h.As(at, () => HealthSystems.Save(null, name, null, sites, parent, "Region"));

    private static void NothingWaits(Installation at) => Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));

    private static string OneMessage(Installation at) =>
        new SyncConflictRow(Assert.Single(SyncConflictList.For(at.Context.ConnectionString, null, isAdministrator: true)), TimeZoneInfo.Utc, false).Explanation;

    private static async Task<(Installation A, Installation B)> TwoAsync(SyncHarness h, Action<Installation> first)
    {
        var a = await h.AddAsync("A");
        first(a);
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        return (a, b);
    }

    private static async Task EqualAsync(SyncHarness h, Installation a, Installation b, params string[] paths)
    {
        await h.SyncAllAsync();
        Assert.Equal(paths, Paths(h, a));
        Assert.Equal(paths, Paths(h, b));
        NothingWaits(a);
        NothingWaits(b);
        Projection.AssertConverged(a, b, "Sites", "HealthSystems");
    }

    [Fact]
    public async Task A_tree_and_its_kinds_come_to_the_other_computer_and_to_one_that_joins_later()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at =>
        {
            var site = h.AddSite(at, "North Clinic");
            Add(h, at, "District", Add(h, at, "Region", Add(h, at, "Alpha Health")), site);
        });
        await EqualAsync(h, a, b, "Alpha Health", "Alpha Health › Region", "Alpha Health › Region › District");
        Assert.Equal("District", h.As(b, () => HealthSystemTree.Read().GroupOf(EquipmentManager.GetSites().Single().SiteID)!.System.Name));
        Assert.Equal("Region", Fixtures.Scalar(b, "SELECT Kind FROM HealthSystems WHERE Name = 'District'"));
    }

    [Fact]
    public async Task Two_halves_of_a_loop_made_offline_end_as_the_first_one_with_one_message()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var (alpha, beta) = (Uid(a, "Alpha"), Uid(a, "Beta"));
        h.As(a, () => HealthSystems.Move(Id(a, alpha), Id(a, beta)));
        h.As(b, () => HealthSystems.Move(Id(b, beta), Id(b, alpha)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Beta", "Beta › Alpha");
        Assert.Contains("inside itself", OneMessage(b));
    }

    [Fact]
    public async Task A_rename_made_offline_does_not_undo_a_move_and_a_site_renamed_offline_stays_in_its_new_group()
    {
        using var h = new SyncHarness();
        var site = 0;
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); site = h.AddSite(at, "North Clinic"); });
        var (beta, siteUid) = (Uid(a, "Beta"), Fixtures.Uid(a, "Sites", site));
        h.As(a, () => { HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "Alpha"))); HealthSystems.Assign([site], Id(a, beta)); });
        await h.SyncAsync(a);
        await Fixtures.Later();
        h.As(b, () =>
        {
            HealthSystems.Save(Id(b, beta), "Beta renamed", null, null);
            var own = EquipmentManager.GetSite(Id(b, siteUid, "Sites"))!;
            own.Name = "North Clinic Imaging";
            EquipmentManager.EditSite(own);
        });
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Alpha", "Alpha › Beta renamed");
        Assert.Equal("Beta renamed", h.As(b, () => HealthSystemTree.Read().GroupOf(Id(b, siteUid, "Sites"))!.System.Name));
        Assert.Equal("North Clinic Imaging", Fixtures.Scalar(a, "SELECT SiteName FROM Sites WHERE Uid = $u", ("$u", siteUid)));
    }

    [Fact]
    public async Task A_new_group_and_a_site_put_offline_into_a_group_that_another_computer_deleted_are_not_lost()
    {
        using var h = new SyncHarness();
        var site = 0;
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Region", Add(h, at, "Alpha")); site = h.AddSite(at, "North Clinic"); });
        var (region, siteUid) = (Uid(a, "Region"), Fixtures.Uid(a, "Sites", site));
        h.As(a, () => HealthSystems.Delete(Id(a, region)));
        await h.SyncAsync(a);
        var fresh = Add(h, b, "District", Id(b, region));
        h.As(b, () => HealthSystems.Assign([Id(b, siteUid, "Sites")], Id(b, region)));
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Alpha", "District");
        Assert.Contains("deleted", OneMessage(b));
        Assert.Equal("Alpha", h.As(b, () => HealthSystemTree.Read().GroupOf(Id(b, siteUid, "Sites"))!.System.Name));
        Assert.NotEqual(0, fresh);
    }

    [Fact]
    public async Task A_group_deleted_elsewhere_gives_its_sites_to_the_group_above_it_also_one_with_an_unsent_change()
    {
        using var h = new SyncHarness();
        var site = 0;
        var (a, b) = await TwoAsync(h, at => { site = h.AddSite(at, "North Clinic"); Add(h, at, "District", Add(h, at, "Region", Add(h, at, "Alpha"), site)); });
        var siteUid = Fixtures.Uid(a, "Sites", site);
        h.As(a, () => HealthSystems.Delete(Id(a, Uid(a, "Region"))));
        await Fixtures.Later();
        h.As(b, () =>
        {
            var own = EquipmentManager.GetSite(Id(b, siteUid, "Sites"))!;
            own.City = "Fairbanks";
            EquipmentManager.EditSite(own);
        });
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Alpha", "Alpha › District");
        foreach (var at in new[] { a, b })
        {
            Assert.Equal("Alpha", h.As(at, () => HealthSystemTree.Read().GroupOf(Id(at, siteUid, "Sites"))!.System.Name));
            Assert.Equal("Fairbanks", Fixtures.Scalar(at, "SELECT City FROM Sites WHERE Uid = $u", ("$u", siteUid)));
        }
    }

    [Fact]
    public async Task Two_groups_that_change_places_offline_arrive_so()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => Add(h, at, "Beta", Add(h, at, "Alpha")));
        h.As(a, () =>
        {
            HealthSystems.Move(Id(a, Uid(a, "Beta")), null);
            HealthSystems.Move(Id(a, Uid(a, "Alpha")), Id(a, Uid(a, "Beta")));
            HealthSystems.Save(Id(a, Uid(a, "Beta")), "Beta", "saved last", null);
        });
        await EqualAsync(h, a, b, "Beta", "Beta › Alpha");
        Assert.Empty(SyncConflictList.For(a.Context.ConnectionString, null, isAdministrator: true));
    }

    [Fact]
    public async Task A_client_account_never_receives_a_group_or_the_group_of_its_site()
    {
        using var h = new SyncHarness();
        var site = 0;
        var (a, _) = await TwoAsync(h, at => { site = h.AddSite(at, "North Clinic"); Add(h, at, "Secret Region", Add(h, at, "Secret Health"), site); });
        var client = await h.AddClientAsync(a, "Client", "client1", site);
        await h.SyncAsync(client);
        Assert.Equal(1, Fixtures.Count(client, "SELECT COUNT(*) FROM Sites"));
        Assert.Equal(0, Fixtures.Count(client, "SELECT COUNT(*) FROM HealthSystems"));
        Assert.Equal(0, Fixtures.Count(client, "SELECT COUNT(*) FROM Sites WHERE HealthSystemID IS NOT NULL"));
        Assert.Equal(0, Fixtures.Count(client, "SELECT COUNT(*) FROM SyncUnresolvedLinks WHERE TargetTable = 'HealthSystems'"));
        Assert.Equal(0, Fixtures.Count(client, "SELECT COUNT(*) FROM AuditLog WHERE COALESCE(OldValue, '') || COALESCE(NewValue, '') LIKE '%Secret%'"));
    }
}
