using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Imaging;

/// <summary>Black-out of burned-in text before saving (plan B, Task B3). Synthetic DICOM only.</summary>
public class BlackoutTests
{
    private static ushort[] Words(DicomDataset ds, int frame = 0)
    {
        var bytes = DicomPixelData.Create(ds).GetFrame(frame).Data;
        var words = new ushort[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, words, 0, bytes.Length);
        return words;
    }

    private static BlackoutPlan All(params BlackoutRect[] rects) => new(rects, new Dictionary<int, IReadOnlyList<BlackoutRect>>());

    [Fact]
    public void Rule_requires_blackout_for_us_secondary_capture_and_yes()
    {
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "US" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "US", BurnedInAnnotation = "NO" }));   // spec §6: US always
        foreach (var m in new[] { "XA", "RF", "SC", "OT" })
            Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = m }), m);
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "YES" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", SopClassUid = "1.2.840.10008.5.1.4.1.1.7.4" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", ImageType = "DERIVED\\SECONDARY" }));
        Assert.True(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "MR", BurnedInAnnotation = "NO", ImageType = "ORIGINAL\\PRIMARY\\SCREEN" }));

        // The header reader carries the flag through from a file.
        using var t = new TempFolder();
        var path = t.File("us.dcm");
        new DicomFile(SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: false)).Save(path);
        var header = DicomFileReader.Read(path).Header!;
        Assert.Equal("YES", header.BurnedInAnnotation);
        Assert.True(DicomBlackout.RequiresBlackout(header));
    }

    [Fact]
    public void Rule_does_not_require_for_ct_with_no()
    {
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT", BurnedInAnnotation = "NO", SopClassUid = "1.2.840.10008.5.1.4.1.1.2", ImageType = "ORIGINAL\\PRIMARY\\AXIAL" }));
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "CT" }));
        Assert.False(DicomBlackout.RequiresBlackout(new DicomHeader { Modality = "XA", BurnedInAnnotation = "NO" }));
    }

    [Fact]
    public void Pixels_inside_rectangles_are_zeroed_outside_unchanged()
    {
        var source = SyntheticDicom.MonoSlice(pixels: Enumerable.Range(1, 16).ToArray(), rows: 4, cols: 4);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(1, 1, 2, 2)));
        var w = Words(result);
        for (var y = 0; y < 4; y++)
        for (var x = 0; x < 4; x++)
        {
            var inside = x is 1 or 2 && y is 1 or 2;
            Assert.Equal(inside ? 0 : y * 4 + x + 1, w[y * 4 + x]);
        }
        Assert.Equal(Enumerable.Range(1, 16).Select(i => (ushort)i), Words(source));   // the source is untouched
    }

    [Fact]
    public void Signed_pixels_use_the_minimum()
    {
        var source = SyntheticDicom.MonoSlice(signed: true, pixels: new[] { 5, -5, 7, 9 }, rows: 2, cols: 2);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(0, 0, 1, 1)));
        var w = Words(result);
        Assert.Equal(short.MinValue, unchecked((short)w[0]));
        Assert.Equal(-5, unchecked((short)w[1]));
    }

    [Fact]
    public void Rgb_channels_are_zeroed()
    {
        var source = SyntheticDicom.RgbSlice(rows: 2, cols: 2);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(1, 0, 1, 1)));
        var bytes = DicomPixelData.Create(result).GetFrame(0).Data;
        Assert.Equal(new byte[] { 0, 0, 0 }, bytes[3..6]);
        Assert.Equal(new byte[] { 2, 4, 6 }, bytes[6..9]);
    }

    [Fact]
    public void Per_frame_rectangles_apply_to_their_frame_only()
    {
        var source = SyntheticDicom.MultiFrame(3);
        var plan = new BlackoutPlan(Array.Empty<BlackoutRect>(),
            new Dictionary<int, IReadOnlyList<BlackoutRect>> { [12] = new[] { new BlackoutRect(0, 0, 4, 4) } });
        // The object's first frame is frame 10 of the series, so series frame 12 is its third frame.
        var result = DicomBlackout.Apply(source, 10, plan);
        Assert.All(Words(result, 0), v => Assert.Equal(0, v));
        Assert.All(Words(result, 1), v => Assert.Equal(10, v));
        Assert.All(Words(result, 2), v => Assert.Equal(0, v));
        Assert.Equal(3, DicomPixelData.Create(result).NumberOfFrames);
    }

    [Fact]
    public void Burned_in_flag_becomes_NO()
    {
        var source = SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: false);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(0, 0, 2, 2)));
        Assert.Equal("NO", result.GetString(DicomTag.BurnedInAnnotation));
        Assert.Equal("YES", source.GetString(DicomTag.BurnedInAnnotation));
    }

    [Fact]
    public void Ultrasound_regions_suggest_outside_rectangles()
    {
        // 32 × 32 image whose ultrasound region is x, y = 8…23.
        var rects = DicomBlackout.SuggestFromUltrasoundRegions(SyntheticDicom.UltrasoundSlice(burnedIn: null, withRegions: true));
        Assert.Equal(32 * 32 - 16 * 16, rects.Sum(r => r.Width * r.Height));
        Assert.Contains(new BlackoutRect(0, 0, 32, 8), rects);
        Assert.Contains(new BlackoutRect(0, 24, 32, 8), rects);
        Assert.Contains(new BlackoutRect(0, 8, 8, 16), rects);
        Assert.Contains(new BlackoutRect(24, 8, 8, 16), rects);
        Assert.Empty(DicomBlackout.SuggestFromUltrasoundRegions(SyntheticDicom.UltrasoundSlice(burnedIn: null, withRegions: false)));
    }

    [Fact]
    public void Rectangles_outside_the_image_are_clamped()
    {
        var source = SyntheticDicom.MonoSlice(pixels: Enumerable.Range(1, 16).ToArray(), rows: 4, cols: 4);
        var result = DicomBlackout.Apply(source, 0, All(new BlackoutRect(-5, -5, 7, 7), new BlackoutRect(10, 10, 5, 5)));
        var w = Words(result);
        Assert.Equal(new ushort[] { 0, 0, 3, 4, 0, 0, 7, 8 }, w[..8]);
        Assert.Equal(Enumerable.Range(9, 8).Select(i => (ushort)i), w[8..]);
    }

    // ------------------------------------------------------------------ black-out editor (Task B6)

    private static async Task<ImportedSeries> ScanFolder(string folder)
    {
        var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    private static Task<ImportedSeries> UltrasoundSeries(TempFolder t, bool withRegions)
    {
        var folder = System.IO.Path.Combine(t.Path, "us");
        Directory.CreateDirectory(folder);
        new DicomFile(SyntheticDicom.UltrasoundSlice(burnedIn: "YES", withRegions: withRegions)).Save(System.IO.Path.Combine(folder, "us.dcm"));
        return ScanFolder(folder);
    }

    [AvaloniaFact]
    public async Task Suggested_regions_cover_outside_the_ultrasound_region()
    {
        using var t = new TempFolder();
        var series = await UltrasoundSeries(t, withRegions: true);
        using var editor = new BlackoutEditorViewModel(new DialogManager(), series);
        await editor.Pane.LoadTask;

        editor.SuggestFromRegionsCommand.Execute(null);

        var expected = DicomBlackout.SuggestFromUltrasoundRegions(DicomFile.Open(series.Slices[0].FilePath).Dataset);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, editor.Regions.Select(r => r.Rect));
        Assert.All(editor.Regions, r => Assert.True(r.AllFrames));
        editor.IsConfirmed = true;
        editor.ApplyCommand.Execute(null);
        Assert.Equal(expected, editor.Result!.AllFrames);
    }

    [AvaloniaFact]
    public async Task Drawn_rectangle_becomes_plan_entry()
    {
        using var t = new TempFolder();
        var series = await UltrasoundSeries(t, withRegions: false);
        using var editor = new BlackoutEditorViewModel(new DialogManager(), series);
        await editor.Pane.LoadTask;
        editor.ApplyToAll = false;

        editor.Pane.BeginShape(ViewerTool.Rectangle, new PixelPoint(12.6, 2.2));
        editor.Pane.EndShape(new PixelPoint(2.4, 10.9));

        var region = Assert.Single(editor.Regions);
        Assert.Equal(new BlackoutRect(2, 2, 11, 9), region.Rect);   // whole pixels covering the drawn rectangle
        Assert.False(region.AllFrames);
        Assert.Equal(0, region.FrameIndex);
        Assert.Empty(editor.Pane.Annotations);                       // drawn as a black-out region, not a measurement
        Assert.Equal(new[] { region.Rect }, editor.Pane.BlackoutPreview!);

        editor.IsConfirmed = true;
        editor.ApplyCommand.Execute(null);
        Assert.Empty(editor.Result!.AllFrames);
        Assert.Equal(new[] { region.Rect }, editor.Result.PerFrame[0]);
    }

    [AvaloniaFact]
    public async Task Confirm_is_required()
    {
        using var t = new TempFolder();
        var series = await UltrasoundSeries(t, withRegions: true);
        using var editor = new BlackoutEditorViewModel(new DialogManager(), series);
        await editor.Pane.LoadTask;
        editor.SuggestFromRegionsCommand.Execute(null);

        editor.ApplyCommand.Execute(null);

        Assert.Null(editor.Result);
        Assert.Equal(BlackoutEditorViewModel.ConfirmMessage, editor.ValidationMessage);
        editor.IsConfirmed = true;
        editor.ApplyCommand.Execute(null);
        Assert.NotNull(editor.Result);
    }

    [AvaloniaFact]
    public async Task Preview_hides_pixels()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 1, size: 64);
        var series = await ScanFolder(t.Path);
        using var editor = new BlackoutEditorViewModel(new DialogManager(), series);
        await editor.Pane.LoadTask;
        editor.Pane.ApplyPreset(1);
        var canvas = new DicomImageCanvas { Pane = editor.Pane, Width = 300, Height = 300 };
        var window = TestWindows.Show(canvas, 300, 300);
        byte Centre()
        {
            var frame = window.CaptureRenderedFrame()!;
            using var fb = frame.Lock();
            return System.Runtime.InteropServices.Marshal.ReadByte(fb.Address, 150 * fb.RowBytes + 150 * 4 + 1);
        }
        Assert.True(Centre() > 50);

        editor.Pane.BeginShape(ViewerTool.Rectangle, new PixelPoint(0, 0));
        editor.Pane.EndShape(new PixelPoint(64, 64));
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.PreviewBlackout);
        Assert.True(Centre() < 5, "the black-out preview hides the pixels");

        editor.PreviewBlackout = false;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Centre() > 50, "without the preview only the outline is drawn");
        window.Close();
    }

    [AvaloniaFact]
    public void Save_dialog_offers_the_blackout_editor()
    {
        using var db = Olympus_2.Tests.Infrastructure.TestDatabase.Create();
        var vm = new SaveSeriesViewModel(new DialogManager(), Array.Empty<ImportedSeries>());
        Assert.True(vm.CanBlackOut);
    }

    [AvaloniaFact]
    public async Task Suggesting_from_an_unreadable_file_says_so_instead_of_reporting_no_regions()
    {
        using var t = new TempFolder();
        var series = await UltrasoundSeries(t, withRegions: true);
        using var editor = new BlackoutEditorViewModel(new DialogManager(), series);
        await editor.Pane.LoadTask;
        File.Delete(series.Slices[0].FilePath);

        editor.SuggestFromRegionsCommand.Execute(null);

        Assert.Empty(editor.Regions);
        Assert.Equal("Could not read the image file to suggest rectangles from.", editor.StatusText);
    }
}
