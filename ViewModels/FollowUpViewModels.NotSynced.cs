namespace Olympus_2.ViewModels;

/// <summary>The Not synced badge on the inbox's follow-up rows.</summary>
public partial class FollowUpsViewModel
{
    private PendingSyncWatcher? _pendingSyncWatcher;

    /// <summary>The follow-ups not on the sync service yet; read with each reload and after each sync run.</summary>
    private PendingSyncWatcher PendingSync => _pendingSyncWatcher ??= new PendingSyncWatcher(ShowPendingSync, ["TestIssues"]);

    /// <summary>A sync run finished: the follow-ups are read again; what was typed and not saved yet stays.</summary>
    private void ShowPendingSync() => Reload(keepEdits: true);
}
