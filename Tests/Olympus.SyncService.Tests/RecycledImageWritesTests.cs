using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// B4.13, the recycled image guard on the sync service: a file's fingerprints (PixelSha256, SopUidHash) never change once stored, and on
/// a series of a signed test the acknowledging RecycleNote is never cleared, administrators included. Client accounts never receive the
/// fingerprints.
/// </summary>
public sealed class RecycledImageWritesTests : IDisposable
{
    private readonly ServiceFixture _s = new();
    private SyncDriver _admin = null!;
    private SyncDriver _phys = null!;
    private readonly string _site = NewUid(), _unit = NewUid();
    private int _minute;

    public void Dispose() => _s.Dispose();

    private IRowStore Store => _s.Get<IRowStore>();

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _admin = new SyncDriver(_s, await _s.SignInAsync("admin"));
        Accepted(await _admin.PushOneAsync(User(NewUid(), "admin", AccessLevel.Administrator)));
        Assert.All((await _admin.PushAsync(Site(_site, "A"), Unit(_unit, _site, "SN-A"))).Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _s.AddAccount("phys", AccessLevel.Physicist);
        Accepted(await _admin.PushOneAsync(User(NewUid(), "phys", AccessLevel.Physicist)));
        _phys = new SyncDriver(_s, await _s.SignInAsync("phys", device: "phys PC"));
    }

    private static JsonObject File(string uid, string? pixel = "p1", string? sop = "s1") =>
        Row(("Uid", uid), ("FileIndex", 0), ("Sha256", "f1"), ("SizeBytes", 10), ("FrameCount", 1), ("PixelSha256", pixel), ("SopUidHash", sop));

    private PushChange Series(string uid, string? session, string? note, JsonObject file, bool first = false) =>
        Up("ImageSeries", uid, Row(("UnitID", Link(_unit)), ("Kind", "Test"), ("TestSessionID", session is null ? null : Link(session)), ("RecycleNote", note)),
            first ? null : Store.Find(uid)!.Seq, Clock.At(++_minute),
            new JsonObject { ["ImageSeriesFiles"] = new JsonArray(file), ["ImageSeriesTests"] = new JsonArray() });

    private async Task<string> SessionAsync(string status, string? signed = null)
    {
        var uid = NewUid();
        Accepted(await _admin.PushOneAsync(TestSession(uid, _unit, status, signed, at: Clock.At(++_minute))));
        return uid;
    }

    private static void Forbidden(ChangeResult result) =>
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.Forbidden), (result.Status, result.Reason));

    private static void Accepted(ChangeResult result) => Assert.Equal(ChangeStatus.Accepted, result.Status);

    [Fact]
    public async Task A_stored_fingerprint_never_changes_but_a_missing_one_is_filled()
    {
        await SetUpAsync();
        var (series, file) = (NewUid(), NewUid());
        var draft = await SessionAsync("Draft");
        Accepted(await _phys.PushOneAsync(Series(series, draft, null, File(file, pixel: null, sop: null), first: true)));

        Accepted(await _phys.PushOneAsync(Series(series, draft, null, File(file))));   // first stored
        Forbidden(await _phys.PushOneAsync(Series(series, draft, null, File(file, pixel: "other"))));
        Forbidden(await _admin.PushOneAsync(Series(series, draft, null, File(file, sop: null))));
        Accepted(await _phys.PushOneAsync(Series(series, draft, "Same phantom, new scan", File(file))));
    }

    [Fact]
    public async Task On_a_signed_test_the_note_is_set_or_changed_to_text_but_never_cleared()
    {
        await SetUpAsync();
        var (series, file) = (NewUid(), NewUid());
        var signed = await SessionAsync("Complete", "2026-12-01");
        Accepted(await _phys.PushOneAsync(Series(series, signed, null, File(file), first: true)));

        Forbidden(await _phys.PushOneAsync(Series(series, signed, "   ", File(file))));
        Accepted(await _phys.PushOneAsync(Series(series, signed, "Same phantom, new scan", File(file))));
        Accepted(await _phys.PushOneAsync(Series(series, signed, "Same phantom, rescanned on purpose", File(file))));
        Forbidden(await _phys.PushOneAsync(Series(series, signed, null, File(file))));
        Forbidden(await _admin.PushOneAsync(Series(series, signed, "", File(file))));
        Forbidden(await _phys.PushOneAsync(Series(series, signed, "Kept", File(NewUid(), pixel: "p2"))));   // the fingerprinted file is not swapped
    }

    [Fact]
    public async Task On_a_draft_the_note_may_still_be_cleared()
    {
        await SetUpAsync();
        var (series, file) = (NewUid(), NewUid());
        var draft = await SessionAsync("Draft");
        Accepted(await _phys.PushOneAsync(Series(series, draft, "A note", File(file), first: true)));

        Accepted(await _phys.PushOneAsync(Series(series, draft, null, File(file))));
    }

    [Fact]
    public async Task A_client_account_never_receives_the_fingerprints()
    {
        await SetUpAsync();
        var (series, file) = (NewUid(), NewUid());
        Accepted(await _phys.PushOneAsync(Series(series, null, null, File(file), first: true)));
        _s.AddAccount("cli", AccessLevel.Client);
        Accepted(await _admin.PushOneAsync(User(NewUid(), "cli", AccessLevel.Client, _site)));
        var client = new SyncDriver(_s, await _s.SignInAsync("cli", device: "cli PC"));

        var pulled = (await client.PullAllAsync()).Single(c => c.Uid == series && c.Op == SyncOp.Upsert);
        var row = Assert.IsType<JsonObject>(Assert.IsType<JsonArray>(pulled.Children!["ImageSeriesFiles"]).Single());
        Assert.Equal("f1", row["Sha256"]!.GetValue<string>());
        Assert.False(row.ContainsKey("PixelSha256"));
        Assert.False(row.ContainsKey("SopUidHash"));
        Assert.False(pulled.Row!.ContainsKey("RecycleNote"));

        var staff = (await _phys.PullAllAsync()).Single(c => c.Uid == series && c.Op == SyncOp.Upsert);
        Assert.Equal("p1", staff.Children!["ImageSeriesFiles"]![0]!["PixelSha256"]!.GetValue<string>());
    }
}
