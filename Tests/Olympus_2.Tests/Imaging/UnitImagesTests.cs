using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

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

        Assert.Equal(DicomViewerViewModel.MissingFilesMessage, vm.StatusText);
        Assert.Equal(2, vm.ActivePane.SliceCount);
    }
}
