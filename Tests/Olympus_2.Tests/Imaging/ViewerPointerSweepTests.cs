using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Imaging;

/// <summary>WP-50 slice A02: the image canvas's pointer, wheel and detach behaviour, and the board view's subscription.</summary>
public class ViewerPointerSweepTests
{
    public ViewerPointerSweepTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<DicomViewerViewModel> Viewer(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    /// <summary>The canvas in the top-left of a larger window, so a release can happen outside it.</summary>
    private static (Window Window, DicomImageCanvas Canvas) Show(DicomViewerViewModel vm)
    {
        var canvas = new DicomImageCanvas
        {
            Pane = vm.Panes[0], Tool = vm.Tool, Width = 320, Height = 320,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        var host = new UserControl { DataContext = vm, Content = canvas };
        return (TestWindows.Show(host, 480, 480), canvas);
    }

    [AvaloniaFact]
    public async Task A02_13_a_sideways_wheel_with_ctrl_held_does_not_zoom()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, _) = Show(vm);
        try
        {
            var zoom = vm.Panes[0].Zoom;
            window.MouseWheel(new Point(100, 100), new Vector(1, 0), RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(zoom, vm.Panes[0].Zoom);
            window.MouseWheel(new Point(100, 100), new Vector(0, 1), RawInputModifiers.Control);
            Assert.True(vm.Panes[0].Zoom > zoom);                                  // the vertical wheel still zooms
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(MouseButton.Middle, RawInputModifiers.MiddleMouseButton)]
    [InlineData(MouseButton.Right, RawInputModifiers.RightMouseButton)]
    public async Task A02_12_a_drag_released_outside_the_pane_ends_there(MouseButton button, RawInputModifiers held)
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, _) = Show(vm);
        try
        {
            var pane = vm.Panes[0];
            var beforeWindow = pane.Window;
            window.MouseDown(new Point(100, 100), button);
            window.MouseMove(new Point(120, 110), held);
            window.MouseMove(new Point(440, 440), held);
            Assert.True(pane.Window != beforeWindow || pane.PanX != 0 || pane.PanY != 0);   // the drag did something
            window.MouseUp(new Point(440, 440), button);                          // released outside the canvas
            Dispatcher.UIThread.RunJobs();
            var (w, x, y) = (pane.Window, pane.PanX, pane.PanY);

            window.MouseMove(new Point(200, 200));                                // back over it, no button held
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(w, pane.Window);
            Assert.Equal(x, pane.PanX);
            Assert.Equal(y, pane.PanY);
        }
        finally { window.Close(); }
    }

    private static int Subscribers(object source, string eventName)
    {
        for (var type = source.GetType(); type is not null; type = type.BaseType)
            if (type.GetField(eventName, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)?.GetValue(source) is Delegate d)
                return d.GetInvocationList().Length;
        return 0;
    }

    [AvaloniaFact]
    public async Task A02_14_a_canvas_removed_from_the_screen_stops_listening_to_its_pane()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        var before = (Subscribers(pane, "PropertyChanged"), Subscribers(pane, "AnnotationsChanged"));
        var canvas = new DicomImageCanvas { Pane = pane, Width = 320, Height = 320 };
        var host = new ContentControl { Content = canvas };
        var window = TestWindows.Show(host, 480, 480);
        try
        {
            Assert.Equal(before.Item1 + 1, Subscribers(pane, "PropertyChanged"));
            host.Content = null;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, (Subscribers(pane, "PropertyChanged"), Subscribers(pane, "AnnotationsChanged")));

            host.Content = canvas;                                                 // shown again: listening again
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before.Item1 + 1, Subscribers(pane, "PropertyChanged"));
            Assert.Equal(before.Item2 + 1, Subscribers(pane, "AnnotationsChanged"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A02_07_a_board_view_off_the_screen_does_not_follow_its_board()
    {
        var board = new BoardViewModel();
        board.Columns.Add(new BoardColumnViewModel("a", "A"));
        board.Columns.Add(new BoardColumnViewModel("b", "B"));
        var view = new BoardView { DataContext = board };
        var host = new ContentControl { Content = view };
        var window = TestWindows.Show(host, 1000, 600);
        try
        {
            var attached = view.ColumnWidth;
            host.Content = null;
            Dispatcher.UIThread.RunJobs();
            board.Columns.Add(new BoardColumnViewModel("c", "C"));
            Assert.Equal(attached, view.ColumnWidth);                              // nothing recomputed for a detached view

            host.Content = view;                                                   // back on screen: the three columns fit
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(attached, view.ColumnWidth);
        }
        finally { window.Close(); }
    }
}
