using Olympus.Sync.Tests.Harness;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The Not synced badges' read of the outbox on a real installation (<see cref="PendingSyncChanges"/>): a record saved here is
/// pending until a run pushes it, reading never changes what a run sends, standalone shows nothing, and the sync status
/// flyout counts the changes waiting.
/// </summary>
public sealed class NotSyncedBadgeTests
{
    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };

    private static PendingSyncChanges Snapshot(Installation at, bool setUp = true)
    {
        PendingSyncChanges.SetUpForTests.Value = (_, _) => setUp;
        try
        {
            return PendingSyncChanges.For(Admin, at.Context.ConnectionString);
        }
        finally
        {
            PendingSyncChanges.SetUpForTests.Value = null;
        }
    }

    private static long Outbox(Installation at) => Count(at, "SELECT COUNT(*) FROM SyncOutbox");

    [Fact]
    public async Task A_record_saved_here_is_pending_until_a_run_pushes_it()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var unitId = h.AddSiteAndUnit(a);
        var siteId = Count(a, "SELECT SiteID FROM Units WHERE ID = $u", ("$u", unitId));
        var waiting = Outbox(a);

        var before = Snapshot(a);

        Assert.True(before.IsActive);
        Assert.True(before.IsPending("Units", unitId));
        Assert.True(before.IsPending("Sites", siteId));
        Assert.False(before.IsPending("Units", unitId + 1000));
        Assert.False(before.IsPending("NotATable", unitId));
        Assert.True(PendingSyncChanges.CountWaiting(a.Context.ConnectionString, SyncHarness.AdminUsername) >= 2);
        Assert.Equal(waiting, Outbox(a));   // reading changes nothing a run sends

        await h.SyncAsync(a);
        var after = Snapshot(a);

        Assert.False(after.IsPending("Units", unitId));
        Assert.False(after.IsPending("Sites", siteId));
        Assert.Equal(0, PendingSyncChanges.CountWaiting(a.Context.ConnectionString, SyncHarness.AdminUsername));
        Assert.True(before.IsPending("Units", unitId));   // a snapshot keeps what it read until the page takes a new one
    }

    [Fact]
    public async Task Standalone_shows_nothing_pending_even_with_changes_in_the_outbox()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var unitId = h.AddSiteAndUnit(a);
        Assert.True(Outbox(a) > 0);

        var snapshot = Snapshot(a, setUp: false);

        Assert.False(snapshot.IsActive);
        Assert.Same(PendingSyncChanges.None, snapshot);
        Assert.False(snapshot.IsPending("Units", unitId));
        Assert.Empty(snapshot.PendingIds("Units"));
    }

    [Fact]
    public async Task The_watcher_shows_the_badges_again_after_a_run_and_stays_quiet_in_standalone()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var unitId = h.AddSiteAndUnit(a);
        var setUp = true;
        var shown = 0;
        using var watcher = new PendingSyncWatcher(() => shown++, ["Units"], () => Snapshot(a, setUp), action => action());
        watcher.Use(watcher.Load());
        Assert.True(watcher.IsPending("Units", unitId));

        await h.SyncAsync(a);
        PendingSyncChanges.NotifyChanged();

        Assert.True(shown >= 1);
        Assert.False(watcher.IsPending("Units", unitId));

        setUp = false;   // sync switched off: the badges go once, then nothing more to show
        PendingSyncChanges.NotifyChanged();
        Assert.False(watcher.Current.IsActive);
        var afterSwitchOff = shown;
        PendingSyncChanges.NotifyChanged();
        Assert.Equal(afterSwitchOff, shown);
    }

    [Fact]
    public async Task The_sync_flyout_counts_the_changes_waiting_and_none_after_a_run()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        using var flyout = new SyncStatusViewModel(() => Admin, () => a.Context.ConnectionString, (_, _) => true,
            new SyncScheduler(() => null, TimeProvider.System), post: action => action());

        flyout.Refresh();
        Assert.True(flyout.HasWaiting);
        Assert.Equal(flyout.WaitingCount + " changes waiting", flyout.WaitingText);

        await h.SyncAsync(a);
        flyout.Refresh();
        Assert.False(flyout.HasWaiting);
        Assert.Equal(0, flyout.WaitingCount);
    }

    [Fact]
    public async Task The_sync_flyout_counts_nothing_where_the_account_does_not_sync()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        using var flyout = new SyncStatusViewModel(() => Admin, () => a.Context.ConnectionString, (_, _) => false,
            new SyncScheduler(() => null, TimeProvider.System), post: action => action());

        flyout.Refresh();

        Assert.False(flyout.HasWaiting);
    }
}
