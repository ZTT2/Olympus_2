using Avalonia.Controls;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The Not synced badge in the test equipment list's Status cell.</summary>
public partial class TestEquipmentViewModel
{
    private PendingSyncWatcher? _pendingSyncWatcher;

    /// <summary>The instruments not on the sync service yet; read with each refresh and after each sync run.</summary>
    private PendingSyncWatcher PendingSync => _pendingSyncWatcher ??= new PendingSyncWatcher(Refresh, ["TestInstruments"]);

    /// <summary>True when the instrument has a change not sent to the sync service yet.</summary>
    public bool IsNotSynced(TestInstrument instrument) => PendingSync.IsPending("TestInstruments", instrument.Id);

    /// <summary>The Status cell: the calibration chip, then the Not synced badge while the instrument has a change not sent yet.</summary>
    private Control StatusCell(TestInstrument instrument) =>
        NotSyncedBadge.Cell(StatusBadgeCell.Create(instrument.StatusText, StatusBadgeClass(instrument)), IsNotSynced(instrument));
}
