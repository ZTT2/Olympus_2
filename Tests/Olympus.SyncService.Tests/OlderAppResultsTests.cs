using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Q11, Q40: an app from before catalogue 67 does not know the uncertainty and the missing feature stored with a result, and drops them when
/// it saves the test. The service refuses only that change; every other change of a test session by an older app goes on. Also the photo
/// filed on a test that another computer signed meanwhile (Q19).
/// </summary>
public sealed class OlderAppResultsTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    private SyncDriver _new = null!, _old = null!;
    private readonly string _unit = NewUid(), _test = NewUid();

    private IRowStore Store => _s.Get<IRowStore>();

    private const string WithBoth = """{"x":"80",":uncertainty":"1.2;2"}""", Lacking = """{":missingFeature":"no dual focal spot"}""";

    private async Task SetUpAsync()
    {
        _s.AddAccount("admin", AccessLevel.Administrator);
        _new = new SyncDriver(_s, await _s.SignInAsync("admin", device: "New PC"));
        var site = NewUid();
        Assert.All((await _new.PushAsync(User(NewUid(), "admin", AccessLevel.Administrator), Site(site, "A"), Unit(_unit, site, "SN-1"))).Results,
            r => Assert.Equal(ChangeStatus.Accepted, r.Status));
        _old = new SyncDriver(_s, await _s.SignInAsync("admin", device: "Old Mac")) { CatalogueVersion = 66 };
    }

    private PushChange Test(string uid, string kvp, string focus, long? baseSeq = null, int at = 0, string notes = "", string? signed = null, long version = 1)
    {
        JsonObject Result(string id, string inputs, int order) => Row(("TestID", id), ("TestName", id), ("Status", "Pass"), ("InputData", inputs), ("SortOrder", order));
        var change = TestSession(uid, _unit, "Complete", signed, version, baseSeq, Clock.At(at), notes);
        return change with { Children = new JsonObject { ["TestResults"] = new JsonArray(Result("kvp", kvp, 0), Result("focus", focus, 1)), ["TestSessionInstruments"] = new JsonArray() } };
    }

    private static (string, string?) Pair(ChangeResult r) => (r.Status, r.Reason);

    [Theory]
    [InlineData("""{"x":"81"}""", Lacking)]
    [InlineData(WithBoth, "{}")]
    public async Task An_older_app_may_not_drop_what_it_does_not_know(string kvp, string focus)
    {
        await SetUpAsync();
        var seq = (await _new.PushOneAsync(Test(_test, WithBoth, Lacking))).Seq!.Value;
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.UpgradeRequired), Pair(await _old.PushOneAsync(Test(_test, kvp, focus, seq, 1))));
        Assert.Contains("1.2;2", Store.Find(_test)!.Payload);
        Assert.Contains("no dual focal spot", Store.Find(_test)!.Payload);

        // Signed, and amended by the older app: the same.
        var signed = (await _new.PushOneAsync(Test(_test, WithBoth, Lacking, seq, 2, signed: "2026-12-15"))).Seq!.Value;
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.UpgradeRequired),
            Pair(await _old.PushOneAsync(Test(_test, kvp, focus, signed, 3, signed: "2026-12-15", version: 2))));
    }

    [Fact]
    public async Task Every_other_change_of_an_older_app_goes_on()
    {
        await SetUpAsync();
        var seq = (await _new.PushOneAsync(Test(_test, WithBoth, Lacking))).Seq!.Value;
        // Notes or a signature: the results go back as they came.
        var noted = await _old.PushOneAsync(Test(_test, WithBoth, Lacking, seq, 1, "from the older app"));
        Assert.Equal(ChangeStatus.Accepted, noted.Status);
        Assert.Equal(ChangeStatus.Accepted, (await _old.PushOneAsync(Test(_test, WithBoth, Lacking, noted.Seq, 2, signed: "2026-12-15"))).Status);

        // A test without either, and a new one.
        var plain = NewUid();
        var first = await _old.PushOneAsync(Test(plain, """{"x":"80"}""", "{}"));
        Assert.Equal(ChangeStatus.Accepted, (await _old.PushOneAsync(Test(plain, """{"x":"82"}""", "{}", first.Seq, 3))).Status);
    }

    [Fact]
    public async Task An_app_from_before_verdicts_may_not_drop_them_but_keeps_the_older_values_it_knows()
    {
        await SetUpAsync();
        var middle = new SyncDriver(_s, await _s.SignInAsync("admin", device: "Middle PC")) { CatalogueVersion = 79 };
        const string withVerdicts = """{"x":"80",":uncertainty":"1.2;2",":verdicts":"[]x"}""";
        var seq = (await _new.PushOneAsync(Test(_test, withVerdicts, Lacking))).Seq!.Value;
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.UpgradeRequired), Pair(await middle.PushOneAsync(Test(_test, WithBoth, Lacking, seq, 1))));
        Assert.Equal(ChangeStatus.Accepted, (await middle.PushOneAsync(Test(_test, withVerdicts, Lacking, seq, 1, "noted"))).Status);
    }

    [Fact]
    public async Task An_app_that_knows_them_may_take_them_away()
    {
        await SetUpAsync();
        var seq = (await _new.PushOneAsync(Test(_test, WithBoth, Lacking))).Seq!.Value;
        Assert.Equal(ChangeStatus.Accepted, (await _new.PushOneAsync(Test(_test, """{"x":"81"}""", "{}", seq, 1))).Status);
        Assert.DoesNotContain("1.2;2", Store.Find(_test)!.Payload);
    }

    private static PushChange Photo(string uid, string test) => Up("RecordAttachments", uid, Row(("EntityTable", "TestSessions"), ("EntityUid", test),
        ("FileName", "kvp ~ a.jpg"), ("Data", new JsonObject { ["blob"] = "AAAA" }), ("AddedDate", "2026-12-15 09:00:00"), ("AddedBy", "Admin")));

    [Fact]
    public async Task A_photo_filed_offline_does_not_reach_a_test_that_another_computer_signed()
    {
        await SetUpAsync();
        _s.AddAccount("phys", AccessLevel.Physicist);
        var other = new SyncDriver(_s, await _s.SignInAsync("phys", device: "Laptop"));
        var before = NewUid();
        var seq = (await _new.PushOneAsync(Test(_test, WithBoth, Lacking))).Seq!.Value;
        Assert.Equal(ChangeStatus.Accepted, (await other.PushOneAsync(Photo(before, _test))).Status);   // not signed yet

        Assert.Equal(ChangeStatus.Accepted, (await _new.PushOneAsync(Test(_test, WithBoth, Lacking, seq, 1, signed: "2026-12-15"))).Status);
        var late = NewUid();
        Assert.Equal((ChangeStatus.Rejected, ChangeReason.SignedConflict), Pair(await other.PushOneAsync(Photo(late, _test))));
        Assert.Null(Store.Find(late));
        Assert.NotNull(Store.Find(before));

        // The computer that signed sends the photos it had before the signature, after the test itself.
        Assert.Equal(ChangeStatus.Accepted, (await _new.PushOneAsync(Photo(NewUid(), _test))).Status);
        // So does another computer of the account that signed.
        var laptop = new SyncDriver(_s, await _s.SignInAsync("admin", device: "Other PC"));
        Assert.Equal(ChangeStatus.Accepted, (await laptop.PushOneAsync(Photo(NewUid(), _test))).Status);
    }
}
