using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Starting a wait timer from the testing dialog (Q56). The timers themselves live in <see cref="WaitTimers"/>, so they outlast the dialog.</summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The lengths offered as one click.</summary>
    public IReadOnlyList<string> WaitTimerPresets { get; } = ["30 s", "1 min", "2 min", "5 min", "10 min"];

    /// <summary>What the timer is for ("Film development"); empty means "Timer".</summary>
    [ObservableProperty] private string _waitTimerName = "";

    /// <summary>How long: "5" (minutes), "90 s", "1:30", "1.5 h".</summary>
    [ObservableProperty] private string _waitTimerLength = "";

    /// <summary>Why the timer did not start, or empty.</summary>
    [ObservableProperty] private string _waitTimerProblem = "";

    /// <summary>Starts the timer with the name and length typed.</summary>
    [RelayCommand]
    private void StartWaitTimer()
    {
        if (WaitDuration.TryParse(WaitTimerLength) is not { } length)
        {
            WaitTimerProblem = "Type a length such as 5, 90 s or 1:30.";
            return;
        }

        var name = string.IsNullOrWhiteSpace(WaitTimerName) ? SelectedGroup?.Name ?? "Timer" : WaitTimerName;
        if (Services.WaitTimers.Current.Start(name, length) is null)
        {
            WaitTimerProblem = $"A timer can run up to 24 hours, and {Services.WaitTimers.MaxTimers} at a time.";
            return;
        }

        WaitTimerProblem = "";
        ValidationMessage = $"Timer started: {name}, {WaitDuration.Format(length)}. It keeps running on other pages.";
    }

    /// <summary>Starts a timer of a preset length ("2 min") with the name typed.</summary>
    [RelayCommand]
    private void StartPresetWaitTimer(string? length)
    {
        WaitTimerLength = length ?? "";
        StartWaitTimer();
    }
}
