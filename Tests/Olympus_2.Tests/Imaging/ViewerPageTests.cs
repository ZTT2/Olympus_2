using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The DICOM Viewer page after the UI/UX unification (DCM-01 to DCM-10): its keys, feedback, series list, Save series sheet,
/// thumbnails, slice positions and the saved-series scan index.
/// </summary>
public class ViewerPageTests
{
    private static async Task<DicomViewerViewModel> Viewer(TempFolder t, int series = 2)
    {
        for (var i = 0; i < series; i++)
            SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "s" + i), 3, size: 16, seriesDescription: "S" + i);
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ThumbnailsTask;
        await Task.WhenAll(vm.Panes.Select(p => p.LoadTask));
        return vm;
    }

    private static (Window Window, DicomViewerView View) Show(DicomViewerViewModel vm)
    {
        var view = new DicomViewerView { DataContext = vm };
        return (TestWindows.Show(view, 1600, 900), view);
    }

    private static void Press(Avalonia.Interactivity.Interactive target, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target });

    // ------------------------------------------------------------------ DCM-10 keys

    [Fact]
    public void The_image_action_keys_are_in_the_key_map_and_the_viewer_hints_alike()
    {
        Assert.Equal(KeyMap.ViewerResetView.Gestures[0], ViewerShortcuts.ResetView);
        Assert.Equal(KeyMap.ViewerKeyImage.Gestures[0], ViewerShortcuts.KeyImage);
        Assert.Equal(KeyMap.ViewerSetBaseline.Gestures[0], ViewerShortcuts.SetBaseline);
        Assert.Equal(KeyMap.ViewerExportPng.Gestures[0], ViewerShortcuts.ExportPng);
        Assert.Equal(KeyMap.ViewerSaveSeries.Gestures[0], ViewerShortcuts.SaveSeries);
        Assert.Equal(KeyMap.ViewerImport.Gestures[0], ViewerShortcuts.Import);
        Assert.Equal("0", ViewerShortcuts.Text(ViewerShortcuts.ResetView));
        Assert.Equal("Reset view (fit to pane) (0)", KeyMap.Tip("Reset view (fit to pane)", KeyMap.ViewerResetView));
        // None of the plain keys is a tool key or a preset key.
        foreach (var key in new[] { ViewerShortcuts.ResetView, ViewerShortcuts.KeyImage, ViewerShortcuts.SetBaseline })
        {
            Assert.Null(ViewerShortcuts.ToolFor(key.Key, KeyModifiers.None));
            Assert.DoesNotContain(key.Key, new[] { Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.T, Key.Space });
        }
    }

    [AvaloniaFact]
    public async Task Zero_resets_the_view_and_ctrl_s_opens_the_save_series_sheet()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            var pane = vm.ActivePane;
            pane.Pan(30, 10, notify: false);
            Press(view, Key.D0);
            Assert.Equal(0, pane.PanX);

            Press(view, Key.S, KeyModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsSaveSheetOpen);
            // While the sheet is open it takes the side panel's place, and Ctrl+S is the sheet's own.
            Assert.False(view.FindControl<Border>("SidePanelHost")!.IsVisible);
            Assert.True(view.FindControl<SideSheet>("SaveSheet")!.IsVisible);

            vm.SaveSheet.Editor!.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.IsSaveSheetOpen);
            Assert.True(view.FindControl<Border>("SidePanelHost")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_viewer_window_takes_no_import_or_save_key_and_shows_no_header_without_a_saved_series()
    {
        using var vm = new DicomViewerViewModel(ViewerHostOptions.Page);
        var (window, view) = Show(vm);
        try
        {
            Press(view, Key.S, KeyModifiers.Control);
            Assert.False(vm.IsSaveSheetOpen);
            Assert.Null(vm.HeaderImportCommand);
            Assert.False(view.FindControl<PageHeader>("PageHeader")!.IsVisible);
            Assert.Equal(DicomViewerViewModel.SavedLead, vm.HeaderLead);
        }
        finally { window.Close(); }
    }

    // ------------------------------------------------------------------ DCM-02 feedback

    [Theory]
    [InlineData(null, ViewerNoticeKind.None)]
    [InlineData("Imported 2 series (6 images).", ViewerNoticeKind.Done)]
    [InlineData("Imported 2 series (6 images). 3 files skipped.", ViewerNoticeKind.Problem)]
    [InlineData("Saved 2 series to the unit.", ViewerNoticeKind.Done)]
    [InlineData("Slice 4 marked as a key image.", ViewerNoticeKind.Done)]
    [InlineData("Could not read the files: boom", ViewerNoticeKind.Failure)]
    [InlineData(DicomViewerViewModel.MissingFilesMessage, ViewerNoticeKind.Problem)]
    [InlineData("No DICOM images found.", ViewerNoticeKind.Problem)]
    [InlineData("Reading files…", ViewerNoticeKind.Progress)]
    [InlineData("Downloading this series from the sync service: 40 %", ViewerNoticeKind.Progress)]
    [InlineData("Import cancelled.", ViewerNoticeKind.Notice)]
    public void Status_sentences_are_sorted_into_toasts_banners_and_progress(string? text, ViewerNoticeKind kind)
    {
        Assert.Equal(kind, ViewerNotices.Classify(text));
    }

    [AvaloniaFact]
    public async Task Skipped_files_are_a_pill_and_the_banner_shows_their_list()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "ct"), 2, size: 16);
        File.WriteAllText(Path.Combine(t.Path, "notes.txt"), "not DICOM");
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });

        Assert.True(vm.HasSkipped);
        Assert.Equal("1 skipped", vm.SkippedPillText);
        Assert.Equal(Banner.Warn, vm.NoticeTone);
        Assert.Equal("Show list", vm.NoticeActionText);
        Assert.False(vm.IsSkippedListOpen);
        vm.SelectedSideTab = SidePanelTab.Header;

        vm.NoticeActionCommand.Execute(null);
        Assert.True(vm.IsSkippedListOpen);
        Assert.Equal(SidePanelTab.Series, vm.SelectedSideTab);
        Assert.Null(vm.Notice);

        vm.ClearSkippedCommand.Execute(null);
        Assert.False(vm.HasSkipped);
        Assert.False(vm.IsSkippedListOpen);
    }

    // ------------------------------------------------------------------ DCM-08 series list

    [AvaloniaFact]
    public async Task Open_in_pane_widens_the_layout_and_remove_takes_a_series_off_the_list_only()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var second = vm.Series[1];
        vm.SelectedSeries = second;

        vm.OpenInPaneNumberCommand.Execute("3");
        Assert.Equal(4, vm.Layout);
        Assert.Same(second.Series, vm.Panes[2].Series);
        Assert.Same(vm.Panes[2], vm.ActivePane);

        vm.RemoveSeriesCommand.Execute(second);
        Assert.DoesNotContain(second, vm.Series);
        Assert.Single(vm.Series);
        Assert.Same(second.Series, vm.Panes[2].Series);   // the pane keeps it
        Assert.True(File.Exists(second.Series.Slices[0].FilePath));
    }

    [AvaloniaFact]
    public async Task Enter_opens_the_selected_series_and_delete_removes_it_from_the_list()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SeriesList");
            var other = vm.Series.First(s => !ReferenceEquals(s.Series, vm.ActivePane.Series));
            vm.SelectedSeries = other;
            Press(list, Key.Enter);
            Assert.Same(other.Series, vm.ActivePane.Series);

            Press(list, Key.Delete);
            Assert.DoesNotContain(other, vm.Series);
        }
        finally { window.Close(); }
    }

    // ------------------------------------------------------------------ DCM-03 Save series sheet

    [AvaloniaFact]
    public async Task Ticking_a_series_in_the_save_sheet_shows_it_in_the_active_pane()
    {
        using var db = TestDatabase.Create();
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var shown = vm.ActivePane.Series!;
        vm.SaveToUnitCommand.Execute(null);
        var editor = Assert.IsType<SaveSeriesViewModel>(vm.SaveSheet.Editor);
        Assert.Same(vm.SaveSheet, editor.Sheet);
        Assert.Single(editor.Rows, r => r.Include);
        Assert.Same(shown, editor.Rows.Single(r => r.Include).Series);

        var other = editor.Rows.Single(r => !r.Include);
        other.Include = true;
        Assert.Same(other.Series, vm.ActivePane.Series);

        // A second Save series leaves the open sheet as it is.
        vm.SaveToUnitCommand.Execute(null);
        Assert.Same(editor, vm.SaveSheet.Editor);
        editor.CancelCommand.Execute(null);
        Assert.False(vm.IsSaveSheetOpen);
    }

    // ------------------------------------------------------------------ DCM-05 thumbnails, DCM-06 slice positions

    [AvaloniaFact]
    public async Task Thumbnails_are_drawn_for_every_series_and_no_row_keeps_its_skeleton()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, series: 5);
        Assert.Equal(5, vm.Series.Count);
        Assert.All(vm.Series, s => Assert.NotNull(s.Thumbnail));
        Assert.All(vm.Series, s => Assert.False(s.IsThumbnailPending));
        Assert.InRange(DicomViewerViewModel.ThumbnailParallelism, 2, 4);
    }

    [AvaloniaFact]
    public async Task Slice_positions_are_worked_out_once_per_series_before_a_pane_opens_it()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, series: 1);
        var series = vm.Series.Single().Series;
        Assert.True(SlicePositionIndex.IsReady(series));
        var positions = SlicePositionIndex.Of(series);
        Assert.Same(positions, SlicePositionIndex.Of(series));
        for (var i = 0; i < series.FrameCount; i++)
        {
            var h = series.FrameAt(i).Header;
            Assert.Equal(ImageGeometry.SlicePosition(h.Image?.Position, h.Image?.Orientation), positions[i]);
            Assert.Equal(positions[i], vm.ActivePane.SlicePositionOf(i));
        }
        Assert.True(vm.ActivePane.HasSlicePositions);
    }

    // ------------------------------------------------------------------ DCM-07 scan index

    [Fact]
    public async Task A_saved_series_folder_is_scanned_once_and_again_only_after_its_files_change()
    {
        SavedScanIndex.Clear();
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 3, size: 16);
        var ct = TestContext.Current.CancellationToken;

        var (first, fromIndex) = await SavedScanIndex.ScanAsync(9001, t.Path, ct);
        Assert.NotNull(first);
        Assert.False(fromIndex);
        Assert.True(SlicePositionIndex.IsReady(first!));

        var (again, fromIndex2) = await SavedScanIndex.ScanAsync(9001, t.Path, ct);
        Assert.Same(first, again);
        Assert.True(fromIndex2);

        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "more"), 2, size: 16);
        var (changed, fromIndex3) = await SavedScanIndex.ScanAsync(9001, t.Path, ct);
        Assert.False(fromIndex3);
        Assert.NotSame(first, changed);
        SavedScanIndex.Clear();
    }

    [Fact]
    public void The_scope_chip_names_the_parts_that_are_known()
    {
        Assert.Equal("Cedar Ridge · CT · SOMATOM go.Up · ACR 120 kV", DicomViewerViewModel.ScopeText("Cedar Ridge", "CT · SOMATOM go.Up", "ACR 120 kV"));
        Assert.Equal("Unit 7", DicomViewerViewModel.ScopeText(null, "Unit 7", " "));
    }
}
