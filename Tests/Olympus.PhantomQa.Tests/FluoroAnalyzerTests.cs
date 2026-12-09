using Olympus.PhantomQa.Fluoro;

namespace Olympus.PhantomQa.Tests;

/// <summary>The fluoroscopy test pattern analysis (item 31), on painted fields with known size and shading.</summary>
public class FluoroAnalyzerTests
{
    private const int Size = 512;
    private const double Spacing = 0.4;
    private static readonly FluoroAnalyzer Analyzer = new();

    /// <summary>
    /// A round field (radius 200 px about the centre) at 1000 that falls off by <paramref name="falloff"/> towards 3 o'clock (a fraction per
    /// 200 px right of the centre), 50 outside; <paramref name="inverted"/> swaps the levels (a field stored dark).
    /// </summary>
    private static QaSeries Image(double falloff = 0.1, bool inverted = false, bool edge = true, Dictionary<string, string>? attributes = null, string modality = "RF")
    {
        var random = new Random(3);
        var values = new float[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                double dx = x - 255.5, dy = y - 255.5;
                bool inside = !edge || dx * dx + dy * dy <= 200 * 200;
                double field = 1000 * (1 - falloff * Math.Max(0, dx) / 200);
                double noise = 5 * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                double v = inside ? field + noise : 50 + noise;
                values[y * Size + x] = (float)(inverted ? 1100 - v : v);
            }
        var slice = new QaSlice(values, Size, Size, Spacing, Spacing, [0, 0, 0], [1, 0, 0, 0, 1, 0], 0);
        return new QaSeries(modality, string.Empty, [slice], attributes ?? new Dictionary<string, string> { [QaAttributes.Kvp] = "72", [QaAttributes.TubeCurrentMa] = "2.4" });
    }

    private static PhantomAnalysisResult Analyse(QaSeries series) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(FluoroAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(FluoroAnalyzer.FivePreset));

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    [Fact]
    public void A_round_field_is_measured_and_its_shading_shows_as_uniformity()
    {
        var result = Analyse(Image());

        Assert.Equal(401 * Spacing, Metric(result, FluoroAnalyzer.FieldWidthTest).Measured!.Value, 2.0);
        Assert.Equal(401 * Spacing, Metric(result, FluoroAnalyzer.FieldHeightTest).Measured!.Value, 2.0);
        Assert.Contains("round", Metric(result, FluoroAnalyzer.FieldWidthTest).Detail, StringComparison.Ordinal);
        // the 3 o'clock ROI sits 30 % of the 401 px field right of the centre: 120 px, 0.1 × 120 / 200 = 6 % darker
        Assert.Equal(6.0, Metric(result, FluoroAnalyzer.UniformityTest).Measured!.Value, 0.5);
        Assert.Equal(5, result.Rois.Count);
        Assert.Equal(72, result.Readings[PhantomReadings.Kvp]);
        Assert.Equal(2.4, result.Readings[FluoroAnalyzer.TubeCurrentReading], 6);
    }

    [Fact]
    public void A_field_stored_dark_is_found_too()
    {
        var result = Analyse(Image(falloff: 0, inverted: true));

        Assert.Equal(401 * Spacing, Metric(result, FluoroAnalyzer.FieldWidthTest).Measured!.Value, 2.0);
        Assert.True(Metric(result, FluoroAnalyzer.UniformityTest).Measured < 1);
    }

    [Fact]
    public void Without_an_edge_the_whole_image_is_the_field()
    {
        var result = Analyse(Image(falloff: 0, edge: false));

        Assert.Equal(Size * Spacing, Metric(result, FluoroAnalyzer.FieldWidthTest).Measured!.Value, 0.01);
        Assert.Contains(result.Fit.Notes, n => n.Contains("No collimation", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_pixel_size_the_field_is_not_measured_in_mm()
    {
        var result = Analyse(Image(attributes: new Dictionary<string, string> { [QaAttributes.PixelSpacingKnown] = "false" }));

        Assert.NotNull(Metric(result, FluoroAnalyzer.FieldWidthTest).Missing);
        Assert.NotNull(Metric(result, FluoroAnalyzer.UniformityTest).Measured);
    }

    [Fact]
    public void The_mesh_and_low_contrast_target_wait_to_be_read_by_eye()
    {
        var result = Analyse(Image());

        foreach (var test in new[] { FluoroAnalyzer.MeshTest, FluoroAnalyzer.LowContrastTargetTest, FluoroAnalyzer.LowContrastLevelTest })
        {
            var m = Metric(result, test);
            Assert.True(m.Manual);
            Assert.Null(m.Measured);
            Assert.Null(m.Missing);
        }
    }

    [Theory]
    [InlineData("RF")]
    [InlineData("XA")]
    public void Fluoroscopy_images_have_an_analyzer(string modality)
    {
        var analyzer = Assert.Single(PhantomAnalyzers.For(Image(modality: modality)));
        Assert.Equal(FluoroAnalyzer.AnalyzerId, analyzer.Id);
        Assert.Empty(analyzer.Families);
    }
}
