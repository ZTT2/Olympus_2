using Olympus.PhantomQa.Us;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// The ultrasound general-purpose phantom analysis (item 31), on painted B-mode images with known answers: speckle that fades 0.5 dB/mm
/// into a noise floor 50 dB down (so the depth of penetration is 100 mm), pins every 10 mm, a dropout band, and text around the image.
/// </summary>
public class UltrasoundAnalyzerTests
{
    private const int Rows = 900, Columns = 600, X0 = 100, Y0 = 50, X1 = 499, Y1 = 849;
    private const double Spacing = 0.2;
    private static readonly UltrasoundAnalyzer Analyzer = new();

    /// <summary>
    /// The image: the area (X0, Y0)–(X1, Y1), 80 × 160 mm at 0.2 mm, log-compressed (4 grey levels per dB). Pins: a column at x = 40 mm, depths
    /// 20–90 mm (8 pins), and a row at depth 60 mm, x = 20–60 mm (5 pins), spaced <paramref name="pinStep"/> mm. <paramref name="dropout"/>
    /// darkens x = 10–14 mm by 20 dB. Text blocks sit above and beside the area.
    /// </summary>
    private static QaSeries Image(bool header = true, bool calibrated = true, bool dropout = false, double pinStep = 10, string modality = "US")
    {
        var random = new Random(11);
        var values = new float[Rows * Columns];
        double noise = Math.Pow(10, -5);
        var pins = new List<(double X, double D)>();
        for (int i = 0; i < 8; i++) pins.Add((40, 20 + i * pinStep));
        for (int i = 0; i < 5; i++) if (i != 2) pins.Add((20 + i * pinStep, 60));
        for (int y = Y0; y <= Y1; y++)
            for (int x = X0; x <= X1; x++)
            {
                double d = (y - Y0) * Spacing, xmm = (x - X0) * Spacing;
                double s = Math.Pow(10, -0.5 * d / 10);
                double intensity = s * Exponential(random) + noise * Exponential(random);
                foreach (var (px, pd) in pins)
                {
                    double ax = (xmm - px) / 1.0, ay = (d - pd) / 0.3;
                    if (ax * ax + ay * ay < 25) intensity += 300 * s * Math.Exp(-(ax * ax + ay * ay) / 2);   // 25 dB above the speckle
                }
                if (dropout && xmm is >= 10 and < 14) intensity *= 0.01;
                values[y * Columns + x] = (float)Math.Clamp(4 * 10 * Math.Log10(intensity) + 220, 0, 255);
            }
        // annotations around the image: a title above, a text column to the right and a logo
        for (int y = 10; y < 30; y++) for (int x = 10; x < 300; x++) values[y * Columns + x] = (x / 3 % 2 == 0) ? 255 : 0;
        for (int y = 100; y < 400; y++) for (int x = 520; x < 590; x++) values[y * Columns + x] = (y / 4 % 3 == 0) ? 230 : 0;
        for (int y = 870; y < 895; y++) for (int x = 450; x < 590; x++) values[y * Columns + x] = 200;
        var attributes = new Dictionary<string, string>();
        if (header) attributes[QaAttributes.ImageRegion] = $"{X0} {Y0} {X1} {Y1}";
        if (!calibrated) attributes[QaAttributes.PixelSpacingKnown] = "false";
        var slice = new QaSlice(values, Rows, Columns, Spacing, Spacing, [0, 0, 0], [1, 0, 0, 0, 1, 0], 0);
        return new QaSeries(modality, string.Empty, [slice], attributes);
    }

    private static double Exponential(Random random) => -Math.Log(1 - random.NextDouble());

    private static PhantomAnalysisResult Analyse(QaSeries series) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(UltrasoundAnalyzer.ImageRole, series), PhantomAnalysisSettings.For(UltrasoundAnalyzer.DefaultPreset));

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    [Fact]
    public void The_depth_of_penetration_is_where_the_echoes_meet_the_noise_floor()
    {
        var result = Analyse(Image());

        Assert.Null(Metric(result, UltrasoundAnalyzer.PenetrationTest).Missing);
        Assert.Equal(100, result.Readings[UltrasoundAnalyzer.PenetrationReading], 5.0);
        Assert.Equal(10, Metric(result, UltrasoundAnalyzer.PenetrationTest).Measured!.Value, 0.5);   // shown in cm, as the test page has it
    }

    [Fact]
    public void Pin_columns_and_rows_give_the_distances_and_their_whole_centimetre_targets()
    {
        var result = Analyse(Image());

        Assert.Equal(70, result.Readings[UltrasoundAnalyzer.VerticalTargetReading], 6);
        Assert.Equal(70, result.Readings[UltrasoundAnalyzer.VerticalReading], 0.6);
        Assert.Equal(40, result.Readings[UltrasoundAnalyzer.HorizontalTargetReading], 6);
        Assert.Equal(40, result.Readings[UltrasoundAnalyzer.HorizontalReading], 0.6);
    }

    [Fact]
    public void A_stretched_scale_shows_as_a_distance_error()
    {
        // pins 10.3 mm apart, as a scanner whose sound speed is 3 % off would show them
        var result = Analyse(Image(pinStep: 10.3));

        Assert.Equal(70, result.Readings[UltrasoundAnalyzer.VerticalTargetReading], 6);
        Assert.Equal(72.1, result.Readings[UltrasoundAnalyzer.VerticalReading], 0.6);
    }

    [Fact]
    public void A_dark_band_across_the_image_is_a_dropout()
    {
        var clean = Analyse(Image());
        var banded = Analyse(Image(dropout: true));

        Assert.Equal(0, Metric(clean, UltrasoundAnalyzer.DropoutTest).Measured);
        Assert.Equal(1, Metric(banded, UltrasoundAnalyzer.DropoutTest).Measured);
        Assert.Matches("band at 1[3-7] % across", Metric(banded, UltrasoundAnalyzer.DropoutTest).Detail);   // x = 10–14 mm of 80
        Assert.True(Metric(banded, UltrasoundAnalyzer.UniformityTest).Measured > Metric(clean, UltrasoundAnalyzer.UniformityTest).Measured + 20);
    }

    [Fact]
    public void Without_a_header_region_the_text_around_the_image_is_left_out()
    {
        var result = Analyse(Image(header: false));

        Assert.Equal(100, result.Readings[UltrasoundAnalyzer.PenetrationReading], 5.0);
        Assert.Equal(70, result.Readings[UltrasoundAnalyzer.VerticalTargetReading], 6);
        Assert.Contains(result.Fit.Notes, n => n.Contains("not black", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_calibration_no_depth_or_distance_is_measured()
    {
        var result = Analyse(Image(calibrated: false));

        Assert.NotNull(Metric(result, UltrasoundAnalyzer.PenetrationTest).Missing);
        Assert.NotNull(Metric(result, UltrasoundAnalyzer.VerticalTest).Missing);
        Assert.NotNull(Metric(result, UltrasoundAnalyzer.UniformityTest).Measured);
        Assert.DoesNotContain(UltrasoundAnalyzer.VerticalReading, result.Readings.Keys);
    }

    [Fact]
    public void An_image_too_shallow_to_reach_the_noise_says_so()
    {
        // only the top 80 mm: the echoes still fade at the bottom
        var full = Image();
        var slice = full.Slices[0];
        int rows = Y0 + (int)(80 / Spacing);
        var cut = new QaSlice(slice.Values.Take(rows * Columns).ToArray(), rows, Columns, Spacing, Spacing, slice.PositionMm, slice.Orientation, 0);
        var result = Analyse(full with { Slices = [cut], Attributes = new Dictionary<string, string> { [QaAttributes.ImageRegion] = $"{X0} {Y0} {X1} {rows - 1}" } });

        Assert.Contains("deeper", Metric(result, UltrasoundAnalyzer.PenetrationTest).Missing, StringComparison.Ordinal);
    }

    [Fact]
    public void The_ring_down_and_cyst_wait_to_be_read_by_eye()
    {
        var result = Analyse(Image());

        Assert.All(new[] { UltrasoundAnalyzer.RingDownTest, UltrasoundAnalyzer.CystAxialTest, UltrasoundAnalyzer.CystLateralTest },
            t => Assert.True(Metric(result, t).Manual));
        Assert.Equal(UltrasoundAnalyzer.AnalyzerId, Assert.Single(PhantomAnalyzers.For(Image())).Id);
    }
}
