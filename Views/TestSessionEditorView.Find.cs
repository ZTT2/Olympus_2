using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Find a reading (Q6): the keys of the find box and the cursor going into it.
public partial class TestSessionEditorView
{
    /// <summary>Puts the cursor in the find box with its text selected (Ctrl+F, the Find button).</summary>
    private void OnFindFocusRequested() =>
        Dispatcher.UIThread.Post(() =>
        {
            FindBox.Focus();
            FindBox.SelectAll();
        }, DispatcherPriority.Background);

    /// <summary>Enter jumps to the chosen match, Up and Down choose, Esc closes the find box (and does not close the dialog).</summary>
    private void OnFindKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is null) return;
        switch (e.Key)
        {
            case Key.Enter:
                _viewModel.JumpToFoundCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Down:
                _viewModel.MoveFindSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MoveFindSelection(-1);
                e.Handled = true;
                break;
            case Key.Escape:
                _viewModel.CloseFindCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    /// <summary>A click on a match jumps to it.</summary>
    private void OnFindListTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: ReadingFindResult result }) _viewModel?.JumpToFoundCommand.Execute(result);
    }
}
