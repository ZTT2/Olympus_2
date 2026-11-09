using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>The DICOM Viewer's side panel: its tabs (the Series tab holds the series list), the status line and the page layout around them.</summary>
public class ViewerSidePanelViewTests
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
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static TabControl SideTabs(DicomViewerView view)
        => view.FindControl<ViewerSidePanelView>("SidePanel")!.GetVisualDescendants().OfType<TabControl>().Single();

    [AvaloniaFact]
    public void Tab_headers_are_series_measurements_profile_header()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            var headers = SideTabs(view).Items.OfType<TabItem>().Select(i => i.Header?.ToString()).ToArray();
            Assert.Equal(new[] { "Series", "Measurements", "Profile", "Header" }, headers);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_series_list_is_in_the_series_tab_and_nothing_is_left_of_the_panes()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SeriesList");
            Assert.NotNull(list.FindAncestorOfType<ViewerSeriesTab>());
            var body = view.FindControl<Grid>("PageBody")!;
            Assert.Equal(2, body.ColumnDefinitions.Count);
            Assert.Equal(0, Grid.GetColumn(view.FindControl<Grid>("PanesColumn")!));
            Assert.Equal(1, Grid.GetColumn(view.FindControl<Border>("SidePanelHost")!));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_viewer_window_hides_the_series_tab()
    {
        using var vm = new DicomViewerViewModel(ViewerHostOptions.Page);
        var (window, view) = Show(vm);
        try
        {
            var seriesTab = SideTabs(view).Items.OfType<TabItem>().Single(i => i.Header?.ToString() == "Series");
            Assert.False(seriesTab.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_tab_row_fits_at_the_docked_width()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var panel = view.FindControl<ViewerSidePanelView>("SidePanel")!;
            var tabs = SideTabs(view);

            var strip = tabs.GetVisualDescendants().OfType<ScrollViewer>().First(sv => sv.GetVisualDescendants().OfType<TabItem>().Any());
            Assert.True(strip.Extent.Width <= strip.Viewport.Width + 0.5, $"extent {strip.Extent.Width} > viewport {strip.Viewport.Width}");

            var header = tabs.Items.OfType<TabItem>().Single(i => i.Header?.ToString() == "Header");
            var expand = panel.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) as string == "Expand the panel");
            var headerRight = header.TranslatePoint(new Point(header.Bounds.Width, 0), panel)!.Value.X;
            var expandLeft = expand.TranslatePoint(new Point(0, 0), panel)!.Value.X;
            Assert.True(headerRight <= expandLeft + 0.5, $"Header tab ends at {headerRight}, Expand starts at {expandLeft}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_status_line_shows_the_status_text()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            vm.StatusText = "x";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("x", view.FindControl<TextBlock>("StatusLine")!.Text);
        }
        finally { window.Close(); }

        using var hosted = new DicomViewerViewModel(ViewerHostOptions.Page);
        var (hostedWindow, hostedView) = Show(hosted);
        try
        {
            hosted.StatusText = "y";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("y", hostedView.FindControl<TextBlock>("StatusLine")!.Text);
        }
        finally { hostedWindow.Close(); }
    }

    [AvaloniaFact]
    public async Task The_series_in_the_active_pane_has_the_accent_edge()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SeriesList");
            var edges = list.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>()
                .Where(r => r.Classes.Contains("PickerCurrentEdge") && r.IsVisible).ToList();
            Assert.Single(edges);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Double_clicking_a_series_opens_it_in_the_active_pane()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var (window, view) = Show(vm);
        try
        {
            var b = vm.Series.Single(s => s.Title == "CT · B");
            Assert.NotSame(b, vm.ActiveSeriesItem);
            vm.SelectedSeries = b;
            Dispatcher.UIThread.RunJobs();

            // The double-tap handler ignores its event arguments, so it is called directly.
            var tab = view.GetVisualDescendants().OfType<ViewerSeriesTab>().Single();
            typeof(ViewerSeriesTab).GetMethod("OnSeriesDoubleTapped", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(tab, new object?[] { null, null });
            await vm.ActivePane.LoadTask;
            Dispatcher.UIThread.RunJobs();

            Assert.Same(b, vm.ActiveSeriesItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task An_empty_series_list_shows_its_empty_state()
    {
        using var empty = new DicomViewerViewModel();
        var (window, view) = Show(empty);
        try
        {
            var tab = view.GetVisualDescendants().OfType<ViewerSeriesTab>().Single();
            var state = tab.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("EmptyState"));
            Assert.True(empty.HasNoSeries);
            Assert.True(state.IsVisible);
        }
        finally { window.Close(); }

        using var t = new TempFolder();
        using var full = await Viewer(t);
        var (window2, view2) = Show(full);
        try
        {
            var tab = view2.GetVisualDescendants().OfType<ViewerSeriesTab>().Single();
            var state = tab.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Classes.Contains("EmptyState"));
            Assert.False(state.IsVisible);
        }
        finally { window2.Close(); }
    }
}
