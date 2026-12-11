using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using Olympus.SyncService.Sync;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Floor maps (D???) on the service: client accounts pull their sites' floor maps and unit markers but never the physicists'
/// room notes; clients and trainees never write any of them; a stale change never brings back a deleted parent; a marker sits on
/// a floor map of its unit's own site.
/// </summary>
public sealed class FloorMapSyncTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _admin = null!;
    private readonly string _siteA = NewUid(), _siteB = NewUid(), _unitA = NewUid(), _unitB = NewUid(), _mapA = NewUid(), _mapB = NewUid();
    private readonly string _markerA = NewUid(), _noteA = NewUid();
    private readonly Dictionary<string, long> _seq = new();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator));
        var response = await _admin.PushAsync(Site(_siteA, "A"), Site(_siteB, "B"), Unit(_unitA, _siteA, "SN-A"), Unit(_unitB, _siteB, "SN-B"),
            Map(_mapA, _siteA), Map(_mapB, _siteB), Marker(_markerA, _unitA, _mapA), Note(_noteA, _mapA));
        Assert.All(response.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        foreach (var r in response.Results) _seq[r.Uid] = r.Seq!.Value;
    }

    private async Task<SyncDriver> AccountAsync(string name, string level)
    {
        _s.AddAccount(name, level);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(User(NewUid(), name, level, [_siteA]))).Status);
        return new SyncDriver(_s, await _s.SignInAsync(name, device: name + " PC"));
    }

    private static PushChange Map(string uid, string site, long? baseSeq = null, DateTimeOffset? at = null, string floor = "Ground") =>
        Up("SiteFloorMaps", uid, Row(("SiteID", Link(site)), ("Building", "Main"), ("Floor", floor), ("SortOrder", 0), ("FilePath", null),
            ("PixelWidth", 800), ("PixelHeight", 600)), baseSeq, at);

    private static PushChange Marker(string uid, string unit, string map, long? baseSeq = null, DateTimeOffset? at = null, double x = 0.5) =>
        Up("UnitMapMarkers", uid, Row(("UnitID", Link(unit)), ("FloorMapID", Link(map)), ("X", x), ("Y", 0.5), ("Outline", null)), baseSeq, at);

    private static PushChange Note(string uid, string map, long? baseSeq = null, DateTimeOffset? at = null, string text = "Key at reception") =>
        Up("FloorMapNotes", uid, Row(("FloorMapID", Link(map)), ("UnitID", null), ("X", 0.2), ("Y", 0.3), ("Text", text), ("PhotoPath", null),
            ("AddedBy", "Phys"), ("AddedDate", "2026-12-01 10:00:00")), baseSeq, at);

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    [Fact]
    public async Task A_client_pulls_its_sites_floor_maps_and_markers_but_never_the_room_notes()
    {
        await SetUpAsync();
        var client = await AccountAsync("cli", AccessLevel.Client);
        var pulled = await client.PullAllAsync();
        Assert.Contains(pulled, c => c.Uid == _mapA);
        Assert.Contains(pulled, c => c.Uid == _markerA);
        Assert.DoesNotContain(pulled, c => c.Uid == _mapB);   // another site
        Assert.DoesNotContain(pulled, c => c.Table == "FloorMapNotes");
        Assert.DoesNotContain("FloorMapNotes", ClientScopes.SiteTables);
    }

    [Theory]
    [InlineData(AccessLevel.Client)]
    [InlineData(AccessLevel.Trainee)]
    public async Task Clients_and_trainees_never_write_floor_maps_markers_or_notes(string level)
    {
        await SetUpAsync();
        var account = await AccountAsync("someone", level);
        Forbidden(await account.PushOneAsync(Map(NewUid(), _siteA)));
        Forbidden(await account.PushOneAsync(Map(_mapA, _siteA, _seq[_mapA], Clock.At(1), floor: "First")));
        Forbidden(await account.PushOneAsync(Marker(_markerA, _unitA, _mapA, _seq[_markerA], Clock.At(1), x: 0.9)));
        Forbidden(await account.PushOneAsync(Note(NewUid(), _mapA)));
        Assert.Equal(ChangeStatus.Rejected, (await account.PushOneAsync(Del("FloorMapNotes", _noteA, _seq[_noteA]))).Status);
        Assert.False(Store.Find(_noteA)!.Deleted);
    }

    [Fact]
    public async Task A_stale_marker_move_or_note_skips_and_never_brings_back_a_deleted_unit_or_floor_map()
    {
        await SetUpAsync();
        string unit = NewUid(), map = NewUid();
        var added = await _admin.PushAsync(Unit(unit, _siteA, "SN-A2"), Map(map, _siteA, floor: "First"));
        Assert.All(added.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("Units", unit, added.Results[0].Seq, at: Clock.At(1)))).Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Del("SiteFloorMaps", map, added.Results[1].Seq, at: Clock.At(1)))).Status);

        var move = await _admin.PushOneAsync(Marker(NewUid(), unit, _mapA, at: Clock.At(2)));
        Assert.Equal((ChangeStatus.Skipped, ChangeReason.ParentDeleted), (move.Status, move.Reason));
        var note = await _admin.PushOneAsync(Note(NewUid(), map, at: Clock.At(2)));
        Assert.Equal((ChangeStatus.Skipped, ChangeReason.ParentDeleted), (note.Status, note.Reason));
        Assert.True(Store.Find(unit)!.Deleted);
        Assert.True(Store.Find(map)!.Deleted);
        Assert.Contains("FloorMapNotes", PushService.SkipOnDeletedParent);
    }

    [Fact]
    public async Task A_marker_on_a_floor_map_of_another_site_is_refused()
    {
        await SetUpAsync();
        var wrong = await _admin.PushOneAsync(Marker(NewUid(), _unitA, _mapB));
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Invalid), (wrong.Status, wrong.Reason));

        // The unit moved to site B: its old marker on site A's map can't be moved there again, a marker on B's map can.
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Unit(_unitA, _siteB, "SN-A", _seq[_unitA], Clock.At(1)))).Status);
        var stale = await _admin.PushOneAsync(Marker(_markerA, _unitA, _mapA, _seq[_markerA], Clock.At(2), x: 0.7));
        Assert.Equal(ChangeStatus.Rejected, stale.Status);
        Assert.Equal(ChangeStatus.Accepted, (await _admin.PushOneAsync(Marker(_markerA, _unitA, _mapB, _seq[_markerA], Clock.At(3)))).Status);
        Assert.Equal(_mapB, SyncPayload.LinkUid(SyncPayload.Row(JsonNode.Parse(Store.Find(_markerA)!.Payload)!.AsObject()), "FloorMapID"));
    }
}
