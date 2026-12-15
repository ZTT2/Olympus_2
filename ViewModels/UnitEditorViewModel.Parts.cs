using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>The unit editor's detector and X-ray tube serials (Q13): typed here, or written by Update Unit when images show a new one.</summary>
public partial class UnitEditorViewModel
{
    [ObservableProperty] private string? _detectorSerial;
    [ObservableProperty] private string? _tubeSerial;
}
