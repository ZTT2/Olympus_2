using System;
using System.Collections.Generic;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The CBT editor in the page's side sheet (CBT-06): the page stays in view beside it. Save and Cancel close the sheet through
/// <see cref="Closer"/> (without one, the editor is a dialog, as tests and older callers open it); a changed field marks it dirty so
/// the sheet asks before Esc or Cancel throws the change away.
/// </summary>
public partial class CbtItemEditorViewModel
{
    /// <summary>The fields whose change is an edit (not the preview's state, the source toggle or the icon search).</summary>
    private static readonly HashSet<string> EditedFields =
        [nameof(Title), nameof(Body), nameof(Url), nameof(Icon), nameof(Color), nameof(IsTypst), nameof(NewFile), nameof(StoredPath),
            nameof(TagsText), nameof(ChaptersText), nameof(NewCaption), nameof(CaptionRemoved)];

    private bool _tracking;

    /// <summary>Closes the side sheet that holds the editor (true: saved); null when the editor is a dialog.</summary>
    public Action<bool>? Closer { get; set; }

    /// <summary>The editor runs in the page's side sheet.</summary>
    public bool InSheet => Closer is not null;

    /// <summary>A field changed since the sheet opened.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>From now on a changed field (or an attached or removed file) marks the editor dirty.</summary>
    public void TrackChanges()
    {
        if (_tracking) return;
        _tracking = true;
        Attachments.CollectionChanged += (_, _) => IsDirty = true;
        LinkedTests.CollectionChanged += (_, _) => IsDirty = true;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_tracking && e.PropertyName is { } name && EditedFields.Contains(name)) IsDirty = true;
    }

    private void Close(bool saved)
    {
        if (Closer is { } close) close(saved);
        else if (saved) _dialog.Close(this, new ShadUI.CloseDialogOptions { Success = true });
        else _dialog.Close(this);
    }
}
