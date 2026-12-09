using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Notifications;

/// <summary>Settings › Notifications › Daily summary: per account on this computer, for administrators and physicists.</summary>
public class DailySummarySettingTests
{
    [AvaloniaFact]
    public void Daily_summary_is_on_by_default_saved_per_account_and_hidden_from_clients()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var admin = GlobalConfig.currentUser!;
            var settings = Notifications();
            Assert.True(settings.CanUseNotifications);
            Assert.True(settings.DailySummary);

            settings.DailySummary = false;
            Assert.False(NotificationStateStore.Default.Load(admin.UserId!.Value).DailySummary);
            Assert.False(Notifications().DailySummary);
            settings.DailySummary = true;

            var client = TestUsers.AddAccount("notify.client", AccessLevels.Client);
            GlobalConfig.currentUser = client;
            Assert.False(new SettingsViewModel().CanUseNotifications);
        }
    }

    /// <summary>Settings with its Notifications section shown (each section is read when first shown).</summary>
    private static SettingsViewModel Notifications()
    {
        var settings = new SettingsViewModel();
        settings.ShowSection(SettingsViewModel.NotificationsSection);
        return settings;
    }
}
