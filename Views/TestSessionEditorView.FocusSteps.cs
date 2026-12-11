using System.Linq;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// Focus mode's steps (glossary: Focus mode): when they close (Esc, Exit, a layout change), the dialog's keyboard goes to the box
// the steps were in, so the physicist goes on where they stopped.
public partial class TestSessionEditorView
{
    private void OnFocusStepsClosed(object? source) => Dispatcher.UIThread.Post(() =>
    {
        switch (source)
        {
            case ReadingViewModel reading:
                Focus(reading);
                break;
            case PageCellViewModel cell when _viewModel is { } vm:
                if (vm.InputPages.FirstOrDefault(p => p.Owns(cell)) is not { } page) return;
                var view = this.GetVisualDescendants().OfType<InputPageEntryView>().FirstOrDefault(v => ReferenceEquals(v.DataContext, page));
                view?.FocusCell(cell);
                break;
        }
    }, DispatcherPriority.Background);
}
