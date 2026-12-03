using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Settings › Multi-user sync (3b W4b): a physicist connects their own account there, because only administrators can open
/// Administration; an administrator keeps it in Administration › Multi-user Sync, and nobody else sees it.
/// </summary>
public sealed class SettingsSyncTests
{
    [AvaloniaFact]
    public void Only_a_physicist_gets_multi_user_sync_in_Settings()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().First(u => u.Username == "Admin");
        using (var admin = new SettingsViewModel())
        {
            Assert.False(admin.CanUseMultiUserSync);
            Assert.Null(admin.MultiUserSync);
        }

        GlobalConfig.currentUser = new User { UserId = 99, Username = "client", AccessLevel = AccessLevels.Client };
        using (var client = new SettingsViewModel()) Assert.False(client.CanUseMultiUserSync);

        GlobalConfig.currentUser = new User { UserId = 98, Username = "dana", AccessLevel = AccessLevels.Physicist };
        using var physicist = new SettingsViewModel();
        Assert.True(physicist.CanUseMultiUserSync);
        Assert.False(physicist.MultiUserSync!.IsAdministrator);
        Assert.True(physicist.MultiUserSync.IsNotConnected);
    }
}
