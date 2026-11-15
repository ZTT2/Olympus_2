using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Phase 3 end to end: the Preview recipe on the ACR CT phantom at 120 kV (CPU, fixed seed) is written by the DICOM writer and read
/// back by the series loader: the series opens, is flagged simulated, keeps the geometry, and the water ROI mean agrees within 1 HU.
/// </summary>
public sealed class PipelineToDicomTests : IDisposable
{
    private const double Kv = 120.0, MAs = 200.0;
    private const ulong Seed = 3;
    private const double ToleranceHu = 1.0;
    private const double GeometryToleranceMm = 1e-3;   // DICOM decimal strings keep 16 characters

    /// <summary>Centre and radius of the ROI in the water background of the phantom's first module, scanner mm (clear of the inserts and the band).</summary>
    private const double RoiX = 0.0, RoiY = 0.0, RoiRadiusMm = 10.0;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "OlympusTests", "sim-p2d-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // A scan can leave a file briefly locked (a known flaky cause elsewhere), so deletion is retried.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); return; }
            catch (IOException) { Thread.Sleep(100); }
            catch (UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }

    [Fact]
    public async Task Preview_series_written_as_dicom_reads_back_simulated_with_the_same_geometry_and_water_hu()
    {
        var ct = TestContext.Current.CancellationToken;
        var unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");
        var pipeline = new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());
        var result = pipeline.Run(new CtAcquisitionRequest
        {
            Phantom = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1"),
            Unit = unit,
            Kv = Kv,
            MAs = MAs,
            Recipe = SimulationRecipe.Preview,
            Kernel = FbpKernel.Standard,
            Seed = Seed,
        }, null, ct);
        var v = result.Volume;

        var written = await DicomSimulationWriter.WriteAsync(
            new SimulationDicomRequest(v, unit.Name, Kv, MAs, v.Kernel, "HFS", "Simulated ACR study", "Simulated ACR CT", result.Fingerprint.ToJson(), _folder), null, ct);
        Assert.Equal(v.SliceCount, written.Files.Count);

        var scan = await DicomSeriesLoader.ScanAsync(new[] { _folder }, null, ct);
        var series = Assert.Single(scan.Series);
        Assert.True(series.IsSimulated);
        Assert.All(series.Slices, h => Assert.True(h.IsSimulated));
        Assert.Equal(v.SliceCount, series.Slices.Count);

        var info = series.Slices[0].Image!;
        Assert.Equal(v.Rows, info.Rows);
        Assert.Equal(v.Columns, info.Columns);
        Assert.Equal(v.PixelSpacingMm, info.RowSpacingMm!.Value, GeometryToleranceMm);
        Assert.Equal(v.PixelSpacingMm, info.ColumnSpacingMm!.Value, GeometryToleranceMm);
        Assert.Equal(v.FirstPixelCentreMm.X, info.Position![0], GeometryToleranceMm);
        Assert.Equal(v.FirstPixelCentreMm.Y, info.Position[1], GeometryToleranceMm);
        Assert.Equal(v.SliceCentresZMm[0], info.Position[2], GeometryToleranceMm);
        Assert.Equal(new[] { 1.0, 0, 0, 0, 1, 0 }, info.Orientation!);

        var (header, frameIndex) = series.FrameAt(0);
        var frame = DicomPixelLoader.Load(header, frameIndex);
        Assert.Equal(v.Columns, frame.Width);
        double written0 = RoiMean(v.Columns, v.Rows, v, (c, r) => v.At(0, r, c));
        double reread = RoiMean(v.Columns, v.Rows, v, (c, r) => frame.ValueAt(c, r));
        Assert.InRange(written0, -20, 20);   // it is the water background
        Assert.Equal(written0, reread, ToleranceHu);

        // End-to-end orientation, from the re-read geometry only: the insert ROIs are placed from the scanner-frame insert centres
        // converted to pixel indices with the re-read Image Position (Patient) and Pixel Spacing.
        var acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");
        var hfs = PhantomPlacement.Default.ToTransform();
        double[] position = info.Position!;
        double columnSpacing = info.ColumnSpacingMm!.Value, rowSpacing = info.RowSpacingMm!.Value;
        double InsertMean(string id)
        {
            var centre = hfs.TransformPoint(acr.AllRegions.Single(r => r.Id == id).Solid.Transform!.TranslationMm);
            double col = (centre.X - position[0]) / columnSpacing, row = (centre.Y - position[1]) / rowSpacing;
            if (id == BoneInsert) Assert.True(col > info.Columns / 2.0 && row < info.Rows / 2.0, $"bone at column {col:F1}, row {row:F1}: not upper right");
            if (id == PolyethyleneInsert) Assert.True(col < info.Columns / 2.0 && row < info.Rows / 2.0, $"polyethylene at column {col:F1}, row {row:F1}: not upper left");
            double radius = InsertRoiRadiusMm / columnSpacing, sum = 0;
            var n = 0;
            for (var r = (int)(row - radius); r <= (int)(row + radius) + 1; r++)
            for (var c = (int)(col - radius); c <= (int)(col + radius) + 1; c++)
            {
                if ((c - col) * (c - col) + (r - row) * (r - row) >= radius * radius) continue;
                sum += frame.ValueAt(c, r);
                n++;
            }
            Assert.True(n > 0, "empty insert ROI");
            return sum / n;
        }
        string[] inserts = [BoneInsert, PolyethyleneInsert, "m1/insert-acrylic", "m1/insert-air", "m1/insert-water"];
        var means = inserts.ToDictionary(id => id, InsertMean);
        Assert.Equal(BoneInsert, means.MaxBy(m => m.Value).Key);       // upper right is the brightest insert
        Assert.True(means[PolyethyleneInsert] < reread - 50, $"polyethylene {means[PolyethyleneInsert]:F0} HU is not darker than water {reread:F0} HU");
    }

    private const string BoneInsert = "m1/insert-bone", PolyethyleneInsert = "m1/insert-polyethylene";

    /// <summary>Radius of the ROI inside each 25 mm insert, mm (clear of the edge blur).</summary>
    private const double InsertRoiRadiusMm = 6.0;

    private static double RoiMean(int columns, int rows, CtImageVolume v, Func<int, int, double> pixel)
    {
        double sum = 0;
        var n = 0;
        for (var r = 0; r < rows; r++)
        for (var c = 0; c < columns; c++)
        {
            double dx = v.FirstPixelCentreMm.X + c * v.PixelSpacingMm - RoiX, dy = v.FirstPixelCentreMm.Y + r * v.PixelSpacingMm - RoiY;
            if (dx * dx + dy * dy >= RoiRadiusMm * RoiRadiusMm) continue;
            sum += pixel(c, r);
            n++;
        }
        Assert.True(n > 0, "empty ROI");
        return sum / n;
    }
}
