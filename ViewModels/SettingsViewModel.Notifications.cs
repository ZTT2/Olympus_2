using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.ViewModels;

/// <summary>Settings › Notifications (administrators and physicists): the daily summary on or off, for this account on this computer.</summary>
public partial class SettingsViewModel
{
    /// <summary>The panel shows for the accounts that have the notification centre.</summary>
    public bool CanUseNotifications => GlobalConfig.currentUser is { CanUsePhysicistApplications: true, UserId: not null };

    private bool _loadingNotifications;

    /// <summary>Daily summary: on unless the account turned it off. Saved at once.</summary>
    [ObservableProperty] private bool _dailySummary = true;

    private void LoadNotificationSettings()
    {
        if (GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        _loadingNotifications = true;
        DailySummary = NotificationCentreViewModel.ReadDailySummarySetting(id);
        _loadingNotifications = false;
    }

    partial void OnDailySummaryChanged(bool value)
    {
        if (_loadingNotifications || GlobalConfig.currentUser is not { CanUsePhysicistApplications: true, UserId: { } id }) return;
        if (NotificationCentreViewModel.SaveDailySummarySetting(id, value))
            NotifyUser("Settings", value ? "The daily summary is on." : "The daily summary is off.");
        else
            NotifyUser("Settings", "The daily summary setting could not be saved.", success: false);
    }
}
