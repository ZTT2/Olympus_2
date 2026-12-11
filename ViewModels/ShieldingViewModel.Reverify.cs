using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

/// <summary>Re-verify failed barriers only (SHD.10).</summary>
public partial class ShieldingViewModel
{
    /// <summary>
    /// Opens a new draft verification copied from the chosen failed one: passing barriers keep their readings, failed barriers
    /// are reopened. Nothing is saved until the editor saves.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUseVerification))]
    private void ReverifyFailed(VerificationListRow? row)
    {
        Choose(row);
        if (GlobalConfig.currentUser is { } user && !ClientAccess.CanEdit(user)) return;
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        ShieldingVerification? earlier = null;
        if (!Try("Shielding verification", () => earlier = ShieldingVerificationManager.Get(id), failure: "Could not load the verification.")
            || earlier is null) return;
        if (ShieldingReverification.FailedKeys(earlier).Count == 0)
        {
            NotifyUser("Shielding verification", "No barrier failed in this survey: nothing to re-verify.", false);
            return;
        }

        OpenVerificationEditor(site, unit, design, ShieldingReverification.From(earlier, DateTime.Today));
    }
}
