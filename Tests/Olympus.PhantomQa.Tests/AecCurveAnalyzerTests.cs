using Olympus.PhantomQa.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// The CT AEC curve from a tapered phantom (B4.02), on a painted stepped water phantom on a table whose tube current follows a known
/// exponential of its water-equivalent diameter: mA = 100 · exp(0.08 · WED/cm), so +8.33 %/cm and doubling every 8.66 cm.
/// </summary>
public class AecCurveAnalyzerTests
{
    private const int Size = 256;
    private const double Spacing = 1.8;
    private const double B = 0.08;
    private static readonly AecCurveAnalyzer Analyzer = new();

    private static double Ma(double diameterMm) => 100 * Math.Exp(B * diameterMm / 10);

    /// <summary>One slice per step: a water disc of <paramref name="diametersMm"/>[k] at z = 10·k mm on a 0 HU table, with its tube current.</summary>
    private static QaSeries Stepped(IReadOnlyList<double> diametersMm, Func<double, double?>? ma = null, Func<double, double?>? mas = null,
        double ctdiPerMa = 0)
    {
        ma ??= d => Ma(d);
        double first = -(Size - 1) / 2.0 * Spacing;
        var slices = new List<QaSlice>();
        for (int k = 0; k < diametersMm.Count; k++)
        {
            double r = diametersMm[k] / 2;
            var v = new float[Size * Size];
            for (int row = 0; row < Size; row++)
                for (int col = 0; col < Size; col++)
                {
                    double x = first + col * Spacing, y = first + row * Spacing;
                    bool phantom = x * x + y * y <= r * r;
                    bool table = y > 190 && y < 205 && Math.Abs(x) < 200;
                    v[row * Size + col] = phantom || table ? 0f : -1000f;
                }
            double? current = ma(diametersMm[k]);
            slices.Add(new QaSlice(v, Size, Size, Spacing, Spacing, [first, first, 10.0 * k], [1, 0, 0, 0, 1, 0], k)
            {
                TubeCurrentMa = current, ExposureMas = mas?.Invoke(diametersMm[k]),
                CtdivolMgy = ctdiPerMa > 0 && current is { } c ? c * ctdiPerMa : null,
            });
        }
        return new QaSeries("CT", "HU", slices, new Dictionary<string, string> { [QaAttributes.GantryTiltDeg] = "0" });
    }

    private static readonly double[] Steps = [160, 200, 240, 280, 320, 360];

    private static PhantomAnalysisResult Analyse(QaSeries series, double? referenceCm = null) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(AecCurveAnalyzer.AxialRole, series),
            PhantomAnalysisSettings.For(AecCurveAnalyzer.Preset) with
            {
                Options = referenceCm is { } r ? new Dictionary<string, double> { [AecCurveAnalyzer.ReferenceWed.Id] = r } : new Dictionary<string, double>(),
            });

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    [Fact]
    public void The_fitted_slope_doubling_and_reference_current_are_the_known_ones()
    {
        var result = Analyse(Stepped(Steps), referenceCm: 25);
        Assert.InRange(Metric(result, AecCurveAnalyzer.SlopeTest).Measured!.Value, 8.0, 8.7);
        Assert.InRange(Metric(result, AecCurveAnalyzer.DoublingTest).Measured!.Value, 8.4, 8.9);
        Assert.InRange(Metric(result, AecCurveAnalyzer.AtReferenceTest).Measured!.Value, Ma(250) * 0.97, Ma(250) * 1.03);
        Assert.InRange(Metric(result, AecCurveAnalyzer.FitTest).Measured!.Value, 0.999, 1.0);
        // the table is left out: the WED of each step is its own diameter
        Assert.InRange(result.Readings[AecCurveAnalyzer.WedReading(0)], 157, 163);
        Assert.InRange(Metric(result, AecCurveAnalyzer.WedRangeTest).Measured!.Value, 19.5, 20.5);
        Assert.Equal(Steps.Length, (int)result.Readings[AecCurveAnalyzer.CountReading]);
        var curve = Assert.Single(result.Curves);
        Assert.Equal(Steps.Length, curve.X.Count);
        Assert.NotNull(curve.Fit);
        Assert.DoesNotContain(result.Metrics, m => m.Test == AecCurveAnalyzer.CtdivolAtReferenceTest);
    }

    [Fact]
    public void Images_with_their_ctdivol_give_the_fitted_ctdivol_at_the_reference()
    {
        var result = Analyse(Stepped(Steps, ctdiPerMa: 0.1), referenceCm: 30);
        Assert.InRange(Metric(result, AecCurveAnalyzer.CtdivolAtReferenceTest).Measured!.Value, Ma(300) * 0.1 * 0.97, Ma(300) * 0.1 * 1.03);
        Assert.True(result.Readings.ContainsKey(AecCurveAnalyzer.CtdivolFitBReading));
    }

    [Fact]
    public void A_fixed_tube_current_says_the_aec_is_off_and_has_no_doubling()
    {
        var result = Analyse(Stepped(Steps, ma: _ => 200));
        Assert.InRange(Metric(result, AecCurveAnalyzer.SlopeTest).Measured!.Value, -0.01, 0.01);
        Assert.NotNull(Metric(result, AecCurveAnalyzer.DoublingTest).Missing);
        Assert.Contains(result.Fit.Notes, n => n.Contains("AEC is off", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_tube_current_the_mas_is_used_and_without_either_it_is_refused()
    {
        var withMas = Analyse(Stepped(Steps, ma: _ => null, mas: d => Ma(d) * 0.5));
        Assert.Equal("mAs", Metric(withMas, AecCurveAnalyzer.AtReferenceTest).Unit);
        Assert.InRange(Metric(withMas, AecCurveAnalyzer.SlopeTest).Measured!.Value, 8.0, 8.7);

        var neither = Stepped(Steps, ma: _ => null);
        Assert.NotNull(Analyzer.CanAnalyse(neither));
        Assert.Throws<PhantomAnalysisException>(() => Analyse(neither));
    }

    [Fact]
    public void A_reference_outside_the_phantom_and_a_phantom_of_one_size_are_said_plainly()
    {
        Assert.NotNull(Metric(Analyse(Stepped(Steps), referenceCm: 45), AecCurveAnalyzer.AtReferenceTest).Missing);
        var uniform = Analyse(Stepped([250, 250, 252, 251]));
        Assert.Contains("tapered or stepped", Metric(uniform, AecCurveAnalyzer.SlopeTest).Missing, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fit_recovers_a_known_exponential()
    {
        var fit = AecFit.Of([10.0, 20, 30], [Math.Exp(1 + 0.1 * 10), Math.Exp(1 + 0.1 * 20), Math.Exp(1 + 0.1 * 30)])!;
        Assert.Equal(0.1, fit.BPerCm, 9);
        Assert.Equal(1, fit.LnA, 9);
        Assert.Equal(Math.Log(2) / 0.1, fit.DoublingCm!.Value, 9);
        Assert.Null(AecFit.Of([10.0], [5.0]));
    }

    [Fact]
    public void Text_naming_a_tapered_phantom_chooses_the_aec_analysis()
    {
        Assert.Equal(AecCurveAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "AEC tapered phantom")!.Id);
        Assert.NotEqual(AecCurveAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "ACR 464 axial")!.Id);
    }
}
