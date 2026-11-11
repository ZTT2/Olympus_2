using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class TestSessionEditorView : UserControl
{
    private TestSessionEditorViewModel? _viewModel;
    private Window? _window;

    public TestSessionEditorView()
    {
        InitializeComponent();
        // Tunnel, so Enter is seen before a TextBox or ComboBox acts on it.
        TestsList.AddHandler(KeyDownEvent, OnReadingKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.ScrollRequested -= OnScrollRequested;
        _viewModel = DataContext as TestSessionEditorViewModel;
        if (_viewModel is not null) _viewModel.ScrollRequested += OnScrollRequested;
    }

    /// <summary>The cursor starts in the first reading still to enter, so testing can begin without the mouse.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is not null) _window.Closing += OnWindowClosing;
        Dispatcher.UIThread.Post(() =>
        {
            if (_viewModel is { CanEdit: true } vm && vm.FirstEmptyReading() is { } first) Focus(first);
        }, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null) _window.Closing -= OnWindowClosing;
        _window = null;
    }

    /// <summary>The window's close button asks about unsaved changes as Close does, and the window closes once they are dealt with.</summary>
    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
        if (_viewModel is not { HasUnsavedChanges: true } vm || _window is not { } window) return;
        e.Cancel = true;
        vm.RequestClose(window.Close);
    }

    /// <summary>
    /// Enter in a reading moves to the next reading of the input, then the first reading of the next input (skipping
    /// tests marked Not performed), scrolling it into view.
    /// A checklist's drop-down, when open, takes Enter itself to pick the highlighted item.
    /// </summary>
    private void OnReadingKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _viewModel is null) return;
        if (e.Source is not Control source) return;
        if (source.GetSelfAndVisualAncestors().OfType<InputPageEntryView>().Any()) return;
        var field = FindReading(source);
        if (field is null) return;
        if (field is ComboBox { IsDropDownOpen: true }) return;
        var current = field.DataContext switch
        {
            ReadingViewModel reading => reading,
            TestInputViewModel input => input.Readings[0],
            _ => null
        };
        if (current is null) return;

        e.Handled = true;
        if (_viewModel.NextReading(current) is { } next) Focus(next);
    }

    /// <summary>The reading control the key came from (the event's source may be a part inside it).</summary>
    private static Control? FindReading(Control source)
    {
        for (Visual? v = source; v is not null; v = v.GetVisualParent())
            if (v is Control control && control.Classes.Contains("Reading")) return control;
        return null;
    }

    /// <summary>Focuses the visible field of a reading (its box, the one box of a single-reading input, or the drop-down of a checklist item).</summary>
    private void Focus(ReadingViewModel reading)
    {
        var input = reading.Input;
        var target = TestsList.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.Classes.Contains("Reading") && c.IsVisible &&
                                 (ReferenceEquals(c.DataContext, reading) || !input.IsMultiReading && ReferenceEquals(c.DataContext, input)));
        if (target is null) return;
        target.Focus(NavigationMethod.Tab);
        target.BringIntoView();
        if (target is TextBox box) box.SelectAll();
    }

    /// <summary>
    /// Scrolls a tab so an entry is at the top. The tab may only just have been selected, so this waits
    /// until its content has been laid out.
    /// </summary>
    private void OnScrollRequested(int tab, int index)
    {
        var (viewer, list) = tab == TestSessionEditorViewModel.WalkthroughTab
            ? (WalkthroughScroll, WalkthroughList)
            : (TestsScroll, TestsList);
        Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(() => ScrollTo(viewer, list, index), DispatcherPriority.Background),
            DispatcherPriority.Background);
    }

    private static void ScrollTo(ScrollViewer viewer, ItemsControl list, int index)
    {
        if (list.ContainerFromIndex(index) is not { } container || viewer.Content is not Visual content) return;
        if (container.TranslatePoint(new Point(0, 0), content) is not { } point) return;
        viewer.Offset = new Vector(viewer.Offset.X, Math.Max(0, point.Y - 4));
    }
}
