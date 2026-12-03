using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;

namespace Olympus.Sync.Tests;

/// <summary>
/// The sidebar's sync status indicator (3b W4; OLY-19 §11.3, §8.6) on a real installation: hidden unless the signed-in account
/// syncs here, the state from the last run (kept in <c>SyncState</c> across restarts), <i>Syncing…</i> while a run goes, and the
/// conflict count: a physicist's own (<c>SyncConflicts.Account</c>), an administrator's all.
/// </summary>
public sealed class SyncStatusTests
{
    private static readonly User Admin = new() { UserId = 1, Username = SyncHarness.AdminUsername, AccessLevel = AccessLevels.Administrator };
    private static readonly User Dana = new() { UserId = 2, Username = "dana", AccessLevel = AccessLevels.Physicist };

    private static SyncStatusViewModel Indicator(Installation at, User user, SyncScheduler? scheduler = null, bool setUp = true) =>
        new(() => user, () => at.Context.ConnectionString, (_, _) => setUp,
            scheduler ?? new SyncScheduler(() => null, TimeProvider.System), post: action => action());

    private static void SetState(Installation at, string key, string? value)
    {
        using var connection = Db.Open(at.Context.ConnectionString);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, key, value);
        transaction.Commit();
    }

    private static void AddConflict(Installation at, string kind, string? account, bool dismissed = false)
    {
        using var connection = Db.Open(at.Context.ConnectionString);
        Db.Execute(connection, """
                               INSERT INTO SyncConflicts (Uid, TableName, RowUid, Kind, Reason, CreatedAt, Dismissed, Account)
                               VALUES ($id, 'Units', $u, $k, 'a test conflict', '2026-12-03T10:00:00.0000000Z', $d, $a)
                               """,
            ("$id", SyncUid.New()), ("$u", SyncUid.New()), ("$k", kind), ("$d", dismissed ? 1 : 0), ("$a", account));
    }

    [Fact]
    public async Task It_is_hidden_while_the_signed_in_account_does_not_sync_here()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        AddConflict(a, "lost", SyncHarness.AdminUsername);
        using var indicator = Indicator(a, Admin, setUp: false);

        indicator.Refresh();

        Assert.False(indicator.IsVisible);
        Assert.Equal(0, indicator.ConflictCount);
    }

    [Fact]
    public async Task After_a_run_that_worked_it_says_synced_with_the_time()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        using var indicator = Indicator(a, Admin);
        indicator.Refresh();
        Assert.Equal(SyncIndicatorState.NotSyncedYet, indicator.State);

        await h.SyncAsync(a);
        indicator.Refresh();

        Assert.True(indicator.IsVisible);
        Assert.Equal(SyncIndicatorState.Synced, indicator.State);
        Assert.StartsWith("Synced ", indicator.Label);
        Assert.True(indicator.IsPassTone);
        Assert.StartsWith("Last synced ", indicator.Details);
    }

    [Fact]
    public async Task An_unreachable_service_reads_offline_and_another_error_a_sync_problem_also_after_a_restart()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        await h.SyncAsync(a);
        using var indicator = Indicator(a, Admin);

        SetState(a, SyncEngine.LastErrorKey, SyncEngine.OfflineMessage);
        indicator.Refresh();
        Assert.Equal(SyncIndicatorState.Offline, indicator.State);
        Assert.Equal("Offline", indicator.Label);
        Assert.True(indicator.IsWarningTone);
        Assert.Contains("Last synced ", indicator.Details);

        SetState(a, SyncEngine.LastErrorKey, "Update Olympus to 3.0.0 or later to sync; work on this computer goes on.");
        indicator.Refresh();
        Assert.Equal(SyncIndicatorState.Problem, indicator.State);
        Assert.Equal("Sync problem", indicator.Label);
        Assert.True(indicator.IsFailTone);
        Assert.StartsWith("Update Olympus to 3.0.0", indicator.Details);
    }

    [Fact]
    public async Task It_says_syncing_while_a_run_goes_and_the_result_when_it_ends()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var release = new TaskCompletionSource<SyncRunResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scheduler = new SyncScheduler(() => a.Context, TimeProvider.System, (_, _) => release.Task);
        using var indicator = Indicator(a, Admin, scheduler);
        indicator.Refresh();

        var run = scheduler.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(SyncIndicatorState.Syncing, indicator.State);
        Assert.Equal("Syncing…", indicator.Label);
        Assert.True(indicator.IsInfoTone);
        Assert.False(indicator.SyncNowCommand.CanExecute(null));

        SetState(a, SyncEngine.LastErrorKey, SyncEngine.OfflineMessage);   // what the engine leaves after an unreachable service
        release.SetResult(new SyncRunResult(0, 0, 0, SyncEngine.OfflineMessage, SyncEngine.OfflineCode));
        await run;

        Assert.Equal(SyncIndicatorState.Offline, indicator.State);
        Assert.True(indicator.SyncNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_physicist_counts_only_their_own_conflicts_and_an_administrator_every_one()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        AddConflict(a, "lost", "dana");
        AddConflict(a, "lost", "dana", dismissed: true);
        AddConflict(a, "rejected", SyncHarness.AdminUsername);
        AddConflict(a, "invalid", account: null);   // a pulled change that could not be read, and rows from before 3b: no account

        using var physicist = Indicator(a, Dana);
        physicist.ShowDetailsCommand.Execute(null);
        Assert.Equal(1, physicist.ConflictCount);
        Assert.Equal("Not synced yet · 1 conflict", physicist.Label);
        Assert.Equal("Your conflicts", physicist.ConflictsHeading);
        var row = Assert.Single(physicist.Conflicts);
        Assert.Equal("Unit", row.Title);
        Assert.Equal("Lost", row.KindLabel);
        Assert.True(physicist.HasConflictRows);

        using var admin = Indicator(a, Admin);
        admin.ShowDetailsCommand.Execute(null);
        Assert.Equal(3, admin.ConflictCount);
        Assert.Equal("Conflicts on this computer", admin.ConflictsHeading);
        Assert.Equal(3, admin.Conflicts.Count);

        Assert.Equal(0, SyncConflictList.CountFor(a.Context.ConnectionString, username: null, isAdministrator: false));
    }

    [Fact]
    public async Task A_database_from_before_the_account_column_gets_it()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        using var connection = Db.Open(a.Context.ConnectionString);
        Db.Execute(connection, "ALTER TABLE SyncConflicts DROP COLUMN Account");
        Assert.Equal(0, SyncConflictList.CountFor(a.Context.ConnectionString, null, isAdministrator: true));   // unreadable: none, no error

        SyncStore.EnsureSchema(connection);

        Assert.True(Db.HasColumn(connection, "SyncConflicts", "Account"));
    }
}
