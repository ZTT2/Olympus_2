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

    private static void StopBefore(Installation at, string path) => at.Interceptor.Faults = (request, _) => request.RequestUri?.AbsolutePath == path ? Fault.BeforeSend : Fault.None;

    /// <summary>Alpha and Beta at the top on both; A then moves Beta into Alpha and sends it.</summary>
    private static async Task<(Installation A, Installation B, string Beta)> MovedAsync(SyncHarness h)
    {
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var beta = Uid(a, "Beta");
        h.As(a, () => HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "Alpha"))));
        await h.SyncAsync(a);
        await Fixtures.Later();
        return (a, b, beta);
    }

    [Fact]
    public async Task A_run_that_stops_between_the_push_and_the_pull_does_not_undo_a_move_with_the_next_edit()
    {
        using var h = new SyncHarness();
        var (a, b, beta) = await MovedAsync(h);
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta renamed", null, null));
        StopBefore(b, "/sync/pull");
        Assert.False((await h.SyncAsync(b, expectSuccess: false)).Succeeded);
        b.Interceptor.Faults = null;
        Assert.Equal(["Alpha", "Alpha › Beta renamed"], Paths(h, b));
        await Fixtures.Later();
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta renamed", "a note", null, h.As(b, () => HealthSystems.Get(Id(b, beta)))!.ParentId));
        await EqualAsync(h, a, b, "Alpha", "Alpha › Beta renamed");
    }

    [Fact]
    public async Task A_group_saved_again_while_its_losing_change_was_out_does_not_undo_a_move()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var beta = Uid(a, "Beta");
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta on B", null, null));
        await Fixtures.Later();
        h.As(a, () => HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "Alpha"))));
        await h.SyncAsync(a);
        await Fixtures.Later();
        b.Interceptor.BeforePush = () =>
        {
            h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta later", null, null));
            return Task.CompletedTask;
        };
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Alpha", "Alpha › Beta later");
    }

    [Fact]
    public async Task Use_this_version_keeps_the_place_a_group_and_a_site_have_now()
    {
        using var h = new SyncHarness();
        var site = 0;
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); site = h.AddSite(at, "North Clinic"); });
        var (beta, siteUid) = (Uid(a, "Beta"), Fixtures.Uid(a, "Sites", site));
        h.As(b, () =>
        {
            HealthSystems.Save(Id(b, beta), "Beta on B", null, null);
            var own = EquipmentManager.GetSite(Id(b, siteUid, "Sites"))!;
            own.City = "Fairbanks";
            EquipmentManager.EditSite(own);
        });
        await Fixtures.Later();
        h.As(a, () => { HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "Alpha"))); HealthSystems.Assign([site], Id(a, beta)); });
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        foreach (var conflict in SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true))
            Assert.Null(h.As(b, () => SyncConflictActions.UseThisVersion(b.Context.ConnectionString, b.Context.AssetsRoot, conflict, SyncHarness.AdminUsername)));
        await EqualAsync(h, a, b, "Alpha", "Alpha › Beta on B");
        Assert.Equal("Fairbanks", Fixtures.Scalar(a, "SELECT City FROM Sites WHERE Uid = $u", ("$u", siteUid)));
        Assert.Equal("Beta on B", h.As(a, () => HealthSystemTree.Read().GroupOf(site)!.System.Name));
    }

    [Fact]
    public async Task A_refused_place_keeps_the_rename_the_note_and_the_kind_of_the_same_save()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var (alpha, beta) = (Uid(a, "Alpha"), Uid(a, "Beta"));
        h.As(a, () => HealthSystems.Move(Id(a, alpha), Id(a, beta)));
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta renamed", "a note", null, Id(b, alpha), "Network"));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Beta renamed", "Beta renamed › Alpha");
        Assert.Contains("inside itself", OneMessage(b));
        Assert.Equal("a note Network", Fixtures.Scalar(a, "SELECT Notes || ' ' || Kind FROM HealthSystems WHERE Uid = $u", ("$u", beta)));
    }

    [Fact]
    public async Task A_group_that_comes_back_because_its_delete_was_refused_says_where_its_sites_are()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => Add(h, at, "Region", Add(h, at, "Alpha"), h.AddSite(at, "North Clinic")));
        var region = Uid(a, "Region");
        h.As(a, () => HealthSystems.Save(Id(a, region), "Region", "changed on A", null, Id(a, Uid(a, "Alpha"))));
        h.As(b, () => HealthSystems.Delete(Id(b, region)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "Alpha", "Alpha › Region");
        Assert.Contains("went up to the group above", OneMessage(b));
    }

    [Fact]
    public async Task Removed_demonstration_groups_go_on_the_other_computer_too_and_a_real_site_in_one_stays()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at =>
        {
            h.AddSite(at, "North Clinic");
            h.As(at, () =>
            {
                foreach (var f in Olympus_2.Services.DemoDataService.Facilities)
                    EquipmentManager.AddSite(new Sites { Name = f.Name, FacilityName = f.FacilityName, Shortcode = f.Shortcode, AddressLine1 = f.Address, City = f.City, State = f.State, ZIP = f.Zip });
                Assert.Equal(3, Olympus_2.Services.DemoDataService.EnsureDemoGroups());
            });
        });
        h.As(b, () => HealthSystems.Assign([EquipmentManager.GetSites().Single(s => s.Name == "North Clinic").SiteID!.Value],
            HealthSystemTree.Read().Nodes.First(n => n.System.IsDemonstration && n.Parent is not null).System.Id));
        await h.SyncAllAsync();
        Assert.Equal(3, h.As(a, () => Olympus_2.Services.DemoDataService.RemoveDemoGroups()));
        await EqualAsync(h, a, b);
        Assert.Equal(6L, Fixtures.Count(b, "SELECT COUNT(*) FROM Sites WHERE HealthSystemID IS NULL"));
    }

    /// <summary>Beta renamed on A, and on B a note with a move that the service refuses: the later of the two saves counts, whole, and the other one is kept.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_move_does_not_send_an_old_name_over_a_later_rename(bool renamedLast)
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var (alpha, beta) = (Uid(a, "Alpha"), Uid(a, "Beta"));
        void OnA() => h.As(a, () => { HealthSystems.Move(Id(a, alpha), Id(a, beta)); HealthSystems.Save(Id(a, beta), "Beta renamed", null, null); });
        void OnB() => h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta", "a note", null, Id(b, alpha)));
        foreach (var save in renamedLast ? new[] { OnB, OnA } : new Action[] { OnA, OnB })
        {
            save();
            await Fixtures.Later();
        }

        await h.SyncAsync(a);
        await h.SyncAsync(b);
        var name = renamedLast ? "Beta renamed" : "Beta";
        await EqualAsync(h, a, b, name, name + " › Alpha");
        Assert.Equal(renamedLast ? "" : "a note", Fixtures.Scalar(a, "SELECT COALESCE(Notes, '') FROM HealthSystems WHERE Uid = $u", ("$u", beta)));
        var conflicts = SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true);
        Assert.Contains(conflicts, c => c.Kind == ChangeStatus.Rejected);
        Assert.Equal(renamedLast, conflicts.Any(c => c.Kind == ChangeStatus.Lost && c.LocalPayload!.Contains("a note")));
    }

    [Fact]
    public async Task A_refused_move_keeps_the_rename_when_the_place_on_the_service_is_not_here_yet()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var (alpha, beta) = (Uid(a, "Alpha"), Uid(a, "Beta"));
        h.As(a, () => HealthSystems.Move(Id(a, alpha), Id(a, beta)));
        Add(h, a, "New");
        h.As(a, () => HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "New"))));
        await Fixtures.Later();
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta renamed", "a note", null, Id(b, alpha)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await EqualAsync(h, a, b, "New", "New › Beta renamed", "New › Beta renamed › Alpha");
        Assert.Equal("a note", Fixtures.Scalar(a, "SELECT Notes FROM HealthSystems WHERE Uid = $u", ("$u", beta)));
        Assert.Contains("inside itself", OneMessage(b));
    }

    /// <summary>B's note and move are refused, and the group that Beta is in on the service (New) is not on B yet: the change waits on B.</summary>
    private static async Task<(Installation A, Installation B, string Beta, string New)> HeldAsync(SyncHarness h, Action<Installation> before)
    {
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); });
        var (alpha, beta) = (Uid(a, "Alpha"), Uid(a, "Beta"));
        h.As(a, () => HealthSystems.Move(Id(a, alpha), Id(a, beta)));
        Add(h, a, "New");
        h.As(a, () => HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "New"))));
        await Fixtures.Later();
        h.As(b, () => HealthSystems.Save(Id(b, beta), "Beta of B", "a note", null, Id(b, alpha)));
        await h.SyncAsync(a);
        before(b);
        await h.SyncAsync(b, expectSuccess: false);
        b.Interceptor.Faults = null;
        Assert.Equal("Blocked", Fixtures.Scalar(b, "SELECT State FROM SyncOutbox WHERE RowUid = $u", ("$u", beta)));
        await Fixtures.Later();
        return (a, b, beta, Uid(a, "New"));
    }

    [Fact]
    public async Task A_change_that_waited_for_a_group_keeps_its_own_time_and_does_not_win_over_a_later_rename()
    {
        using var h = new SyncHarness();
        var (a, b, beta, _) = await HeldAsync(h, _ => { });
        const string time = "SELECT ChangedAt FROM SyncOutbox WHERE RowUid = $u";
        var made = Fixtures.Scalar(b, time, ("$u", beta));
        h.As(a, () => HealthSystems.Save(Id(a, beta), "Beta renamed later", null, null, Id(a, Uid(a, "New"))));
        await h.SyncAsync(a);
        await Fixtures.Later();

        StopBefore(b, "/sync/push");
        await h.SyncAsync(b, expectSuccess: false);
        b.Interceptor.Faults = null;
        Assert.Equal("Pending", Fixtures.Scalar(b, "SELECT State FROM SyncOutbox WHERE RowUid = $u", ("$u", beta)));
        Assert.Equal(made, Fixtures.Scalar(b, time, ("$u", beta)));

        await h.SyncAsync(b);   // it is sent: the service compares the two and the list keeps the one that lost
        NothingWaits(b);
        await EqualAsync(h, a, b, "New", "New › Beta renamed later", "New › Beta renamed later › Alpha");
        Assert.Contains(SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true), c => c.Kind == ChangeStatus.Lost && c.LocalPayload!.Contains("a note"));
    }

    [Fact]
    public async Task A_change_that_waits_for_a_group_that_is_deleted_meanwhile_takes_the_place_the_service_has_now()
    {
        using var h = new SyncHarness();
        var (a, b, _, created) = await HeldAsync(h, at => StopBefore(at, "/sync/pull"));
        h.As(a, () => HealthSystems.Delete(Id(a, created)));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAsync(b);
        NothingWaits(b);
        await EqualAsync(h, a, b, "Beta", "Beta › Alpha");   // the delete moved Beta up on A after the save on B: the last save counts, and B's is in the list
        Assert.Contains(SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true), c => c.Kind == ChangeStatus.Lost && c.LocalPayload!.Contains("a note"));
    }

    [Fact]
    public async Task A_change_that_waits_for_a_group_that_never_comes_is_sent_from_the_top_after_a_full_pull()
    {
        using var h = new SyncHarness();
        var (a, b, beta, created) = await HeldAsync(h, _ => { });
        h.As(b, () => Db.Execute("UPDATE SyncConflicts SET ServerPayload = replace(ServerPayload, $new, $gone) WHERE RowUid = $u", ("$new", created), ("$gone", SyncUid.New()), ("$u", beta)));
        await h.SyncAsync(b);
        NothingWaits(b);
        await EqualAsync(h, a, b, "New", "New › Beta of B", "New › Beta of B › Alpha");   // the service has the place, and B takes it from there
    }

    [Fact]
    public async Task Use_this_version_says_that_the_place_stays()
    {
        using var h = new SyncHarness();
        var (a, b) = await TwoAsync(h, at => { Add(h, at, "Alpha"); Add(h, at, "Beta"); Add(h, at, "Gamma"); });
        var beta = Uid(a, "Beta");
        h.As(b, () => HealthSystems.Move(Id(b, beta), Id(b, Uid(b, "Alpha"))));
        await Fixtures.Later();
        h.As(a, () => HealthSystems.Move(Id(a, beta), Id(a, Uid(a, "Gamma"))));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        var lost = Assert.Single(SyncConflictList.For(b.Context.ConnectionString, null, isAdministrator: true));
        var question = new SyncConflictRow(lost, TimeZoneInfo.Utc, false).UseThisVersionQuestion;
        Assert.StartsWith("Site group Beta goes back", question);
        Assert.Contains("stays as it is now", question);
    }
}
