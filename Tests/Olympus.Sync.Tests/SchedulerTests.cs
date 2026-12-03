using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// When the engine runs and how it stops (design OLY-19 §11.1, §16.4 cancellation; D167): one run at a time, back-off after
/// failures, and a cancelled run (sign-out, restore, a change of data folder, exit) leaves no partial batch, so the next run
/// completes.
/// </summary>
public sealed class SchedulerTests
{
    private static void EditUnit(SyncHarness h, Installation at, string serial, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(h.UnitId(at, serial))!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    [Fact]
    public async Task A_run_cancelled_while_its_push_is_out_leaves_no_partial_batch_and_the_next_run_completes()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        var scheduler = new SyncScheduler(() => a.Context, h.Time);
        EditUnit(h, a, "SN-1", "pushed after the cancel");
        Task<bool>? cancelled = null;
        a.Interceptor.BeforePush = () =>
        {
            cancelled = scheduler.CancelAsync();   // sign-out while the batch is on its way
            return Task.CompletedTask;
        };

        var first = await scheduler.RunOnceAsync(TestContext.Current.CancellationToken);

        Assert.Equal("cancelled", first!.ErrorCode);
        Assert.True(await cancelled!);
        Assert.Equal(1, Count(a, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = 'Units'"));
        Assert.DoesNotContain("pushed after the cancel", h.Service<Olympus.SyncService.Data.IRowStore>().Find(Scalar(a, "SELECT Uid FROM Units")!)!.Payload);

        var second = await scheduler.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.True(second!.Succeeded, second.Error);
        await h.SyncAsync(b);
        Assert.Equal("pushed after the cancel", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
        Projection.AssertConverged(a, b, "Sites", "Units");
    }

    [Fact]
    public async Task A_run_cancelled_while_applying_a_pull_keeps_its_cursor_and_the_next_run_completes()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var site = h.AddSite(a, "North");
        for (var i = 0; i < 30; i++) h.AddUnit(a, site, $"SN-{i}");
        await h.SyncAsync(a);
        var cursor = Scalar(b, "SELECT Value FROM SyncState WHERE Key = 'LastPulledSeq'");
        var scheduler = new SyncScheduler(() => b.Context, h.Time);
        Task<bool>? cancelled = null;
        b.Interceptor.AfterResponse = (request, _) =>
        {
            if (request.RequestUri?.AbsolutePath == "/sync/pull") cancelled ??= scheduler.CancelAsync();   // a restore starts
            return Task.CompletedTask;
        };

        Assert.Equal("cancelled", (await scheduler.RunOnceAsync(TestContext.Current.CancellationToken))!.ErrorCode);
        Assert.True(await cancelled!);
        Assert.Equal(cursor, Scalar(b, "SELECT Value FROM SyncState WHERE Key = 'LastPulledSeq'"));

        b.Interceptor.AfterResponse = null;
        Assert.True((await scheduler.RunOnceAsync(TestContext.Current.CancellationToken))!.Succeeded);
        Assert.Equal(30, Count(b, "SELECT COUNT(*) FROM Units"));
        Projection.AssertConverged(a, b, "Sites", "Units");
    }

    [Fact]
    public async Task Failed_runs_wait_twice_as_long_each_time_up_to_an_hour_and_a_success_resets_the_wait()
    {
        var outcomes = new Queue<SyncRunResult>(
            Enumerable.Repeat(new SyncRunResult(0, 0, 0, "offline", "offline"), 6).Append(new SyncRunResult(1, 1, 0)));
        var context = new SyncContext("", "", new HttpClient(), new MemoryTokenStore(), true, AccessLevels.Administrator, "99.0.0",
            NoSyncNotifier.Instance, TimeProvider.System, new ListLog(), TimeSpan.Zero);
        var scheduler = new SyncScheduler(() => context, TimeProvider.System, (_, _) => Task.FromResult(outcomes.Dequeue()));

        var waits = new List<TimeSpan>();
        for (var i = 0; i < 7; i++)
        {
            await scheduler.RunOnceAsync(TestContext.Current.CancellationToken);
            waits.Add(scheduler.NextDelay);
        }

        Assert.Equal(new[] { 10, 20, 40, 60, 60, 60, 5 }, waits.Select(w => (int)w.TotalMinutes));
    }

    [Fact]
    public async Task Nothing_runs_while_sync_is_not_set_up()
    {
        var runs = 0;
        var scheduler = new SyncScheduler(() => null, TimeProvider.System, (_, _) =>
        {
            runs++;
            return Task.FromResult(new SyncRunResult(0, 0, 0));
        });

        Assert.Null(await scheduler.RunOnceAsync(TestContext.Current.CancellationToken));
        scheduler.Start();
        scheduler.RequestRun();
        await scheduler.StopAsync(finalRun: true);

        Assert.Equal(0, runs);
    }

    [Fact]
    public async Task Exit_pushes_the_last_changes_in_a_final_run()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        var scheduler = new SyncScheduler(() => a.Context, h.Time);
        EditUnit(h, a, "SN-1", "saved just before exit");

        await scheduler.StopAsync(finalRun: true);

        await h.SyncAsync(b);
        Assert.Equal("saved just before exit", Scalar(b, "SELECT Notes FROM Units WHERE SerialNumber = 'SN-1'"));
    }
}
