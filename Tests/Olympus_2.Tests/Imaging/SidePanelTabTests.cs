using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Which tab the viewer's side panel shows, and when it changes on its own.</summary>
public class SidePanelTabTests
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

    [AvaloniaTheory]
    [InlineData(SidePanelTab.Series, 0)]
    [InlineData(SidePanelTab.Measurements, 1)]
    [InlineData(SidePanelTab.Header, 2)]
    [InlineData(SidePanelTab.Profile, 3)]
    public void The_tab_index_and_the_tab_round_trip_in_both_directions(SidePanelTab tab, int index)
    {
        using var vm = new DicomViewerViewModel();
        vm.SelectedSideTabIndex = index;
        Assert.Equal(tab, vm.SelectedSideTab);
        Assert.Equal(index, vm.SelectedSideTabIndex);

        vm.SelectedSideTab = tab == SidePanelTab.Series ? SidePanelTab.Profile : SidePanelTab.Series;
        vm.SelectedSideTab = tab;
        Assert.Equal(index, vm.SelectedSideTabIndex);
        Assert.Equal(index, DicomViewerViewModel.SideTabOrder.ToList().IndexOf(tab));
    }

    [AvaloniaFact]
    public void Out_of_range_tab_indexes_are_ignored()
    {
        using var vm = new DicomViewerViewModel();
        vm.SelectedSideTab = SidePanelTab.Header;
        vm.SelectedSideTabIndex = -1;
        vm.SelectedSideTabIndex = 5;
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public void The_page_opens_on_the_series_tab()
    {
        using var vm = new DicomViewerViewModel();
        Assert.Equal(SidePanelTab.Series, vm.SelectedSideTab);
        Assert.Equal(0, vm.SelectedSideTabIndex);
    }

    [AvaloniaFact]
    public void A_viewer_window_opens_on_measurements_and_never_shows_series()
    {
        using var vm = new DicomViewerViewModel(ViewerHostOptions.Page);
        Assert.True(vm.IsHosted);
        Assert.Equal(SidePanelTab.Measurements, vm.SelectedSideTab);
        vm.SelectedSideTab = SidePanelTab.Series;
        Assert.Equal(SidePanelTab.Measurements, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task An_import_shows_the_series_tab()
    {
        using var t = new TempFolder();
        using var vm = new DicomViewerViewModel();
        vm.SelectedSideTab = SidePanelTab.Header;
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
        await vm.ImportPathsAsync(new[] { t.Path });
        Assert.Equal(SidePanelTab.Series, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task An_import_that_reads_nothing_still_shows_the_series_tab()
    {
        using var t = new TempFolder();
        using var vm = new DicomViewerViewModel();
        vm.SelectedSideTab = SidePanelTab.Header;
        await vm.ImportPathsAsync(new[] { t.Path });
        Assert.Equal(SidePanelTab.Series, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task A_finished_measurement_shows_measurements()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SelectedSideTab = SidePanelTab.Header;
        var pane = vm.ActivePane;
        pane.BeginShape(ViewerTool.Distance, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        Assert.Equal(SidePanelTab.Measurements, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task A_finished_profile_shows_profile()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SelectedSideTab = SidePanelTab.Header;
        var pane = vm.ActivePane;
        pane.BeginShape(ViewerTool.Profile, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        Assert.Equal(SidePanelTab.Profile, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task A_shape_too_small_to_keep_changes_nothing()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SelectedSideTab = SidePanelTab.Header;
        var pane = vm.ActivePane;
        pane.BeginShape(ViewerTool.Distance, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(5, 5));
        Assert.Empty(pane.Annotations);
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task Opening_a_series_selecting_a_measurement_and_changing_pane_change_nothing()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.ActivePane;
        pane.BeginShape(ViewerTool.Distance, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        vm.SelectedSideTab = SidePanelTab.Header;

        vm.OpenInPane(vm.Series[1], vm.Panes[0]);
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);
        await vm.Panes[0].LoadTask;

        pane.Selected = pane.Annotations.FirstOrDefault();
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);

        vm.ActivePane = vm.Panes[1];
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task A_mirrored_roi_does_not_change_the_tab_again()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SyncSlices = true;
        vm.ActivePane = vm.Panes[1];
        vm.SelectedSideTab = SidePanelTab.Header;

        // A shape finished in a pane that is not the active one (as a mirrored ROI is) leaves the tab alone.
        var other = vm.Panes[0];
        other.BeginShape(ViewerTool.Ellipse, new PixelPoint(10, 10));
        other.EndShape(new PixelPoint(30, 30));
        await vm.Panes[1].LoadTask;
        Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);

        // The same shape in the active pane does change it.
        var active = vm.Panes[1];
        active.BeginShape(ViewerTool.Ellipse, new PixelPoint(10, 10));
        active.EndShape(new PixelPoint(30, 30));
        Assert.NotEqual(SidePanelTab.Header, vm.SelectedSideTab);
    }

    [AvaloniaFact]
    public async Task Has_no_series_follows_the_series_list()
    {
        using var vm = new DicomViewerViewModel();
        Assert.True(vm.HasNoSeries);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
        await vm.ImportPathsAsync(new[] { t.Path });
        Assert.False(vm.HasNoSeries);
        Assert.Contains(nameof(DicomViewerViewModel.HasNoSeries), changed);
        vm.Series.Clear();
        Assert.True(vm.HasNoSeries);
    }

    [AvaloniaFact]
    public async Task Side_panel_window_title_ends_with_side_panel()
    {
        using var vm = new DicomViewerViewModel();
        Assert.Equal("Side panel", vm.SidePanelWindowTitle);
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        Assert.EndsWith(" · Side panel", vm.SidePanelWindowTitle);
    }
}
