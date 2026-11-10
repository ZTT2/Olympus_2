using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>The leave check prompt: the question and the user's choice (Save, Discard or Stay).</summary>
public sealed partial class LeaveScreenViewModel : ObservableObject
{
    private readonly Action<LeaveChoice>? _chosen;

    /// <summary>Creates the prompt with no listener (the view's design-time and registration use).</summary>
    public LeaveScreenViewModel()
    {
    }

    /// <summary>Creates the prompt; <paramref name="chosen"/> runs once with the user's choice.</summary>
    /// <param name="prompt">The question, naming the screen being left.</param>
    /// <param name="chosen">Called with the choice.</param>
    public LeaveScreenViewModel(string prompt, Action<LeaveChoice> chosen)
    {
        _prompt = prompt;
        _chosen = chosen;
    }

    /// <summary>The question the prompt asks, naming the screen being left.</summary>
    [ObservableProperty] private string _prompt = string.Empty;

    /// <summary>The choice the user made, or null while the prompt is open.</summary>
    [ObservableProperty] private LeaveChoice? _result;

    private void Choose(LeaveChoice choice)
    {
        if (Result is not null) return;
        Result = choice;
        _chosen?.Invoke(choice);
    }

    /// <summary>Saves the pending edits, then leaves.</summary>
    [RelayCommand]
    private void Save() => Choose(LeaveChoice.Save);

    /// <summary>Restores the baseline, then leaves.</summary>
    [RelayCommand]
    private void Discard() => Choose(LeaveChoice.Discard);

    /// <summary>Keeps the screen and the pending edits.</summary>
    [RelayCommand]
    private void Stay() => Choose(LeaveChoice.Stay);
}
