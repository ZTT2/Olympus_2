using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>
/// Change tracking through the managers (design §16.2, §16.7 1c): an unchanged save queues nothing, an aggregate save
/// queues its root once, and a manager writing while another connection applies changes gets no lock error (§11.1).
/// </summary>
public sealed class ManagerTrackingTests
{
    [Fact]
    public void Saving_an_unchanged_site_through_the_manager_queues_nothing()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        using var c = db.Open();
        SyncRows.Clear(c);

        Assert.True(EquipmentManager.EditSite(EquipmentManager.GetSite(site.SiteID!.Value)));
        Assert.Equal(0, SyncRows.Outbox(c));

        var changed = EquipmentManager.GetSite(site.SiteID!.Value)!;
        changed.City = "Juneau";
        Assert.True(EquipmentManager.EditSite(changed));
        Assert.Equal(1, SyncRows.Outbox(c, "Sites"));
        Assert.Equal(1, SyncRows.Outbox(c, "AuditLog"));   // the change is audited: its entry is a record of its own (group C)
    }

    [Fact]
    public void Saving_a_design_with_its_barriers_queues_the_design_once()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var design = new ShieldingDesign { UnitID = unit.id, Name = "Room 1", Revision = 1, Status = "Draft" };
        design.Barriers.Add(new ShieldingBarrier { Name = "Wall A", Material = "Lead" });
        design.Barriers.Add(new ShieldingBarrier { Name = "Door" });
        var id = ShieldingManager.AddDesign(design);
        using var c = db.Open();
        SyncRows.Clear(c);

        var stored = ShieldingManager.GetDesign(id)!;
        stored.Barriers[0].Thickness = "2 mm";
        ShieldingManager.UpdateDesign(stored);   // replaces every barrier row (F2)

        Assert.Equal(1, SyncRows.Outbox(c, "ShieldingDesigns"));
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'ShieldingBarriers'"));
    }

    [Fact]
    public async Task A_manager_saving_while_another_connection_applies_changes_gets_no_lock_error()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var connectionString = GlobalConfig.ConnectionString;
        var stop = DateTime.UtcNow.AddSeconds(2);
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();

        var applier = Task.Run(() =>
        {
            using var c = Db.Open(connectionString);
            var n = 0;
            while (DateTime.UtcNow < stop)
                try
                {
                    SyncStore.Untracked(c, t =>
                    {
                        Db.Execute(t, "UPDATE Sites SET Owner = $o WHERE ID = $id", ("$o", $"applier {n++}"), ("$id", site.SiteID));
                        Thread.Sleep(2);   // hold the lock a little, as a batch would
                        return 0;
                    });
                }
                catch (Exception e) { errors.Enqueue(e); }
                finally
                {
                    // A real applier pauses between batches (a network round trip at least). Without the pause it takes the write lock
                    // again the moment it lets go and the manager's busy wait seldom wins: on master 1 run in 3 saw 1 or 2
                    // saves, and with database encryption (D148, slightly longer transactions) every run did; SQLite's busy wait
                    // backs off in steps up to 100 ms, so a few milliseconds were still missed 1 run in 5.
                    Thread.Sleep(20);
                }
        }, TestContext.Current.CancellationToken);

        var saves = 0;
        while (DateTime.UtcNow < stop)
            try
            {
                var s = EquipmentManager.GetSite(site.SiteID!.Value)!;
                s.City = $"City {saves++}";
                Assert.True(EquipmentManager.EditSite(s));
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException) { errors.Enqueue(e); }

        await applier;
        Assert.Empty(errors);
        Assert.True(saves > 10, $"only {saves} saves ran");
    }
}
