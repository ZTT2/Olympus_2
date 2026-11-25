using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The Shielding page's radionuclide-data.json notice (A14-22), shown while a nuclear medicine design is selected.</summary>
public partial class ShieldingViewModel
{
    /// <summary>The block, the nuclides the file now changes and its problems; null when there is nothing to say or no NM design is selected.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowRadionuclideDataNotice))]
    private string? _radionuclideDataNotice;

    public bool ShowRadionuclideDataNotice => RadionuclideDataNotice is not null;

    /// <summary>Follows the selected design: the notice concerns nuclear medicine designs only.</summary>
    private void RefreshRadionuclideDataNotice() =>
        RadionuclideDataNotice = SelectedDesign is { IsNm: true } ? RadionuclideDataService.Notice : null;
}
