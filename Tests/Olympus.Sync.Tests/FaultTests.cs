using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Faults and versions (design OLY-19 §6.6, §16.4 fault injection): dropped connections and a restarted service lose and
/// duplicate nothing; an older app is held back where the service requires it, and a newer catalogue pulls what earlier
/// pulls skipped.
/// </summary>
public sealed class FaultTests
{
    private static readonly string[] SitesAndUnits = ["Sites", "Units"];

    private static void EditUnit(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(h.UnitId(at, serial))!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    [Fact]
    public async Task Connections_dropped_before_requests_and_before_answers_lose_and_duplicate_nothing()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North");
        for (var i = 0; i < 6; i++) h.AddUnit(a, site, $"SN-{i}");
        await h.SyncAllAsync();

        // Every third request fails, alternately before the service sees it and after it answered.
        foreach (var at in new[] { a, b })
            at.Interceptor.Faults = (_, n) => n % 3 != 0 ? Fault.None : n % 2 == 0 ? Fault.BeforeSend : Fault.AfterResponse;
        var random = new Random(20261203);
        for (var round = 0; round < 8; round++)
        {
            var at = round % 2 == 0 ? a : b;
            EditUnit(h, at, $"SN-{random.Next(6)}", $"edit {round} on {at.Name}");
            if (round % 3 == 0) h.AddUnit(at, h.As(at, () => EquipmentManager.GetUnits().First().SiteID!.Value), $"SN-new-{round}");
            await h.SyncAsync(at, expectSuccess: false);
        }

        foreach (var at in new[] { a, b }) at.Interceptor.Faults = null;
        await h.SyncAllAsync(rounds: 3);

        Projection.AssertConverged(a, b, SitesAndUnits);
        Assert.Equal(Count(a, "SELECT COUNT(*) FROM Units"), h.ServiceCount("SELECT COUNT(*) FROM Rows WHERE TableName = 'Units' AND Deleted = 0"));
        Assert.Equal(9, Count(a, "SELECT COUNT(*) FROM Units"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'invalid'") + Count(b, "SELECT COUNT(*) FROM SyncConflicts WHERE Kind = 'invalid'"));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox") + Count(b, "SELECT COUNT(*) FROM SyncOutbox"));
    }

    [Fact]
    public async Task A_service_restarted_between_a_push_and_a_pull_carries_on_where_it_was()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();

        EditUnit(h, a, "SN-1", "before the restart");
        await h.SyncAsync(a);
        h.RestartService();
        await h.SyncAsync(b);
        EditUnit(h, b, "SN-1", "after the restart");
        await h.SyncAllAsync();

        Assert.Equal("after the restart", Scalar(a, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Projection.AssertConverged(a, b, SitesAndUnits);
    }

    [Fact]
    public async Task After_an_upgrade_to_a_newer_catalogue_the_records_earlier_pulls_skipped_arrive()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North");
        h.AddUnit(a, site, "SN-1");
        h.AddUnit(a, site, "SN-2");
        await h.SyncAllAsync();

        // B as it was before the upgrade: an older catalogue had no Units table, so its pulls passed the units by.
        using (var c = b.Open())
        {
            SyncStore.Untracked(c, t =>
            {
                Db.Execute(t, "DELETE FROM Units");
                Db.Execute(t, "DELETE FROM SyncRowState WHERE TableName = 'Units'");
                return 0;
            });
            Db.Execute(c, "UPDATE SyncState SET Value = $v WHERE Key = 'CatalogueVersion'", ("$v", (SyncSchema.Version - 1).ToString()));
        }

        await h.SyncAsync(b);

        Assert.Equal(2, Count(b, "SELECT COUNT(*) FROM Units"));
        Assert.Equal(SyncSchema.Version.ToString(), Scalar(b, "SELECT Value FROM SyncState WHERE Key = 'CatalogueVersion'"));
        Assert.Equal(0, (await h.SyncAsync(b)).Pushed);
        Projection.AssertConverged(a, b, SitesAndUnits);
    }

    [Fact]
    public async Task An_older_app_is_held_back_from_pushing_an_aggregate_whose_children_changed_and_nothing_is_erased()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var unit = h.AddSiteAndUnit(a);
        using (var c = a.Open())
        {
            var id = SyncRows.Insert(c, SyncSchema.Find("ImageSeries")!, new Dictionary<string, object?>
            {
                ["UnitID"] = unit, ["Kind"] = "QC", ["Notes"] = "from A", ["TestSessionID"] = null, ["TestIssueID"] = null, ["QcRecordID"] = null, ["Folder"] = $"Images/{unit}/series"
            });
            Assert.True(id > 0);
        }

        await h.SyncAllAsync();
        var series = Scalar(a, "SELECT Uid FROM ImageSeries")!;

        // B runs a build whose catalogue is older than the one that added ImageSeriesFiles.FrameCount (§6.6).
        b.Context = b.Context with { CatalogueVersion = SyncSchema.MinimumPushVersion("ImageSeries") - 1 };
        using (var c = b.Open())
        {
            Db.Execute(c, "UPDATE ImageSeries SET Notes = 'from the older app' WHERE Uid = $u", ("$u", series));
            Db.Execute(c, "UPDATE Units SET Room = 'still syncs' WHERE SerialNumber = 'SN-1'");
        }

        await h.SyncAsync(b);
        await h.SyncAsync(a);

        Assert.Equal("upgrade required", Scalar(b, "SELECT BlockReason FROM SyncOutbox WHERE RowUid = $u AND State = 'Blocked'", ("$u", series)));
        Assert.Equal("from A", Scalar(a, "SELECT Notes FROM ImageSeries WHERE Uid = $u", ("$u", series)));
        Assert.Equal("still syncs", Scalar(a, "SELECT Room FROM Units WHERE SerialNumber = 'SN-1'"));

        // After the update, the held record stays held until it is edited again (a plain re-send could carry what the older app
        // dropped); that edit sends it.
        b.Context = b.Context with { CatalogueVersion = SyncSchema.Version };
        await h.SyncAsync(b);
        Assert.Equal("Blocked", Scalar(b, "SELECT State FROM SyncOutbox WHERE RowUid = $u", ("$u", series)));
        using (var c = b.Open())
            Db.Execute(c, "UPDATE ImageSeries SET Notes = 'saved again after the update' WHERE Uid = $u", ("$u", series));
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        Assert.Equal("saved again after the update", Scalar(a, "SELECT Notes FROM ImageSeries WHERE Uid = $u", ("$u", series)));
    }

    [Fact]
    public async Task An_app_below_the_services_minimum_version_is_refused_and_keeps_its_changes()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        a.Context = a.Context with { AppVersion = "1.0.0" };

        var result = await h.SyncAsync(a, expectSuccess: false);

        Assert.Equal("upgrade_required", result.ErrorCode);
        Assert.True(Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Units'") > 0);
    }
}
