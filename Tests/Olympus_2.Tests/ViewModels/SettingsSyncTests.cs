using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Settings › Multi-user sync (3b W4b, D192): every account but an administrator connects its own account there, because only
/// administrators can open Administration and each account's changes wait for its own run; an administrator keeps it in
/// Administration › Multi-user Sync.
/// </summary>
public sealed class SettingsSyncTests
{
    [AvaloniaFact]
    public void Every_account_but_an_administrator_gets_multi_user_sync_in_Settings()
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
        // A client's changes wait for its own run too (D192), so it connects here as well.
        using (var client = new SettingsViewModel()) Assert.True(client.CanUseMultiUserSync);

        GlobalConfig.currentUser = new User { UserId = 98, Username = "dana", AccessLevel = AccessLevels.Physicist };
        using var physicist = new SettingsViewModel();
        physicist.ShowSection(SettingsViewModel.SyncSection);   // the section is read when it is first shown (SET-06)
        Assert.True(physicist.CanUseMultiUserSync);
        Assert.False(physicist.MultiUserSync!.IsAdministrator);
        Assert.True(physicist.MultiUserSync.IsNotConnected);
    }
}
