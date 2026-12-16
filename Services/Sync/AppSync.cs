using System;
using System.Threading.Tasks;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The app's one <see cref="SyncScheduler"/> and its hooks (design OLY-19 §11.1, D167): started with the background work,
/// cancelled on sign-out and before a database restore, given a final run on exit. Idle until Stage 3b: no sync service is
/// set up yet, so <see cref="ContextFactory"/> answers null and nothing runs. 3b sets the factory from Admin › Multi-user sync
/// (the signed-in account, the device token store, the database's connection string and <c>DatabaseEncryption.IsEncrypted</c>).
/// </summary>
public static class AppSync
{
    /// <summary>Builds the context of the next run, or null while sync is not set up or nobody is signed in.</summary>
    public static Func<SyncContext?> ContextFactory { get; set; } = () => null;

    public static SyncScheduler Scheduler { get; } = new(NextContext, TimeProvider.System);

    /// <summary>The context of the next scheduled run; none while a join is replacing the database (<see cref="SyncJoining.IsJoining"/>).</summary>
    internal static SyncContext? NextContext() => SyncJoining.IsJoining ? null : ContextFactory();

    public static void Start() => Scheduler.Start();

    /// <summary>
    /// Raised (on the caller's thread) after this installation's sync set-up or its conflicts may have changed outside a run:
    /// connected, disconnected, founded or joined, a conflict kept or settled. The sidebar's status indicator reads them again.
    /// </summary>
    public static event Action? StatusChanged;

    public static void NotifyStatusChanged() => StatusChanged?.Invoke();

    /// <summary>Sign-out, a restore: the run in progress stops (at most <see cref="SyncScheduler.CancelWait"/>); the schedule goes on.</summary>
    public static void CancelRun() => Wait(Scheduler.CancelAsync(), SyncScheduler.CancelWait, "cancel");

    /// <summary>Exit: the schedule stops after one final run, at most <see cref="SyncScheduler.ExitBudget"/>.</summary>
    public static void StopForExit() => Wait(Scheduler.StopAsync(finalRun: true), SyncScheduler.ExitBudget + TimeSpan.FromSeconds(5), "exit");

    private static void Wait(Task task, TimeSpan limit, string what)
    {
        try
        {
            if (!task.Wait(limit)) LogService.Info($"Sync {what}: the run did not stop in time; its changes stay in the outbox");
        }
        catch (AggregateException e)
        {
            LogService.Error($"Sync {what} failed", e.InnerException ?? e);
        }
    }
}
