using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One practice in Administration › Maintenance › Practices on this Computer.</summary>
public sealed partial class PracticeRow(PracticeEntry practice, bool isOpen) : ObservableObject
{
    public PracticeEntry Practice { get; } = practice;
    public bool IsOpen { get; } = isOpen;
    public bool CanRemove => !IsOpen && Practice.Id != PracticeStore.FirstId;

    /// <summary>The name box; Rename saves it.</summary>
    [ObservableProperty] private string _name = practice.Name;
    public string RemoveName => $"Remove {Practice.Name} from the list";
}

/// <summary>
/// Administration › Maintenance › Practices on this Computer (Q86): the practices of this computer, each with its own data folder.
/// Add, rename, take off the list and put back. No action here moves, copies or deletes a data folder. It holds no reference to its
/// page (D52): toasts and the question come in as delegates.
/// </summary>
public sealed partial class PracticesOnComputerViewModel(Action<string, string, bool> notify, Action<string, string, string, Action> confirm,
    Func<string?> brandName) : ViewModelBase
{
    /// <summary>False while the data folder is fixed (<c>OLYMPUS_DATA_DIR</c>): the card is not shown.</summary>
    public bool IsAvailable => Practices.IsAvailable;

    [ObservableProperty] private IReadOnlyList<PracticeRow> _rows = [];

    /// <summary>Practices with a folder here that are not on the list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFound))]
    private IReadOnlyList<PracticeEntry> _found = [];

    public bool HasFound => Found.Count > 0;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _newName = string.Empty;

    public void Load()
    {
        Rows = Practices.All.Select(p => new PracticeRow(p, p.Id == Practices.Open.Id)).ToList();
        Found = Practices.Found();
        OnPropertyChanged(nameof(IsAvailable));
    }

    private bool CanAdd() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add() => Run("Practice not added", () =>
    {
        var added = Practices.Add(NewName);
        // With two, each needs a name that says which is which: the first takes the practice's own name when nobody named it yet.
        if (Practices.All[0] is { Id: PracticeStore.FirstId, Name: PracticeStore.DefaultFirstName } first && FreeBrandName() is { } own)
            Practices.Rename(first.Id, own);
        NewName = string.Empty;
        notify("Practice added", $"{added.Name} starts empty, with accounts of its own. Open it with Switch Practice in the account menu.", true);
    });

    private string? FreeBrandName() =>
        brandName()?.Trim() is { Length: > 0 and <= PracticeStore.MaxNameLength } name
        && Practices.All.All(p => !string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)) ? name : null;

    [RelayCommand]
    private void Rename(PracticeRow? row)
    {
        if (row is null || row.Name == row.Practice.Name) return;
        Run("Name not saved", () =>
        {
            Practices.Rename(row.Practice.Id, row.Name);
            notify("Name saved", "The window and Switch Practice show the new name.", true);
        });
    }

    [RelayCommand]
    private void Remove(PracticeRow? row)
    {
        if (row is not { CanRemove: true }) return;
        confirm($"Remove {row.Practice.Name} from the list?",
            "Nothing is deleted: its database, files and backups stay on this computer, and you can put it back here.",
            "Remove from List", () => Run("Practice not removed", () => Practices.Remove(row.Practice.Id)));
    }

    [RelayCommand]
    private void PutBack(PracticeEntry? practice)
    {
        if (practice is not null) Run("Practice not put back", () => Practices.PutBack(practice.Id));
    }

    private void Run(string failure, Action change)
    {
        if (Attempt(change, "Could not write the list of practices on this computer.") is { } problem) notify(failure, problem, false);
        Load();
    }
}
