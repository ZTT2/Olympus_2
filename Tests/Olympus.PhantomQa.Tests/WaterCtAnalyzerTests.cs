using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>The water phantom analysis for daily CT QC (ADD-015 Phase 3), on painted water cylinders with known answers.</summary>
public class WaterCtAnalyzerTests
{
    private const int Size = 300;
    private const double Spacing = 0.8;
    private static readonly WaterCtAnalyzer Analyzer = new();

    /// <summary>
    /// Five slices, the phantom (radius 105 mm at (10, −6) mm, water at <paramref name="water"/> HU plus <paramref name="top"/> HU in its
    /// upper third) on slices 1–3 and air on 0 and 4.
    /// </summary>
    private static CtImageVolume Cylinder(double water = 2, double top = 4, double noiseSd = 3)
    {
        double first = -(Size - 1) / 2.0 * Spacing;
        var random = new Random(5);
        var values = new float[5 * Size * Size];
        for (int s = 0; s < 5; s++)
            for (int row = 0; row < Size; row++)
                for (int col = 0; col < Size; col++)
                {
                    double x = first + col * Spacing - 10, y = first + row * Spacing + 6;
                    bool inside = s is >= 1 and <= 3 && x * x + y * y <= 105 * 105;
                    double noise = noiseSd * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                    values[(s * Size + row) * Size + col] = inside ? (float)(water + (y < -35 ? top : 0) + noise) : -1000f;
                }
        return new CtImageVolume
        {
            Columns = Size, Rows = Size, PixelSpacingMm = Spacing, SliceThicknessMm = 5, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = [0.0, 5, 10, 15, 20], Hu = values, Method = "FBP", Kernel = "Standard",
        };
    }

    private static PhantomAnalysisResult Analyse(CtImageVolume v, Dictionary<string, int>? pins = null) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(WaterCtAnalyzer.AxialRole, AcrPainter.Series(v)),
            new PhantomAnalysisSettings(WaterCtAnalyzer.DailyPreset, pins ?? new Dictionary<string, int>()));

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    [Fact]
    public void The_middle_slice_of_the_phantom_gives_water_noise_and_uniformity()
    {
        var result = Analyse(Cylinder());

        var station = result.Fit.Stations.Single();
        Assert.Equal(10.0, station.ZMm);
        Assert.InRange(station.CentreXMm!.Value, 9, 11);
        Assert.InRange(station.CentreYMm!.Value, -7, -5);
        Assert.InRange(Metric(result, WaterCtAnalyzer.WaterTest).Measured!.Value, 1.5, 2.5);
        Assert.InRange(Metric(result, WaterCtAnalyzer.NoiseTest).Measured!.Value, 2.7, 3.3);
        // the 12 o'clock ROI sits in the upper third, 4 HU above the rest
        Assert.InRange(Metric(result, WaterCtAnalyzer.UniformityTest).Measured!.Value, 3.4, 4.6);
        Assert.True(Metric(result, WaterCtAnalyzer.ArtifactsTest).Manual);
        Assert.Equal(5, result.Rois.Count);
        Assert.InRange(result.Readings[PhantomReadings.Mean(WaterCtAnalyzer.EdgeRoi("12"))], 5.5, 6.5);
        Assert.InRange(result.Readings[PhantomReadings.Sd(WaterCtAnalyzer.CentreRoi)], 2.7, 3.3);
    }

    [Fact]
    public void A_pinned_slice_is_measured_and_one_without_the_phantom_is_refused()
    {
        var v = Cylinder();
        // AcrPainter.Series lists the slices last first: viewer index 3 is slice 1 (z 5 mm), viewer index 0 is slice 4 (air)
        var pinned = Analyse(v, new() { [WaterCtAnalyzer.CentreStation] = 3 });
        Assert.Equal(5.0, pinned.Fit.Stations.Single().ZMm);
        Assert.Equal(StationState.Pinned, pinned.Fit.Stations.Single().State);
        Assert.Throws<PhantomAnalysisException>(() => Analyse(v, new() { [WaterCtAnalyzer.CentreStation] = 0 }));
    }

    [Fact]
    public void A_series_without_a_phantom_is_refused()
    {
        var empty = Cylinder();
        Array.Fill(empty.Hu, -1000f);
        Assert.Throws<PhantomAnalysisException>(() => Analyse(empty));
    }

    [Theory]
    [InlineData("Daily QA water", null, false, WaterCtAnalyzer.AnalyzerId)]
    [InlineData("ACR QC abdomen", null, false, AcrCt464Analyzer.AnalyzerId)]
    [InlineData("Head 5 mm", null, true, WaterCtAnalyzer.AnalyzerId)]
    [InlineData("Head 5 mm", null, false, AcrCt464Analyzer.AnalyzerId)]
    [InlineData("Water", AcrCt464Analyzer.AnalyzerId, false, AcrCt464Analyzer.AnalyzerId)]
    public void The_CT_analyzer_follows_the_kept_analysis_then_daily_QC_then_the_description(string text, string? kept, bool dailyQc, string expected) =>
        Assert.Equal(expected, PhantomAnalyzers.Choose("CT", text, kept, dailyQc)!.Id);
}
