using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

// The focused reading (glossary: Send to reading): the testing dialog tells its view model which reading box or page cell
// was focused last, and follows a send from the DICOM Viewer to the next reading.
public partial class TestSessionEditorView
{
    /// <summary>A reading box or input page cell got the focus: it becomes the focused reading.</summary>
    private void OnFieldGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_viewModel is not { } vm || e.Source is not Control source) return;
        // Q19: a test's notes and buttons count as working on it too.
        vm.TestWorkedOn(source.GetSelfAndVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<TestEntryViewModel>().FirstOrDefault());
        foreach (var control in source.GetSelfAndVisualAncestors().OfType<Control>())
        {
            switch (control.DataContext)
            {
                case PageCellViewModel cell when control is TextBox or ComboBox:
                    vm.PageCellFocused(cell);
                    return;
                case ReadingViewModel reading when control.Classes.Contains("Reading"):
                    vm.ReadingFocused(reading);
                    return;
                case TestInputViewModel input when control.Classes.Contains("Reading"):
                    vm.ReadingFocused(input.Readings[0]);
                    return;
            }
        }
    }

    /// <summary>A value was sent from the viewer: the keyboard focus of this dialog moves to the next reading, as Enter does.</summary>
    private void OnSentToReading(ReadingSent sent)
    {
        if (sent.Next is not { } next) return;
        if (next.Reading is { } reading)
        {
            Focus(reading);
            return;
        }
        if (next.Page is not { } page || next.Cell is not { } cell) return;
        Dispatcher.UIThread.Post(() =>
        {
            var view = this.GetVisualDescendants().OfType<InputPageEntryView>().FirstOrDefault(v => ReferenceEquals(v.DataContext, page));
            view?.FocusCell(cell);
        });
    }
}
