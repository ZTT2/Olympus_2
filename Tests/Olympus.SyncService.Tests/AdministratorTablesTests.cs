using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// D297: the practice settings only an administrator may change on the desktop (<see cref="AdministratorTables"/>) are
/// administrators' only through the service too, and so is taking a locked record back to an unlocked state.
/// </summary>
public sealed class AdministratorTablesTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private async Task<(SyncDriver Admin, SyncDriver Physicist)> AccountsAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _s.AddAccount("phys", AccessLevel.Physicist);
        var admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        var physicist = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
        return (admin, physicist);
    }

    private static PushChange Brand(string uid, string name, long? baseSeq = null, int minute = 0) =>
        Up("PracticeBrand", uid, Row(("Name", name), ("ContactLines", "1 Main St")), baseSeq, Clock.At(minute));

    private static PushChange Levels(string uid, string levels, long? baseSeq = null, int minute = 0) =>
        Up("DoseNotificationLevels", uid, Row(("Levels", levels)), baseSeq, Clock.At(minute));

    private static PushChange Board(string uid, string name, long? baseSeq = null, int minute = 0) =>
        Up("TaskBoards", uid, Row(("Name", name), ("SortOrder", 1), ("IsClosed", 0), ("IsDefault", 0)), baseSeq, Clock.At(minute));

    private static PushChange Setting(string key, string value, long? baseSeq = null, int minute = 0) =>
        Up("AppSettings", SyncUid.Deterministic("AppSettings", key), Row(("Value", value)), baseSeq, Clock.At(minute));

    [Fact]
    public void Every_administrator_table_is_a_record_table_of_the_catalogue()
    {
        foreach (var name in AdministratorTables.Tables)
            Assert.True(SyncSchema.Find(name) is { IsRecord: true }, name);
        Assert.NotNull(SyncSchema.Find("AppSettings"));
    }

    [Fact]
    public async Task A_physicist_can_not_add_or_change_an_administrator_setting_and_an_administrator_can()
    {
        var (admin, physicist) = await AccountsAsync();
        var (brand, levels, board) = (NewUid(), NewUid(), NewUid());

        foreach (var change in new[] { Brand(brand, "Planted"), Levels(levels, "1; 2"), Board(board, "Planted") })
        {
            var refused = await physicist.PushOneAsync(change);
            Assert.Equal(ChangeStatus.Rejected, refused.Status);
            Assert.Equal(ChangeReason.Forbidden, refused.Reason);
        }
        Assert.Null(_s.Get<IRowStore>().Find(brand));

        var brandSeq = (await admin.PushOneAsync(Brand(brand, "Practice"))).Seq;
        var levelsSeq = (await admin.PushOneAsync(Levels(levels, "60; 75"))).Seq;
        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Board(board, "Visits"))).Status);

        var changed = await physicist.PushAsync(Brand(brand, "Hijacked", brandSeq, 5), Levels(levels, "999; 999", levelsSeq, 5));
        Assert.All(changed.Results, r => Assert.Equal(ChangeReason.Forbidden, r.Reason));
        Assert.DoesNotContain("Hijacked", _s.Get<IRowStore>().Find(brand)!.Payload);
        Assert.DoesNotContain("999", _s.Get<IRowStore>().Find(levels)!.Payload);

        Assert.Equal(ChangeStatus.Accepted, (await admin.PushOneAsync(Brand(brand, "Renamed", brandSeq, 6))).Status);
    }

    [Fact]
    public async Task A_refused_change_to_a_stored_setting_brings_the_service_version_back_to_staff()
    {
        var (admin, physicist) = await AccountsAsync();
        var (brand, planted) = (NewUid(), NewUid());
        var seq = (await admin.PushOneAsync(Brand(brand, "Practice"))).Seq;

        var refused = await physicist.PushOneAsync(Brand(brand, "Local edit", seq, 5));
        var nothingStored = await physicist.PushOneAsync(Brand(planted, "Planted"));

        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden, seq), (refused.Status, refused.Reason, refused.Seq));
        Assert.Contains("Practice", refused.Payload!.ToJsonString());   // the client replaces its stale copy with this
        Assert.Null(nothingStored.Payload);
    }

    [Fact]
    public async Task A_physicist_sending_back_the_stored_copy_of_a_setting_is_not_refused()
    {
        var (admin, physicist) = await AccountsAsync();
        var brand = NewUid();
        var seq = (await admin.PushOneAsync(Brand(brand, "Practice"))).Seq;

        var same = await physicist.PushOneAsync(Brand(brand, "Practice", seq));

        Assert.NotEqual(ChangeReason.Forbidden, same.Reason);
        Assert.NotEqual(ChangeStatus.Rejected, same.Status);
    }

    [Fact]
    public async Task A_physicist_can_not_delete_an_administrator_setting()
    {
        var (admin, physicist) = await AccountsAsync();
        var board = NewUid();
        var seq = (await admin.PushOneAsync(Board(board, "Visits"))).Seq;

        var refused = await physicist.PushOneAsync(Del("TaskBoards", board, seq));

        Assert.Equal(ChangeStatus.Rejected, refused.Status);
        Assert.False(_s.Get<IRowStore>().Find(board)!.Deleted);
    }

    [Fact]
    public async Task Only_the_practice_default_release_setting_is_administrator_only()
    {
        var (admin, physicist) = await AccountsAsync();

        var release = await physicist.PushOneAsync(Setting("DefaultReleaseID", "x"));
        var marker = await physicist.PushOneAsync(Setting("SuiteSeedCompleted", "1"));

        Assert.Equal(ChangeReason.Forbidden, release.Reason);
        Assert.NotEqual(ChangeReason.Forbidden, marker.Reason);
    }

    [Fact]
    public async Task Only_an_administrator_takes_an_approved_design_back_to_draft()
    {
        var (admin, physicist) = await AccountsAsync();
        var (site, unit, design) = (NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(unit, site, "SN-1"));
        var draft = await physicist.PushOneAsync(Design(design, unit, "Draft"));
        var approved = await physicist.PushOneAsync(Design(design, unit, "Approved", baseSeq: draft.Seq, at: Clock.At(1)));
        Assert.Equal(ChangeStatus.Accepted, approved.Status);

        var reopened = await physicist.PushOneAsync(Design(design, unit, "Draft", baseSeq: approved.Seq, at: Clock.At(2), modified: "m2"));
        Assert.Equal(ChangeReason.Forbidden, reopened.Reason);

        var archived = await physicist.PushOneAsync(Design(design, unit, "Archived", baseSeq: approved.Seq, at: Clock.At(3), modified: "m3"));
        Assert.Equal(ChangeStatus.Accepted, archived.Status);   // archiving keeps it locked: any physicist

        var byAdmin = await admin.PushOneAsync(Design(design, unit, "Draft", baseSeq: archived.Seq, at: Clock.At(4), modified: "m4"));
        Assert.Equal(ChangeStatus.Accepted, byAdmin.Status);
    }

    [Fact]
    public async Task A_physicist_can_not_delete_an_approved_design_but_can_delete_a_draft()
    {
        var (admin, physicist) = await AccountsAsync();
        var (site, unit, approvedDesign, draftDesign) = (NewUid(), NewUid(), NewUid(), NewUid());
        await admin.PushAsync(Site(site, "A"), Unit(unit, site, "SN-1"));
        var first = await physicist.PushOneAsync(Design(approvedDesign, unit, "Draft"));
        var approved = await physicist.PushOneAsync(Design(approvedDesign, unit, "Approved", baseSeq: first.Seq, at: Clock.At(1)));
        var draft = await physicist.PushOneAsync(Design(draftDesign, unit, "Draft"));

        var refused = await physicist.PushOneAsync(Del("ShieldingDesigns", approvedDesign, approved.Seq));
        Assert.Equal(ChangeReason.Forbidden, refused.Reason);
        Assert.False(_s.Get<IRowStore>().Find(approvedDesign)!.Deleted);

        Assert.Equal(ChangeStatus.Accepted, (await physicist.PushOneAsync(Del("ShieldingDesigns", draftDesign, draft.Seq))).Status);
    }
}
