using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus.SyncService.Data;

namespace Olympus.Sync.Tests;

/// <summary>Merging duplicate sites and units with several computers (Q72): nothing that a computer saved while offline is lost.</summary>
public sealed class RecordMergeSyncTests
{
    private static readonly string[] Compared = ["Sites", "Units", "TestSessions", "AuditLog"];

    private static Dictionary<string, MergeTake> Keep => [];

    private static long Id(Installation at, string table, string uid) => Fixtures.Count(at, $"SELECT ID FROM {table} WHERE Uid = $u", ("$u", uid));

    private static long UnitOf(Installation at, string sessionUid) => Fixtures.Count(at, "SELECT UnitID FROM TestSessions WHERE Uid = $u", ("$u", sessionUid));

    private static string UidOfUnit(Installation at, string serial) => Fixtures.Scalar(at, "SELECT Uid FROM Units WHERE SerialNumber = $s", ("$s", serial))!;

    /// <summary>Two units of one site on two computers: CT-1 (kept) and CT-01 (the duplicate), each with a test.</summary>
    private static async Task<(Installation A, Installation B, string Kept, string Other, string KeptTest, string OtherTest)> TwoUnitsAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A", suites: true);
        var site = h.AddSite(a, "North Clinic");
        var (kept, other) = (h.AddUnit(a, site, "CT-1"), h.AddUnit(a, site, "CT-01"));
        var keptTest = h.AddSession(a, kept, "kept", TestSession.Draft, "t1");
        var otherTest = h.AddSession(a, other, "other", TestSession.Draft, "t1");
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        return (a, b, Fixtures.Uid(a, "Units", kept), Fixtures.Uid(a, "Units", other), Fixtures.Uid(a, "TestSessions", keptTest), Fixtures.Uid(a, "TestSessions", otherTest));
    }

    private static void Merge(SyncHarness h, Installation at, MergeKind kind, string keptUid, string otherUid, Dictionary<string, MergeTake>? take = null)
    {
        var table = kind == MergeKind.Site ? "Sites" : "Units";
        h.As(at, () => RecordMerges.Merge(kind, (int)Id(at, table, keptUid), (int)Id(at, table, otherUid), take ?? Keep));
    }

    [Fact]
    public async Task A_test_saved_offline_under_the_merged_unit_stands_under_the_kept_one_on_every_computer()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, otherTest) = await TwoUnitsAsync(h);

        // B is offline: it adds a test, and changes one, under the unit A merges away meanwhile.
        var offline = Fixtures.Uid(b, "TestSessions", h.AddSession(b, (int)Id(b, "Units", other), "made offline", TestSession.Draft, "t9"));
        h.EditSession(b, otherTest, s => s.Notes = "changed offline");
        await Fixtures.Later();
        Merge(h, a, MergeKind.Unit, kept, other);

        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            var unit = Id(at, "Units", kept);
            Assert.Equal(unit, UnitOf(at, offline));
            Assert.Equal(unit, UnitOf(at, otherTest));
            Assert.Equal("changed offline", Fixtures.Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", otherTest)));
            Assert.Equal(3, h.As(at, () => TestManager.GetSessions((int)unit)).Count);
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0"));
            Assert.Equal(["CT-1"], h.As(at, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber));
        }

        // A computer that joins later sees the same.
        var c = await h.AddAsync("C", join: true);
        await h.SyncAsync(c);
        Assert.Equal(Id(c, "Units", kept), UnitOf(c, offline));
        Assert.Equal(3, h.As(c, () => TestManager.GetSessions((int)Id(c, "Units", kept))).Count);
        Projection.AssertConverged(a, b, Compared);
        Projection.AssertConverged(a, c, Compared);
    }

    [Fact]
    public async Task A_signed_test_of_the_merged_unit_keeps_its_content_on_the_service_and_on_every_computer()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, otherTest) = await TwoUnitsAsync(h);
        h.EditSession(a, otherTest, s => s.Status = TestSession.Complete);
        h.SignSession(a, otherTest, "Dr Test");
        await h.SyncAllAsync();
        var held = h.Service<IRowStore>().Find(otherTest)!;
        string Read(Installation at)
        {
            using var connection = at.Open();
            using var transaction = connection.BeginTransaction();
            return SyncPayload.Hash(new SyncTranslator(transaction, at.Context.AssetsRoot).Read(SyncSchema.Find("TestSessions")!, otherTest));
        }

        var hash = Read(a);
        Assert.Equal(held.PayloadHash, hash);

        Merge(h, a, MergeKind.Unit, kept, other);
        await h.SyncAllAsync();

        Assert.Equal(Id(a, "Units", kept), UnitOf(a, otherTest));
        Assert.Equal(Id(b, "Units", kept), UnitOf(b, otherTest));
        Assert.Equal(hash, Read(a));
        Assert.Equal(hash, Read(b));
        var now = h.Service<IRowStore>().Find(otherTest)!;
        Assert.Equal((held.Seq, held.PayloadHash, held.Payload), (now.Seq, now.PayloadHash, now.Payload));
    }

    [Fact]
    public async Task Work_under_the_merged_unit_from_a_draft_open_on_this_computer_goes_to_the_kept_one()
    {
        using var h = new SyncHarness();
        var (a, _, kept, other, _, otherTest) = await TwoUnitsAsync(h);
        var open = h.As(a, () => TestManager.GetSession((int)Id(a, "TestSessions", otherTest)))!;
        Merge(h, a, MergeKind.Unit, kept, other);
        open.Notes = "saved from the page that was open";
        h.As(a, () => TestManager.SaveSession(open));
        Assert.Equal(Id(a, "Units", kept), UnitOf(a, otherTest));
        Assert.Equal("saved from the page that was open", Fixtures.Scalar(a, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", otherTest)));
    }

    [Fact]
    public async Task Undo_gives_each_computer_both_units_back_with_their_own_tests()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, keptTest, otherTest) = await TwoUnitsAsync(h);
        Merge(h, a, MergeKind.Unit, kept, other, new() { ["SerialNumber"] = MergeTake.Other });
        await h.SyncAllAsync();
        Assert.Equal("CT-01", Fixtures.Scalar(b, "SELECT SerialNumber FROM Units WHERE Uid = $u", ("$u", kept)));

        h.As(b, () => RecordMerges.Undo(MergeKind.Unit, (int)Id(b, "Units", other)));
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(["CT-01", "CT-1"], h.As(at, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber!).Order(StringComparer.Ordinal));
            Assert.Equal(Id(at, "Units", other), UnitOf(at, otherTest));
            Assert.Equal(Id(at, "Units", kept), UnitOf(at, keptTest));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncMergedLinks"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0"));
        }

        Projection.AssertConverged(a, b, Compared);
    }

    [Fact]
    public async Task Two_computers_that_merge_the_pair_into_each_other_end_with_one_unit_and_every_test()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, keptTest, otherTest) = await TwoUnitsAsync(h);
        Merge(h, a, MergeKind.Unit, kept, other);
        await Fixtures.Later();
        Merge(h, b, MergeKind.Unit, other, kept);
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(["CT-1"], h.As(at, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber));
            Assert.Equal(UnitOf(at, keptTest), UnitOf(at, otherTest));
        }

        Projection.AssertConverged(a, b, "Units", "TestSessions");
    }

    [Fact]
    public async Task A_unit_added_twice_offline_is_merged_into_the_one_the_service_refused()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", suites: true);
        var site = h.AddSite(a, "North Clinic");
        await h.SyncAsync(a);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        var first = Fixtures.Uid(a, "Units", h.AddUnit(a, site, "CT-1"));
        var test = Fixtures.Uid(a, "TestSessions", h.AddSession(a, (int)Id(a, "Units", first), "on A", TestSession.Draft, "t1"));
        var second = Fixtures.Uid(b, "Units", h.AddUnit(b, (int)Fixtures.Count(b, "SELECT ID FROM Sites"), "CT-1"));
        var mine = Fixtures.Uid(b, "TestSessions", h.AddSession(b, (int)Id(b, "Units", second), "on B", TestSession.Draft, "t1"));
        await h.SyncAsync(a);
        await h.SyncAsync(b);
        Assert.Equal(1, Fixtures.Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE Reason = 'duplicate' AND Dismissed = 0"));

        Merge(h, b, MergeKind.Unit, second, first);   // B keeps its own row, which the service refused until now
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Single(h.As(at, () => EquipmentManager.GetUnits()));
            Assert.Equal(Id(at, "Units", second), UnitOf(at, test));
            Assert.Equal(Id(at, "Units", second), UnitOf(at, mine));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncConflicts WHERE Dismissed = 0"));
        }
    }

    [Fact]
    public async Task A_client_of_the_merged_site_sees_the_records_of_both_under_the_kept_site_and_after_undo_only_its_own()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", suites: true);
        var (north, northOld, south) = (h.AddSite(a, "North Clinic"), h.AddSite(a, "N. Clinic"), h.AddSite(a, "South Clinic"));
        h.AddSession(a, h.AddUnit(a, north, "N-1"), "n", TestSession.Complete, "t1");
        h.AddSession(a, h.AddUnit(a, northOld, "N-2"), "o", TestSession.Complete, "t1");
        h.AddSession(a, h.AddUnit(a, south, "S-1"), "s", TestSession.Complete, "t1");
        var (northUid, oldUid) = (Fixtures.Uid(a, "Sites", north), Fixtures.Uid(a, "Sites", northOld));
        await h.SyncAsync(a);
        var client = await h.AddClientAsync(a, "Client", "client1", northOld);
        await h.SyncAsync(client);
        string[] Serials() => Fixtures.Scalar(client, "SELECT GROUP_CONCAT(SerialNumber, ',') FROM (SELECT SerialNumber FROM Units ORDER BY SerialNumber)")!.Split(',');
        Assert.Equal(["N-2"], Serials());

        Merge(h, a, MergeKind.Site, northUid, oldUid);
        await h.SyncAsync(a);
        await h.SyncAsync(client);
        await h.SyncAsync(client);
        Assert.Equal(["N-1", "N-2"], Serials());
        Assert.Equal(2, Fixtures.Count(client, "SELECT COUNT(*) FROM TestSessions"));
        Assert.Equal(1, Fixtures.Count(client, "SELECT COUNT(DISTINCT SiteID) FROM Units"));
        Assert.Equal(0, Fixtures.Count(client, "SELECT COUNT(*) FROM Sites WHERE MergedBy IS NOT NULL OR MergedValues IS NOT NULL"));   // staff only
        Assert.Equal(["North Clinic"], h.As(client, () => EquipmentManager.GetSites()).Select(s => s.Name));

        h.As(a, () => RecordMerges.Undo(MergeKind.Site, northOld));
        await h.SyncAsync(a);
        await h.SyncAsync(client);
        await h.SyncAsync(client);
        Assert.Equal(["N-2"], Serials());
        Assert.Equal(["N. Clinic"], h.As(client, () => EquipmentManager.GetSites()).Select(s => s.Name));
    }

    /// <summary>Moves the unit to the site, as the edit dialog does.</summary>
    private static void MoveUnit(SyncHarness h, Installation at, string unitUid, string siteUid) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit((int)Id(at, "Units", unitUid))!;
        unit.SiteID = (int)Id(at, "Sites", siteUid);
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    [Fact]
    public async Task The_clients_of_the_site_that_a_merged_unit_moves_to_get_the_tests_of_both()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, keptTest, otherTest) = await TwoUnitsAsync(h);
        var north = Fixtures.Scalar(a, "SELECT Uid FROM Sites")!;
        var south = Fixtures.Uid(a, "Sites", h.AddSite(a, "South Clinic"));
        foreach (var test in new[] { keptTest, otherTest }) h.EditSession(a, test, s => s.Status = TestSession.Complete);
        Merge(h, a, MergeKind.Unit, kept, other);
        await h.SyncAllAsync();
        var ofNorth = await h.AddClientAsync(a, "North", "client1", (int)Id(a, "Sites", north));
        var ofSouth = await h.AddClientAsync(a, "South", "client2", (int)Id(a, "Sites", south));
        await h.SyncAllAsync();
        Assert.Equal(2, Fixtures.Count(ofNorth, "SELECT COUNT(*) FROM TestSessions"));

        MoveUnit(h, a, kept, south);
        await h.SyncAllAsync();
        await h.SyncAllAsync();

        Assert.Equal(0, Fixtures.Count(ofSouth, "SELECT COUNT(*) FROM SyncInbox"));
        Assert.Equal(["CT-1"], h.As(ofSouth, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber));
        Assert.Equal(2, h.As(ofSouth, () => TestManager.GetSessions((int)Id(ofSouth, "Units", kept))).Count);
        Assert.Equal(0, Fixtures.Count(ofNorth, "SELECT COUNT(*) FROM TestSessions"));
        Assert.Equal(0, Fixtures.Count(ofNorth, "SELECT COUNT(*) FROM SyncInbox"));
        Assert.Equal(1, Fixtures.Count(a, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Unit' AND Field = 'Site' AND EntityUid = $u", ("$u", other)));
        Projection.AssertConverged(a, b, Compared);
    }

    [Fact]
    public async Task A_move_made_before_that_computer_heard_of_the_merge_takes_the_duplicate_along_too()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, _) = await TwoUnitsAsync(h);
        var south = Fixtures.Uid(a, "Sites", h.AddSite(a, "South Clinic"));
        await h.SyncAllAsync();
        MoveUnit(h, b, kept, south);   // offline
        Merge(h, a, MergeKind.Unit, kept, other);
        await h.SyncAsync(a);
        await h.SyncAllAsync();
        await h.SyncAllAsync();
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(2, Fixtures.Count(at, "SELECT COUNT(*) FROM Units WHERE SiteID = $s", ("$s", Id(at, "Sites", south))));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
        }

        Projection.AssertConverged(a, b, Compared);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_undo_and_a_site_restore_made_after_the_backup_outlive_a_restore_of_the_service(bool editedElsewhere)
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, otherTest) = await TwoUnitsAsync(h);
        var closed = Fixtures.Uid(a, "Sites", h.AddSite(a, "Closed Clinic"));
        Merge(h, a, MergeKind.Unit, kept, other, new() { ["SerialNumber"] = MergeTake.Other });
        h.As(a, () => SiteArchive.Archive((int)Id(a, "Sites", closed), "Closed", DateTime.Now));
        await h.SyncAllAsync();
        var backup = h.SnapshotService();
        h.As(a, () => RecordMerges.Undo(MergeKind.Unit, (int)Id(a, "Units", other)));
        h.As(a, () => SiteArchive.Restore((int)Id(a, "Sites", closed)));
        await h.SyncAllAsync();
        if (editedElsewhere)
        {
            MoveUnit(h, b, other, closed);
            await h.SyncAllAsync();
        }

        h.RestoreService(backup);
        await h.SyncAllAsync();
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(["CT-01", "CT-1"], h.As(at, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber!).Order(StringComparer.Ordinal));
            Assert.Equal(["Closed Clinic", "North Clinic"], h.As(at, () => EquipmentManager.GetSites()).Select(s => s.Name!).Order(StringComparer.Ordinal));
            Assert.Equal(Id(at, "Units", other), UnitOf(at, otherTest));
            Assert.Equal(0, Fixtures.Count(at, "SELECT COUNT(*) FROM SyncOutbox"));
        }

        Projection.AssertConverged(a, b, Compared);
    }

    [Fact]
    public async Task An_undo_made_while_another_computer_edited_the_duplicate_is_not_lost()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, otherTest) = await TwoUnitsAsync(h);
        Merge(h, a, MergeKind.Unit, kept, other);
        await h.SyncAllAsync();
        h.As(a, () => RecordMerges.Undo(MergeKind.Unit, (int)Id(a, "Units", other)));   // offline
        await Fixtures.Later();
        h.As(b, () => Db.Execute("UPDATE Units SET Notes = 'a later edit' WHERE Uid = $u", ("$u", other)));
        await h.SyncAsync(b);
        await h.SyncAllAsync();
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(2, h.As(at, () => EquipmentManager.GetUnits()).Count);
            Assert.Equal("a later edit", Fixtures.Scalar(at, "SELECT Notes FROM Units WHERE Uid = $u", ("$u", other)));
            Assert.Equal(Id(at, "Units", other), UnitOf(at, otherTest));
        }

        Projection.AssertConverged(a, b, Compared);
    }

    [Fact]
    public async Task The_service_follows_the_merge_for_every_record_under_the_site_and_back()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A", suites: true);
        var (north, old) = (h.AddSite(a, "North Clinic"), h.AddSite(a, "N. Clinic"));
        h.AddSession(a, h.AddUnit(a, old, "N-2"), "o", TestSession.Complete, "t1");
        var (northUid, oldUid) = (Fixtures.Uid(a, "Sites", north), Fixtures.Uid(a, "Sites", old));
        await h.SyncAsync(a);
        var under = h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE SiteUid = $s", ("$s", oldUid));
        Assert.True(under >= 3);

        Merge(h, a, MergeKind.Site, northUid, oldUid);
        await h.SyncAsync(a);
        Assert.Equal(0, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE SiteUid = $s", ("$s", oldUid)));

        h.As(a, () => RecordMerges.Undo(MergeKind.Site, old));
        await h.SyncAsync(a);
        Assert.Equal(under, h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE SiteUid = $s", ("$s", oldUid)));
    }

    [Fact]
    public async Task A_computer_that_deletes_the_kept_unit_offline_does_not_take_the_other_units_tests_along()
    {
        using var h = new SyncHarness();
        var (a, b, kept, other, _, otherTest) = await TwoUnitsAsync(h);
        Merge(h, a, MergeKind.Unit, kept, other);
        await h.SyncAsync(a);
        h.As(b, () => EquipmentManager.DeleteUnit((int)Id(b, "Units", kept)));   // B has not heard of the merge
        await h.SyncAsync(b);
        await h.SyncAllAsync();

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(["CT-1"], h.As(at, () => EquipmentManager.GetUnits()).Select(u => u.SerialNumber));
            Assert.Equal(Id(at, "Units", kept), UnitOf(at, otherTest));
        }

        Projection.AssertConverged(a, b, "Units", "TestSessions");
    }
}
