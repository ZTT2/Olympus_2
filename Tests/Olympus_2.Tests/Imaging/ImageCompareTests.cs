using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>Shared block #25: image difference, blink and swipe (DCM.03, DCM.11), and the slice strip's marks (DCM.12).</summary>
public class ImageCompareTests
{
    private static ImageFrame Frame(int w, int h, float value, string units = "HU") =>
        new(w, h, Enumerable.Repeat(value, w * h).ToArray()) { RowSpacingMm = 1, ColumnSpacingMm = 1, Units = units };

    [Fact]
    public void Difference_is_current_minus_reference_on_the_current_grid()
    {
        var a = Frame(4, 4, 10);
        a.Values[5] = 16;
        var b = Frame(2, 2, 9);   // a coarser reference is sampled onto the 4 × 4 grid
        var d = ImageDifference.Difference(a, b);
        Assert.Equal((4, 4, "HU"), (d.Width, d.Height, d.Units));
        Assert.Equal(1, d.Values[0]);
        Assert.Equal(7, d.Values[5]);
        var s = ImageDifference.Stats(d)!;
        Assert.Equal(7, s.MaxAbs);
        Assert.Equal((1, 1), (s.MaxX, s.MaxY));
        Assert.Equal(16, s.PixelCount);
        Assert.Null(ImageDifference.Stats(d, (_, _) => false));
    }

    [Fact]
    public void Difference_scale_is_centred_on_zero_with_a_ct_default_of_five_hu()
    {
        var w = ImageDifference.Window(5);
        Assert.Equal((0.0, 10.0), (w.Centre, w.Width));
        Assert.Equal(ImageDifference.DefaultRangeCt, ImageDifference.DefaultRange(Frame(2, 2, 0)));
        var lut = ImageDifference.Lut;
        Assert.Equal(0xFFFFFFFFu, lut.Argb[128] | 0x00010101u);   // white (within rounding) at zero
        Assert.Equal(0xFF0000FFu, lut.Argb[0]);
        Assert.Equal(0xFFFF0000u, lut.Argb[255]);
    }

    [Fact]
    public void Swipe_takes_the_left_part_from_one_image_and_the_rest_from_the_other()
    {
        var left = Enumerable.Repeat((byte)1, 4 * 2 * 4).ToArray();
        var right = Enumerable.Repeat((byte)2, 4 * 2 * 4).ToArray();
        var s = ImageDifference.Swipe(left, right, 4, 2, 0.5);
        Assert.Equal(1, s[0]);
        Assert.Equal(1, s[1 * 4]);
        Assert.Equal(2, s[2 * 4]);
        Assert.Equal(2, s[(4 + 3) * 4]);
    }

    [AvaloniaFact]
    public void Compare_shows_a_difference_pane_and_overlays_only_in_the_first_pane()
    {
        using var compare = new ImageCompareViewModel();
        var first = new ViewerPaneViewModel();
        var second = new ViewerPaneViewModel();
        first.ShowComputedFrame(Frame(4, 4, 12), new WindowLevel(0, 100), ColourLuts.Grey, "A");
        second.ShowComputedFrame(Frame(4, 4, 10), new WindowLevel(0, 100), ColourLuts.Grey, "B");
        compare.SetPanes(first, second);

        compare.SetModeCommand.Execute("Difference");
        Assert.True(compare.IsDifference);
        Assert.NotNull(compare.DifferencePane.Frame);
        Assert.Equal(2, compare.DifferencePane.Frame!.Values[0]);
        Assert.Equal(5m, compare.DifferenceRange);
        Assert.Contains("Mean Δ +2.0", compare.DifferenceSummary);

        compare.SetModeCommand.Execute("Swipe");
        Assert.Same(second, compare.OverlayFor(first));
        Assert.Null(compare.OverlayFor(second));
        Assert.Null(compare.DifferencePane.Frame);
        compare.SwipeFraction = 2;
        Assert.Equal(1, compare.SwipeFraction);

        compare.SetModeCommand.Execute("Swipe");   // the same mode again goes back to side by side
        Assert.True(compare.IsSideBySide);
        Assert.Null(compare.OverlayFor(first));
    }

    [AvaloniaFact]
    public void The_viewer_compares_only_in_the_one_by_two_layout_and_adds_a_third_column_for_the_difference()
    {
        using var vm = new DicomViewerViewModel();
        Assert.False(vm.CanCompare);
        Assert.Null(vm.Compare.First);
        vm.Layout = 2;
        Assert.True(vm.CanCompare);
        Assert.Same(vm.Panes[0], vm.Compare.First);
        vm.Compare.Mode = ImageCompareMode.Difference;
        Assert.Equal(3, vm.PaneColumns);
        Assert.Equal(3, vm.DisplayPanes.Count);
        Assert.Same(vm.Compare.DifferencePane, vm.DisplayPanes[2]);
        vm.Layout = 4;
        Assert.True(vm.Compare.IsSideBySide);
        Assert.Equal(4, vm.DisplayPanes.Count);
        Assert.Equal(2, vm.PaneColumns);
    }

    [AvaloniaFact]
    public void Slice_strip_marks_stations_and_measured_slices()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 5);
        var series = Olympus_2.Services.Dicom.DicomSeriesLoader.ScanAsync([t.Path], null, default).GetAwaiter().GetResult().Series.Single();
        var pane = new ViewerPaneViewModel();
        pane.Load(series, (_, _) => Frame(8, 8, 0));
        pane.AnnotationsOf(3).Add(new Annotation(AnnotationKind.Distance));
        pane.StationSlices = new System.Collections.Generic.Dictionary<int, string> { [1] = "Module 1" };

        var marks = pane.SliceMarks();
        Assert.Equal(new[] { (1, SliceMarkKind.Station), (3, SliceMarkKind.Measurement) }, marks.Select(m => (m.SliceIndex, m.Kind)));
        Assert.Equal("Module 1", marks[0].Text);
    }
}
