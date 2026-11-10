using System;
using System.Threading.Tasks;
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

/// <summary>One card on the suite home; <see cref="SuiteHomeViewModel.Update"/> sets its summary and tone from the open draft.</summary>
public sealed partial class SuiteHomeCardViewModel : ObservableObject
{
    /// <summary>Opens a screen through the page's leave check; set by the page.</summary>
    public Func<SuiteScreen, Task>? Navigate { get; set; }

    [ObservableProperty] private string _title = string.Empty;

    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>The screen the card's Open button shows.</summary>
    [ObservableProperty] private SuiteScreen _screen;

    [ObservableProperty] private string _iconName = string.Empty;

    [ObservableProperty] private SuiteHomeTone _tone;

    /// <summary>False when the card is disabled (Input Pages until P6).</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OpenCommand))] private bool _isAvailable = true;

    /// <summary>The text shown on a disabled card, e.g. "Coming with input pages".</summary>
    [ObservableProperty] private string _unavailableText = string.Empty;

    private bool CanOpen() => IsAvailable;

    /// <summary>Opens the card's screen.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task Open() => Navigate is { } go ? go(Screen) : Task.CompletedTask;
}
