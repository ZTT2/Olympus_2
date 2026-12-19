using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// Task-based detectability (d′, B4.04) on painted ACR CT series whose answer is known: white noise of SD σ on pixels of Δx gives a flat
/// NPS σ²Δx², so an unblurred disc of radius R and contrast C has NPW d′ = C·R·√π / (σ·Δx); a Gaussian blur of SD s has
/// TTF 50 % at √(ln 2 / 2π²) / s.
/// </summary>
public class AcrCtDetectabilityAnalyzerTests
{
    private static readonly AcrCtDetectabilityAnalyzer Analyzer = new();
    private const double Pixel = 0.7, NoiseSd = 5;

    private static PhantomAnalysisResult Analyse(QaSeries series, double diameterMm = 5, double contrastHu = 10) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(AcrCt464Analyzer.AxialRole, series),
            PhantomAnalysisSettings.For(AcrCtDetectabilityAnalyzer.Preset) with
            {
                Options = new Dictionary<string, double>
                {
                    [AcrCtDetectabilityAnalyzer.TaskDiameter.Id] = diameterMm,
                    [AcrCtDetectabilityAnalyzer.TaskContrast.Id] = contrastHu,
                },
            },
            TestContext.Current.CancellationToken);

    private static double Value(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test).Measured!.Value;

    private static CtImageVolume Volume(double blurSdMm = 0, double rotationDeg = 0)
    {
        var v = AcrPainter.Paint(AcrPainter.Pose(6, -4, 2, rotationDeg), AcrPainter.Range(-20, 140, 5), size: 320, spacingMm: Pixel);
        if (blurSdMm > 0) Blur(v, blurSdMm / Pixel);
        var random = new Random(11);
        for (int i = 0; i < v.Hu.Length; i++)
            v.Hu[i] += (float)(NoiseSd * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()));
        return v;
    }

    [Fact]
    public void White_noise_and_no_blur_give_the_textbook_d_prime()
    {
        var result = Analyse(AcrPainter.Series(Volume()));
        double expected = 10 * 2.5 * Math.Sqrt(Math.PI) / (NoiseSd * Pixel);   // ≈ 10.4
        Assert.InRange(Value(result, AcrCtDetectabilityAnalyzer.DPrimeTest), 0.85 * expected, 1.1 * expected);
        Assert.InRange(Value(result, AcrCtDetectabilityAnalyzer.NoiseTest), 0.95 * NoiseSd, 1.05 * NoiseSd);
        Assert.Equal(2, result.Curves.Count);
        Assert.Contains(result.Rois, r => r.Id == AcrCtDetectabilityAnalyzer.TtfInsert);
        Assert.Contains(result.Rois, r => r.Id == "nps-1");
    }

    [Fact]
    public void A_Gaussian_blur_gives_its_TTF_and_lowers_d_prime()
    {
        const double s = 1.0;
        var sharp = Analyse(AcrPainter.Series(Volume()));
        var blurred = Analyse(AcrPainter.Series(Volume(blurSdMm: s)));
        double f50 = Math.Sqrt(Math.Log(2) / (2 * Math.PI * Math.PI)) / s * 10;   // lp/cm ≈ 1.87
        Assert.InRange(Value(blurred, AcrCtDetectabilityAnalyzer.TtfF50Test), 0.9 * f50, 1.1 * f50);
        // the same white noise on a blurred object: the disc's signal falls, so d′ falls
        Assert.True(Value(blurred, AcrCtDetectabilityAnalyzer.DPrimeTest) < 0.95 * Value(sharp, AcrCtDetectabilityAnalyzer.DPrimeTest));
        Assert.InRange(Value(blurred, AcrCtDetectabilityAnalyzer.NoiseTest), 0.95 * NoiseSd, 1.05 * NoiseSd);
    }

    [Fact]
    public void D_prime_is_proportional_to_the_task_contrast_and_rises_with_size()
    {
        var series = AcrPainter.Series(Volume(rotationDeg: 4));
        double d10 = Value(Analyse(series, 5, 10), AcrCtDetectabilityAnalyzer.DPrimeTest);
        double d20 = Value(Analyse(series, 5, 20), AcrCtDetectabilityAnalyzer.DPrimeTest);
        double big = Value(Analyse(series, 10, 10), AcrCtDetectabilityAnalyzer.DPrimeTest);
        Assert.Equal(2 * d10, d20, 6);
        Assert.InRange(big / d10, 1.8, 2.2);   // d′ ∝ R for white noise; a little more, as the 5 mm disc loses more of its spectrum past Nyquist
    }

    [Fact]
    public void The_trend_counts_only_results_at_the_same_CTDIvol()
    {
        var series = AcrPainter.Series(Volume());
        series = series with { Slices = series.Slices.Select(sl => sl with { CtdivolMgy = 16 }).ToList() };
        var result = Analyse(series);
        Assert.Equal([AcrCtDetectabilityAnalyzer.CtdivolTest], Analyzer.SameForTrend);
        Assert.Equal(16, Value(result, AcrCtDetectabilityAnalyzer.CtdivolTest), 6);
        var noDose = Analyse(AcrPainter.Series(Volume())).Metrics.Single(m => m.Test == AcrCtDetectabilityAnalyzer.CtdivolTest);
        Assert.Null(noDose.Measured);
        Assert.NotNull(noDose.Missing);
    }

    [Theory]
    [InlineData(0.49, 0)]
    [InlineData(0.49, 8)]
    [InlineData(0.98, -5)]
    public void Noise_ROIs_stay_inside_the_phantom_and_clear_of_the_beads(double pixel, double rotationDeg)
    {
        int size = (int)Math.Ceiling(240 / pixel);
        double first = -(size - 1) / 2.0 * pixel;
        var volume = new CtImageVolume
        {
            Columns = size, Rows = size, PixelSpacingMm = pixel, SliceThicknessMm = 5, FirstPixelCentreMm = (first, first),
            SliceCentresZMm = [80], Hu = new float[size * size], Method = "FBP", Kernel = "Standard",
        };
        var placement = new PhantomPlacement(3, -2, 0, rotationDeg, PatientOrientation.HeadFirst);
        var (n, rois) = AcrCtDetectabilityAnalyzer.NpsRois(volume, placement, new Circle(3, -2, AcrCt464.BodyRadiusMm));
        Assert.True(n * pixel <= AcrCtDetectabilityAnalyzer.MaxNpsRoiMm);
        Assert.True(rois.Count >= 4);
        double d = AcrCt464.BeadSeparationMm / 2 / Math.Sqrt(2);
        foreach (var (_, (x, y, half)) in rois)
        {
            foreach (var (cx, cy) in new[] { (x - half, y - half), (x + half, y - half), (x - half, y + half), (x + half, y + half) })
                Assert.True(Math.Sqrt((cx - 3) * (cx - 3) + (cy + 2) * (cy + 2)) <= AcrCt464.BodyRadiusMm - AcrCtDetectabilityAnalyzer.EdgeMarginMm + 0.5);
            foreach (var (bx, by) in new[] { (d, d), (-d, -d) })
            {
                var b = Olympus.Simulation.Truth.CtImageMeasure.ToScanner(placement, bx, by, 80);
                Assert.False(Math.Abs(b.X - x) < half + 1 && Math.Abs(b.Y - y) < half + 1);
            }
        }
    }

    /// <summary>A separable Gaussian blur of every slice, SD in pixels.</summary>
    private static void Blur(CtImageVolume v, double sdPx)
    {
        int r = (int)Math.Ceiling(4 * sdPx), n = v.Columns, plane = n * v.Rows;
        var k = Enumerable.Range(-r, 2 * r + 1).Select(i => Math.Exp(-i * i / (2 * sdPx * sdPx))).ToArray();
        double sum = k.Sum();
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        Parallel.For(0, v.SliceCentresZMm.Count, s =>
        {
            var a = new double[plane];
            var b = new double[plane];
            for (int i = 0; i < plane; i++) a[i] = v.Hu[s * plane + i];
            for (int row = 0; row < v.Rows; row++)
                for (int col = 0; col < n; col++)
                {
                    double acc = 0;
                    for (int j = -r; j <= r; j++) acc += k[j + r] * a[row * n + Math.Clamp(col + j, 0, n - 1)];
                    b[row * n + col] = acc;
                }
            for (int row = 0; row < v.Rows; row++)
                for (int col = 0; col < n; col++)
                {
                    double acc = 0;
                    for (int j = -r; j <= r; j++) acc += k[j + r] * b[Math.Clamp(row + j, 0, v.Rows - 1) * n + col];
                    v.Hu[s * plane + row * n + col] = (float)acc;
                }
        });
    }
}
