using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// The page side of a side sheet (<c>Controls/SideSheet.cs</c>, standards S4): which editor the page's sheet shows, if
/// any. The page opens an editor with <see cref="Open"/> and a callback for when it closes; the editor closes itself with
/// <see cref="Close"/> (saved or not), the way a dialog's view model calls <c>DialogManager.Close</c>. The view binds
/// the sheet's <c>IsOpen</c> to <see cref="IsOpen"/> and its texts and commands to <see cref="Editor"/>.
/// </summary>
public partial class SideSheetState<TEditor> : ObservableObject where TEditor : class
{
    private Action<TEditor, bool>? _closed;

    /// <summary>The editor shown in the sheet; null while the sheet is closed.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsOpen))]
    private TEditor? _editor;

    public bool IsOpen => Editor is not null;

    /// <summary>
    /// Shows <paramref name="editor"/> in the sheet, in place of any editor already open (the page decides first whether
    /// that one may be dropped). <paramref name="closed"/> runs once when it closes: true when it saved.
    /// </summary>
    public void Open(TEditor editor, Action<TEditor, bool>? closed = null)
    {
        _closed = closed;
        Editor = editor;
    }

    /// <summary>Closes the sheet and runs the open call's callback. Nothing when no editor is open.</summary>
    public void Close(bool saved)
    {
        if (Editor is not { } editor) return;
        var closed = _closed;
        _closed = null;
        Editor = null;
        closed?.Invoke(editor, saved);
    }
}
