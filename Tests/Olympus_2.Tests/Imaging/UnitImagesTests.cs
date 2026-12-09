using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Imaging;

/// <summary>Saved image series in the viewer (plan B, Task B7) and the unit's Images tab (Task B8).</summary>
public class UnitImagesTests
{
    public UnitImagesTests() => TestEnvironment.UseInvariantNumbers();

    internal const string Acr = "ACR – Adult abdomen";

    /// <summary>Saves a small synthetic CT series to <paramref name="unitId"/> through the real saver.</summary>
    internal static async Task<ImageSeries> SaveCt(int unitId, string scanSetting = Acr, bool baseline = false, int slices = 3,
        string kind = SeriesKinds.Test, string? description = null, int? sessionId = null, IReadOnlyList<string>? tests = null,
        int? issueId = null, int? qcRecordId = null, string? amendmentReason = null)
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, slices, size: 32);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, TestContext.Current.CancellationToken);
        var series = Assert.Single(scan.Series);
        var result = await SeriesSaver.SaveAsync(new SaveSeriesRequest(series, unitId, kind, scanSetting, baseline, sessionId,
            tests ?? Array.Empty<string>(), issueId, qcRecordId, description, null, null, amendmentReason), null, TestContext.Current.CancellationToken);
        return ImageSeriesManager.Get(result.SeriesId)!;
    }

    private static async Task<DicomViewerViewModel> Opened(ImageSeries s, bool readOnly = false)
    {
        var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: readOnly, SaveAnnotations: !readOnly));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;
        return vm;
    }

    // ------------------------------------------------------------------ B7: saved series in the viewer

    [AvaloniaFact]
    public async Task Open_saved_series_restores_its_annotations()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        var roi = new Annotation(AnnotationKind.Ellipse) { Label = "Disc" };
        roi.Points.Add(new PixelPoint(5, 5));
        roi.Points.Add(new PixelPoint(15, 15));
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { SavedAnnotationMapper.ToSaved(s.Id, 1, roi) });

        using var vm = await Opened(s);
        var pane = vm.ActivePane;
        Assert.Equal(s.Id, pane.SavedSeries?.Id);
        Assert.Equal(3, pane.SliceCount);
        Assert.Empty(pane.Annotations);
        pane.ShowSlice(1, notify: false);
        await pane.LoadTask;

        var restored = Assert.Single(pane.Annotations);
        Assert.Equal(AnnotationKind.Ellipse, restored.Kind);
        Assert.Equal(new[] { new PixelPoint(5, 5), new PixelPoint(15, 15) }, restored.Points);
        Assert.Equal("Disc", restored.Label);
        Assert.StartsWith("Mean", restored.ValueText);
        Assert.Equal($"Siemens Ysio (SN-1) · {Acr}", vm.HostTitle);

        var owner = new Window();
        owner.Show();
        var window = DicomViewerWindow.Show(owner, vm);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(vm.HostTitle, window.Title);
        window.Close();
        owner.Close();
    }

    [AvaloniaFact]
    public async Task Annotations_are_saved_after_a_change()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        var delay = DicomViewerViewModel.AnnotationSaveDelay;
        DicomViewerViewModel.AnnotationSaveDelay = TimeSpan.FromMilliseconds(100);
        try
        {
            using var vm = await Opened(s);
            var pane = vm.ActivePane;

            pane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
            pane.EndShape(new PixelPoint(20, 2));
            Assert.Empty(ImageSeriesManager.Annotations(s.Id));   // saved after a pause, not on every change
            await vm.AnnotationSaveTask;

            var saved = Assert.Single(ImageSeriesManager.Annotations(s.Id));
            Assert.Equal(0, saved.SliceIndex);
            Assert.Equal("Distance", saved.Kind);
            Assert.False(saved.IsKeyImage);

            pane.DeleteSelected();
            await vm.AnnotationSaveTask;
            Assert.Empty(ImageSeriesManager.Annotations(s.Id));
        }
        finally
        {
            DicomViewerViewModel.AnnotationSaveDelay = delay;
        }
    }

    [AvaloniaFact]
    public async Task Read_only_viewer_hides_editing_commands()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        using var vm = await Opened(s, readOnly: true);

        Assert.True(vm.IsReadOnly);
        Assert.False(vm.CanEdit);
        Assert.False(vm.ImportFilesCommand.CanExecute(null));
        Assert.False(vm.ImportFolderCommand.CanExecute(null));
        Assert.False(vm.SaveToUnitCommand.CanExecute(null));
        Assert.False(vm.MarkAsKeyImageCommand.CanExecute(null));
        Assert.False(vm.MarkAsBaselineCommand.CanExecute(null));
        Assert.True(vm.CompareWithBaselineCommand.CanExecute(null));

        // Measuring still works, but nothing is saved.
        vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
        vm.ActivePane.EndShape(new PixelPoint(20, 2));
        await vm.AnnotationSaveTask;
        Assert.Single(vm.ActivePane.Annotations);
        Assert.Empty(ImageSeriesManager.Annotations(s.Id));
    }

    [AvaloniaFact]
    public async Task Compare_with_baseline_opens_it_beside()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var baseline = await SaveCt(unit.id!.Value, baseline: true);
        var later = await SaveCt(unit.id!.Value);
        using var vm = await Opened(later);
        vm.SyncSlices = false;

        await vm.CompareWithBaselineCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Layout);
        Assert.Equal(later.Id, vm.Panes[0].SavedSeries?.Id);
        Assert.Equal(baseline.Id, vm.Panes[1].SavedSeries?.Id);
        Assert.True(vm.SyncSlices);
    }

    [AvaloniaFact]
    public async Task No_baseline_message()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        using var vm = await Opened(s);

        await vm.CompareWithBaselineCommand.ExecuteAsync(null);

        Assert.Equal($"No baseline for {Acr} yet.", vm.StatusText);
        Assert.Equal(1, vm.Layout);
    }

    [AvaloniaFact]
    public async Task Key_image_toggles()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        using var vm = await Opened(s);
        var pane = vm.ActivePane;
        pane.ShowSlice(1, notify: false);
        await pane.LoadTask;

        vm.MarkAsKeyImageCommand.Execute(null);

        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id));
        Assert.True(key.IsKeyImage);
        Assert.True(key.ShowInReport);
        Assert.Equal(1, key.SliceIndex);
        Assert.Equal(pane.Window.Centre, key.WindowCentre);
        Assert.Equal(pane.Window.Width, key.WindowWidth);
        Assert.True(pane.IsKeyImage);

        vm.MarkAsKeyImageCommand.Execute(null);
        Assert.Empty(ImageSeriesManager.Annotations(s.Id));
        Assert.False(pane.IsKeyImage);
    }

    [AvaloniaFact]
    public async Task Missing_files_are_reported()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        var second = ImageSeriesManager.Files(s.Id)[1];
        File.Delete(Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(second.RelativePath.Split('/')).ToArray()));

        using var vm = await Opened(s);

        Assert.Equal(DicomViewerViewModel.ShiftedSlicesMessage, vm.StatusText);   // a writable viewer also says changes aren't saved (D115)
        Assert.Equal(2, vm.ActivePane.SliceCount);
    }

    // ------------------------------------------------------------------ B8: Unit › Images tab

    private static UnitImagesViewModel Tab(List<(string Title, string Message, bool Success)>? messages = null, bool readOnly = false) =>
        new(new DialogManager(), readOnly, (title, message, success) => messages?.Add((title, message, success)));

    private static ImageSeriesRow Row(UnitImagesViewModel vm, int id) => vm.Groups.SelectMany(g => g.Items).Single(r => r.Series.Id == id);

    [AvaloniaFact]
    public async Task Groups_by_scan_setting_with_artifacts_last()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        await SaveCt(u, "Daily water");
        await SaveCt(u, Acr);
        await SaveCt(u, Acr);
        await SaveCt(u, "Ring check", kind: SeriesKinds.Artifact, description: "Ring artifact at the isocentre");

        var vm = Tab();
        vm.Load(unit, site);

        Assert.Equal(new[] { Acr, "Daily water", UnitImagesViewModel.ArtifactGroupTitle }, vm.Groups.Select(g => g.Title));
        Assert.Equal(2, vm.Groups[0].Items.Count);
        Assert.All(vm.Groups[^1].Items, r => Assert.Equal("Artifact record", r.Series.KindText));
        Assert.Equal(4, vm.Rows.Count);
        Assert.Equal(new[] { true, false, true, true }, vm.Rows.Select(r => r.IsFirstInGroup));
        Assert.True(vm.HasSeries);

        // The panel renders without throwing (TreeDataGrid and binding pitfalls, CODEBASE.md §14.3).
        var window = TestWindows.Show(new UnitImagesPanel { DataContext = vm }, 1200, 700);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Mark_as_baseline_updates_badge_and_history()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var first = await SaveCt(unit.id!.Value, baseline: true);
        var second = await SaveCt(unit.id!.Value);
        var messages = new List<(string, string, bool)>();
        var vm = Tab(messages);
        vm.Load(unit, site);
        vm.Selected = Row(vm, second.Id);

        vm.MarkAsBaselineCommand.Execute(null);

        Assert.True(Row(vm, second.Id).IsBaseline);
        Assert.Equal("Baseline", Row(vm, second.Id).BaselineText);
        Assert.False(Row(vm, first.Id).IsBaseline);
        Assert.StartsWith("Baseline until", Row(vm, first.Id).BaselineText);
        Assert.Equal(second.Id, vm.Selected?.Series.Id);
        Assert.Equal(new[] { second.Id, first.Id }, vm.BaselineHistory.Select(r => r.Series.Id));
        Assert.Contains(messages, m => m.Item3);
    }

    [AvaloniaFact]
    public async Task Delete_refused_for_signed_link_shows_message()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var linked = await SaveCt(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var loose = await SaveCt(unit.id!.Value, "Daily water");
        var messages = new List<(string Title, string Message, bool Success)>();
        var vm = Tab(messages);
        vm.Load(unit, site);

        Assert.False(vm.DeleteSeries(Row(vm, linked.Id)));
        Assert.Contains(messages, m => m.Message == ImageSeriesManager.SignedDeleteMessage && !m.Success);
        Assert.NotNull(ImageSeriesManager.Get(linked.Id));
        Assert.Contains("2026-11-07", Row(vm, linked.Id).SessionText);

        Assert.True(vm.DeleteSeries(Row(vm, loose.Id)));
        Assert.Null(ImageSeriesManager.Get(loose.Id));
        Assert.DoesNotContain(vm.Rows, r => r.Series.Id == loose.Id);
    }

    [AvaloniaFact]
    public async Task Zip_contains_all_files_and_readme()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value, slices: 3);
        using var stream = new MemoryStream();

        await SeriesZipExporter.ExportAsync(s, stream, null, TestContext.Current.CancellationToken);

        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(new[] { $"{Acr}/0001.dcm", $"{Acr}/0002.dcm", $"{Acr}/0003.dcm", "README.txt" }, zip.Entries.Select(e => e.FullName));
        var first = ImageSeriesManager.Files(s.Id)[0];
        using (var entry = zip.GetEntry($"{Acr}/0001.dcm")!.Open())
        using (var copy = new MemoryStream())
        {
            entry.CopyTo(copy);
            Assert.Equal(File.ReadAllBytes(Path.Combine(new[] { GlobalConfig.assetsRoot }.Concat(first.RelativePath.Split('/')).ToArray())), copy.ToArray());
        }
        using var readme = new StreamReader(zip.GetEntry("README.txt")!.Open());
        Assert.Contains("Anonymised by Olympus", readme.ReadToEnd());
    }

    [AvaloniaFact]
    public async Task Storage_text_sums_sizes()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = Tab();
        vm.Load(unit, site);
        Assert.Equal("No images saved for this unit yet.", vm.StorageText);
        Assert.False(vm.HasSeries);

        var a = await SaveCt(unit.id!.Value);
        var b = await SaveCt(unit.id!.Value, "Daily water");
        vm.Load(unit, site);

        Assert.Equal($"This unit's images use {ImageSeries.FormatSize(a.SizeBytes + b.SizeBytes)}", vm.StorageText);
    }

    [AvaloniaFact]
    public async Task Edit_details_saves_scan_setting_and_notes()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SaveCt(unit.id!.Value);
        var editor = new ImageSeriesDetailsViewModel(new DialogManager(), s) { ScanSetting = " " };

        editor.SaveCommand.Execute(null);
        Assert.Equal("Enter a scan setting.", editor.ValidationMessage);

        editor.ScanSetting = "Daily water";
        editor.Description = "Repeat after service";
        editor.Notes = "Tube replaced";
        editor.SaveCommand.Execute(null);

        var saved = ImageSeriesManager.Get(s.Id)!;
        Assert.Equal("Daily water", saved.ScanSetting);
        Assert.Equal("Repeat after service", saved.Description);
        Assert.Equal("Tube replaced", saved.Notes);
        Assert.Null(editor.ValidationMessage);
    }

    [AvaloniaFact]
    public void Add_image_series_from_the_tab_locks_only_the_unit()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var vm = new SaveSeriesViewModel(new DialogManager(), Array.Empty<ImportedSeries>(), new SaveSeriesContext(unit.id!.Value, null, null));
        Assert.False(vm.CanChooseUnit);
        Assert.True(vm.CanChooseKind);
        Assert.True(vm.CanChooseSession);
        var locked = new SaveSeriesViewModel(new DialogManager(), Array.Empty<ImportedSeries>(), new SaveSeriesContext(unit.id!.Value, null, SeriesKinds.Test));
        Assert.False(locked.CanChooseKind);
        Assert.False(locked.CanChooseSession);
    }

    /// <summary>A26-12: the Auto columns (date, images, size) take one width across the header and every row, so the headings line up.</summary>
    [AvaloniaFact]
    public async Task Series_list_auto_columns_share_one_width_in_header_and_rows()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        await SaveCt(u, "Daily water", slices: 3);
        await SaveCt(u, Acr, slices: 12);

        var vm = Tab();
        vm.Load(unit, site);
        var window = TestWindows.Show(new UnitImagesPanel { DataContext = vm }, 1200, 700);
        Dispatcher.UIThread.RunJobs();
        var grids = window.GetVisualDescendants().OfType<Avalonia.Controls.Grid>().Where(g => g.ColumnDefinitions.Count == 7).ToList();
        Assert.True(grids.Count >= 3, "header plus two rows expected");
        foreach (var col in new[] { 0, 3, 4 })
            Assert.Single(grids.Select(g => Math.Round(g.ColumnDefinitions[col].ActualWidth, 1)).Distinct());
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_saved_series_opens_in_the_Site_Workspace_with_the_series_selected()
    {
        // DCM-04: the header's Open in Site Workspace hands off to the unit's Images tab, which selects the series.
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        await SaveCt(unit.id!.Value);
        var s = await SaveCt(unit.id!.Value, "Daily water");
        var previous = Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler;
        Olympus_2.Services.SiteWorkspaceRequest? opened = null;
        Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = r => opened = r;
        try
        {
            var vm = await Opened(s);
            Assert.True(vm.CanOpenInSiteWorkspace);
            vm.OpenInSiteWorkspaceCommand.Execute(null);
        }
        finally
        {
            Olympus_2.Services.SiteWorkspaceNavigator.OpenHandler = previous;
        }

        Assert.Equal(Olympus_2.Services.SiteWorkspaceRequest.ImageSeries(site.SiteID!.Value, unit.id!.Value, s.Id), opened);
        var tabs = new SiteWorkspaceUnitTabs(new DialogManager(), (_, _, _) => { });
        tabs.SetUnit(unit, site);
        tabs.Show(WorkspaceTabKind.Images, Olympus_2.Services.SiteWorkspaceRequest.SeriesIdOf(opened!.Row));
        Assert.Equal(s.Id, tabs.Images.Selected?.Series.Id);
    }
}
