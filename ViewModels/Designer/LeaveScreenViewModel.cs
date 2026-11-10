using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>The leave check prompt: the question and the user's choice. The commands do nothing yet (task 5.4).</summary>
public sealed partial class LeaveScreenViewModel : ObservableObject
{
    /// <summary>The question the prompt asks, naming the screen being left.</summary>
    [ObservableProperty] private string _prompt = string.Empty;

    /// <summary>The choice the user made, or null while the prompt is open.</summary>
    [ObservableProperty] private LeaveChoice? _result;

    /// <summary>Saves the pending edits, then leaves. Does nothing yet.</summary>
    [RelayCommand]
    private void Save()
    {
    }

    /// <summary>Restores the baseline, then leaves. Does nothing yet.</summary>
    [RelayCommand]
    private void Discard()
    {
    }

    /// <summary>Keeps the screen and the pending edits. Does nothing yet.</summary>
    [RelayCommand]
    private void Stay()
    {
    }
}
