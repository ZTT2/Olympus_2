using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The QC checklist library on the service (QC.06): QcChecklists (natural key Name and Modality) and their numbered versions in
/// QcChecklistVersions (natural key ChecklistID and VersionNumber, locked once published), pushed and pulled by staff only.
/// Also the older-app guard on shielding designs (FloorplanWall.Assembly, SHD.03).
/// </summary>
public sealed class QcChecklistSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _checklist = NewUid(), _version = NewUid();
    private long _versionSeq;

    private IRowStore Store => _s.Get<IRowStore>();

    private const string Items = """[{"name":"Water CT number","low":-4,"high":4}]""";

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator))).Status);
        var response = await _admin.PushAsync(Checklist(_checklist, "Daily CT", "CT"), Version(_version, _checklist, 1, "Published"));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _versionSeq = response.Results.Single(r => r.Uid == _version).Seq!.Value;
    }

    private async Task<SyncDriver> AccountAsync(string name, string level, params string[] sites)
    {
        _s.AddAccount(name, level);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), name, level, sites))).Status);
        return new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC"));
    }

    private static PushChange Checklist(string uid, string name, string modality) =>
        Up("QcChecklists", uid, Row(("Name", name), ("Modality", modality), ("CreatedDate", "2026-12-12"), ("CreatedBy", "Admin"), ("Active", 1)));

    private static PushChange Version(string uid, string checklist, int number, string state, string items = Items, long? baseSeq = null,
        DateTimeOffset? at = null, string? retired = null) =>
        Up("QcChecklistVersions", uid, Row(("ChecklistID", Link(checklist)), ("VersionNumber", number), ("State", state), ("Items", items),
            ("ContentHash", "h" + number), ("PublishedDate", state == "Draft" ? null : "2026-12-12"), ("PublishedBy", "Admin"),
            ("ModifiedDate", "2026-12-12"), ("RetiredDate", retired)), baseSeq, at);

    [Fact]
    public async Task A_checklist_and_its_version_reach_another_staff_computer_whole()
    {
        await SetUpAsync();
        var physicist = await AccountAsync("phys", AccessLevel.Physicist);
        var pulled = (await physicist.PullAllAsync()).Where(c => c.Op == SyncOp.Upsert).ToList();
        var checklist = Assert.Single(pulled, c => c.Uid == _checklist).Row!;
        Assert.Equal(("Daily CT", "CT"), (checklist["Name"]!.GetValue<string>(), checklist["Modality"]!.GetValue<string>()));
        var version = Assert.Single(pulled, c => c.Uid == _version).Row!;
        Assert.Equal(Items, version["Items"]!.GetValue<string>());
        Assert.Equal(_checklist, version["ChecklistID"]!["uid"]!.GetValue<string>());

        // A physicist adds a checklist of its own, which the administrator pulls.
        var own = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await physicist.PushOneAsync(Checklist(own, "Weekly MR", "MR"))).Status);
        Assert.Contains(await _admin.PullAllAsync(), c => c.Uid == own);
    }

    [Fact]
    public async Task A_second_checklist_of_the_same_name_and_modality_is_a_duplicate_and_another_modality_is_not()
    {
        await SetUpAsync();
        var twin = await _admin.PushOneAsync(Checklist(NewUid(), " daily ct ", "ct"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate, _checklist), (twin.Status, twin.Reason, twin.OtherUid));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Checklist(NewUid(), "Daily CT", "MR"))).Status);
    }

    [Fact]
    public async Task Two_offline_publishes_of_one_version_number_conflict_and_another_checklist_may_use_the_number()
    {
        await SetUpAsync();
        var second = await _admin.PushOneAsync(Version(NewUid(), _checklist, 1, "Published", """[{"name":"Noise"}]"""));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Duplicate), (second.Status, second.Reason));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Version(NewUid(), _checklist, 2, "Draft"))).Status);

        var other = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Checklist(other, "Daily MR", "MR"))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Version(NewUid(), other, 1, "Published"))).Status);
    }

    [Fact]
    public async Task A_published_version_keeps_its_checks_and_only_its_lifecycle_changes()
    {
        await SetUpAsync();
        var edit = await _admin.PushOneAsync(Version(_version, _checklist, 1, "Published", """[{"name":"Changed"}]""", _versionSeq, Clock.At(1)));
        Assert.NotEqual(ChangeStatus.Accepted, edit.Status);
        Assert.Contains("Water CT number", Store.Find(_version)!.Payload);

        var retired = await _admin.PushOneAsync(Version(_version, _checklist, 1, "Retired", baseSeq: _versionSeq, at: Clock.At(2),
            retired: "2026-12-13"));
        Assert.Equal(ChangeStatus.Accepted, retired.Status);
        Assert.Contains("Retired", Store.Find(_version)!.Payload);
    }

    [Fact]
    public async Task A_client_pulls_no_checklist_and_may_not_push_one()
    {
        await SetUpAsync();
        var site = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Site(site, "A"))).Status);
        var client = await AccountAsync("cli", AccessLevel.Client, site);
        Assert.DoesNotContain(await client.PullAllAsync(), c => c.Table is "QcChecklists" or "QcChecklistVersions");
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden),
            Pair(await client.PushOneAsync(Checklist(NewUid(), "Site list", "CT"))));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden),
            Pair(await client.PushOneAsync(Version(NewUid(), _checklist, 3, "Draft"))));
    }

    [Fact]
    public async Task An_app_older_than_the_wall_assembly_may_not_push_a_shielding_design()
    {
        await SetUpAsync();
        var site = NewUid();
        var unit = NewUid();
        Assert.All((await _admin.PushAsync(Site(site, "A"), Unit(unit, site, "SN-1"))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.Equal(60, SyncSchema.MinimumPushVersion("ShieldingDesigns"));

        _admin.CatalogueVersion = 59;
        var old = await _admin.PushOneAsync(Design(NewUid(), unit, "Draft"));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.UpgradeRequired), Pair(old));

        _admin.CatalogueVersion = SyncSchema.Version;
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Design(NewUid(), unit, "Draft"))).Status);
    }

    private static (string, string?) Pair(ChangeResult r) => (r.Status, r.Reason);
}
