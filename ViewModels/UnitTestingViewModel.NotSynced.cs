using Avalonia.Controls;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The Not synced badge in the Test Results table's Result cell.</summary>
public partial class UnitTestingViewModel
{
    private PendingSyncWatcher? _pendingSyncWatcher;

    /// <summary>The unit's tests not on the sync service yet; read with each load of the list and after each sync run.</summary>
    private PendingSyncWatcher PendingSync => _pendingSyncWatcher ??= new PendingSyncWatcher(ShowPendingSync, ["TestSessions"]);

    /// <summary>True when the test has a change not sent to the sync service yet.</summary>
    public bool IsNotSynced(TestSession session) => PendingSync.IsPending("TestSessions", session.Id);

    /// <summary>The Result cell: the result chip, then the Not synced badge while the test has a change not sent yet.</summary>
    private Control ResultCell(TestSession session) => NotSyncedBadge.Cell(ResultChip(session), IsNotSynced(session));

    /// <summary>A sync run finished: the list is read again (the selected test stays selected).</summary>
    private void ShowPendingSync()
    {
        if (_unit is null) return;
        _reselectSessionId ??= SelectedSession?.Id;
        LoadSessions();
    }
}
