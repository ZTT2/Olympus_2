using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>Nested site groups on the sync service: no loop, no deleted parent, five levels, and no offline edit undoes a move.</summary>
public sealed class SiteGroupNestingTests : IDisposable
{
    private readonly ServiceFixture _s = new();
    private SyncDriver _one = null!;
    private SyncDriver _two = null!;

    public void Dispose() => _s.Dispose();

    private async Task StartAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _one = new SyncDriver(_s, await _s.SignInAsync("admin"));
        _two = new SyncDriver(_s, await _s.SignInAsync("admin", device: "other PC"));
    }

    private static PushChange Group(string uid, string name, string? parent = null, long? baseSeq = null, int at = 0, string? kind = null) =>
        Up("HealthSystems", uid, Row(("Name", name), ("Notes", null), ("CreatedBy", "Dana"), ("CreatedDate", "2026-12-01"), ("ParentID", parent is null ? null : Link(parent)), ("Kind", kind)), baseSeq, Clock.At(at - 60));   // before the service's clock, which a later time is cut to

    private static PushChange InGroup(string site, string name, string? group, long? baseSeq = null, int at = 0)
    {
        var change = Site(site, name, baseSeq, Clock.At(at - 60));
        change.Row!["HealthSystemID"] = group is null ? null : Link(group);
        return change;
    }

    private StoredRow Held(string uid) => _s.Get<IRowStore>().Find(uid)!;

    private string? Place(string uid) => SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(Held(uid).Payload)!.AsObject()), Held(uid).Table == "Sites" ? "HealthSystemID" : "ParentID");

    private async Task<string[]> ChainAsync(int levels)
    {
        var uids = Enumerable.Range(0, levels).Select(_ => NewUid()).ToArray();
        for (var i = 0; i < levels; i++) Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Group(uids[i], "Level " + (i + 1), i == 0 ? null : uids[i - 1]))).Status);
        return uids;
    }

    [Fact]
    public async Task The_second_half_of_a_loop_is_refused_and_gets_the_services_version_back()
    {
        await StartAsync();
        string a = NewUid(), b = NewUid();
        await _one.PushAsync(Group(a, "A"), Group(b, "B"));
        var (seqA, seqB) = (Held(a).Seq, Held(b).Seq);

        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Group(a, "A", b, seqA, 5))).Status);
        var refused = await _two.PushOneAsync(Group(b, "B", a, seqB, 6));

        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Invalid), (refused.Status, refused.Reason));
        Assert.Equal(seqB, refused.Seq);
        Assert.Null(SyncPayload.LinkUid(SyncPayload.Row(refused.Payload!), "ParentID"));
        Assert.Equal((b, (string?)null), (Place(a), Place(b)));
        Assert.Equal(ChangeStatus.Rejected, (await _one.PushOneAsync(Group(b, "B", b, seqB, 7))).Status);
    }

    [Fact]
    public async Task A_sixth_level_is_refused_also_when_the_moved_group_brings_the_levels()
    {
        await StartAsync();
        var five = await ChainAsync(5);
        Assert.Equal(ChangeReason.Invalid, (await _one.PushOneAsync(Group(NewUid(), "Level 6", five[4]))).Reason);

        string top = NewUid(), low = NewUid();
        await _one.PushAsync(Group(top, "Top"), Group(low, "Low", top));
        Assert.Equal(ChangeReason.Invalid, (await _one.PushOneAsync(Group(top, "Top", five[3], Held(top).Seq, 3))).Reason);
        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Group(top, "Top", five[2], Held(top).Seq, 3))).Status);
    }

    [Fact]
    public async Task A_parent_that_is_not_here_waits_and_a_deleted_one_or_a_site_is_refused()
    {
        await StartAsync();
        string parent = NewUid(), child = NewUid(), site = NewUid();
        Assert.Equal((ChangeStatus.Retry, ChangeReason.MissingParent), (await _one.PushOneAsync(Group(child, "Child", parent))) is var r ? (r.Status, r.Reason) : default);
        // Both in one push, the child first: the second push brings it.
        Assert.Equal(new[] { ChangeStatus.Retry, ChangeStatus.Accepted }, (await _one.PushAsync(Group(child, "Child", parent), Group(parent, "Parent"))).Results.Select(x => x.Status));
        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Group(child, "Child", parent))).Status);

        await _one.PushOneAsync(InGroup(site, "A", null));
        Assert.Equal(ChangeReason.Invalid, (await _one.PushOneAsync(Group(NewUid(), "Odd", site))).Reason);

        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Del("HealthSystems", parent, Held(parent).Seq))).Status);
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.ParentDeleted), (await _two.PushOneAsync(Group(NewUid(), "Late", parent))) is var late ? (late.Status, late.Reason) : default);
    }

    [Fact]
    public async Task Two_groups_that_change_places_in_one_push_are_both_taken_in_the_end()
    {
        await StartAsync();
        string a = NewUid(), b = NewUid();
        await _one.PushAsync(Group(b, "B"), Group(a, "A", b));
        PushChange[] swap = [Group(b, "B", a, Held(b).Seq, 5), Group(a, "A", null, Held(a).Seq, 6)];
        Assert.Equal(new[] { ChangeStatus.Retry, ChangeStatus.Accepted }, (await _one.PushAsync(swap)).Results.Select(x => x.Status));
        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(swap[0])).Status);
        Assert.Equal(((string?)null, a), (Place(a), Place(b)));
    }

    [Fact]
    public async Task A_rename_made_on_an_older_version_does_not_undo_a_move_and_a_real_move_counts()
    {
        await StartAsync();
        string a = NewUid(), b = NewUid(), c = NewUid(), site = NewUid();
        await _one.PushAsync(Group(a, "A"), Group(b, "B"), Group(c, "C"), InGroup(site, "North", null));
        var (seq, siteSeq) = (Held(c).Seq, Held(site).Seq);
        await _one.PushAsync(Group(c, "C", a, seq, 5), InGroup(site, "North", a, siteSeq, 5));

        // The other computer saw C at the top and the site in no group.
        Assert.All((await _two.PushAsync(Group(c, "C renamed", null, seq, 6), InGroup(site, "North renamed", null, siteSeq, 6))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.Equal((a, a), (Place(c), Place(site)));
        Assert.Contains("C renamed", Held(c).Payload);
        Assert.Contains("North renamed", Held(site).Payload);

        // A move made on the older version is a move.
        Assert.Equal(ChangeStatus.Accepted, (await _two.PushOneAsync(Group(c, "C", b, seq, 7))).Status);
        Assert.Equal(b, Place(c));
        // And so is one to the top made on the version the service has.
        Assert.Equal(ChangeStatus.Accepted, (await _two.PushOneAsync(Group(c, "C", null, Held(c).Seq, 8))).Status);
        Assert.Null(Place(c));
    }

    [Fact]
    public async Task The_computer_whose_place_was_put_right_gets_it_also_when_nothing_else_differs()
    {
        await StartAsync();
        string a = NewUid(), c = NewUid();
        await _one.PushAsync(Group(a, "A"), Group(c, "C"));
        var seq = Held(c).Seq;
        await _one.PushOneAsync(Group(c, "New name", a, seq, 5));
        var moved = Held(c).Seq;

        var answer = await _two.PushOneAsync(Group(c, "New name", null, seq, 6));

        Assert.Equal(ChangeStatus.Accepted, answer.Status);
        Assert.True(answer.Seq > moved);
        Assert.Equal(a, Place(c));
    }

    [Fact]
    public async Task An_app_that_does_not_know_the_parent_clears_neither_it_nor_the_kind()
    {
        await StartAsync();
        string a = NewUid(), c = NewUid();
        await _one.PushAsync(Group(a, "A"), Group(c, "C", a, kind: "Region"));
        var older = new SyncDriver(_s, await _s.SignInAsync("admin", device: "old PC")) { CatalogueVersion = 69 };

        Assert.Equal(ChangeStatus.Accepted, (await older.PushOneAsync(Up("HealthSystems", c, Row(("Name", "Renamed"), ("Notes", null), ("CreatedBy", "Dana"), ("CreatedDate", "2026-12-01")), Held(c).Seq, Clock.At(5)))).Status);

        Assert.Equal(a, Place(c));
        Assert.Contains("Region", Held(c).Payload);
        Assert.Contains("Renamed", Held(c).Payload);
    }

    [Fact]
    public async Task What_another_computer_put_in_a_deleted_group_goes_up_to_the_group_above_it()
    {
        await StartAsync();
        string top = NewUid(), region = NewUid(), inner = NewUid(), north = NewUid(), south = NewUid();
        await _one.PushAsync(Group(top, "Top"), Group(region, "Region", top), InGroup(south, "South", null));
        await _two.PushAsync(Group(inner, "Inner", region), InGroup(north, "North", region));

        Assert.Equal(ChangeStatus.Accepted, (await _one.PushOneAsync(Del("HealthSystems", region, Held(region).Seq))).Status);

        Assert.Equal((top, top), (Place(inner), Place(north)));
        Assert.Contains(await _two.PullAllAsync(), c => c.Uid == north && SyncPayload.LinkUid(c.Row!, "HealthSystemID") == top);
        // A site put into it later, by a computer that has not heard of the delete.
        Assert.Equal(ChangeStatus.Accepted, (await _two.PushOneAsync(InGroup(south, "South", region, Held(south).Seq, 9))).Status);
        Assert.Equal(top, Place(south));
    }

    [Fact]
    public async Task A_tree_deleted_in_one_push_goes_whole()
    {
        await StartAsync();
        var three = await ChainAsync(3);
        var results = (await _one.PushAsync(three.Select(u => Del("HealthSystems", u, Held(u).Seq)).ToArray())).Results;
        Assert.All(results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.All(three, u => Assert.True(Held(u).Deleted));
    }
}
