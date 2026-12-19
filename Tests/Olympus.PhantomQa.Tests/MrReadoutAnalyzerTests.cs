using Olympus.PhantomQa.Mr;

namespace Olympus.PhantomQa.Tests;

/// <summary>The MR readout analyses: coil elements (B5.08), the RF interference screen (B5.09) and the fBIRN stability test (B5.10), on painted images with known answers.</summary>
public class MrReadoutAnalyzerTests
{
    private const int Size = 96;

    // ------------------------------------------------------------------ coil elements

    /// <summary>One element image: a bright blob of <paramref name="peak"/> at (cx, cy), noise <paramref name="sigma"/> in each channel.</summary>
    private static float[] Element(double peak, double sigma, int cx, int cy, int seed) =>
        MrPainter.Magnitude(Size, Size, (c, r) => peak * Math.Exp(-0.5 * (Math.Pow(c - cx, 2) + Math.Pow(r - cy, 2)) / (14.0 * 14.0)), sigma, new Random(seed));

    private static PhantomAnalysisResult Coil(IReadOnlyList<QaSlice> elements, IReadOnlyList<QaSlice>? repeat = null, IReadOnlyDictionary<string, string>? baseline = null,
        IReadOnlyDictionary<string, string>? attributes = null, double dropPercent = 10)
    {
        var inputs = new Dictionary<string, QaSeries> { [CoilElementAnalyzer.ElementsRole] = MrPainter.Series(elements, attributes) };
        if (repeat is not null) inputs[QaRoles.Second] = MrPainter.Series(repeat, attributes);
        var settings = new PhantomAnalysisSettings(CoilElementAnalyzer.NemaPreset, new Dictionary<string, int>())
        {
            PreviousExtras = baseline ?? new Dictionary<string, string>(),
            Parameters = new Dictionary<string, double> { [CoilElementAnalyzer.DropParameter] = dropPercent },
        };
        return new CoilElementAnalyzer().Analyse(new PhantomAnalysisInputs(inputs), settings, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_background_rayleigh_correction_gives_the_known_snr_of_each_element()
    {
        // blob peak 1000, σ 10 per channel: the ROI (15 mm = 7.5 px radius at 2 mm pixels) averages the blob to about 0.92 of the peak
        var elements = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 1), Size, Size, 0), MrPainter.Slice(Element(500, 10, 48, 48, 2), Size, Size, 1) };

        var result = Coil(elements);

        var first = result.Metrics.Single(m => m.Test == CoilElementAnalyzer.ElementTest(1)).Measured!.Value;
        var second = result.Metrics.Single(m => m.Test == CoilElementAnalyzer.ElementTest(2)).Measured!.Value;
        Assert.InRange(first, 80, 100);
        Assert.InRange(second / first, 0.46, 0.54);
        Assert.Equal(2, result.Extras.Count(p => p.Key.StartsWith("snr:", StringComparison.Ordinal)));
        Assert.Equal(2, result.Rois.Count);
    }

    [Fact]
    public void The_difference_method_gives_the_same_snr_without_the_background()
    {
        // two acquisitions of one noise-free blob (σ 10): SNR = mean of the pair ÷ (SD of the difference ÷ √2)
        var a = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 1), Size, Size, 0) };
        var b = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 2), Size, Size, 0) };

        var viaBackground = Coil(a).Metrics.Single(m => m.Test == CoilElementAnalyzer.ElementTest(1)).Measured!.Value;
        var viaDifference = Coil(a, b).Metrics.Single(m => m.Test == CoilElementAnalyzer.ElementTest(1)).Measured!.Value;

        Assert.InRange(viaDifference / viaBackground, 0.9, 1.1);
        Assert.InRange(viaDifference, 80, 100);
    }

    [Fact]
    public void An_element_below_its_baseline_by_more_than_the_percentage_is_flagged()
    {
        var elements = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 1), Size, Size, 0), MrPainter.Slice(Element(700, 10, 48, 48, 2), Size, Size, 1) };
        var now = Coil(elements).Extras;
        double second = double.Parse(now["snr:2"], System.Globalization.CultureInfo.InvariantCulture);
        // element 2 is now at 70 % of the baseline's value
        var baseline = new Dictionary<string, string> { ["snr:1"] = now["snr:1"], ["snr:2"] = (second / 0.7).ToString(System.Globalization.CultureInfo.InvariantCulture), ["coil"] = "Head 32" };

        var result = Coil(elements, baseline: baseline, attributes: new Dictionary<string, string> { [QaAttributes.ReceiveCoil] = "Head 32" });

        // element 1 equals its baseline; element 2 is at 70 % of its own
        Assert.Equal(1, result.Metrics.Single(m => m.Test == CoilElementAnalyzer.BelowBaselineTest).Measured);
        Assert.InRange(result.Metrics.Single(m => m.Test == CoilElementAnalyzer.LowestVsBaselineTest).Measured!.Value, 69, 71);
        Assert.Contains(result.Fit.Notes, n => n.Contains("Head 32", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_a_baseline_the_elements_are_listed_and_the_result_says_so()
    {
        var result = Coil([MrPainter.Slice(Element(1000, 10, 48, 48, 1), Size, Size, 0)]);

        Assert.DoesNotContain(result.Metrics, m => m.Test == CoilElementAnalyzer.BelowBaselineTest);
        Assert.Contains(result.Fit.Notes, n => n.Contains("No baseline", StringComparison.Ordinal));
    }

    [Fact]
    public void A_second_series_of_another_size_is_refused()
    {
        var a = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 1), Size, Size, 0) };
        var b = new[] { MrPainter.Slice(Element(1000, 10, 48, 48, 2), Size, Size, 0), MrPainter.Slice(Element(1000, 10, 48, 48, 3), Size, Size, 1) };

        Assert.Throws<PhantomAnalysisException>(() => Coil(a, b));
    }

    // ------------------------------------------------------------------ RF interference

    private const int Readout = 128;

    /// <summary>A noise-only image set with sinusoidal-interference stripes at the readout columns <paramref name="lines"/> (amplitude as a fraction of the noise mean).</summary>
    private static QaSeries NoiseScan(IReadOnlyDictionary<int, double> lines, int images = 2, int seed = 5, bool phantom = false)
    {
        var random = new Random(seed);
        var slices = new List<QaSlice>();
        for (int i = 0; i < images; i++)
            slices.Add(MrPainter.Slice(MrPainter.Magnitude(Readout, Readout,
                (c, r) => (lines.TryGetValue(c, out var a) ? a * 10 : 0) + (phantom && Math.Abs(c - 64) < 40 && Math.Abs(r - 64) < 40 ? 2000 : 0), 10, random), Readout, Readout, i));
        return MrPainter.Series(slices, new Dictionary<string, string>
        {
            [QaAttributes.PixelBandwidthHz] = "250", [QaAttributes.PhaseEncodingDirection] = "COL", [QaAttributes.ImagingFrequencyMhz] = "63.87",
        });
    }

    private static PhantomAnalysisResult Rf(QaSeries closed, QaSeries? open = null, Dictionary<string, double>? typed = null)
    {
        var inputs = new Dictionary<string, QaSeries> { [RfInterferenceAnalyzer.NoiseRole] = closed };
        if (open is not null) inputs[RfInterferenceAnalyzer.OpenRole] = open;
        return new RfInterferenceAnalyzer().Analyse(new PhantomAnalysisInputs(inputs),
            new PhantomAnalysisSettings("noise-profile", new Dictionary<string, int>()) { Parameters = typed ?? new Dictionary<string, double>() }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void A_stripe_at_a_readout_position_is_a_line_at_its_frequency_offset()
    {
        // column 90 of 128, 250 Hz per pixel: (90 − 64) × 250 = +6.5 kHz from the centre frequency
        var result = Rf(NoiseScan(new Dictionary<int, double> { [90] = 1.0 }));

        Assert.Equal(1, result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LinesTest).Measured);
        var line = result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LineTest(1));
        Assert.Equal("kHz", line.Unit);
        Assert.Equal(6.5, line.Measured!.Value, 1);
        Assert.Contains("f0 63.8700 MHz ± 0.0065 MHz", line.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_noise_scan_without_interference_has_no_lines()
    {
        Assert.Equal(0, Rf(NoiseScan(new Dictionary<int, double>(), images: 3)).Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LinesTest).Measured);
    }

    [Fact]
    public void A_line_only_with_the_door_open_is_told_from_the_scanners_own()
    {
        var closed = NoiseScan(new Dictionary<int, double> { [30] = 1.0 }, seed: 5);
        var open = NoiseScan(new Dictionary<int, double> { [30] = 1.0, [100] = 1.2 }, seed: 6);

        var result = Rf(closed, open);

        Assert.Equal(1, result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LinesTest).Measured);
        Assert.Equal(2, result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.OpenLinesTest).Measured);
        var openOnly = result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.OpenOnlyTest);
        Assert.Equal(1, openOnly.Measured);
        Assert.Contains("±9.00 kHz", openOnly.Detail, StringComparison.Ordinal);
        Assert.Equal(0, result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.ClosedOnlyTest).Measured);
    }

    [Fact]
    public void An_image_of_a_phantom_is_not_taken_for_a_noise_scan_and_the_header_bandwidth_is_needed_for_hertz()
    {
        var withPhantom = Rf(NoiseScan(new Dictionary<int, double>(), phantom: true));
        Assert.Contains(withPhantom.Fit.Notes, n => n.Contains("not that of a single receive channel", StringComparison.Ordinal));

        var noBandwidth = new QaSeries("MR", string.Empty, NoiseScan(new Dictionary<int, double> { [90] = 1.0 }).Slices, new Dictionary<string, string>());
        var result = Rf(noBandwidth);
        Assert.Equal("px", result.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LineTest(1)).Unit);
        Assert.Contains(result.Fit.Notes, n => n.Contains("No pixel bandwidth", StringComparison.Ordinal));
        // typing the bandwidth gives the frequency
        var typed = Rf(noBandwidth, typed: new Dictionary<string, double> { [RfInterferenceAnalyzer.BandwidthParameter] = 250 });
        Assert.Equal("kHz", typed.Metrics.Single(m => m.Test == RfInterferenceAnalyzer.LineTest(1)).Unit);
    }

    // ------------------------------------------------------------------ fBIRN

    private const int FbirnSize = 48;

    /// <summary>
    /// A time series of a uniform phantom: 1000 plus a static pattern of <paramref name="pattern"/> (×1000), a linear drift of
    /// <paramref name="driftPercent"/> over the run, a global fluctuation of <paramref name="common"/> (fraction, white in time), and independent noise of σ per voxel.
    /// </summary>
    private static QaSeries Fmri(int volumes, double sigma, double driftPercent = 0, double common = 0, double pattern = 0, int seed = 3, int slices = 1)
    {
        var random = new Random(seed);
        var list = new List<QaSlice>();
        int viewer = 0;
        double[] global = Enumerable.Range(0, volumes).Select(_ => common * MrPainter.Gaussian(random)).ToArray();
        for (int t = 0; t < volumes; t++)
            for (int z = 0; z < slices; z++)
            {
                var v = new float[FbirnSize * FbirnSize];
                for (int r = 0; r < FbirnSize; r++)
                    for (int c = 0; c < FbirnSize; c++)
                    {
                        double signal = 1000 * (1 + driftPercent / 100 * t / volumes + global[t]) * (1 + pattern * Math.Sin(0.7 * c) * Math.Cos(0.5 * r));
                        v[r * FbirnSize + c] = (float)(signal + sigma * MrPainter.Gaussian(random));
                    }
                list.Add(MrPainter.Slice(v, FbirnSize, FbirnSize, viewer++, z * 5.0, 3.0));
            }
        return MrPainter.Series(list, new Dictionary<string, string> { [QaAttributes.RepetitionTimeMs] = "2000" });
    }

    private static PhantomAnalysisResult Fbirn(QaSeries s, double discard = 0) =>
        new FbirnAnalyzer().Analyse(PhantomAnalysisInputs.Of(FbirnAnalyzer.SeriesRole, s),
            new PhantomAnalysisSettings(FbirnAnalyzer.FbirnPreset, new Dictionary<string, int>()) { Parameters = new Dictionary<string, double> { [FbirnAnalyzer.DiscardParameter] = discard } },
            TestContext.Current.CancellationToken);

    private static double M(PhantomAnalysisResult r, string test) => r.Metrics.Single(m => m.Test == test).Measured!.Value;

    [Fact]
    public void Independent_noise_gives_the_sfnr_and_snr_of_the_signal_over_sigma_and_a_fluctuation_of_its_cv()
    {
        // 1000 ± 10 per voxel, 120 images: SFNR = SNR = 100; the ROI mean (441 voxels) fluctuates by 10/√441 = 0.476 mm of 1000
        var result = Fbirn(Fmri(120, 10));

        Assert.InRange(M(result, FbirnAnalyzer.SfnrTest), 97, 104);
        Assert.InRange(M(result, FbirnAnalyzer.SnrTest), 93, 108);
        Assert.InRange(M(result, FbirnAnalyzer.SignalTest), 999, 1001);
        Assert.InRange(M(result, FbirnAnalyzer.FluctuationTest), 0.040, 0.056);
        Assert.Equal(120, M(result, FbirnAnalyzer.VolumesTest));
        // nothing coherent: CV(1) / CV(21) is the ROI width, 21
        Assert.InRange(M(result, FbirnAnalyzer.DecorrelationTest), 18, 24);
    }

    [Fact]
    public void A_static_pattern_does_not_change_the_snr_but_a_drift_gives_the_percent_drift()
    {
        var plain = Fbirn(Fmri(120, 10));
        var patterned = Fbirn(Fmri(120, 10, pattern: 0.05, driftPercent: 1.5));

        Assert.InRange(M(patterned, FbirnAnalyzer.SnrTest) / M(plain, FbirnAnalyzer.SnrTest), 0.93, 1.07);
        // a linear drift of 1.5 % over the run (the last image is 1.5 × 119/120 above the first)
        Assert.InRange(M(patterned, FbirnAnalyzer.DriftTest), 1.35, 1.6);
        // a second-order detrend removes it: the fluctuation is that of the noise
        Assert.InRange(M(patterned, FbirnAnalyzer.FluctuationTest), 0.04, 0.06);
    }

    [Fact]
    public void A_coherent_fluctuation_sets_the_radius_of_decorrelation()
    {
        // independent noise 1 % per voxel (CV(1) = 1 %) and a global fluctuation of 0.2 %: the curves meet at width 1 / 0.2 = 5
        var result = Fbirn(Fmri(200, 10, common: 0.002));

        Assert.InRange(M(result, FbirnAnalyzer.DecorrelationTest), 3.5, 7.5);
        // the global fluctuation also shows in the percent fluctuation of the ROI mean
        Assert.InRange(M(result, FbirnAnalyzer.FluctuationTest), 0.19, 0.25);
        Assert.Contains(result.Readings.Keys, k => k == "mr-fbirn:cv:21");
    }

    [Fact]
    public void The_middle_slice_is_measured_and_discarded_images_are_left_out()
    {
        var result = Fbirn(Fmri(40, 10, slices: 3), discard: 5);

        // 40 images per slice, 5 discarded, 35 made even: 34
        Assert.Equal(34, M(result, FbirnAnalyzer.VolumesTest));
        Assert.Equal(5.0, result.Fit.Stations.Single().ZMm);
        Assert.Contains(result.Fit.Notes, n => n.Contains("fBIRN uses 200", StringComparison.Ordinal));
    }

    [Fact]
    public void A_short_series_is_refused_with_the_reason()
    {
        var analyzer = new FbirnAnalyzer();
        Assert.Contains("at least 20", analyzer.CanAnalyse(Fmri(10, 10))!, StringComparison.Ordinal);
        Assert.Null(analyzer.CanAnalyse(Fmri(30, 10)));
    }
}
