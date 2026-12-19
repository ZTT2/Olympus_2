using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class HomeViewModel
{
    /// <summary>Monitor display patterns (B3.04) from the search box: a quick look at a reading monitor, with nothing to fill.</summary>
    private void OpenMonitorPatterns()
    {
        if (!ClientAccess.CanTest(GlobalConfig.currentUser)) return;
        UnitTabDialogs.Ensure<Views.DisplayPatternsView, DisplayPatternsViewModel>(Dialog);
        Dialog.CreateDialog(new DisplayPatternsViewModel(Dialog)).Dismissible().Show();
    }
}
