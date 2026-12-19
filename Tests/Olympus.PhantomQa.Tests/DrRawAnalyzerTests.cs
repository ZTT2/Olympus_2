using Olympus.PhantomQa.Xray;

namespace Olympus.PhantomQa.Tests;

/// <summary>
/// The raw-image detector analyses (B5.03 to B5.06): the shared raw-image check, the field DQE, missed bad pixels, lag and ghosting, and
/// grid lines and cutoff, each on synthetic images whose answer is known.
/// </summary>
public class DrRawAnalyzerTests
{
    /// <summary>A seeded xorshift64* generator: the legacy seeded <see cref="Random"/> has lagged correlations that show up as heavy tails in neighbourhood statistics.</summary>
    private sealed class Rng(ulong seed)
    {
        private ulong _s = seed * 0x9E3779B97F4A7C15UL + 0x1234567UL;

        public double NextDouble()
        {
            _s ^= _s >> 12;
            _s ^= _s << 25;
            _s ^= _s >> 27;
            return ((_s * 0x2545F4914F6CDD1DUL) >> 11) * (1.0 / (1UL << 53));
        }
    }

    private static double Gaussian(Rng r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    private static QaSlice Slice(int rows, int cols, double pitch, int index, Func<int, int, double> value, double noiseSd, int seed)
    {
        var random = new Rng((ulong)seed);
        var values = new float[rows * cols];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                values[r * cols + c] = (float)(value(c, r) + noiseSd * Gaussian(random));
        return new QaSlice(values, rows, cols, pitch, pitch, [0, 0, index], [1, 0, 0, 0, 1, 0], index);
    }

    private static QaSeries Series(IEnumerable<QaSlice> slices, string? intent = "FOR PROCESSING", string? relationship = "LIN", string modality = "DX")
    {
        var attributes = new Dictionary<string, string> { [QaAttributes.Kvp] = "70", [QaAttributes.ExposureMas] = "4" };
        if (intent is not null) attributes[QaAttributes.PresentationIntent] = intent;
        if (relationship is not null) attributes[QaAttributes.PixelIntensityRelationship] = relationship;
        return new QaSeries(modality, string.Empty, slices.ToList(), attributes);
    }

    private static PhantomAnalysisResult Run(IPhantomAnalyzer analyzer, QaSeries series, Dictionary<string, double>? parameters = null,
        IReadOnlyDictionary<string, string>? previous = null, Dictionary<string, int>? pins = null)
    {
        var settings = new PhantomAnalysisSettings(string.Empty, pins ?? new Dictionary<string, int>())
        {
            Parameters = parameters ?? new Dictionary<string, double>(),
            PreviousExtras = previous ?? new Dictionary<string, string>(),
        };
        return analyzer.Analyse(PhantomAnalysisInputs.Of(DrRawAnalyzer.ImageRole, series), settings, TestContext.Current.CancellationToken);
    }

    private static QaMetric Metric(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test);

    /// <summary>The standard normal CDF (Abramowitz and Stegun 7.1.26), for blurred edges.</summary>
    private static double Phi(double x)
    {
        double t = 1 / (1 + 0.2316419 * Math.Abs(x));
        double d = 0.3989423 * Math.Exp(-x * x / 2);
        double p = d * t * (0.3193815 + t * (-0.3565638 + t * (1.781478 + t * (-1.821256 + t * 1.330274))));
        return x > 0 ? 1 - p : p;
    }

    // ------------------------------------------------------------------ the raw image check

    [Theory]
    [InlineData("FOR PROCESSING", "LIN", true)]
    [InlineData("FOR PROCESSING", "LOG", true)]
    [InlineData("FOR PROCESSING", null, true)]
    [InlineData(null, null, true)]
    [InlineData("FOR PRESENTATION", "LIN", false)]
    [InlineData("FOR PROCESSING", "DISP", false)]
    public void The_raw_image_check_refuses_presentation_and_display_images(string? intent, string? relationship, bool acceptable)
    {
        var check = RawImageCheck.Evaluate(intent, relationship);
        Assert.Equal(acceptable, check.IsAcceptable);
        Assert.Equal(acceptable, check.Problem is null);
    }

    [Fact]
    public void The_raw_image_check_notes_log_and_unknown_linearity()
    {
        var log = RawImageCheck.Evaluate("FOR PROCESSING", "LOG");
        Assert.False(log.IsLinear);
        Assert.Contains(log.Notes, n => n.Contains("LOG"));
        Assert.Contains(RawImageCheck.Evaluate(null, null).Notes, n => n.Contains("Presentation Intent Type"));
        Assert.True(RawImageCheck.Evaluate("FOR PROCESSING", "LIN").IsLinear);
        Assert.Null(RawImageCheck.Evaluate("FOR PROCESSING", null).IsLinear);
    }

    [Fact]
    public void The_detector_analyses_refuse_a_for_presentation_series()
    {
        var series = Series([Slice(128, 128, 0.2, 0, (c, r) => 1000, 5, 1), Slice(128, 128, 0.2, 1, (c, r) => 1000, 5, 2)], intent: "FOR PRESENTATION");
        foreach (var analyzer in new IPhantomAnalyzer[] { new DetectorDqeAnalyzer(), new BadPixelAnalyzer(), new LagGhostAnalyzer(), new GridAnalyzer() })
        {
            Assert.Contains("FOR PRESENTATION", analyzer.CanAnalyse(series));
            Assert.Throws<PhantomAnalysisException>(() => Run(analyzer, series));
        }
    }

    [Fact]
    public void The_detector_analyses_are_offered_for_dx_cr_and_mg_after_the_flat_field_one()
    {
        var ids = PhantomAnalyzers.ForModality("DX").Select(a => a.Id).ToList();
        Assert.Equal(["flat-field", "light-field", "detector-dqe", "bad-pixels", "lag-ghost", "grid"], ids);
        Assert.Equal(GridAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("DX", "Grid out flat")!.Id);
        Assert.Equal(LagGhostAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CR", "Lag test")!.Id);
        Assert.Equal(BadPixelAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("DX", "Bad pixel flats")!.Id);
        Assert.Equal(DetectorDqeAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("MG", "DQE flat 28 kV")!.Id);
        Assert.Equal(FlatFieldAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("DX", "Flat field")!.Id);
    }

    // ------------------------------------------------------------------ the noise power spectrum

    [Fact]
    public void White_noise_has_a_flat_normalised_noise_power_spectrum_of_variance_times_pixel_area_over_mean_squared()
    {
        var slice = Slice(1024, 1024, 0.2, 0, (c, r) => 1000, 10, 3);
        var nps = Nps2D.Measure(slice.Values, 1024, 0.2, 0.2, 0, 0, 1023, 1023, 256, TestContext.Current.CancellationToken)!;
        double expected = 100 * 0.04 / (1000.0 * 1000);
        foreach (double f in new[] { 0.5, 1, 2, 2.5 })
        {
            Assert.InRange(Nps2D.At(nps.CutU(), nps.DuLpPerMm, f) / expected, 0.87, 1.13);
            Assert.InRange(Nps2D.At(nps.CutV(), nps.DvLpPerMm, f) / expected, 0.87, 1.13);
        }
        Assert.InRange(nps.Mean, 995, 1005);
    }

    [Fact]
    public void A_slow_gradient_does_not_enter_the_noise_power_spectrum()
    {
        var slice = Slice(512, 512, 0.2, 0, (c, r) => 1000 * (1 + 0.1 * (c / 512.0 - 0.5) + 0.05 * (r / 512.0 - 0.5) * (r / 512.0 - 0.5)), 10, 3);
        var nps = Nps2D.Measure(slice.Values, 512, 0.2, 0.2, 0, 0, 511, 511, 256, TestContext.Current.CancellationToken)!;
        double expected = 100 * 0.04 / (1000.0 * 1000);
        Assert.InRange(Nps2D.At(nps.CutU(), nps.DuLpPerMm, 0.3) / expected, 0.8, 1.2);
    }

    // ------------------------------------------------------------------ B5.03 field DQE

    /// <summary>
    /// A quantum-limited detector: q photons/mm²/µGy at <paramref name="kerma"/> µGy on a 0.1 mm pixel (so <c>q·K·a</c> photons a pixel, gain 1,
    /// Poisson noise), plus a slanted edge blurred by a Gaussian of 0.15 mm. Its DQE is then its MTF squared.
    /// </summary>
    private static QaSeries QuantumDetector(double kerma, double q, double blurMm, bool kermaOnly = false)
    {
        const double pitch = 0.1;
        double photons = q * kerma * pitch * pitch;
        var flat = Slice(768, 768, pitch, 0, (c, r) => photons, Math.Sqrt(photons), 11);
        double tilt = Math.Tan(3 * Math.PI / 180), cos = Math.Cos(3 * Math.PI / 180);
        var edge = Slice(768, 768, pitch, 1, (c, r) =>
        {
            double d = (c - 384 - tilt * (r - 384)) * cos * pitch;
            return 0.2 * photons + 0.8 * photons * Phi(d / blurMm);
        }, 2, 12);
        return Series(kermaOnly ? [flat] : [flat, edge]);
    }

    [Fact]
    public void The_field_DQE_of_a_quantum_limited_detector_equals_its_squared_MTF()
    {
        double q = DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray;
        const double kerma = 2.5, blur = 0.15;
        var series = QuantumDetector(kerma, q, blur);
        var result = Run(new DetectorDqeAnalyzer(), series, new() { [DetectorDqeAnalyzer.KermaParameterPrefix + 1] = kerma });

        foreach (double f in new[] { 0.5, 1, 2 })
        {
            double mtf = Math.Exp(-2 * Math.PI * Math.PI * blur * blur * f * f);
            var metric = Metric(result, DetectorDqeAnalyzer.DqeTest(f));
            Assert.Equal("%", metric.Unit);
            Assert.InRange(metric.Measured!.Value, (mtf * mtf - 0.10) * 100, (mtf * mtf + 0.10) * 100);
        }
        Assert.NotNull(Metric(result, DetectorDqeAnalyzer.DqeNyquistTest).Measured);
        Assert.InRange(Metric(result, DetectorDqeAnalyzer.Mtf50Test).Measured!.Value, 0.9, 1.1 * Math.Sqrt(Math.Log(2) / 2) / (Math.PI * blur) * 1.1);
        Assert.DoesNotContain(result.Metrics, m => m.Test.StartsWith("dqe-rel", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_typed_kerma_the_DQE_is_relative_and_labelled_trend_only()
    {
        var series = QuantumDetector(2.5, DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray, 0.15);
        var result = Run(new DetectorDqeAnalyzer(), series);

        var rel = Metric(result, DetectorDqeAnalyzer.RelativeDqeTest(1));
        Assert.Contains("trend only", rel.Label);
        Assert.NotNull(rel.Measured);
        Assert.DoesNotContain(result.Metrics, m => m.Test == DetectorDqeAnalyzer.DqeTest(1));
        Assert.Contains(result.Fit.Notes, n => n.Contains("relative"));
        // the relative number ranks the frequencies like the true DQE does
        Assert.True(Metric(result, DetectorDqeAnalyzer.RelativeDqeTest(0.5)).Measured > rel.Measured);
        Assert.True(rel.Measured > Metric(result, DetectorDqeAnalyzer.RelativeDqeTest(2)).Measured);
    }

    [Fact]
    public void Three_flats_with_a_kerma_measure_the_response_and_linearise_a_square_root_detector()
    {
        const double pitch = 0.1;
        double q = DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray;
        // a detector whose value is the square root of the exposure: only the measured response puts it right
        double Value(double k) => 40 * Math.Sqrt(q * k * pitch * pitch);
        var slices = new List<QaSlice>();
        double[] kermas = [1, 2.5, 5];
        for (int i = 0; i < kermas.Length; i++)
            slices.Add(Slice(768, 768, pitch, i, (c, r) => Value(kermas[i]), 3, 20 + i));
        double tilt = Math.Tan(3 * Math.PI / 180), cos = Math.Cos(3 * Math.PI / 180);
        slices.Add(Slice(768, 768, pitch, 3, (c, r) =>
        {
            double d = (c - 384 - tilt * (r - 384)) * cos * pitch;
            return Value(2.5) * (0.5 + 0.5 * Phi(d / 0.15));
        }, 0.5, 30));
        var result = Run(new DetectorDqeAnalyzer(), Series(slices, relationship: "LIN"), new()
        {
            [DetectorDqeAnalyzer.KermaParameterPrefix + 1] = 1, [DetectorDqeAnalyzer.KermaParameterPrefix + 2] = 2.5, [DetectorDqeAnalyzer.KermaParameterPrefix + 3] = 5,
        });

        Assert.Contains(result.Fit.Notes, n => n.Contains("linearised"));
        Assert.True(Metric(result, DetectorDqeAnalyzer.LinearityTest).Measured > DetectorDqeAnalyzer.NonLinearPercent);
        Assert.NotNull(Metric(result, DetectorDqeAnalyzer.DqeTest(0.5)).Measured);
    }

    [Fact]
    public void Flats_with_the_same_kerma_give_the_through_origin_gain_and_the_2015_beam_qualities_are_set()
    {
        var notes = new List<string>();
        var response = Response.Fit([(2.5, 100.0), (2.5, 102.0)], false, notes);
        Assert.True(response.Known);
        Assert.Equal(101.0 / 2.5, response.Gain, 9);
        Assert.Equal(0, response.Offset);
        Assert.Contains(notes, n => n.Contains("through the origin", StringComparison.Ordinal));
        Assert.False(Response.Fit([(2.5, 100.0), (2.5, 102.0)], true, []).Known);   // a LOG image cannot be linearised from one kerma
        Assert.Equal([20673.0, 29653.0, 32490.0, 31007.0], DqeBeamQualities.All.Select(q => q.SnrSquaredPerMm2PerMicrogray));
    }

    [Fact]
    public void A_series_without_an_edge_image_measures_no_DQE_and_says_why()
    {
        var series = QuantumDetector(2.5, DqeBeamQualities.Default.SnrSquaredPerMm2PerMicrogray, 0.15, kermaOnly: true);
        var flat = series.Slices[0];
        var two = Series([flat, Slice(768, 768, 0.1, 1, (c, r) => flat.Values[0], 20, 5)]);
        var result = Run(new DetectorDqeAnalyzer(), two, new() { [DetectorDqeAnalyzer.KermaParameterPrefix + 1] = 2.5 });
        Assert.All(result.Metrics.Where(m => m.Test.StartsWith("dqe-", StringComparison.Ordinal) && m.Test != DetectorDqeAnalyzer.LinearityTest),
            m => Assert.Contains("edge", m.Missing, StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ B5.04 bad pixels

    private static List<QaSlice> DefectFlats(params (int Col, int Row)[] extraDead)
    {
        var dead = new HashSet<(int, int)> { (100, 100) };
        for (int dr = 0; dr < 3; dr++)
            for (int dc = 0; dc < 3; dc++) dead.Add((140 + dc, 130 + dr));
        foreach (var d in extraDead) dead.Add(d);
        var flats = new List<QaSlice>();
        for (int i = 0; i < 4; i++)
        {
            var random = new Random(40 + i);
            flats.Add(Slice(256, 256, 0.15, i, (c, r) =>
            {
                if (dead.Contains((c, r))) return 0;
                if (c == 60 && r == 50) return 1800;                                   // a hot pixel
                if (c == 200 && r == 30) return 1000 + (i % 2 == 0 ? 300 : -300);        // a noisy pixel (its mean is normal)
                return 1000;
            }, 5, 40 + i));
        }
        return flats;
    }

    [Fact]
    public void Missed_bad_pixels_are_found_grouped_and_the_central_ones_flagged()
    {
        var result = Run(new BadPixelAnalyzer(), Series(DefectFlats()), new() { [BadPixelAnalyzer.ThresholdParameter] = 6 });

        // 1 dead + 1 hot + 1 noisy + a 3 × 3 dead cluster
        Assert.InRange(Metric(result, BadPixelAnalyzer.CountTest).Measured!.Value, 12, 13);
        Assert.Equal(1, Metric(result, BadPixelAnalyzer.ClusterTest).Measured);           // the one cluster of two or more
        Assert.Equal(9, Metric(result, BadPixelAnalyzer.LargestTest).Measured);
        Assert.Equal(2, Metric(result, BadPixelAnalyzer.CentralTest).Measured);   // the lone dead pixel and the 3 × 3 are in the middle half
        Assert.Contains("correction", Metric(result, BadPixelAnalyzer.CountTest).Detail);
        Assert.DoesNotContain(result.Metrics, m => m.Test == BadPixelAnalyzer.NewPixelsTest);
        Assert.StartsWith("256 256;", result.Extras[BadPixelAnalyzer.MapKey]);
    }

    [Fact]
    public void A_later_analysis_lists_only_the_defects_and_clusters_new_since_the_last_map()
    {
        var first = Run(new BadPixelAnalyzer(), Series(DefectFlats()), new() { [BadPixelAnalyzer.ThresholdParameter] = 6 });
        var second = Run(new BadPixelAnalyzer(), Series(DefectFlats((200, 180), (201, 180))),
            new() { [BadPixelAnalyzer.ThresholdParameter] = 6 }, previous: first.Extras);

        Assert.Equal(2, Metric(second, BadPixelAnalyzer.NewPixelsTest).Measured);
        Assert.Equal(1, Metric(second, BadPixelAnalyzer.NewClustersTest).Measured);
        Assert.Contains("180", Metric(second, BadPixelAnalyzer.NewClustersTest).Detail);
        // the same detector again: nothing new
        var third = Run(new BadPixelAnalyzer(), Series(DefectFlats()), new() { [BadPixelAnalyzer.ThresholdParameter] = 6 }, previous: first.Extras);
        Assert.Equal(0, Metric(third, BadPixelAnalyzer.NewPixelsTest).Measured);
    }

    [Fact]
    public void A_map_of_another_image_size_is_not_compared_and_two_flats_test_only_the_mean()
    {
        var flats = DefectFlats().Take(2).ToList();
        var result = Run(new BadPixelAnalyzer(), Series(flats), new() { [BadPixelAnalyzer.ThresholdParameter] = 6 },
            previous: new Dictionary<string, string> { [BadPixelAnalyzer.MapKey] = "128 128;5,6" });
        Assert.Contains(result.Fit.Notes, n => n.Contains("different image size"));
        Assert.Contains(result.Fit.Notes, n => n.Contains("only the mean"));
        Assert.DoesNotContain(result.Metrics, m => m.Test == BadPixelAnalyzer.NewPixelsTest);
        Assert.Contains(result.Fit.Notes, n => n.Contains("correction"));
        Assert.NotNull(new BadPixelAnalyzer().CanAnalyse(Series([flats[0]])));
    }

    [Fact]
    public void A_bad_pixel_map_round_trips_as_coordinates_only()
    {
        var pixels = new HashSet<int> { 3, 700, 701, 65_000 };
        var text = BadPixelAnalyzer.FormatMap(pixels, 256, 256);
        var (back, note) = BadPixelAnalyzer.ParseMap(text, 256, 256);
        Assert.Null(note);
        Assert.Equal(pixels, back);
        Assert.Null(BadPixelAnalyzer.ParseMap("garbage", 256, 256).Pixels);
    }

    // ------------------------------------------------------------------ B5.05 lag and ghosting

    private static QaSlice BlockImage(int index, double level) =>
        Slice(512, 512, 0.2, index, (c, r) => r is >= 200 and < 300 && c is >= 150 and < 250 ? 40 : level, 3, 50 + index);

    /// <summary>A later flat of <paramref name="level"/> whose previously exposed surround (everything outside the block) holds <paramref name="residual"/> more.</summary>
    private static QaSlice AfterImage(int index, double level, double residual, double gain = 1) =>
        Slice(512, 512, 0.2, index, (c, r) => r is >= 200 and < 300 && c is >= 150 and < 250 ? level : level * gain + residual, 3, 60 + index);

    [Fact]
    public void Lag_is_the_residual_in_the_block_area_as_a_share_of_the_first_exposure_and_the_delay_is_recorded()
    {
        var series = Series([BlockImage(0, 1000), AfterImage(1, 1000, 20)]);
        var result = Run(new LagGhostAnalyzer(), series, new() { [LagGhostAnalyzer.DelayParameterPrefix + 1] = 30, [LagGhostAnalyzer.AfterMasParameter] = 2 });

        var lag = Metric(result, LagGhostAnalyzer.LagTest);
        Assert.InRange(lag.Measured!.Value, 1.7, 2.3);
        Assert.InRange(Metric(result, LagGhostAnalyzer.GhostTest).Measured!.Value, 1.7, 2.3);
        Assert.Contains("delay 30 s", lag.Detail);
        Assert.Contains("later exposure 2 mAs", lag.Detail);
        Assert.Equal(30, result.Readings["lag:delay-1"]);
        Assert.Single(result.Rois);
        Assert.Equal(LagGhostAnalyzer.BlockStation, result.Rois[0].Station);
        Assert.Contains(result.Fit.Notes, n => n.Contains("single later image"));
    }

    [Fact]
    public void No_residual_gives_no_lag_and_a_delay_that_is_missing_is_noted()
    {
        var result = Run(new LagGhostAnalyzer(), Series([BlockImage(0, 1000), AfterImage(1, 1000, 0)]));
        Assert.InRange(Metric(result, LagGhostAnalyzer.LagTest).Measured!.Value, -0.4, 0.4);
        Assert.Contains("delay not recorded", Metric(result, LagGhostAnalyzer.LagTest).Detail);
        Assert.Contains(result.Fit.Notes, n => n.Contains("delay"));
    }

    [Fact]
    public void Two_later_images_at_different_levels_tell_additive_lag_from_a_gain_change()
    {
        // a constant 20 whatever the level: additive lag
        var additive = Run(new LagGhostAnalyzer(), Series([BlockImage(0, 1000), AfterImage(1, 1000, 20), AfterImage(2, 500, 20)]));
        Assert.Contains(additive.Fit.Notes, n => n.Contains("additive lag"));
        Assert.InRange(Metric(additive, LagGhostAnalyzer.LagTest + "-2").Measured!.Value, 1.7, 2.3);
        Assert.InRange(Metric(additive, LagGhostAnalyzer.GhostTest + "-2").Measured!.Value, 3.5, 4.5);
        // a 2 % gain change of the exposed area: the difference follows the level
        var gain = Run(new LagGhostAnalyzer(), Series([BlockImage(0, 1000), AfterImage(1, 1000, 0, 1.02), AfterImage(2, 500, 0, 1.02)]));
        Assert.Contains(gain.Fit.Notes, n => n.Contains("multiplicative"));
        Assert.InRange(Metric(gain, LagGhostAnalyzer.GhostTest).Measured!.Value, 1.7, 2.3);
        Assert.InRange(Metric(gain, LagGhostAnalyzer.GhostTest + "-2").Measured!.Value, 1.7, 2.3);
    }

    [Fact]
    public void Lag_without_a_block_shadow_says_so()
    {
        var series = Series([Slice(256, 256, 0.2, 0, (c, r) => 1000, 3, 1), Slice(256, 256, 0.2, 1, (c, r) => 1000, 3, 2)]);
        Assert.Contains("block", Assert.Throws<PhantomAnalysisException>(() => Run(new LagGhostAnalyzer(), series)).Message);
    }

    // ------------------------------------------------------------------ B5.06 grid lines and cutoff

    [Fact]
    public void Grid_lines_give_the_frequency_orientation_and_strength_of_the_strongest_spectrum_peak()
    {
        // 48 cycles in a 256-pixel ROI of 0.1 mm: 1.875 lp/mm along the columns, so vertical lines of 1 % modulation
        double f = 48.0 / (256 * 0.1);
        var slice = Slice(512, 512, 0.1, 0, (c, r) => 1000 * (1 + 0.01 * Math.Sin(2 * Math.PI * f * c * 0.1)), 5, 70);
        var result = Run(new GridAnalyzer(), Series([slice]));

        Assert.InRange(Metric(result, GridAnalyzer.FrequencyTest).Measured!.Value, f - 0.02, f + 0.02);
        Assert.InRange(Metric(result, GridAnalyzer.OrientationTest).Measured!.Value, 88, 92);
        Assert.InRange(Metric(result, GridAnalyzer.StrengthTest).Measured!.Value, 0.8, 1.2);
        Assert.Contains("vertical lines", Metric(result, GridAnalyzer.FrequencyTest).Detail);
        Assert.Contains(result.Fit.Notes, n => n.Contains("grid out"));
        Assert.DoesNotContain(result.Metrics, m => m.Test == GridAnalyzer.CutoffFlagTest);
    }

    [Fact]
    public void A_flat_without_grid_lines_finds_none_and_says_a_suppressed_grid_may_hide_them()
    {
        var result = Run(new GridAnalyzer(), Series([Slice(512, 512, 0.1, 0, (c, r) => 1000, 5, 71)]));
        Assert.NotNull(Metric(result, GridAnalyzer.FrequencyTest).Missing);
        Assert.Contains(result.Fit.Notes, n => n.Contains("suppression"));
    }

    [Fact]
    public void A_line_frequency_near_the_Nyquist_frequency_warns_of_moire()
    {
        double f = 120.0 / (256 * 0.1);   // 4.69 lp/mm against a Nyquist of 5
        var slice = Slice(512, 512, 0.1, 0, (c, r) => 1000 * (1 + 0.02 * Math.Sin(2 * Math.PI * f * c * 0.1)), 5, 72);
        var result = Run(new GridAnalyzer(), Series([slice]));
        Assert.Contains(result.Fit.Notes, n => n.Contains("moiré"));
    }

    [Fact]
    public void A_grid_in_flat_that_rolls_off_towards_both_edges_is_flagged_as_a_possible_cutoff()
    {
        double f = 48.0 / (256 * 0.1);
        var gridOut = Slice(512, 512, 0.1, 0, (c, r) => 1000, 5, 73);
        // the grid transmits 60 % at the centre and loses up to 40 % towards both left and right edges (the outer half of the profile)
        var gridIn = Slice(512, 512, 0.1, 1, (c, r) =>
        {
            double xn = Math.Abs(c - 255.5) / 256;
            double taper = 1 - 0.4 * Math.Max(0, (xn - 0.5) / 0.5);
            return 600 * taper * (1 + 0.01 * Math.Sin(2 * Math.PI * f * c * 0.1));
        }, 4, 74);
        var result = Run(new GridAnalyzer(), Series([gridOut, gridIn]));

        Assert.Equal(GridAnalyzer.GridInStation, result.Fit.Stations[0].Station);
        Assert.Equal(1, result.Fit.Stations[0].ViewerIndex);       // the one with the lines
        Assert.Equal(0, result.Fit.Stations[1].ViewerIndex);
        Assert.InRange(Metric(result, GridAnalyzer.CutoffXTest).Measured!.Value, 12, 22);
        Assert.InRange(Metric(result, GridAnalyzer.AsymmetryXTest).Measured!.Value, 0, 3);
        Assert.InRange(Metric(result, GridAnalyzer.CutoffYTest).Measured!.Value, -1.5, 1.5);
        Assert.Equal(1, Metric(result, GridAnalyzer.CutoffFlagTest).Measured);
        var note = Assert.Single(result.Fit.Notes, n => n.StartsWith("Possible grid cutoff", StringComparison.Ordinal));
        Assert.Contains("off-focus", note);
        Assert.Contains("possible", note);
    }

    [Fact]
    public void A_grid_that_rolls_off_on_one_side_only_is_possibly_off_centre_or_off_level()
    {
        var gridOut = Slice(512, 512, 0.1, 1, (c, r) => 1000, 5, 75);
        var gridIn = Slice(512, 512, 0.1, 0, (c, r) => 600 * (1 - 0.35 * Math.Max(0, (c - 256) / 256.0 - 0.3) / 0.7), 4, 76);
        var result = Run(new GridAnalyzer(), Series([gridIn, gridOut]), pins: new() { [GridAnalyzer.GridInStation] = 0, [GridAnalyzer.GridOutStation] = 1 });
        Assert.Contains(result.Fit.Notes, n => n.Contains("right edge") && n.Contains("off-centre"));
        Assert.True(Metric(result, GridAnalyzer.AsymmetryXTest).Measured > 5);
    }

    [Fact]
    public void A_grid_with_an_even_profile_is_not_flagged()
    {
        var gridOut = Slice(512, 512, 0.1, 0, (c, r) => 1000, 5, 77);
        var gridIn = Slice(512, 512, 0.1, 1, (c, r) => 640, 4, 78);
        var result = Run(new GridAnalyzer(), Series([gridOut, gridIn]), pins: new() { [GridAnalyzer.GridInStation] = 1, [GridAnalyzer.GridOutStation] = 0 });
        Assert.Equal(0, Metric(result, GridAnalyzer.CutoffFlagTest).Measured);
        Assert.DoesNotContain(result.Fit.Notes, n => n.StartsWith("Possible grid cutoff", StringComparison.Ordinal));
    }
}
