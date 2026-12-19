using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// The record retention schedule and legal holds on the service (B3.28): only administrators write <c>RetentionRules</c> and
/// <c>LegalHolds</c>; client accounts and trainees never pull them; and a record under an active hold is deleted by nobody,
/// administrators included, until the hold is released.
/// </summary>
public sealed class LegalHoldSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();
    private readonly string _site = NewUid(), _unit = NewUid(), _test = NewUid();
    private SyncDriver _admin = null!;

    public void Dispose() => _s.Dispose();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        var response = await _admin.PushAsync(Site(_site, "Providence"), Unit(_unit, _site, "SN-1"), TestSession(_test, _unit));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
    }

    private static PushChange Hold(string uid, string? site = null, string? unit = null, string? recordType = null, string? record = null,
        string? released = null, long? baseSeq = null, int minute = 0) =>
        Up("LegalHolds", uid, Row(("SiteID", site is null ? null : Link(site)), ("UnitID", unit is null ? null : Link(unit)), ("RecordType", recordType),
            ("RecordUid", record), ("Reason", "Litigation 2026-14"), ("PlacedBy", "admin"), ("PlacedDate", "2026-11-08"), ("ReleasedDate", released)),
            baseSeq, Clock.At(minute));

    private static PushChange Rule(string uid) =>
        Up("RetentionRules", uid, Row(("RecordType", "DoseReport"), ("KeepYears", 7L), ("Action", "Delete")));

    private long SeqOf(string uid) => _s.Get<IRowStore>().Find(uid)!.Seq;

    [Theory]
    [InlineData("site")]
    [InlineData("unit")]
    [InlineData("record")]
    public async Task A_held_record_is_deleted_by_nobody_until_the_hold_is_released(string on)
    {
        await SetUpAsync();
        var hold = NewUid();
        var placed = on switch
        {
            "site" => Hold(hold, site: _site),
            "unit" => Hold(hold, unit: _unit),
            _ => Hold(hold, recordType: "UnsignedTest", record: _test)
        };
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(placed)).Status);

        var refused = await _admin.PushOneAsync(Del("TestSessions", _test, SeqOf(_test), _unit));
        Assert.Equal(ChangeReason.Forbidden, refused.Reason);
        Assert.False(_s.Get<IRowStore>().Find(_test)!.Deleted);

        var release = placed with { Row = placed.Row!.DeepClone().AsObject(), BaseSeq = SeqOf(hold), ChangedAt = Clock.At(1) };
        release.Row!["ReleasedDate"] = "2026-11-09";
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(release)).Status);

        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("TestSessions", _test, SeqOf(_test), _unit))).Status);
    }

    [Fact]
    public async Task A_hold_on_a_test_covers_its_image_series()
    {
        await SetUpAsync();
        var series = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Up("ImageSeries", series,
            Row(("UnitID", Link(_unit)), ("Kind", "Test"), ("TestSessionID", Link(_test)))))).Status);
        await _admin.PushOneAsync(Hold(NewUid(), recordType: "UnsignedTest", record: _test));

        Assert.Equal(ChangeReason.Forbidden, (await _admin.PushOneAsync(Del("ImageSeries", series, SeqOf(series)))).Reason);
    }

    [Fact]
    public async Task A_hold_elsewhere_does_not_stop_a_delete()
    {
        await SetUpAsync();
        var other = NewUid();
        await _admin.PushOneAsync(Site(other, "Westerly"));
        await _admin.PushOneAsync(Hold(NewUid(), site: other));

        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("TestSessions", _test, SeqOf(_test), _unit))).Status);
    }

    [Theory]
    [InlineData(AccessLevel.Physicist)]
    [InlineData(AccessLevel.Trainee)]
    [InlineData(AccessLevel.Client)]
    public async Task Only_an_administrator_writes_retention_rules_and_holds(string level)
    {
        await SetUpAsync();
        _s.AddAccount("other", level);
        var user = NewUid();
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(user, "other", level, _site))).Status);
        var other = new SyncDriver(_s, await _s.SignInAsync("other", device: "Other PC"));

        foreach (var change in new[] { Rule(NewUid()), Hold(NewUid(), site: _site) })
            Assert.Equal(ChangeStatus.Rejected, (await other.PushOneAsync(change)).Status);

        var (rule, hold) = (NewUid(), NewUid());
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Rule(rule))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Hold(hold, site: _site))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await other.PushOneAsync(Del("RetentionRules", rule, SeqOf(rule)))).Status);
        Assert.Equal(ChangeStatus.Rejected, (await other.PushOneAsync(Del("LegalHolds", hold, SeqOf(hold)))).Status);
        Assert.False(_s.Get<IRowStore>().Find(hold)!.Deleted);
    }

    [Theory]
    [InlineData(AccessLevel.Trainee)]
    [InlineData(AccessLevel.Client)]
    public async Task Clients_and_trainees_do_not_pull_rules_or_holds(string level)
    {
        await SetUpAsync();
        await _admin.PushAsync(Rule(NewUid()), Hold(NewUid(), site: _site));
        _s.AddAccount("other", level);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), "other", level, _site))).Status);
        var other = new SyncDriver(_s, await _s.SignInAsync("other", device: "Other PC"));

        var pulled = await other.PullAllAsync();

        Assert.DoesNotContain(pulled, c => c.Table is "RetentionRules" or "LegalHolds");
    }
}
