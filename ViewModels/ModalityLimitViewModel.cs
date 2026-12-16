using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Sync.Contracts;

namespace Olympus_2.ViewModels;

/// <summary>A modality to tick for a limited client account (Q77).</summary>
public sealed partial class ModalityChoice(string name, bool isSelected) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] private bool _isSelected = isSelected;
}

/// <summary>
/// Which modalities a client account sees at its sites (Q77): every one, or the ticked ones. Used by the account editor and Invite a Client….
/// </summary>
public sealed partial class ModalityLimitViewModel : ViewModelBase
{
    private readonly string? _stored;

    public ModalityLimitViewModel(string? stored)
    {
        _stored = stored;
        var area = ClientArea.Parse(stored);
        _isLimited = area is not null;
        Choices = ModalityNames.All.Select(m => new ModalityChoice(m, area?.Modalities.Contains(m) == true)).ToList();
        foreach (var choice in Choices)
            choice.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(CountText));
                Changed?.Invoke();
            };
    }

    /// <summary>The user changed the limit.</summary>
    public event Action? Changed;

    public IReadOnlyList<ModalityChoice> Choices { get; }

    [ObservableProperty] private bool _isLimited;

    partial void OnIsLimitedChanged(bool value) => Changed?.Invoke();

    /// <summary>"2 of 12 modalities".</summary>
    public string CountText => $"{Choices.Count(c => c.IsSelected)} of {Choices.Count} modalities";

    public string? Problem => IsLimited && !Choices.Any(c => c.IsSelected) ? "Tick at least one modality, or show every modality." : null;

    /// <summary>What to store: the value as it was when nothing changed for an account without a limit; "All" when a limit is taken away.</summary>
    public string? ToStored() => IsLimited ? ClientArea.Store(Choices.Where(c => c.IsSelected).Select(c => c.Name))
        : ClientArea.Parse(_stored) is null ? _stored : ClientArea.NoLimit;
}
