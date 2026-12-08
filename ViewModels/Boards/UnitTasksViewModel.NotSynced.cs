namespace Olympus_2.ViewModels.Boards;

/// <summary>The Not synced badge on the unit's task cards.</summary>
public sealed partial class UnitTasksViewModel
{
    private PendingSyncWatcher? _pendingSyncWatcher;

    /// <summary>The tasks not on the sync service yet; read with each read of the unit's tasks and after each sync run.</summary>
    private PendingSyncWatcher PendingSync => _pendingSyncWatcher ??= new PendingSyncWatcher(ShowPendingSync, ["CalendarTasks"]);

    /// <summary>A sync run finished: the unit's tasks are read again.</summary>
    private void ShowPendingSync()
    {
        if (IsLoaded) Read();
    }
}
