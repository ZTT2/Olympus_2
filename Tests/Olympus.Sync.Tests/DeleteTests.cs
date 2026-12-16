using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Deletes by group (design OLY-19 §8.4): a record and every record under it go as one group, judged whole by the service;
/// an edit beats a delete on both sides; a refused delete comes back to the deleter at once.
/// </summary>
public sealed class DeleteTests
{
    private static readonly string[] Tree = ["Sites", "Units", "TestSessions"];

    private static void DeleteUnit(SyncHarness h, Installation at, string serial) => h.As(at, () => EquipmentManager.DeleteUnit(h.UnitId(at, serial)));

    private static long Units(Installation at, string serial) => Count(at, "SELECT COUNT(*) FROM Units WHERE SerialNumber = $s", ("$s", serial));

    [Fact]
    public async Task A_unit_deleted_on_A_goes_with_its_sessions_everywhere()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();
        var unitUid = Uid(a, "Units", unit);

        DeleteUnit(h, a, "SN-1");
        await h.SyncAllAsync();

        Assert.Equal(0, Units(b, "SN-1"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM TestResults"));
        var store = h.Service<Olympus.SyncService.Data.IRowStore>();
        Assert.True(store.Find(unitUid)!.Deleted);
        Assert.True(store.Find(session)!.Deleted);
        // The pull passed the deletes: A's markers are gone and nothing is pending on either side.
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers") + Count(a, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_unit_deleted_while_another_installation_added_a_session_comes_back_to_the_deleter_and_a_later_delete_works()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();

        var added = Uid(b, "TestSessions", h.AddSession(b, h.UnitId(b, "SN-1"), "added on B", TestSession.Draft, "kvp"));
        await h.SyncAsync(b);
        DeleteUnit(h, a, "SN-1");   // A has not seen B's session
        await h.SyncAsync(a);

        // Refused as a stale delete (§8.4): no half-deleted unit; A has the unit back at once, with B's session.
        Assert.Equal(1, Units(a, "SN-1"));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", added)));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE TableName = 'Units' AND Reason = $r", ("$r", ChangeReason.StaleDelete)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
        await h.SyncAllAsync();
        Projection.AssertConverged(a, b, Tree);

        // Now A has seen everything: the same delete goes through.
        DeleteUnit(h, a, "SN-1");
        await h.SyncAllAsync();
        Assert.Equal(0, Units(a, "SN-1") + Units(b, "SN-1"));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_session_edited_on_B_after_its_unit_was_deleted_on_A_restores_the_unit_everywhere()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();

        DeleteUnit(h, a, "SN-1");
        await h.SyncAsync(a);   // accepted: the unit and its session are deleted on the service
        h.EditSession(b, session, s => s.Notes = "edited on B, offline");
        await h.SyncAsync(b);   // an edit beats a delete: the group comes back (§8.4)
        await h.SyncAllAsync();

        Assert.Equal(1, Units(a, "SN-1"));
        Assert.Equal("edited on B, offline", Scalar(a, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.False(h.Service<Olympus.SyncService.Data.IRowStore>().Find(session)!.Deleted);
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_pulled_delete_over_a_session_with_an_unsent_change_keeps_the_unit_and_names_the_session()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Complete, "kvp"));
        await h.SyncAllAsync();

        h.SignSession(b, session, "Dr B");
        // B's signed session can't go out yet (held as blocked, as a duplicate would be), so B pulls A's delete over it.
        using (var c = b.Open()) Db.Execute(c, "UPDATE SyncOutbox SET State = 'Blocked', BlockReason = 'test' WHERE RowUid = $u", ("$u", session));
        DeleteUnit(h, a, "SN-1");
        await h.SyncAsync(a);
        await h.SyncAsync(b);

        Assert.Equal(1, Units(b, "SN-1"));
        Assert.Equal("Dr B", Scalar(b, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'kept' AND TableName = 'Units' AND OtherUid = $u", ("$u", session)));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'kept' AND TableName = 'Units' AND Account = $a", ("$a", SyncHarness.AdminUsername)));

        // Once it can go, its push restores the group on the service and A gets the unit and the signed session back.
        using (var c = b.Open()) Db.Execute(c, "UPDATE SyncOutbox SET State = 'Pending', BlockReason = NULL WHERE RowUid = $u", ("$u", session));
        await h.SyncAllAsync();
        Assert.Equal(1, Units(a, "SN-1"));
        Assert.Equal("Dr B", Scalar(a, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_delete_group_larger_than_a_batch_of_upserts_goes_in_one_batch()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var checks = SyncSchema.Find("QcChecks")!;
        using (var c = a.Open())
            for (var i = 0; i < PushRequest.MaxUpserts + 50; i++)
                SyncRows.Insert(c, checks, new Dictionary<string, object?> { ["UnitID"] = unit, ["Name"] = $"Check {i}" });
        await h.SyncAllAsync(rounds: 3);
        Assert.Equal(PushRequest.MaxUpserts + 50, Count(b, "SELECT COUNT(*) FROM QcChecks"));

        DeleteUnit(h, a, "SN-1");
        var deletesPerPush = new List<int>();
        a.Interceptor.AfterResponse = async (request, _) =>
        {
            if (request.RequestUri?.AbsolutePath != "/sync/push") return;
            var body = await request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
            deletesPerPush.Add(System.Text.RegularExpressions.Regex.Matches(body, "\"op\":\"delete\"").Count);
        };
        await h.SyncAsync(a);
        await h.SyncAsync(b);

        // The unit and its 250 checks: one group, never split, though the audit entries of the delete take two upsert batches.
        Assert.Equal([PushRequest.MaxUpserts + 51], deletesPerPush.Where(n => n > 0));
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM QcChecks") + Units(b, "SN-1"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE PushedSeq IS NULL"));
    }

    // ------------------------------------------------------------------ a refused delete restores what a later delete of the same batch takes

    private static void MoveUnit(SyncHarness h, Installation at, string serial, int site) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(h.UnitId(at, serial))!;
        unit.SiteID = site;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    private static long NotDeleted(Installation at, string uid) =>
        Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE RowUid = $u AND Reason = $r", ("$u", uid), ("$r", ChangeReason.StaleDelete));

    /// <summary>On A, before one sync: the unit moves to another site, its old site is deleted, then the unit. The service still has the unit under the old site.</summary>
    private static async Task<(Installation A, Installation B, string Site, string Unit, string Session)> MovedThenDeletedAsync(SyncHarness h, bool editedOnB)
    {
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var old = h.AddSite(a, "Old Clinic");
        var next = h.AddSite(a, "New Clinic");
        var unit = h.AddUnit(a, old, "SN-1");
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();
        var (siteUid, unitUid) = (Uid(a, "Sites", old), Uid(a, "Units", unit));
        if (editedOnB)
        {
            h.As(b, () =>
            {
                var own = EquipmentManager.GetUnit(h.UnitId(b, "SN-1"))!;
                own.Room = "77";
                Assert.True(EquipmentManager.EditUnit(own));
            });
            await h.SyncAsync(b);
        }

        MoveUnit(h, a, "SN-1", next);
        h.As(a, () => EquipmentManager.DeleteSite(old));
        await Later();
        DeleteUnit(h, a, "SN-1");
        Assert.Equal(2, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE RowUid IN ($s, $u)", ("$s", siteUid), ("$u", unitUid)));
        await h.SyncAsync(a);
        return (a, b, siteUid, unitUid, session);
    }

    [Fact]
    public async Task A_unit_moved_and_deleted_stays_deleted_when_the_delete_of_its_old_site_is_refused()
    {
        using var h = new SyncHarness();
        var (a, b, site, unit, session) = await MovedThenDeletedAsync(h, editedOnB: false);
        Assert.Equal(1, NotDeleted(a, site));
        Assert.Equal(0, NotDeleted(a, unit));
        await h.SyncAllAsync();

        Assert.Equal(0, Units(a, "SN-1") + Units(b, "SN-1"));
        foreach (var at in new[] { a, b }) Assert.Equal(0, Count(at, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", session)));
        var store = h.Service<Olympus.SyncService.Data.IRowStore>();
        Assert.True(store.Find(unit)!.Deleted);
        Assert.True(store.Find(session)!.Deleted);
        Assert.False(store.Find(site)!.Deleted);
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox") + Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_unit_restored_with_its_old_site_is_listed_too_when_its_own_delete_is_refused()
    {
        using var h = new SyncHarness();
        var (a, b, site, unit, _) = await MovedThenDeletedAsync(h, editedOnB: true);
        Assert.Equal((1, 1), (NotDeleted(a, site), NotDeleted(a, unit)));
        await h.SyncAllAsync();

        Assert.Equal((1, 1), (Units(a, "SN-1"), Units(b, "SN-1")));
        Assert.Equal("77", Scalar(a, "SELECT Room FROM Units WHERE Uid = $u", ("$u", unit)));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_draft_test_moved_and_deleted_stays_deleted_when_the_delete_of_its_old_unit_is_refused()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North Clinic");
        var old = h.AddUnit(a, site, "SN-1");
        var next = h.AddUnit(a, site, "SN-2");
        var session = Uid(a, "TestSessions", h.AddSession(a, old, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();
        var oldUid = Uid(a, "Units", old);

        h.EditSession(a, session, s => s.UnitId = next);
        Assert.Equal(next, Count(a, "SELECT UnitID FROM TestSessions WHERE Uid = $u", ("$u", session)));
        DeleteUnit(h, a, "SN-1");
        await Later();
        h.As(a, () => TestManager.DeleteSession((int)Count(a, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", session))));
        Assert.Equal(2, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE RowUid IN ($s, $u)", ("$s", session), ("$u", oldUid)));
        await h.SyncAsync(a);
        Assert.Equal((1, 0), (NotDeleted(a, oldUid), NotDeleted(a, session)));
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b }) Assert.Equal(0, Count(at, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", session)));
        var store = h.Service<Olympus.SyncService.Data.IRowStore>();
        Assert.True(store.Find(session)!.Deleted);
        Assert.False(store.Find(oldUid)!.Deleted);
        Projection.AssertConverged(a, b, Tree);
    }

    /// <summary>
    /// On A: a draft test moves to another unit and gets results, its photo does not reach the service, and the unit it was on is deleted. The service
    /// still has the test on that unit, so it refuses the delete and sends the unit back with the older test.
    /// </summary>
    private static async Task<(Installation A, Installation B, string Old, string Session)> MovedAndHeldBackAsync(SyncHarness h, bool signed)
    {
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North Clinic");
        var old = h.AddUnit(a, site, "SN-1");
        var next = h.AddUnit(a, site, "SN-2");
        var session = Uid(a, "TestSessions", h.AddSession(a, old, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();
        var oldUid = Uid(a, "Units", old);

        h.EditSession(a, session, s =>
        {
            s.UnitId = next;
            s.Notes = "measured";
            s.Results[0].ResultValue = 81;
            s.Results.Add(new Olympus_2.Models.Testing.TestResult { TestId = "hvl", TestName = "Test hvl", ResultValue = 3, Status = TestStatus.Pass, SortOrder = 1 });
            if (signed) s.Status = TestSession.Complete;
        });
        if (signed) h.SignSession(a, session, "Dr A");

        // The photo changes between its hash and its upload: the service refuses the bytes, so the test waits for the next run.
        var photo = Path.Combine(a.Context.AssetsRoot, "photo.png");
        Directory.CreateDirectory(a.Context.AssetsRoot);
        File.WriteAllBytes(photo, [1, 2, 3]);
        using (var c = a.Open())
            Db.Execute(c, "INSERT INTO SyncAttachments (Uid, OwnerTable, OwnerUid, ColumnName, LocalPath, State) VALUES ($id, 'TestSessions', $u, 'Photo', 'photo.png', 'Present')",
                ("$id", SyncUid.New()), ("$u", session));
        a.Interceptor.Faults = (request, _) =>
        {
            if (request.RequestUri!.AbsolutePath == "/files/check") File.WriteAllBytes(photo, [4, 5, 6]);
            return Fault.None;
        };

        DeleteUnit(h, a, "SN-1");
        await h.SyncAsync(a);
        a.Interceptor.Faults = null;
        return (a, b, oldUid, session);
    }

    private static void AssertMeasured(Installation at, string session, bool signed)
    {
        Assert.Equal("SN-2", Scalar(at, "SELECT u.SerialNumber FROM TestSessions s JOIN Units u ON u.ID = s.UnitID WHERE s.Uid = $u", ("$u", session)));
        Assert.Equal("measured", Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(signed ? "Dr A" : null, Scalar(at, "SELECT SignedBy FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal((2, 1), (Count(at, "SELECT COUNT(*) FROM TestResults"), Count(at, "SELECT COUNT(*) FROM TestResults WHERE TestID = 'kvp' AND ResultValue = 81")));
        // The last test date is that of the unit the test is on now: the restored unit has none.
        Assert.Null(Scalar(at, "SELECT LastTested FROM Units WHERE SerialNumber = 'SN-1'"));
        Assert.Equal(signed, Scalar(at, "SELECT LastTested FROM Units WHERE SerialNumber = 'SN-2'") is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_test_moved_and_held_back_keeps_its_results_when_the_delete_of_its_old_unit_is_refused(bool signed)
    {
        using var h = new SyncHarness();
        var (a, b, old, session) = await MovedAndHeldBackAsync(h, signed);
        var store = h.Service<Olympus.SyncService.Data.IRowStore>();

        // The unit is back, and the test here is untouched and still waits.
        Assert.Equal((1, 1), (NotDeleted(a, old), Units(a, "SN-1")));
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u", ("$u", session)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncInbox") + Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers"));
        AssertMeasured(a, session, signed);

        // The photo goes with the next run, and the test with it.
        await h.SyncAllAsync();
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.False(store.Find(session)!.Deleted);
        Assert.False(store.Find(old)!.Deleted);
        foreach (var at in new[] { a, b }) AssertMeasured(at, session, signed);
        Projection.AssertConverged(a, b, Tree);
    }

    // ------------------------------------------------------------------ the delete review of 3 Dec

    [Fact]
    public async Task A_kept_delete_whose_unsent_change_is_unchanged_still_restores_the_group()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();

        // An outbox row with nothing new in it (an unchanged save), held back when the delete arrives.
        using (var c = b.Open())
            Db.Execute(c, "INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, BaseSeq, State) " +
                          "SELECT 'TestSessions', $u, strftime('%Y-%m-%dT%H:%M:%fZ','now'), 1, Seq, 'Blocked' FROM SyncRowState WHERE RowUid = $u", ("$u", session));
        DeleteUnit(h, a, "SN-1");
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.Equal(1, Units(b, "SN-1"));

        using (var c = b.Open()) Db.Execute(c, "UPDATE SyncOutbox SET State = 'Pending' WHERE RowUid = $u", ("$u", session));
        await h.SyncAllAsync();

        // Not dropped as a no-op: it went out, the service restored the group, and A has the unit again.
        Assert.Equal(1, Units(a, "SN-1"));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_kept_root_whose_held_change_is_discarded_takes_the_delete_after_all()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        var session = Uid(a, "TestSessions", h.AddSession(a, unit, "draft", TestSession.Draft, "kvp"));
        await h.SyncAllAsync();

        h.EditSession(b, session, s => s.Notes = "held");
        using (var c = b.Open()) Db.Execute(c, "UPDATE SyncOutbox SET State = 'Blocked' WHERE RowUid = $u", ("$u", session));
        DeleteUnit(h, a, "SN-1");
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.Equal(1, Units(b, "SN-1"));

        using (var c = b.Open()) Db.Execute(c, "DELETE FROM SyncOutbox WHERE RowUid = $u", ("$u", session));   // the physicist discards it
        await h.SyncAsync(b);

        Assert.Equal(0, Units(b, "SN-1"));
        Assert.Equal(1, Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'kept, then deleted'"));
        Projection.AssertConverged(a, b, Tree);
    }

    [Fact]
    public async Task A_record_deleted_while_its_first_push_is_out_is_deleted_on_the_service_too()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        var sessionId = h.AddSession(a, unit, "short-lived", TestSession.Draft, "kvp");
        var session = Uid(a, "TestSessions", sessionId);
        a.Interceptor.BeforePush = () =>
        {
            h.As(a, () => TestManager.DeleteSession(sessionId));   // no row state yet, so the trigger wrote no marker
            return Task.CompletedTask;
        };

        await h.SyncAllAsync(rounds: 3);

        Assert.True(h.Service<Olympus.SyncService.Data.IRowStore>().Find(session)!.Deleted);
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM TestSessions WHERE Uid = $u", ("$u", session)));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE PushedSeq IS NULL"));
    }

    [Fact]
    public async Task A_delete_group_larger_than_the_service_takes_stays_local_and_is_listed_once()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", signIn: false);
        using var connection = a.Open();
        using var transaction = Olympus_2.Data.Db.BeginWrite(connection);
        var top = SyncUid.New();
        Db.Execute(transaction, "INSERT INTO SyncDeleteMarkers (TableName, RowUid, DeletedAt, BaseSeq) VALUES ('Units', $u, '2026-12-03T00:00:00.000Z', 1)", ("$u", top));
        for (var i = 0; i < PushRequest.MaxDeleteMarkers; i++)
            Db.Execute(transaction, "INSERT INTO SyncDeleteMarkers (TableName, RowUid, ParentTable, ParentUid, DeletedAt, BaseSeq) VALUES ('QcChecks', $u, 'Units', $p, '2026-12-03T00:00:00.000Z', 1)",
                ("$u", SyncUid.New()), ("$p", top));

        for (var run = 0; run < 2; run++)
            Assert.Null(Olympus_2.Services.Sync.SyncPacker.Pack(transaction, "device:x", TimeSpan.Zero, a.Context.AssetsRoot));

        Assert.Equal(1, Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'too large' AND RowUid = $u", ("$u", top)));
        Assert.Equal(PushRequest.MaxDeleteMarkers + 1, Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SyncDeleteMarkers WHERE PushedSeq IS NULL"));
    }
}
