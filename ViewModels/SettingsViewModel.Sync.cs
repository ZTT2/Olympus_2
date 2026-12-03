using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Multi-user sync (3b W4b): a physicist connects their own account to the sync service, syncs now, sees their devices
/// and disconnects, with the same view and view model as Admin › Multi-user Sync. Each account syncs as itself (D179) and only
/// administrators can open Administration, so without this a physicist's computer could never sync. Set Up Server and the first
/// sync stay an administrator's (the view hides them).
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The section shows: the signed-in account is a physicist.</summary>
    public bool CanUseMultiUserSync => MultiUserSync is not null;

    /// <summary>The section's view model (null for everyone else; administrators use Administration › Multi-user Sync).</summary>
    public MultiUserSyncViewModel? MultiUserSync { get; private set; }

    private void LoadMultiUserSync()
    {
        if (GlobalConfig.currentUser?.AccessLevel != AccessLevels.Physicist) return;
        MultiUserSync = new MultiUserSyncViewModel((title, message, success) => NotifyUser(title, message, success));
        // Use This Version replaces another computer's version: asked first, with the page's dialog.
        MultiUserSync.UseConfirm((title, message, action, yes) => SimulationDialog.CreateDialog(title, message)
            .WithPrimaryButton(action, () =>
                {
                    SimulationDialog.Close(true);
                    yes();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => SimulationDialog.Close(false))
            .Dismissible()
            .Show());
        MultiUserSync.Load();
    }
}
