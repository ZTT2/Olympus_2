using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>Collapsible left outline rail state for the Tests tab in the Test Session Editor.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>Whether the left outline rail (Data Entry and test sections) is shown.</summary>
    [ObservableProperty] private bool _isOutlineOpen = true;

    /// <summary>Shows or hides the left outline rail on the Tests tab.</summary>
    [RelayCommand]
    private void ToggleOutline() => IsOutlineOpen = !IsOutlineOpen;
}
