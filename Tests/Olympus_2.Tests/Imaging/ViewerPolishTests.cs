using System.IO.Compression;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using FellowOakDicom;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Imaging;

/// <summary>Deferred minor findings of the DICOM Viewer review (plan B, Part 1).</summary>
public class ViewerPolishTests
{
    // ------------------------------------------------------------------ M1: loading and decoding

    [Fact]
    public void Missing_codec_says_codec_not_available()
    {
        using var t = new TempFolder();
        var path = t.File("x.dcm");
        new DicomFile(SyntheticDicom.UndecodableSlice()).Save(path);
        var header = DicomFileReader.Read(path).Header!;
        var probe = DicomPixelLoader.CodecsAvailableProbe;
        DicomPixelLoader.CodecsAvailableProbe = () => false;
        try
        {
            var e = Assert.Throws<DicomPixelException>(() => DicomPixelLoader.Load(header, 0));
            Assert.StartsWith("Codec not available for", e.Message);
        }
        finally
        {
            DicomPixelLoader.CodecsAvailableProbe = probe;
        }
    }

    private sealed class CancelOnFirstReport(CancellationTokenSource cts) : IProgress<int>
    {
        public void Report(int value) => cts.Cancel();
    }

    private static string ViewerImportRoot => Path.Combine(Path.GetTempPath(), "Olympus", "ViewerImport");

    private static HashSet<string> ImportFolders() =>
        Directory.Exists(ViewerImportRoot) ? Directory.GetDirectories(ViewerImportRoot).ToHashSet(StringComparer.OrdinalIgnoreCase) : new();

    [Fact]
    public async Task Cancelled_zip_import_leaves_no_temp_folder()
    {
        using var t = new TempFolder();
        var source = Path.Combine(t.Path, "series");
        SyntheticDicom.WriteCtSeries(source, 4, size: 16);
        var zip = t.File("series.zip");
        ZipFile.CreateFromDirectory(source, zip);
        var before = ImportFolders();

        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            DicomSeriesLoader.ScanAsync(new[] { zip }, new CancelOnFirstReport(cts), cts.Token));

        Assert.Empty(ImportFolders().Except(before));
    }

    [Fact]
    public async Task Frame_loaded_after_dispose_is_not_kept()
    {
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var cache = new FrameCache(3, (_, _) =>
        {
            started.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return new ImageFrame(1, 1, new float[] { 1 });
        }, prefetch: 0);
        var load = cache.GetAsync(0, TestContext.Current.CancellationToken);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        cache.Dispose();
        release.Set();
        await load;
        Assert.Equal(0, cache.CachedBytes);
    }

    // ------------------------------------------------------------------ M2: geometry, labels and ROI text

    private static ImageFrame Plane(int size, double spacing, double[] position, double[]? orientation = null, float[]? values = null) =>
        new(size, size, values ?? new float[size * size])
        {
            RowSpacingMm = spacing,
            ColumnSpacingMm = spacing,
            Position = position,
            Orientation = orientation ?? new[] { 1.0, 0, 0, 0, 1, 0 },
        };

    [Fact]
    public void Patient_position_of_pixel_centre_zero_is_image_position()
    {
        var f = Plane(8, 0.7, new[] { -5.0, -7, 30 });
        var p = ImageGeometry.ToPatient(f, new PixelPoint(0.5, 0.5))!;
        Assert.Equal(-5, p[0], 6);
        Assert.Equal(-7, p[1], 6);
        Assert.Equal(30, p[2], 6);
    }

    [Fact]
    public void Mirror_between_different_spacings_is_centred()
    {
        // Both cover the same 32 mm field centred on the isocentre; Image Position is the centre of pixel (0, 0).
        var fine = Plane(64, 0.5, new[] { -16 + 0.25, -16 + 0.25, 0 });
        var coarse = Plane(32, 1.0, new[] { -16 + 0.5, -16 + 0.5, 0 });
        var centre = ImageGeometry.ToPatient(fine, new PixelPoint(32, 32))!;
        Assert.Equal(0, centre[0], 6);
        Assert.Equal(0, centre[1], 6);
        var mapped = ImageGeometry.FromPatient(coarse, centre)!.Value;
        Assert.Equal(16, mapped.X, 6);
        Assert.Equal(16, mapped.Y, 6);
    }

    [Fact]
    public void Coronal_position_text_uses_y()
    {
        var coronal = Plane(4, 1, new[] { 1.0, 42, 3 }, new[] { 1.0, 0, 0, 0, 0, -1 });
        Assert.Equal("y = 42.0 mm", Olympus_2.ViewModels.ViewerPaneViewModel.PositionLabel(coronal));
        var axial = Plane(4, 1, new[] { 0.0, 0, 12.5 });
        Assert.Equal("z = 12.5 mm", Olympus_2.ViewModels.ViewerPaneViewModel.PositionLabel(axial));
        var c = Math.Sqrt(0.5);
        var oblique = Plane(4, 1, new[] { 0.0, 0, 0 }, new[] { 1.0, 0, 0, 0, c, c });
        Assert.StartsWith("pos = ", Olympus_2.ViewModels.ViewerPaneViewModel.PositionLabel(oblique));
    }

    [Fact]
    public void Roi_detail_text_has_min_max_pixels()
    {
        var f = Plane(4, 1, new[] { 0.0, 0, 0 }, values: Enumerable.Range(0, 16).Select(i => (float)i).ToArray());
        var roi = new Annotation(AnnotationKind.Rectangle);
        roi.Points.Add(new PixelPoint(0, 0));
        roi.Points.Add(new PixelPoint(2, 2));
        roi.Measure(f);
        Assert.Equal("Min 0.0  Max 5.0  Pixels 4", roi.DetailText);
        var line = new Annotation(AnnotationKind.Distance);
        line.Points.Add(new PixelPoint(0, 0));
        line.Points.Add(new PixelPoint(2, 0));
        line.Measure(f);
        Assert.Equal(string.Empty, line.DetailText);
    }

    // ------------------------------------------------------------------ M3: interaction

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

    [AvaloniaFact]
    public async Task Dropped_folder_is_imported()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 3, seriesDescription: "Dropped");
        using var vm = new DicomViewerViewModel();
        await vm.ImportDroppedAsync(new[] { t.Path });
        Assert.Contains(vm.Series, s => s.Title == "CT · Dropped");
    }

    [AvaloniaFact]
    public async Task Dropped_series_loads_into_the_target_pane_and_makes_it_active()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var a = vm.Series.Single(s => s.Title == "CT · A");
        Assert.True(vm.DropSeries(a, vm.Panes[1]));
        Assert.Same(a.Series, vm.Panes[1].Series);
        Assert.Same(vm.Panes[1], vm.ActivePane);
    }

    [AvaloniaFact]
    public async Task A_stale_item_changes_nothing()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var stale = vm.Series.Single(s => s.Title == "CT · B");
        vm.Series.Remove(stale);
        var before = vm.ActivePane.Series;
        Assert.False(vm.DropSeries(stale, vm.ActivePane));
        Assert.Same(before, vm.ActivePane.Series);
    }

    [AvaloniaFact]
    public async Task A_pane_that_is_not_on_the_page_changes_nothing()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var other = vm.Series.Single(s => s.Title == "CT · B");
        using var orphan = new ViewerPaneViewModel();
        Assert.False(vm.DropSeries(other, orphan));
        Assert.Null(orphan.Series);
        Assert.Same(vm.Panes[0], vm.ActivePane);
    }

    [AvaloniaFact]
    public async Task Pan_syncs_when_sync_zoom_is_on()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SyncZoom = true;
        vm.Panes[0].Pan(12, -7, notify: true);
        Assert.Equal(12, vm.Panes[1].PanX);
        Assert.Equal(-7, vm.Panes[1].PanY);
        vm.SyncZoom = false;
        vm.Panes[0].Pan(5, 5, notify: true);
        Assert.Equal(12, vm.Panes[1].PanX);
    }

    [AvaloniaFact]
    public async Task Pending_angle_is_removed_on_slice_change()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var pane = vm.Panes[0];
        pane.BeginShape(ViewerTool.Angle, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        Assert.Single(pane.Annotations);
        pane.Step(1);
        await pane.LoadTask;
        pane.Step(-1);
        await pane.LoadTask;
        Assert.Empty(pane.Annotations);

        pane.BeginShape(ViewerTool.Angle, new PixelPoint(5, 5));
        pane.EndShape(new PixelPoint(20, 5));
        vm.Tool = ViewerTool.Distance;
        Assert.Empty(pane.Annotations);
    }

    [AvaloniaFact]
    public async Task The_side_panel_is_one_control_and_its_tab_is_kept_on_the_view_model()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            var panel = view.GetVisualDescendants().OfType<ViewerSidePanelView>().Single();
            var tabs = panel.GetVisualDescendants().OfType<TabControl>().Single();

            vm.SelectedSideTab = SidePanelTab.Profile;
            Assert.Equal(2, tabs.SelectedIndex);

            tabs.SelectedIndex = 3;
            Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Expand_widens_the_side_panel_in_place_and_restores_it()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            // Wide enough that 45 % of the width the panes and the side panel share is more than the docked width.
            view.Measure(new Avalonia.Size(1600, 800));
            view.Arrange(new Avalonia.Rect(0, 0, 1600, 800));
            var host = view.FindControl<Border>("SidePanelHost")!;
            Assert.Equal(SidePanelLayout.Docked, host.Width);

            vm.ToggleExpandSidePanelCommand.Execute(null);
            Assert.Equal(SidePanelMode.Expanded, vm.SidePanelMode);
            var shared = view.FindControl<Grid>("PanesColumn")!.Bounds.Width + host.Bounds.Width;
            Assert.Equal(SidePanelLayout.ExpandedWidth(shared), host.Width, 3);
            Assert.True(host.Width > SidePanelLayout.Docked);

            vm.ToggleExpandSidePanelCommand.Execute(null);
            Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
            Assert.Equal(SidePanelLayout.Docked, host.Width);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Expand_toggles_between_docked_and_expanded()
    {
        using var vm = new DicomViewerViewModel();
        vm.ToggleExpandSidePanelCommand.Execute(null);
        Assert.Equal(SidePanelMode.Expanded, vm.SidePanelMode);
        Assert.True(vm.IsSidePanelExpanded);
        vm.ToggleExpandSidePanelCommand.Execute(null);
        Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
        Assert.False(vm.IsSidePanelExpanded);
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

    [AvaloniaFact]
    public async Task Keys_are_ignored_when_a_button_has_focus()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var (window, view) = Show(vm);
        try
        {
            var button = view.GetVisualDescendants().OfType<Button>().First();
            button.Focus();
            Press(button, Key.Space);
            Assert.False(vm.ActivePane.IsPlaying);
            Press(view, Key.Space);
            Assert.True(vm.ActivePane.IsPlaying);
            vm.ActivePane.ToggleCine();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Keys_on_a_ribbon_tab_are_not_pane_shortcuts()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            var tab = view.GetVisualDescendants().OfType<TabItem>().First();
            var before = vm.ActivePane.SliceIndex;
            Press(tab, Key.Down);
            Assert.Equal(before, vm.ActivePane.SliceIndex);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Keys_in_a_window_level_box_are_not_pane_shortcuts()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = Show(vm);
        try
        {
            var box = view.GetVisualDescendants().OfType<NumericUpDown>().First();
            var before = vm.ActivePane.SliceIndex;
            Press(box, Key.Down);
            Assert.Equal(before, vm.ActivePane.SliceIndex);
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ series picker

    [AvaloniaFact]
    public async Task Expanding_a_series_lists_its_slices_under_it_and_collapsing_removes_them()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var n = vm.Series[0].Series.FrameCount;
        Assert.Equal(2, vm.PickerRows.Count);
        vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
        Assert.Equal(2 + n, vm.PickerRows.Count);
        Assert.StartsWith($"1 / {n}", ((SliceRow)vm.PickerRows[1]).Label);
        Assert.IsType<SeriesRow>(vm.PickerRows[1 + n]);
        vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
        Assert.Equal(2, vm.PickerRows.Count);
    }

    [AvaloniaFact]
    public async Task A_slice_row_shows_its_position_when_the_header_has_one()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.ToggleSeriesExpandedCommand.Execute(vm.Series[1]);
        var slices = vm.PickerRows.OfType<SliceRow>().ToList();
        Assert.Equal(vm.Series[1].Series.FrameCount, slices.Count);
        Assert.All(slices, s => Assert.Same(vm.Series[1], s.Item));
        Assert.Matches(@"^1 / 4 · -?\d+\.\d mm$", slices[0].Label);
    }

    [AvaloniaFact]
    public async Task Choosing_a_slice_opens_that_series_at_that_slice()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.OpenSliceCommand.Execute(new SliceRow(vm.Series[1], 3, ""));
        Assert.Same(vm.Series[1].Series, vm.ActivePane.Series);
        Assert.Equal(3, vm.ActivePane.SliceIndex);
        Assert.Same(vm.Series[1], vm.ActiveSeriesItem);
    }

    [AvaloniaFact]
    public async Task Re_importing_a_series_drops_its_slice_rows()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
        vm.Series[0] = new ImportedSeriesItem(vm.Series[0].Series);     // what a re-import does
        Assert.Equal(2, vm.PickerRows.Count);
        Assert.False(vm.Series[0].IsExpanded);
    }

    [AvaloniaFact]
    public async Task The_picker_dropdown_marks_the_active_series_and_slice()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SelectedRibbonTab = 1;                                          // Series
        var (window, view) = Show(vm);
        try
        {
            var picker = view.GetVisualDescendants().OfType<SeriesPicker>().Single();
            var button = picker.FindControl<Button>("PickerButton")!;
            vm.ToggleSeriesExpandedCommand.Execute(vm.ActiveSeriesItem);
            vm.ActivePane.ShowSlice(2, notify: false);
            button.Flyout!.ShowAt(button);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var surface = (Control)((Flyout)button.Flyout).Content!;
            var rows = surface.GetVisualDescendants().OfType<ListBoxItem>().ToList();
            Assert.Equal(vm.PickerRows.Count, rows.Count);
            var edges = surface.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>()
                .Where(r => r.Classes.Contains("PickerCurrentEdge")).ToList();
            Assert.Single(edges, e => e.IsVisible);
            var checks = surface.GetVisualDescendants().OfType<Lucide.Avalonia.LucideIcon>()
                .Where(i => i.Kind == Lucide.Avalonia.LucideIconKind.Check).ToList();
            Assert.Equal(vm.ActiveSeriesItem!.Series.FrameCount, checks.Count);
            var shown = Assert.Single(checks, c => c.IsVisible);
            Assert.Equal(2, ((SliceRow)shown.DataContext!).Index);
            button.Flyout.Hide();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_active_series_follows_the_active_pane()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        vm.ActivePane = vm.Panes[1];
        Assert.Same(vm.Series.Single(s => s.Title == "CT · B"), vm.ActiveSeriesItem);
        Assert.Contains(nameof(DicomViewerViewModel.ActiveSeriesItem), raised);
    }

    // ------------------------------------------------------------------ preset dropdown and window fine-tuning

    /// <summary>A test database with Admin signed in, and the preset cache read for it.</summary>
    private static TestDatabase SignedInDatabase()
    {
        var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = new UserManager().GetUsers().Single(u => u.Username == "Admin");
        WindowPresetManager.Reload();
        return db;
    }

    [AvaloniaFact]
    public async Task Saving_the_current_window_adds_a_custom_preset_and_it_becomes_current()
    {
        using var db = SignedInDatabase();
        try
        {
            using var t = new TempFolder();
            using var vm = await Viewer(t);
            vm.ActivePane.SetWindow(new WindowLevel(60, 150), notify: true);
            Assert.Null(vm.CurrentPreset);
            Assert.Equal("Custom", vm.PresetButtonText);
            vm.NewPresetName = "Liver";
            vm.SavePresetCommand.Execute(null);
            Assert.Null(vm.PresetError);
            Assert.Equal("", vm.NewPresetName);
            Assert.Equal("Liver", vm.CurrentPreset?.Name);
            Assert.Equal("Liver", vm.PresetButtonText);
            var custom = Assert.Single(vm.CustomPresets);
            Assert.True(custom.IsCurrent);
            Assert.Equal(6, vm.BuiltInPresets.Count);
            Assert.Equal("1", vm.BuiltInPresets[0].Key);
            Assert.Contains(vm.ActivePane.Presets, p => p.Name == "Liver");
            Assert.Contains(vm.Panes[1].Presets, p => p.Name == "Liver");               // every pane of the viewer

            vm.NewPresetName = "liver";
            vm.SavePresetCommand.Execute(null);
            Assert.Equal("A preset with this name already exists.", vm.PresetError);
            Assert.Equal("liver", vm.NewPresetName);                                      // kept, to correct it

            vm.DeletePresetCommand.Execute(custom.Preset);
            Assert.Empty(vm.CustomPresets);
            Assert.Null(vm.CurrentPreset);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            WindowPresetManager.Reload();
        }
    }

    [AvaloniaFact]
    public async Task A_client_in_a_read_only_viewer_window_can_save_its_own_preset()
    {
        using var db = SignedInDatabase();
        try
        {
            var users = new UserManager();
            var client = users.GetUser(users.AddUser(new User { Username = "client.presets", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass"))!;
            GlobalConfig.currentUser = client;
            using var t = new TempFolder();
            SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
            using var vm = new DicomViewerViewModel(DicomViewerWindow.OptionsForCurrentUser());
            Assert.True(vm.IsReadOnly);
            var scan = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None);
            vm.ActivePane.Load(scan.Series.Single());
            await vm.ActivePane.LoadTask;
            Assert.True(vm.SavePresetCommand.CanExecute(null));
            vm.ActivePane.SetWindow(new WindowLevel(55, 333), notify: true);   // matches no built-in preset
            vm.NewPresetName = "My window";
            vm.SavePresetCommand.Execute(null);
            Assert.Null(vm.PresetError);
            Assert.Equal("My window", vm.CurrentPreset?.Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
            WindowPresetManager.Reload();
        }
    }

    [AvaloniaFact]
    public void With_no_series_the_preset_dropdown_says_presets_and_save_is_off()
    {
        using var vm = new DicomViewerViewModel();
        Assert.Equal("Presets", vm.PresetButtonText);
        Assert.Null(vm.CurrentPreset);
        Assert.False(vm.SavePresetCommand.CanExecute(null));
        Assert.False(vm.HasNoPresets);
    }

    [AvaloniaFact]
    public async Task Changing_the_window_by_hand_leaves_no_current_preset()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.ApplyPresetCommand.Execute(vm.ActivePane.Presets[1]);
        Assert.Equal("Lung", vm.CurrentPreset?.Name);
        Assert.True(vm.BuiltInPresets[1].IsCurrent);
        vm.NudgeWindowCommand.Execute("W+");
        Assert.Null(vm.CurrentPreset);
        Assert.Equal("Custom", vm.PresetButtonText);
        Assert.DoesNotContain(vm.BuiltInPresets, p => p.IsCurrent);
    }

    [AvaloniaFact]
    public async Task A_key_press_makes_its_preset_current()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var (window, view) = Show(vm);
        try
        {
            Press(view, Key.D3);
            Assert.Equal("Bone", vm.CurrentPreset?.Name);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_nudge_follows_window_sync()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        vm.SetLayoutCommand.Execute("2");
        vm.OpenInPane(vm.Series[1], vm.Panes[1]);
        vm.ActivePane = vm.Panes[0];
        vm.SyncWindow = true;
        vm.NudgeWindowCommand.Execute("L+");
        Assert.Equal(vm.Panes[0].Window, vm.Panes[1].Window);
    }

    [AvaloniaFact]
    public async Task An_mr_series_without_presets_shows_the_empty_hint()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        vm.ActivePane.Load(vm.Series[0].Series with { Modality = "MR" });
        await vm.ActivePane.LoadTask;
        Assert.True(vm.HasNoPresets);
        Assert.Empty(vm.BuiltInPresets);
    }

    [AvaloniaFact]
    public async Task Key_6_applies_sixth_preset()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t, two: false);
        var (window, view) = Show(vm);
        try
        {
            var sixth = vm.ActivePane.Presets[5].Value;
            Press(view, Key.D6);
            Assert.Equal(sixth, vm.ActivePane.Window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Loading_another_series_removes_its_mirrors()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var a = vm.Panes[0]; var b = vm.Panes[1];
        a.BeginShape(ViewerTool.Ellipse, new PixelPoint(20, 20));
        a.EndShape(new PixelPoint(40, 40));
        Assert.Contains(b.Annotations, m => m.MirrorOf is not null);
        vm.OpenInPane(vm.Series.Single(s => s.Title == "CT · B"), a);
        await a.LoadTask;
        Assert.DoesNotContain(b.Annotations, m => m.MirrorOf is not null);
    }

    [Fact]
    public void Lut_mapping_equals_direct_mapping()
    {
        var random = new Random(7);
        var values = Enumerable.Range(0, 64 * 64).Select(_ => (float)random.Next(-1024, 3072)).ToArray();
        var f = new ImageFrame(64, 64, values);
        Assert.True(f.IsIntegerValued);
        Assert.False(new ImageFrame(2, 1, new[] { 0.5f, 1f }).IsIntegerValued);
        foreach (var wl in new[] { new WindowLevel(40, 400), new WindowLevel(-600, 1500), new WindowLevel(0.5, 1) })
        {
            var bgra = ImageRenderer.ToBgra(f, wl, invert: false);
            for (var i = 0; i < values.Length; i++)
                Assert.Equal(wl.Map(values[i]), bgra[i * 4]);
        }
    }
}
