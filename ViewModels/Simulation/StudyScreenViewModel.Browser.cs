using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A row of the study browser: a study and whether it is the one on screen.</summary>
public sealed record StudyBrowserRow(StudyRow Row, bool IsCurrent)
{
    public string Name => Row.Name;

    public StudyStateChip Chip => Row.Chip;

    /// <summary>The row button's tooltip (and so its accessible name with the text).</summary>
    public string Tip => IsCurrent ? $"{Row.Name}: on screen" : $"Open {Row.Name}";
}

public sealed partial class StudyScreenViewModel
{
    /// <summary>
    /// The study browser's rows (Ribbon and Instrument workspaces): every simulated study, newest first, the one on screen
    /// marked. Read with the study (<see cref="Load"/>).
    /// </summary>
    public BulkObservableCollection<StudyBrowserRow> BrowserStudies { get; } = new();

    /// <summary>
    /// The study browser is open (true) or collapsed to a rail (false). A study has just been opened, so it starts as a
    /// rail and the image keeps its budget (plan §3.0, §3.2).
    /// </summary>
    [ObservableProperty] private bool _isStudyBrowserExpanded;

    /// <summary>Another study was chosen in the study browser: the page opens it in place of this one.</summary>
    public event EventHandler<int>? OpenStudyRequested;

    /// <summary>The rail's expand button and the browser's collapse button.</summary>
    [RelayCommand]
    private void ToggleStudyBrowser() => IsStudyBrowserExpanded = !IsStudyBrowserExpanded;

    /// <summary>A study browser row: another study opens (choosing the one on screen does nothing).</summary>
    [RelayCommand]
    private void OpenBrowserStudy(StudyBrowserRow? row)
    {
        if (row is null || row.IsCurrent) return;
        OpenStudyRequested?.Invoke(this, row.Row.Id);
    }

    private void ApplyBrowser(IReadOnlyList<StudyRow> rows) =>
        BrowserStudies.ReplaceAll(rows.Select(r => new StudyBrowserRow(r, r.Id == StudyId)).ToList());
}
