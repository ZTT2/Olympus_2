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
            // A client account's notifications all open the Messages page (item 30, D???).
            if (CanOpenPhysicistApplications) OpenDashboardDestination(destination);
            else if (destination.Page == Data.ApplicationPageNames.Messages) OpenMessages(destination.ConversationKey);
        };
        // The sync status indicator's conflict count is the notification centre's: a change rebuilds its list.
        SyncStatus.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SyncStatusViewModel.ConflictCount)) centre.SyncConflictsChanged();
            // A sync run that worked may have brought other computers' records (SHL-03): the bell reads again.
            else if (e.PropertyName == nameof(SyncStatusViewModel.LastSynced) && centre.IsAvailable) _ = centre.RefreshAsync();
        };
        return centre;
    }
}
