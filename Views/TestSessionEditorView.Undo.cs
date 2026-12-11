using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Undo and Redo keys of the testing dialog (item 28): Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z take back or redo the session's last change,
// wherever the cursor is. With nothing to undo, a text box keeps its own undo.
public partial class TestSessionEditorView
{
    /// <summary>The Undo and Redo keys, and the right-click menu of every text field in the dialog (item 29).</summary>
    private void AttachUndoKeys()
    {
        AddHandler(KeyDownEvent, OnUndoKeyDown, RoutingStrategies.Tunnel);
        TextFieldContextMenu.Attach(this, () => _viewModel is { CanEdit: true } vm ? new(vm.UndoCommand, vm.RedoCommand) : null);
    }

    private void OnUndoKeyDown(object? sender, KeyEventArgs e)
    {
        // Ctrl+= / Ctrl+- / Ctrl+0 zoom the report preview while it is shown (item 22).
        if (_viewModel is { IsReportPreviewShown: true } shown && SessionReportPreviewPane.HandleZoomKey(shown.ReportPreview, e))
        {
            e.Handled = true;
            return;
        }
        if (_viewModel is not { CanEdit: true } vm || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var command = e.Key switch
        {
            Key.Z when !shift => vm.UndoCommand,
            Key.Z => vm.RedoCommand,
            Key.Y when !shift => vm.RedoCommand,
            _ => null
        };
        if (command is null || !command.CanExecute(null)) return;
        command.Execute(null);
        e.Handled = true;
    }
}
