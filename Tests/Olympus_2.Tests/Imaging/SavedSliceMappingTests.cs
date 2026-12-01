using Avalonia.Headless.XUnit;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// A missing file of a saved series never moves key images or measurements onto other images (REVIEW.md finding 4,
/// D115), and black-out of an uncompressed YBR image keeps the colours outside its rectangles (finding 12).
/// </summary>
public class SavedSliceMappingTests
{
    public SavedSliceMappingTests() => TestEnvironment.UseInvariantNumbers();

    private static void DeleteFirstFile(ImageSeries s)
    {
        var first = ImageSeriesManager.Files(s.Id).OrderBy(f => f.Index).First();
        File.Delete(ImageSeriesManager.FullPath(first));
    }

    private static SavedAnnotation Ellipse(int seriesId, int slice)
    {
        var roi = new Annotation(AnnotationKind.Ellipse) { Label = "Disc" };
        roi.Points.Add(new PixelPoint(8, 8));
        roi.Points.Add(new PixelPoint(24, 24));
        return SavedAnnotationMapper.ToSaved(seriesId, slice, roi);
    }

    [Fact]
    public async Task Saving_a_series_records_each_files_frame_count()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);

        var files = ImageSeriesManager.Files(s.Id);
        Assert.Equal(3, files.Count);
        Assert.All(files, f => Assert.Equal(1, f.FrameCount));
    }

    [Fact]
    public void Migration_adds_the_frame_count_column_and_older_files_read_as_unknown()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var (series, files) = ImageSeriesManagerTests.NewSeries(unit.id!.Value);
        var id = ImageSeriesManager.Register(series, files, Array.Empty<string>());
        using (var c = db.Open())
            Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE ImageSeriesFiles DROP COLUMN FrameCount");
        DatabaseSchema.EnsureCreated();
        using (var c = db.Open())
            Assert.True(Db.HasColumn(c, "ImageSeriesFiles", "FrameCount"));
        Assert.All(ImageSeriesManager.Files(id), f => Assert.Null(f.FrameCount));
    }

    [AvaloniaFact]
    public async Task A_missing_first_file_does_not_move_a_report_key_image()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        ImageSeriesManager.SetKeyImage(s.Id, 0, SavedAnnotationMapper.KeyImage(s.Id, 0, new WindowLevel(40, 400), true));
        ImageSeriesManager.SetKeyImage(s.Id, 1, SavedAnnotationMapper.KeyImage(s.Id, 1, new WindowLevel(40, 400), true));
        DeleteFirstFile(s);

        var images = await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken);

        Assert.Equal(2, images.Count);
        Assert.Empty(images[0].Png);                                   // slice 1's file is gone
        Assert.Contains("missing", images[0].Caption);
        Assert.NotEmpty(images[1].Png);
        Assert.Contains("z = 5.0 mm", images[1].Caption);             // before the fix: the third image (z = 10.0 mm)
    }

    [Fact]
    public async Task A_series_saved_before_frame_counts_shows_its_key_images_as_missing_when_a_file_is_gone()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        using (var c = db.Open())
            Db.Execute(c, "UPDATE ImageSeriesFiles SET FrameCount = NULL");
        var files = ImageSeriesManager.Files(s.Id);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { ImageSeriesManager.FullFolder(s) }, null, TestContext.Current.CancellationToken);

        var complete = SavedSliceMap.Build(files, scan.Series.Single());
        Assert.True(complete.IsIdentity);
        Assert.Equal(2, complete.ToScanned(2));

        DeleteFirstFile(s);
        scan = await DicomSeriesLoader.ScanAsync(new[] { ImageSeriesManager.FullFolder(s) }, null, TestContext.Current.CancellationToken);
        var unknown = SavedSliceMap.Build(files, scan.Series.Single());
        Assert.False(unknown.IsIdentity);
        Assert.Null(unknown.ToScanned(1));                             // no guess
    }

    [AvaloniaFact]
    public async Task Viewer_restores_measurements_on_their_own_images_and_does_not_save_while_a_file_is_missing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1) });
        DeleteFirstFile(s);

        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;

        Assert.Equal(2, vm.ActivePane.SliceCount);
        Assert.True(vm.ActivePane.HasShiftedSlices);
        Assert.Single(vm.ActivePane.AnnotationsOf(0));                // saved slice 1 is now the pane's first image
        Assert.Empty(vm.ActivePane.AnnotationsOf(1));
        Assert.Equal(0, vm.ActivePane.ScannedSliceOf(1));
        Assert.Null(vm.ActivePane.ScannedSliceOf(0));
        Assert.Equal(DicomViewerViewModel.ShiftedSlicesMessage, vm.StatusText);

        vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
        vm.ActivePane.EndShape(new PixelPoint(20, 2));
        vm.FlushAnnotations();
        vm.MarkAsKeyImageCommand.Execute(null);

        var stored = ImageSeriesManager.Annotations(s.Id);
        Assert.Single(stored);                                         // nothing written at the pane's indexes
        Assert.Equal(1, stored[0].SliceIndex);
    }

    // ------------------------------------------------------------------ 12: black-out of YBR_FULL

    [Fact]
    public void Blackout_converts_uncompressed_ybr_to_rgb_before_relabelling()
    {
        var ds = SyntheticDicom.RgbSlice(rows: 2, cols: 2);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "YBR_FULL");
        var ybr = new byte[]
        {
            100, 128, 128,     // pixel 0: grey, blacked out
            76, 85, 255,       // pixel 1: red
            100, 128, 128,     // pixel 2: grey
            100, 128, 128,     // pixel 3: grey
        };
        ds.Remove(DicomTag.PixelData);
        DicomPixelData.Create(ds, true).AddFrame(new MemoryByteBuffer(ybr));

        var result = DicomBlackout.Apply(ds, 0, new BlackoutPlan(new[] { new BlackoutRect(0, 0, 1, 1) },
            new Dictionary<int, IReadOnlyList<BlackoutRect>>()));

        Assert.Equal("RGB", result.GetSingleValue<string>(DicomTag.PhotometricInterpretation));
        var rgb = DicomPixelData.Create(result).GetFrame(0).Data;
        Assert.Equal(new byte[] { 0, 0, 0 }, rgb.Take(3));
        Assert.True(rgb[3] > 240 && rgb[4] < 15 && rgb[5] < 15, $"red was {rgb[3]},{rgb[4]},{rgb[5]}");
        Assert.Equal(new byte[] { 100, 100, 100 }, rgb.Skip(6).Take(3));   // before the fix: 100, 128, 128
    }
}
