using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FellowOakDicom;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;

namespace Olympus_2.Tests.Imaging;

/// <summary>The DICOM image canvas draws the shared image text plan; the page switches it on and off.</summary>
public class CanvasImageTextTests
{
    /// <summary>A viewer with two CT series (A, B) imported; A in pane 1, B in pane 2 when <paramref name="two"/>.</summary>
    private static async Task<DicomViewerViewModel> Viewer(TempFolder t, bool two = true)
    {
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "b"), 4, seriesDescription: "B");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        if (two) vm.Layout = 2;
        vm.OpenInPane(vm.Series.Single(s => s.Title == "CT · A"), vm.Panes[0]);
        if (two) vm.OpenInPane(vm.Series.Single(s => s.Title == "CT · B"), vm.Panes[1]);
        await Task.WhenAll(vm.Panes.Select(p => p.LoadTask));
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    private static (Window Window, DicomViewerView View) Show(DicomViewerViewModel vm)
    {
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        return (window, view);
    }

    private static void Press(Avalonia.Interactivity.Interactive target, Key key) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = target });

    private static List<DicomImageCanvas> Canvases(Visual root) => root.GetVisualDescendants().OfType<DicomImageCanvas>().ToList();

    private static byte[] Snapshot(Window window)
    {
        var frame = window.CaptureRenderedFrame()!;
        using var fb = frame.Lock();
        var bytes = new byte[fb.RowBytes * fb.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(fb.Address, bytes, 0, bytes.Length);
        return bytes;
    }

    [AvaloniaFact]
    public async Task The_canvas_has_image_text_on_by_default_and_follows_the_page()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();

        var canvases = Canvases(view);
        Assert.NotEmpty(canvases);
        Assert.All(canvases, c => Assert.True(c.ShowImageText));

        vm.ShowImageText = false;
        Dispatcher.UIThread.RunJobs();
        Assert.All(Canvases(view), c => Assert.False(c.ShowImageText));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Key_t_toggles_image_text_and_is_ignored_in_a_text_box()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ShowImageText);

        Press(view, Key.T);
        Assert.False(vm.ShowImageText);
        Press(view, Key.T);
        Assert.True(vm.ShowImageText);

        // A key typed in a text box (the Header tab's filter) must not toggle.
        vm.SelectedSideTab = SidePanelTab.Header;
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<TextBox>().First();
        Press(box, Key.T);
        Assert.True(vm.ShowImageText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_image_tab_has_an_image_text_toggle()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        Dispatcher.UIThread.RunJobs();

        var imageTab = view.GetVisualDescendants().OfType<TabItem>().First(i => Equals(i.Header, ViewerRibbonLayout.ImageTab));
        imageTab.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        var toggle = view.GetVisualDescendants().OfType<ToggleButton>()
            .First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == "Image text"));
        Assert.True(toggle.IsChecked);
        vm.ShowImageText = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(toggle.IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void The_black_out_editor_draws_no_image_text()
    {
        var view = new BlackoutEditorView();
        var window = new Window { Width = 900, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var canvas = Canvases(view).Single();
        Assert.False(canvas.ShowImageText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_pane_renders_with_and_without_image_text()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var (window, _) = Show(vm);
        Dispatcher.UIThread.RunJobs();

        var pane = vm.ActivePane;
        pane.BeginShape(ViewerTool.Distance, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        pane.BeginShape(ViewerTool.Ellipse, new PixelPoint(10, 10));
        pane.EndShape(new PixelPoint(30, 30));
        pane.BeginShape(ViewerTool.Probe, new PixelPoint(15, 15));
        pane.EndShape(new PixelPoint(15, 15));
        Dispatcher.UIThread.RunJobs();

        var withText = Snapshot(window);
        vm.ShowImageText = false;
        Dispatcher.UIThread.RunJobs();
        var withoutText = Snapshot(window);
        Assert.NotEqual(withText, withoutText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_pane_without_geometry_draws_image_text_only_when_it_is_on()
    {
        using var t = new TempFolder();
        new DicomFile(SyntheticDicom.RgbSlice()).Save(t.File("rgb.dcm"));
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        var (window, _) = Show(vm);
        Dispatcher.UIThread.RunJobs();

        var withText = Snapshot(window);
        vm.ShowImageText = false;
        Dispatcher.UIThread.RunJobs();
        var withoutText = Snapshot(window);
        Assert.NotEqual(withText, withoutText);
        window.Close();
    }
}
