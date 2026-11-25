using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Settings › About: radionuclide-data.json, how it was read and its notice (A14-22).</summary>
public partial class SettingsViewModel
{
    public string RadionuclideDataFile => RadionuclideDataService.FilePath;

    /// <summary>"3 entries apply", "Could not be read: nuclear medicine shielding is blocked", …</summary>
    public string RadionuclideDataStatus => RadionuclideDataService.StatusText;

    /// <summary>The block, the nuclides the file now changes and its problems; null when there is nothing to say.</summary>
    public string? RadionuclideDataNotice => RadionuclideDataService.Notice;

    public bool HasRadionuclideDataNotice => RadionuclideDataNotice is not null;

    /// <summary>Re-reads radionuclide-data.json (lifts the block once the file is fixed or removed) and refreshes the row and notice.</summary>
    [RelayCommand]
    private void ReloadRadionuclideData()
    {
        RadionuclideDataService.Reload();
        OnPropertyChanged(nameof(RadionuclideDataStatus));
        OnPropertyChanged(nameof(RadionuclideDataNotice));
        OnPropertyChanged(nameof(HasRadionuclideDataNotice));
    }
}
