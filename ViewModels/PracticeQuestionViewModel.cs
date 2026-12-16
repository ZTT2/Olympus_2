using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One practice that can open, with what tells it apart from the others.</summary>
public sealed record PracticeChoice(PracticeEntry Practice, DateTime? LastUsed)
{
    public string Name => Practice.Name;

    public string Detail => (Practice.Id == PracticeStore.FirstId ? "The first practice of this computer. " : "")
                            + (LastUsed is { } at ? $"Last used {at.ToString("d MMM yyyy, HH:mm", CultureInfo.CurrentCulture)}." : "No database here.");

    public string OpenName => $"Open {Practice.Name}";
}

/// <summary>
/// The question at start when Olympus is not sure which practice was open, or its folder is gone (Q86, <see cref="Practices.Question"/>).
/// It chooses nothing for the person. The answer is stored and Olympus starts again; closing the window ends Olympus.
/// </summary>
public sealed partial class PracticeQuestionViewModel : ViewModelBase
{
    private readonly Action _close;

    public PracticeQuestionViewModel(Action close)
    {
        _close = close;
        Problem = Practices.Question?.Problem ?? string.Empty;
        Choices = (Practices.Question?.Choices ?? []).Select(p => new PracticeChoice(p, Practices.LastUsed(p.Id))).ToList();
    }

    public string Problem { get; }
    public IReadOnlyList<PracticeChoice> Choices { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    /// <summary>Marks the new start; tests replace it.</summary>
    internal Action StartAgain { get; set; } = () => AppStart.IsRestartWanted = true;

    [RelayCommand]
    private void Open(PracticeChoice? choice)
    {
        if (choice is null) return;
        Message = Attempt(() => Practices.Choose(choice.Practice.Id), "Could not store the choice on this computer.");
        if (HasMessage) return;
        StartAgain();
        _close();
    }

    [RelayCommand]
    private void Exit() => _close();
}
