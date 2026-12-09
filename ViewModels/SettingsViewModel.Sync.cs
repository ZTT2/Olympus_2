using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Multi-user sync (3b W4b): an account that isn't an administrator connects itself to the sync service, syncs now,
/// sees its devices and disconnects, with the same view and view model as Admin › Multi-user Sync. Each account syncs as itself
/// (D190, D192) and only administrators can open Administration, so without this a physicist's computer could never sync. Set Up
/// Server, the address and the first sync stay an administrator's (the view hides or locks them).
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>
    /// The section shows: the signed-in account is not an administrator (physicist, trainee or client). Each account's changes
    /// wait for its own run (D192), so every account that works here must be able to connect; the service decides what it may do.
    /// </summary>
    public bool CanUseMultiUserSync { get; }

    /// <summary>The section's view model (null for administrators, who use Administration › Multi-user Sync, and with nobody signed in).</summary>
    public MultiUserSyncViewModel? MultiUserSync { get; private set; }

    private void LoadMultiUserSync()
    {
        if (GlobalConfig.currentUser is not { IsAdministrator: false }) return;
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
        OnPropertyChanged(nameof(MultiUserSync));
    }
}
