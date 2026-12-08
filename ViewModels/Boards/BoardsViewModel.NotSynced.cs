namespace Olympus_2.ViewModels.Boards;

/// <summary>The Not synced badge on task cards (a board and My tasks).</summary>
public partial class BoardsViewModel
{
    private PendingSyncWatcher? _pendingSyncWatcher;

    /// <summary>The tasks not on the sync service yet; read with each load of a board and after each sync run.</summary>
    private PendingSyncWatcher PendingSync => _pendingSyncWatcher ??= new PendingSyncWatcher(ShowPendingSync, ["CalendarTasks"]);

    /// <summary>A sync run finished: the shown task cards are built again from the tasks already read.</summary>
    private void ShowPendingSync()
    {
        if (SelectedTab?.Kind is BoardTabKind.Board or BoardTabKind.MyTasks) ShowTasks();
    }
}
