using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One choice of Administration › Data › Idle Lock: Off, or a number of minutes.</summary>
public sealed record IdleLockChoice(int? Minutes)
{
    public string Label => Minutes is { } m ? $"After {m} minutes" : "Off";

    public override string ToString() => Label;
}

/// <summary>Administration › Data › Idle Lock (D226): how long this computer may sit without input before Olympus locks.</summary>
public partial class AdminViewModel
{
    public IReadOnlyList<IdleLockChoice> IdleLockChoices { get; } = IdleLock.Choices.Select(m => new IdleLockChoice(m)).ToList();

    [ObservableProperty] private IdleLockChoice? _selectedIdleLockChoice;

    private bool _loadingIdleLock;

    private void LoadIdleLock()
    {
        _ = Loading.Run("the idle lock setting", IdleLock.ReadSetting, minutes =>
        {
            _loadingIdleLock = true;
            try
            {
                SelectedIdleLockChoice = IdleLockChoices.FirstOrDefault(c => c.Minutes == minutes)
                                         ?? IdleLockChoices.First(c => c.Minutes == IdleLock.DefaultMinutes);
            }
            finally
            {
                _loadingIdleLock = false;
            }
        });
    }

    // A new choice is saved at once, as the test intervals are.
    partial void OnSelectedIdleLockChoiceChanged(IdleLockChoice? value)
    {
        if (_loadingIdleLock || value is null) return;
        _ = Try("Idle lock", () => IdleLock.SaveSetting(value.Minutes),
            value.Minutes is { } m ? $"Olympus on this computer locks after {m} minutes without use." : "The idle lock is off on this computer.",
            "Could not save the idle lock setting.");
    }
}
