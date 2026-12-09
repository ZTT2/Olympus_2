using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;

namespace Olympus_2.ViewModels;

/// <summary>
/// The dose report editor's editor frame (FND-08, standards S11; Controls/EditorFrame.cs): Back with the path, the title and
/// state pill, and the save-state line, which needs to know whether anything changed since the editor opened.
/// </summary>
public partial class DoseReportEditorViewModel
{
    /// <summary>The inputs whose change is an unsaved change (worksheet values and units are tracked where they change).</summary>
    private static readonly HashSet<string> TrackedInputs =
    [
        nameof(PatientMrn), nameof(PatientName), nameof(PatientDob), nameof(ExamDate), nameof(Physicist), nameof(Notes), nameof(FollowUpPlan),
        nameof(ExamType), nameof(Method)
    ];

    /// <summary>Off while the constructor fills the editor, so opening a report is not a change.</summary>
    private bool _tracking;

    /// <summary>Something changed since the editor opened: Back asks before discarding, and the save-state line says so.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>The frame's title: "New Dose Report" or "Edit Dose Report" (the site is in <see cref="BackText"/>).</summary>
    public string EditorTitle => _existing is null ? "New Dose Report" : "Edit Dose Report";

    /// <summary>Back with the path: the page and the site the report belongs to.</summary>
    public string BackText => HostBackText ?? $"Dosimetry · {Site?.Name ?? DosimetryViewModel.AllSites}";

    /// <summary>Back's words when the editor is hosted in the Site Workspace ("Back to Cedar Ridge Imaging"); null on the Dosimetry page.</summary>
    public string? HostBackText { get; init; }

    /// <summary>The state pill: New until the report is first saved, then Saved.</summary>
    public string StateText => _existing is null ? "New" : "Saved";

    public string StateTone => _existing is null ? StatusBadgeCell.Info : StatusBadgeCell.Ok;

    /// <summary>The save-state line with no unsaved changes.</summary>
    public string CleanText => _existing is null ? "Not saved yet" : "No unsaved changes";

    /// <summary>Called once the constructor has filled the editor: from here on a change of an input is an unsaved change.</summary>
    private void StartTrackingChanges()
    {
        _tracking = true;
        UnitPicker.Selected.CollectionChanged += (_, _) => MarkChanged();
    }

    private void MarkChanged()
    {
        if (_tracking) IsDirty = true;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && TrackedInputs.Contains(name)) MarkChanged();
    }
}
