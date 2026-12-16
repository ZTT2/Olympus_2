using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.ViewModels.Compliance;

namespace Olympus_2.ViewModels;

/// <summary>The Compliance page for staff and the Logbook page for trainees (QoL D4). A client account has neither.</summary>
public partial class HomeViewModel
{
    public static bool CanOpenCompliance => GlobalConfig.currentUser is { } user && user.CanUsePhysicistApplications && !ClientAccess.IsClient(user);

    public static bool CanOpenLogbook => GlobalConfig.currentUser is { IsTrainee: true };

    [RelayCommand]
    private void GoToCompliance() => OpenCompliance(null);

    /// <summary>Opens the Compliance page, at the tab with this title when one is given (a notice sends the person there).</summary>
    internal void OpenCompliance(string? tab)
    {
        if (!CanOpenCompliance) return;
        Open<ComplianceViewModel>(ApplicationPageNames.Compliance, ComplianceViewModel.Title, page =>
        {
            if (tab is not null) page.Show(tab);
        });
    }

    [RelayCommand]
    private void GoToLogbook()
    {
        if (!CanOpenLogbook) return;
        Open<LogbookViewModel>(ApplicationPageNames.Logbook, LogbookViewModel.Title, _ => { });
    }
}
