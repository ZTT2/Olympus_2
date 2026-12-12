using System.Globalization;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>The Image quality tab: ROI sets (DCM.05) and z-profiles (DCM.06).</summary>
public class ImageQualityTabTests
{
    /// <summary>A 100 × 100 image, 1 mm pixels, air (-1000) around a 60 mm water disc (0) centred at (50, 50).</summary>
    private static ImageFrame Phantom(float water = 0)
    {
        var v = new float[100 * 100];
        for (var y = 0; y < 100; y++)
        for (var x = 0; x < 100; x++)
            v[y * 100 + x] = (x + 0.5 - 50) * (x + 0.5 - 50) + (y + 0.5 - 50) * (y + 0.5 - 50) <= 30 * 30 ? water : -1000;
        return new ImageFrame(100, 100, v) { RowSpacingMm = 1, ColumnSpacingMm = 1, Units = "HU" };
    }

    [Fact]
    public void Uniformity_set_is_centred_on_the_phantom_with_four_rois_inside_its_edge()
    {
        var items = RoiSet.Place(Phantom(), RoiSetKind.Uniformity5, 100);   // r ≈ 5.6 mm
        Assert.Equal(new[] { "C", "12", "3", "6", "9" }, items.Select(i => i.Label));
        Assert.Equal(50, items[0].Centre.X, 1);
        Assert.Equal(50, items[0].Centre.Y, 1);
        var twelve = items[1];
        Assert.True(twelve.TopLeft.Y > 20 && twelve.Centre.Y < 50);   // inside the disc's top edge (y = 20)
        Assert.Equal(30 - 5.64 - RoiSet.EdgeGapMm, 50 - twelve.Centre.Y, 0);
        Assert.Single(RoiSet.Place(Phantom(), RoiSetKind.Noise1));
    }

    [Fact]
    public void Z_profile_flags_only_a_slice_far_from_the_others()
    {
        var stats = Enumerable.Range(0, 10).Select(i => (i, new RoiStats(i == 4 ? 8 : 0.1 * (i % 3), 6, 0, 0, 100, 100))).ToList();
        var z = ZProfile.From("C", "HU", stats);
        Assert.Equal(new[] { 4 }, z.Outliers.Select(o => o.Slice));
        Assert.Contains("1 outlier: image 5", z.Summary(CultureInfo.InvariantCulture));
        Assert.StartsWith("Image\tMean\tSD", z.PasteText(CultureInfo.InvariantCulture));

        var flat = ZProfile.From("C", "HU", Enumerable.Range(0, 5).Select(i => (i, new RoiStats(0.2 * i, 6, 0, 0, 1, null))));
        Assert.Empty(flat.Outliers);   // steps under 1 HU are never outliers
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task Stamping_adds_measured_rois_and_the_z_profile_reads_every_slice()
    {
        using var t = new TempFolder();
        Olympus_2.Services.Imaging.SyntheticDicom.WriteCtSeries(t.Path, 4);
        var series = Olympus_2.Services.Dicom.DicomSeriesLoader.ScanAsync([t.Path], null, default).GetAwaiter().GetResult().Series.Single();
        using var vm = new DicomViewerViewModel();
        vm.ActivePane.Load(series, (i, _) => Phantom(i));
        await vm.ActivePane.LoadTask;

        vm.StampRoiSetCommand.Execute(null);
        Assert.Equal(5, vm.ActivePane.Annotations.Count);
        Assert.All(vm.ActivePane.Annotations, a => Assert.NotNull(a.Stats));

        vm.ActivePane.Selected = vm.ActivePane.Annotations[0];
        await vm.RunZProfileCommand.ExecuteAsync(null);
        Assert.Equal(new[] { 0.0, 1, 2, 3 }, vm.ZProfileMeans!.Select(m => System.Math.Round(m)));
        Assert.Contains("Z-profile", vm.ImageQualityPasteText(CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task Contact_sheet_uses_the_key_images_or_else_each_pane_and_makes_a_pdf()
    {
        using var t = new TempFolder();
        Olympus_2.Services.Imaging.SyntheticDicom.WriteCtSeries(t.Path, 4);
        var series = Olympus_2.Services.Dicom.DicomSeriesLoader.ScanAsync([t.Path], null, default).GetAwaiter().GetResult().Series.Single();
        using var vm = new DicomViewerViewModel();
        vm.ActivePane.Load(series, (i, _) => Phantom(i));
        await vm.ActivePane.LoadTask;
        vm.StampRoiSetCommand.Execute(null);

        var tiles = await vm.ContactSheetTilesAsync(default);
        var tile = Assert.Single(tiles);
        Assert.Contains("image 1 / 4", tile.Caption[0]);
        Assert.StartsWith("W ", tile.Caption[1]);
        Assert.Equal(2 + 4, tile.Caption.Count);   // at most four measurement lines
        var pdf = Olympus_2.Services.Imaging.ContactSheetPdf.GeneratePdf(new Olympus_2.Services.Imaging.ContactSheet("Test", ["1 pane"], tiles));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }
}
