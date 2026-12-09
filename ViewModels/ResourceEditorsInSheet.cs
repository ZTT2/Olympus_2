using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Resources editors in the page's side sheet (RES-03): the list and the article stay in view beside them. Save and Cancel close
/// the sheet through <c>Closer</c> (without one the editor is a dialog, as tests and older callers open it); a changed field marks
/// the editor dirty, so the sheet asks before Esc or Cancel throws the change away.
/// </summary>
internal static class ResourceSheetEdits
{
    /// <summary>Property changes that are not edits: the editor's own state.</summary>
    private static readonly HashSet<string> NotEdits = new(StringComparer.Ordinal)
    {
        "IsDirty", "InSheet", "SelectedTabIndex", "ValidationMessage", "HasValidationMessage", "Result"
    };

    /// <summary>True when a change notice for <paramref name="name"/> is an edit of the record.</summary>
    public static bool IsEdit(string? name) =>
        name is { Length: > 0 } && !NotEdits.Contains(name) && !name.EndsWith("Error", StringComparison.Ordinal);
}

public partial class ReferenceModelEditorViewModel
{
    private bool _tracking;

    /// <summary>Closes the side sheet that holds the editor (true: saved); null when the editor is a dialog.</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The editor runs in the page's side sheet.</summary>
    public bool InSheet => Closer is not null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>From now on a changed field marks the editor dirty.</summary>
    public void TrackChanges() => _tracking = true;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_tracking && ResourceSheetEdits.IsEdit(e.PropertyName)) IsDirty = true;
    }

    private void CloseEditor(bool saved)
    {
        if (Closer is { } close) close(saved);
        else if (saved) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }
}

public partial class ResourceEditorViewModel
{
    private bool _tracking;

    /// <summary>Closes the side sheet that holds the editor (true: saved); null when the editor is a dialog.</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The editor runs in the page's side sheet.</summary>
    public bool InSheet => Closer is not null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>From now on a changed field marks the editor dirty.</summary>
    public void TrackChanges() => _tracking = true;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_tracking && ResourceSheetEdits.IsEdit(e.PropertyName)) IsDirty = true;
    }

    private void CloseEditor(bool saved)
    {
        if (Closer is { } close) close(saved);
        else if (saved) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }
}

public partial class ReferenceComponentEditorViewModel
{
    private bool _tracking;

    /// <summary>Closes the side sheet that holds the editor (true: saved); null when the editor is a dialog.</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The editor runs in the page's side sheet.</summary>
    public bool InSheet => Closer is not null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>From now on a changed field marks the editor dirty.</summary>
    public void TrackChanges() => _tracking = true;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_tracking && ResourceSheetEdits.IsEdit(e.PropertyName)) IsDirty = true;
    }

    private void CloseEditor(bool saved)
    {
        if (Closer is { } close) close(saved);
        else if (saved) _dialog.Close(this, new CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }
}
