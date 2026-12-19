using Olympus.PhantomQa.Xray;

namespace Olympus.PhantomQa.Tests;

/// <summary>B3.25: the light field check from a DR image, on painted images with known edges and corner markers.</summary>
public class LightFieldAnalyzerTests
{
    private static readonly LightFieldAnalyzer Analyzer = new();

    private static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>
    /// 600 × 600 pixels of 0.5 mm: unexposed 50, the X-ray field (columns 100–499, rows 80–519) at 1000, noise SD 10, and a coin of
    /// radius 16 pixels (signal 60) centred on each light field corner.
    /// </summary>
    private static QaSeries Image((double C, double R)[] coins, Dictionary<string, string>? attributes = null, double inField = 1000, double outside = 50)
    {
        const int Size = 600;
        var random = new Random(11);
        var values = new float[Size * Size];
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
            {
                bool field = c >= 100 && c < 500 && r >= 80 && r < 520;
                bool coin = coins.Any(k => (c - k.C) * (c - k.C) + (r - k.R) * (r - k.R) <= 16 * 16);
                double v = coin ? outside + 10 : field ? inField : outside;
                values[r * Size + c] = (float)(v + 10 * Gaussian(random));
            }
        return new QaSeries("DX", string.Empty, [new QaSlice(values, Size, Size, 0.5, 0.5, [0, 0, 0], [1, 0, 0, 0, 1, 0], 0)],
            attributes ?? new Dictionary<string, string> { [QaAttributes.SidMm] = "1000" });
    }

    private static PhantomAnalysisResult Analyse(QaSeries series) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(LightFieldAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(LightFieldAnalyzer.Preset),
            TestContext.Current.CancellationToken);

    private static double Measured(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test).Measured!.Value;

    [Fact]
    public void Markers_inside_the_field_give_each_edge_offset_and_the_sums_against_two_percent()
    {
        var result = Analyse(Image([(110, 100), (480, 100), (110, 510), (480, 510)]));
        // X-ray edges at the 50 % crossings 99.5, 499.5, 79.5, 519.5 (pixel centres): offsets 5.25, 9.75, 10.25, 4.75 mm
        Assert.Equal(5.25, Measured(result, LightFieldAnalyzer.LeftTest), tolerance: 0.1);
        Assert.Equal(9.75, Measured(result, LightFieldAnalyzer.RightTest), tolerance: 0.1);
        Assert.Equal(10.25, Measured(result, LightFieldAnalyzer.TopTest), tolerance: 0.1);
        Assert.Equal(4.75, Measured(result, LightFieldAnalyzer.BottomTest), tolerance: 0.1);
        Assert.Equal(15, Measured(result, LightFieldAnalyzer.SumXTest), tolerance: 0.3);
        Assert.Equal(200, Measured(result, LightFieldAnalyzer.FieldWidthTest), tolerance: 0.3);
        Assert.Equal(20, result.Readings[LightFieldAnalyzer.LimitReading], 6);
        Assert.StartsWith("Within the limit 20.0 mm", result.Metrics.Single(m => m.Test == LightFieldAnalyzer.SumYTest).Detail);
        Assert.Equal(4, result.Rois.Count);
    }

    [Fact]
    public void A_marker_cut_by_the_field_edge_is_found_by_its_arc_and_the_offset_is_negative()
    {
        // the left coins sit 4.5 pixels outside the X-ray field's left edge: only their right part shows
        var result = Analyse(Image([(95, 100), (480, 100), (95, 510), (480, 510)]));
        Assert.Equal(-2.25, Measured(result, LightFieldAnalyzer.LeftTest), tolerance: 0.5);
        Assert.Contains("inside the light edge", result.Metrics.Single(m => m.Test == LightFieldAnalyzer.LeftTest).Detail);
    }

    [Fact]
    public void Distances_move_to_the_marker_plane_and_the_limit_follows_the_source_to_object_distance()
    {
        var attributes = new Dictionary<string, string> { [QaAttributes.SidMm] = "1000", [QaAttributes.SodMm] = "900" };
        var result = Analyse(Image([(110, 100), (480, 100), (110, 510), (480, 510)], attributes));
        Assert.Equal(5.25 * 0.9, Measured(result, LightFieldAnalyzer.LeftTest), tolerance: 0.1);
        Assert.Equal(18, result.Readings[LightFieldAnalyzer.LimitReading], 6);
    }

    [Fact]
    public void Reversed_polarity_reads_the_same_and_a_sum_over_the_limit_says_so()
    {
        var result = Analyse(Image([(140, 120), (470, 120), (140, 500), (470, 500)], inField: 50, outside: 1000));
        Assert.Equal(20.25, Measured(result, LightFieldAnalyzer.LeftTest), tolerance: 0.1);
        Assert.StartsWith("Over the limit", result.Metrics.Single(m => m.Test == LightFieldAnalyzer.SumXTest).Detail);
    }

    [Fact]
    public void A_missing_marker_or_an_uncollimated_image_says_what_to_do()
    {
        var result = Analyse(Image([(110, 100), (480, 100), (110, 510)]));
        var left = result.Metrics.Single(m => m.Test == LightFieldAnalyzer.LeftTest);
        Assert.Null(left.Measured);
        Assert.Contains("lower right", left.Missing);
        Assert.NotNull(result.Metrics.Single(m => m.Test == LightFieldAnalyzer.FieldWidthTest).Measured);

        var flat = new QaSeries("DX", string.Empty, [new QaSlice(Enumerable.Repeat(1000f, 200 * 200).ToArray(), 200, 200, 0.5, 0.5, [0, 0, 0], [1, 0, 0, 0, 1, 0], 0)],
            new Dictionary<string, string>());
        Assert.Throws<PhantomAnalysisException>(() => Analyse(flat));
    }

    [Fact]
    public void A_series_named_for_collimation_chooses_the_light_field_check()
    {
        Assert.Equal(LightFieldAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("DX", "Light field congruence")?.Id);
        Assert.NotEqual(LightFieldAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("DX", "Chest PA")?.Id);
    }

    [Fact]
    public void A_marker_belongs_to_one_corner_at_most()
    {
        // a small field: one marker sits within reach of both upper corners, the nearer one takes it
        var field = new LightFieldAnalyzer.Field(0, 40, 0, 100, 1, 0, null);
        var corners = LightFieldAnalyzer.CornerMarkers(field, [new LightFieldAnalyzer.Marker(15, 2, 20)]);

        Assert.Single(corners, c => c.Marker is not null);
        Assert.Equal("Upper left", corners.Single(c => c.Marker is not null).Name);
    }
}
