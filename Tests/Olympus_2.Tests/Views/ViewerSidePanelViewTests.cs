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
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>The DICOM Viewer's side panel: its tabs (the Series tab holds the series list), the banner and the page layout around them.</summary>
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
        var window = TestWindows.Show(view, 1200, 800);
        return (window, view);
    }

    private static TabControl SideTabs(DicomViewerView view)
        => view.SidePanel.GetVisualDescendants().OfType<TabControl>().Single();

    /// <summary>A tab's name: its header text, or the first text of a header with a count (DCM-09).</summary>
    private static string? TabName(TabItem tab) =>
        tab.Header as string ?? (tab.Header as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;

    [AvaloniaFact]
    public void The_side_panel_has_its_five_tabs_with_the_series_list_in_the_first_and_nothing_left_of_the_panes()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            var tabs = SideTabs(view);
            Assert.Contains("Tabs", tabs.Classes);
            var headers = tabs.Items.OfType<TabItem>().Select(TabName).ToArray();
            Assert.Equal(new[] { "Series", "Measurements", "Header", "Profile", "QA" }, headers);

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
            var seriesTab = SideTabs(view).Items.OfType<TabItem>().Single(i => TabName(i) == "Series");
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
            var panel = view.SidePanel;
            var tabs = SideTabs(view);

            // One row of tabs (the dense underline style): every tab at the same height.
            var tops = tabs.Items.OfType<TabItem>().Select(t => t.TranslatePoint(new Point(0, 0), panel)!.Value.Y).Distinct().ToList();
            Assert.Single(tops);

            var header = tabs.Items.OfType<TabItem>().Last();               // the right-most tab (QA, the Phantom analysis)
            var expand = panel.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) as string == "Expand the panel");
            var headerRight = header.TranslatePoint(new Point(header.Bounds.Width, 0), panel)!.Value.X;
            var expandLeft = expand.TranslatePoint(new Point(0, 0), panel)!.Value.X;
            Assert.True(headerRight <= expandLeft + 0.5, $"Last tab ends at {headerRight}, Expand starts at {expandLeft}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_problem_shows_as_a_banner_over_the_panes_and_a_success_as_no_banner()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            var banner = view.FindControl<Olympus_2.Controls.Banner>("NoticeBanner")!;
            Assert.Same(view.FindControl<Grid>("PanesColumn"), banner.Parent);
            vm.StatusText = DicomViewerViewModel.MissingFilesMessage;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(DicomViewerViewModel.MissingFilesMessage, banner.Text);
            Assert.Equal(Olympus_2.Controls.Banner.Warn, banner.Tone);
            Assert.Equal("Dismiss", banner.ActionText);

            vm.StatusText = "Saved 2 series to the unit.";
            Dispatcher.UIThread.RunJobs();
            Assert.Null(vm.Notice);
            Assert.Null(banner.Text);
        }
        finally { window.Close(); }

        using var hosted = new DicomViewerViewModel(ViewerHostOptions.Page);
        var (hostedWindow, hostedView) = Show(hosted);
        try
        {
            hosted.StatusText = "Could not save the image: disk full";
            Dispatcher.UIThread.RunJobs();
            var banner = hostedView.FindControl<Olympus_2.Controls.Banner>("NoticeBanner")!;
            Assert.Equal("Could not save the image: disk full", banner.Text);
            Assert.Equal(Olympus_2.Controls.Banner.Bad, banner.Tone);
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
            var state = tab.GetVisualDescendants().OfType<Olympus_2.Controls.EmptyState>().Single();
            Assert.True(empty.HasNoSeries);
            Assert.True(state.IsVisible);
            Assert.Same(empty.ImportFilesCommand, state.ActionCommand);
        }
        finally { window.Close(); }

        using var t = new TempFolder();
        using var full = await Viewer(t);
        var (window2, view2) = Show(full);
        try
        {
            var tab = view2.GetVisualDescendants().OfType<ViewerSeriesTab>().Single();
            var state = tab.GetVisualDescendants().OfType<Olympus_2.Controls.EmptyState>().Single();
            Assert.False(state.IsVisible);
        }
        finally { window2.Close(); }
    }
}
