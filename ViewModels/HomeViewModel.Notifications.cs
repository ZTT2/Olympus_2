using System;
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

    /// <summary>The practice notice bar (Q83): read at each page change, which includes a sign-in.</summary>
    public PracticeNoticeBannerViewModel NoticeBanner { get; } = new();

    /// <summary>
    /// The checks that follow a sign-in or a page change: the practice notice bar, and (once per run and account) the visit reminders that are due (Q65) and the send-later items
    /// that came due while Olympus was closed, on a computer with no sync service (Q34).
    /// </summary>
    private void RefreshSignInExtras()
    {
        NoticeBanner.Refresh();
        if (Data.GlobalConfig.currentUser is { UserId: { } sender })
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (!Models.ScheduledSends.FirstCheck(sender)) return;
                    Models.ScheduledSends.RunDue(sender, DateTime.Now);
                    Models.VisitReminders.SendDue(DateTime.Now);
                    Models.ExportSchedules.RunDue(sender, DateTime.Now);
                }
                catch (Microsoft.Data.Sqlite.SqliteException)
                {
                    // Tried again at the next start.
                }
            });
    }

    private NotificationCentreViewModel CreateNotificationCentre()
    {
        var centre = new NotificationCentreViewModel(syncConflicts: () => SyncStatus.ConflictCount);
        centre.OpenRequested += destination =>
        {
            // A client account's notifications all open the Messages page (item 30, D309).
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
