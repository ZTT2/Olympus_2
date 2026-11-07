using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class TestSessionEditorView : UserControl
{
    private TestSessionEditorViewModel? _viewModel;

    public TestSessionEditorView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.ScrollRequested -= OnScrollRequested;
        _viewModel = DataContext as TestSessionEditorViewModel;
        if (_viewModel is not null) _viewModel.ScrollRequested += OnScrollRequested;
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
