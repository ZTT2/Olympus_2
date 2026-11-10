using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>How a suite home card is drawn: plain, needs attention, or blocked.</summary>
public enum SuiteHomeTone
{
    None,
    Attention,
    Blocked
}

/// <summary>One card on the suite home. Its contents are set when the home is built from the open draft (task 5.4).</summary>
public sealed partial class SuiteHomeCardViewModel : ObservableObject
{
    [ObservableProperty] private string _title = string.Empty;

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>The screen the card's Open button shows.</summary>
    [ObservableProperty] private SuiteScreen _screen;

    [ObservableProperty] private string _iconName = string.Empty;

    [ObservableProperty] private SuiteHomeTone _tone;

    /// <summary>False when the card is disabled (Input Pages until P6).</summary>
    [ObservableProperty] private bool _isAvailable;

    /// <summary>The text shown on a disabled card, e.g. "Coming with input pages".</summary>
    [ObservableProperty] private string _unavailableText = string.Empty;

    /// <summary>Opens the card's screen. Does nothing yet.</summary>
    [RelayCommand]
    private void Open()
    {
    }
}
