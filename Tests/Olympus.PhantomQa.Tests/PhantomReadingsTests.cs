using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Tests;

/// <summary>The raw readings an ACR CT analysis keeps for filling a test's input pages, and the module-3 bead distance (ADD-015 Phase 1).</summary>
public class PhantomReadingsTests
{
    private static readonly AcrCt464Analyzer Analyzer = new();
    private const int Size = 256;
    private const double Spacing = 0.85;

    private static PhantomAnalysisResult Analyse(QaSeries series) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(AcrCt464Analyzer.AxialRole, series), PhantomAnalysisSettings.For(AcrCt464Analyzer.Acr2017Preset),
            TestContext.Current.CancellationToken);

    /// <summary>Two bright pixels on the z = 80 mm slice (module 3), ±<paramref name="offset"/> pixels from (cx, cy) mm on both axes; returns their distance, mm.</summary>
    private static double PaintBeads(CtImageVolume v, double cx, double cy, int offset, float hu = 400)
    {
        int slice = v.SliceCentresZMm.ToList().IndexOf(80);
        int Col(double x) => (int)Math.Round((x - v.FirstPixelCentreMm.X) / v.PixelSpacingMm);
        int Row(double y) => (int)Math.Round((y - v.FirstPixelCentreMm.Y) / v.PixelSpacingMm);
        int c = Col(cx), r = Row(cy);
        v.Hu[(slice * v.Rows + r - offset) * v.Columns + c - offset] += hu;
        v.Hu[(slice * v.Rows + r + offset) * v.Columns + c + offset] += hu;
        return Math.Sqrt(2) * 2 * offset * v.PixelSpacingMm;
    }

    [Fact]
    public void The_readings_hold_each_ROI_mean_and_SD_and_the_header_values()
    {
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(12, -8, 3, 6), AcrPainter.Range(-20, 140, 5), noiseSd: 5));
        series = series with { Attributes = new Dictionary<string, string>(series.Attributes) { [QaAttributes.Kvp] = "120" } };
        var result = Analyse(series);
        var metrics = result.Metrics.ToDictionary(m => m.Test);

        foreach (string insert in TruthRois.Inserts)
            Assert.Equal(metrics["ct-number:" + insert].Measured!.Value, result.Readings[PhantomReadings.Mean(insert)], 6);
        Assert.Equal(metrics["noise"].Measured!.Value, result.Readings[PhantomReadings.Sd(TruthRois.UniformityCentre)], 6);
        foreach (var (hour, _, _) in TruthRois.EdgeHours) Assert.True(result.Readings.ContainsKey(PhantomReadings.Mean(TruthRois.Edge(hour))));
        Assert.InRange(result.Readings[PhantomReadings.Sd(TruthRois.RodBackground)], 4, 6);
        Assert.Equal(120.0, result.Readings[PhantomReadings.Kvp]);
        Assert.Equal(5.0, result.Readings[PhantomReadings.SliceThicknessMm]);
    }

    /// <summary>A water disc of radius 100 mm at (cx, cy) with noise, one slice at z = 80 mm, air outside.</summary>
    private static CtImageVolume Disc(double cx, double cy, double noiseSd = 5)
    {
        double first = -(Size - 1) / 2.0 * Spacing;
        var random = new Random(3);
        var values = new float[Size * Size];
        for (int row = 0; row < Size; row++)
            for (int col = 0; col < Size; col++)
            {
                double x = first + col * Spacing - cx, y = first + row * Spacing - cy;
                values[row * Size + col] = x * x + y * y <= 100 * 100
                    ? (float)(noiseSd * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()))
                    : -1000f;
            }
        return new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = Spacing, SliceThicknessMm = 5, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = [80.0], Hu = values, Method = "FBP", Kernel = "Standard",
        };
    }

    [Fact]
    public void The_two_beads_give_their_distance_and_a_slice_without_them_gives_none()
    {
        var volume = Disc(12, -8);
        var phantom = new Circle(12, -8, 100);
        Assert.Null(BeadDistance.Find(volume, 0, phantom));

        double expected = PaintBeads(volume, 12, -8, 42);
        var beads = BeadDistance.Find(volume, 0, phantom);
        Assert.NotNull(beads);
        Assert.Equal(expected, beads.DistanceMm, 0.3);
    }

    [Fact]
    public void A_very_bright_bead_does_not_hide_a_faint_one()
    {
        var volume = Disc(0, 0);
        int c = (int)Math.Round((0 - volume.FirstPixelCentreMm.X) / Spacing);
        volume.Hu[(c - 42) * Size + c - 42] += 20000;   // a bead the size of a pixel: tungsten carbide at full CT number
        volume.Hu[(c + 42) * Size + c + 42] += 120;     // a bead mostly outside the slice
        var beads = BeadDistance.Find(volume, 0, new Circle(0, 0, 100));
        Assert.NotNull(beads);
        Assert.Equal(Math.Sqrt(2) * 84 * Spacing, beads.DistanceMm, 0.3);
    }

    [Fact]
    public void The_analysis_reports_the_bead_distance_and_keeps_it_as_a_reading()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(12, -8, 0, 6), AcrPainter.Range(-20, 140, 5), noiseSd: 5);
        int plane = volume.Rows * volume.Columns, slice = volume.SliceCentresZMm.ToList().IndexOf(80);
        Array.Copy(volume.Hu, (slice - 1) * plane, volume.Hu, slice * plane, plane);   // without the model's own beads
        double expected = PaintBeads(volume, 12, -8, 42);
        var result = Analyse(AcrPainter.Series(volume));
        var distance = result.Metrics.Single(m => m.Test == AcrCt464Analyzer.DistanceTest);
        Assert.Null(distance.Missing);
        Assert.Equal(expected, distance.Measured!.Value, 0.5);
        Assert.Equal(100.0, distance.Expected);
        Assert.Equal(distance.Measured.Value, result.Readings[PhantomReadings.BeadDistanceMm]);
    }

    [Fact]
    public void Without_beads_the_distance_row_says_to_measure_by_hand()
    {
        // the painted model's own beads can fall on a pixel centre: the bead slice is replaced by its neighbour, which has none
        var volume = AcrPainter.Paint(AcrPainter.Pose(), AcrPainter.Range(-20, 140, 5), noiseSd: 5);
        int plane = volume.Rows * volume.Columns, beads = volume.SliceCentresZMm.ToList().IndexOf(80);
        Array.Copy(volume.Hu, (beads - 1) * plane, volume.Hu, beads * plane, plane);
        var result = Analyse(AcrPainter.Series(volume));
        var distance = result.Metrics.Single(m => m.Test == AcrCt464Analyzer.DistanceTest);
        Assert.Null(distance.Measured);
        Assert.Contains("by hand", distance.Missing, StringComparison.Ordinal);
        Assert.False(result.Readings.ContainsKey(PhantomReadings.BeadDistanceMm));
    }
}
