using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.ViewModels;

/// <summary>The header's notification centre (the bell) and its daily summary.</summary>
public partial class HomeViewModel
{
    /// <summary>
    /// The bell in the header and its flyout (administrators and physicists). Its Open goes where a Dashboard worklist row's
    /// Open goes (<see cref="OpenDashboardDestination"/>); the sync conflicts row asks the view to show the sync status flyout.
    /// </summary>
    public NotificationCentreViewModel NotificationCentre { get; }

    private NotificationCentreViewModel CreateNotificationCentre()
    {
        var centre = new NotificationCentreViewModel(syncConflicts: () => SyncStatus.ConflictCount);
        centre.OpenRequested += destination =>
        {
            if (CanOpenPhysicistApplications) OpenDashboardDestination(destination);
        };
        // The sync status indicator's conflict count is the notification centre's: a change rebuilds its list.
        SyncStatus.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SyncStatusViewModel.ConflictCount)) centre.SyncConflictsChanged();
        };
        return centre;
    }
}
