using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using static Olympus.Sync.Tests.Harness.Fixtures;
using static Olympus.Sync.Tests.Harness.SyncHarness;

namespace Olympus.Sync.Tests;

/// <summary>A computer whose app is older than the columns and result values of catalogue 67, before and after its update (§6.6).</summary>
public sealed class OlderAppTests
{
    private const int Older = 66;

    private static async Task<(Installation A, Installation B, string Uid)> TwoComputersAsync(SyncHarness h, bool signed = false)
    {
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var id = h.AddSession(a, h.AddSiteAndUnit(a), "from A", TestSession.Complete, "kvp", "hvl");
        var uid = Uid(a, "TestSessions", id);
        h.EditSession(a, uid, s => s.Results[0].Uncertainty = new Olympus_2.Models.Testing.ResultUncertainty(1.2, 2, []));
        if (signed) h.SignSession(a, uid, "Dr A");
        await h.SyncAllAsync();
        MakeOlder(b);
        return (a, b, uid);
    }

    private static void MakeOlder(Installation at)
    {
        at.Context = at.Context with { CatalogueVersion = Older };
        using var c = at.Open();
        Db.Execute(c, "UPDATE SyncState SET Value = $v WHERE Key = 'CatalogueVersion'", ("$v", Older.ToString()));
    }

    private static void Update(Installation at) => at.Context = at.Context with { CatalogueVersion = SyncSchema.Version };

    private static bool HasUncertainty(Installation at, string uid) =>
        Count(at, "SELECT COUNT(*) FROM TestResults r JOIN TestSessions s ON s.ID = r.SessionID WHERE s.Uid = $u AND r.InputData LIKE '%:uncertainty%'", ("$u", uid)) == 1;

    [Fact]
    public async Task A_test_the_older_app_stripped_is_held_and_becomes_a_normal_conflict_after_the_update()
    {
        using var h = new SyncHarness();
        var (a, b, uid) = await TwoComputersAsync(h);
        await Later();
        h.EditSession(b, uid, s => { s.Notes = "typed on the older app"; s.Results[0].Uncertainty = null; });
        await h.SyncAsync(b);
        Assert.Equal("upgrade required", Scalar(b, "SELECT BlockReason FROM SyncOutbox WHERE RowUid = $u AND State = 'Blocked'", ("$u", uid)));
        await h.SyncAsync(a);
        Assert.True(HasUncertainty(a, uid));

        Update(b);
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", uid)));
        Assert.Equal("typed on the older app", Scalar(a, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));   // the later change wins
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Conflicts WHERE Uid = $u AND LoserPayload LIKE '%:uncertainty%'", ("$u", uid)));   // and the other is kept
    }

    [Fact]
    public async Task A_signed_test_keeps_its_uncertainty_and_the_older_apps_amendment_goes_to_the_conflicts()
    {
        using var h = new SyncHarness();
        var (a, b, uid) = await TwoComputersAsync(h, signed: true);
        await Later();
        h.EditSession(b, uid, s => { s.Notes = "amended on the older app"; s.AmendmentReason = "typo"; s.Results[0].Uncertainty = null; });
        await h.SyncAsync(b);
        Update(b);
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        Assert.True(HasUncertainty(a, uid));
        Assert.True(HasUncertainty(b, uid));
        Assert.Equal("from A", Scalar(b, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Reason = 'amendment conflict'", ("$u", uid)));
    }

    [Fact]
    public async Task An_edit_of_the_older_app_that_was_never_sent_is_a_conflict_too_when_the_updated_app_sends_it()
    {
        using var h = new SyncHarness();
        var (_, b, uid) = await TwoComputersAsync(h);
        await Later();
        h.EditSession(b, uid, s => { s.Notes = "offline"; s.Results[0].Uncertainty = null; });
        Update(b);
        await h.SyncAsync(b);
        Assert.Equal(1, h.ServiceCount("SELECT COUNT(*) FROM Conflicts WHERE Uid = $u AND LoserPayload LIKE '%:uncertainty%'", ("$u", uid)));
    }

    /// <summary>A change that waits past the first run after the update (a missing unit or file, or another account's) still says how old its data is.</summary>
    [Fact]
    public async Task A_change_that_waits_past_the_first_run_strips_nothing_either()
    {
        using var h = new SyncHarness();
        var (a, b, uid) = await TwoComputersAsync(h, signed: true);
        using (var c = a.Open()) Db.Execute(c, "UPDATE Units SET DetectorSerial = 'D-1' WHERE SerialNumber = 'SN-1'");
        await h.SyncAsync(a);
        await Later();
        h.EditSession(b, uid, s => { s.Notes = "amended on the older app"; s.AmendmentReason = "typo"; s.Results[0].Uncertainty = null; });
        using (var c = b.Open())
        {
            Db.Execute(c, "UPDATE Units SET Room = '7' WHERE SerialNumber = 'SN-1'");
            Db.Execute(c, "UPDATE SyncOutbox SET Account = 'somebody else'");
        }

        Update(b);
        await h.SyncAsync(b);
        Assert.Equal(2, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN ('TestSessions', 'Units')"));
        using (var c = b.Open()) Db.Execute(c, "UPDATE SyncOutbox SET Account = NULL");
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        Assert.True(HasUncertainty(a, uid));
        Assert.Equal("from A", Scalar(a, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        Assert.Equal("7|D-1", Scalar(a, "SELECT Room || '|' || COALESCE(DetectorSerial, '') FROM Units WHERE SerialNumber = 'SN-1'"));
    }

    [Fact]
    public async Task A_photo_filed_offline_on_a_test_signed_elsewhere_is_not_sent_and_the_conflict_says_so()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var uid = Uid(a, "TestSessions", h.AddSession(a, h.AddSiteAndUnit(a), "from A", TestSession.Complete, "kvp"));
        await h.SyncAllAsync();
        h.SignSession(a, uid, "Dr A");
        h.As(b, () => RecordAttachments.Add("TestSessions", (int)Count(b, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid)), "kvp ~ a.jpg", [1, 2, 3], DateTime.Now));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'RecordAttachments'"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM RecordAttachments"));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM RecordAttachments"));   // the photo itself is not lost
        var row = Assert.Single(SyncConflictList.For(b.Context.ConnectionString, null, true).Select(e => new SyncConflictRow(e, TimeZoneInfo.Utc, false)));
        Assert.StartsWith("Photo or file", row.Title);
        Assert.StartsWith("Not filed: another computer signed the test first.", row.Explanation);
    }

    [Fact]
    public async Task An_updated_app_sends_no_empty_value_for_a_column_it_has_not_pulled_yet()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        using (var c = a.Open()) Db.Execute(c, "UPDATE Units SET DetectorSerial = 'D-1', TubeSerial = 'T-1' WHERE SerialNumber = 'SN-1'");
        await h.SyncAllAsync();

        // B pulled the unit with the older app, which passed the new columns by; then it edits the unit and is updated.
        MakeOlder(b);
        using (var c = b.Open())
        {
            SyncStore.Untracked(c, t => { Db.Execute(t, "UPDATE Units SET DetectorSerial = NULL, TubeSerial = NULL"); return 0; });
            Db.Execute(c, "UPDATE Units SET Room = '7', TubeSerial = 'T-2' WHERE SerialNumber = 'SN-1'");
        }

        Update(b);
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        foreach (var at in new[] { a, b })
            Assert.Equal("7|D-1|T-2", Scalar(at, "SELECT Room || '|' || COALESCE(DetectorSerial, '') || '|' || COALESCE(TubeSerial, '') FROM Units WHERE SerialNumber = 'SN-1'"));

        // Once everything is pulled, an emptied value is sent like any other.
        using (var c = b.Open()) Db.Execute(c, "UPDATE Units SET DetectorSerial = NULL WHERE SerialNumber = 'SN-1'");
        await h.SyncAllAsync();
        Assert.Null(Scalar(a, "SELECT DetectorSerial FROM Units WHERE SerialNumber = 'SN-1'"));
    }
}
