using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Truth;

namespace Olympus.PhantomQa.Tests;

/// <summary>Phantom analysis of the ACR CT phantom end to end on painted series (step 1.4).</summary>
public class AcrCt464AnalyzerTests
{
    private static readonly AcrCt464Analyzer Analyzer = new();

    private static PhantomAnalysisResult Analyse(QaSeries series, PhantomAnalysisSettings? settings = null) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(AcrCt464Analyzer.AxialRole, series), settings ?? PhantomAnalysisSettings.For(AcrCt464Analyzer.Acr2017Preset),
            TestContext.Current.CancellationToken);

    private static double Expected(string insert) =>
        GroundTruth.SpectrumEstimateHu(AcrPainter.Phantom, PhantomMaterialLibrary.BuiltIn, TruthRois.InsertRegion(insert), 120);

    [Fact]
    public void A_simulated_series_made_without_quantum_noise_has_no_CNR_and_a_real_one_still_does()
    {
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(12, -8, 3, 6), AcrPainter.Range(-20, 140, 5), noiseSd: 5));
        QaMetric Cnr(QaSeries s) => Analyse(s).Metrics.Single(m => m.Test == "cnr");
        QaSeries WithNoiseFlag(string value) => series with
        {
            Attributes = new Dictionary<string, string>(series.Attributes) { [QaAttributes.QuantumNoise] = value },
        };

        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, Cnr(WithNoiseFlag("false")).Missing);   // a noise-free simulated series: "noise is off"
        Assert.Null(Cnr(WithNoiseFlag("true")).Missing);
        Assert.Null(Cnr(series).Missing);                                                       // a real scan has no flag and keeps its CNR
    }

    [Fact]
    public void A_noisy_series_gives_the_painted_CT_numbers_and_noise()
    {
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(12, -8, 3, 6), AcrPainter.Range(-20, 140, 5), noiseSd: 5));
        var result = Analyse(series);
        var metrics = result.Metrics.ToDictionary(m => m.Test);
        foreach (string insert in TruthRois.Inserts)
            Assert.InRange(metrics["ct-number:" + insert].Measured!.Value, Expected(insert) - 2, Expected(insert) + 2);
        Assert.InRange(metrics["noise"].Measured!.Value, 4, 6);
        Assert.InRange(metrics["uniformity"].Measured!.Value, 0, 2);
        Assert.Null(metrics["noise"].Expected); // a real scan has no true value
        Assert.Equal("CT number", result.Metrics[0].Group);
        Assert.Equal(4, result.Fit.Stations.Count);
        Assert.Contains(result.Rois, r => r.Id == "bone" && r.Station == AcrCt464Analyzer.StationId(1));
        Assert.Contains(result.Rois, r => r.Id == TruthRois.UniformityCentre && r.Station == AcrCt464Analyzer.StationId(3));
    }

    [Fact]
    public void Stations_name_the_viewer_slices()
    {
        // the series lists slices in reverse z order: viewer index 0 is the last z
        var z = AcrPainter.Range(-20, 140, 5);
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(), z));
        var fit = Analyse(series).Fit;
        int ViewerOf(double zz) => z.Count - 1 - z.ToList().IndexOf(zz);
        Assert.Equal([ViewerOf(0), ViewerOf(40), ViewerOf(80), ViewerOf(120)], fit.Stations.Select(s => s.ViewerIndex!.Value));
        Assert.Equal([0.0, 40, 80, 120], fit.Stations.Select(s => s.ZMm!.Value));
    }

    [Fact]
    public void A_reversed_phantom_reports_its_stations_and_ROIs_in_the_series_frame()
    {
        var z = AcrPainter.Range(-140, 20, 5);
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(-10, 6, 0, 5, reversed: true), z, noiseSd: 3));
        var result = Analyse(series);
        Assert.True(result.Fit.Reversed);
        Assert.Equal([0.0, -40, -80, -120], result.Fit.Stations.Select(s => s.ZMm!.Value));
        Assert.InRange(result.Fit.Stations[0].CentreXMm!.Value, -10.7, -9.3);
        var bone = result.Rois.Single(r => r.Id == "bone");
        Assert.Equal(0.0, bone.ZMm, 6);
        var metrics = result.Metrics.ToDictionary(m => m.Test);
        Assert.InRange(metrics["ct-number:bone"].Measured!.Value, Expected("bone") - 3, Expected("bone") + 3);
        Assert.InRange(metrics["ct-number:air"].Measured!.Value, Expected("air") - 3, Expected("air") + 3);
    }

    [Fact]
    public void A_pinned_module_comes_from_the_settings()
    {
        var z = AcrPainter.Range(-20, 140, 5);
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(), z));
        int viewerAt85 = z.Count - 1 - z.ToList().IndexOf(85);
        var settings = new PhantomAnalysisSettings(AcrCt464Analyzer.Acr2017Preset, new Dictionary<string, int> { [AcrCt464Analyzer.StationId(3)] = viewerAt85 });
        var fit = Analyse(series, settings).Fit;
        Assert.Equal(StationState.Pinned, fit.Stations[2].State);
        Assert.Equal(viewerAt85, fit.Stations[2].ViewerIndex);
    }

    [Fact]
    public void Tilted_and_non_CT_series_are_refused_with_a_reason()
    {
        var volume = AcrPainter.Paint(AcrPainter.Pose(), [0.0], size: 32, spacingMm: 7);
        Assert.Equal(CtSeriesVolume.TiltedText, Analyzer.CanAnalyse(AcrPainter.Series(volume, tilted: true)));
        Assert.NotNull(Analyzer.CanAnalyse(AcrPainter.Series(volume) with { Modality = "MR" }));
        Assert.Throws<PhantomAnalysisException>(() => Analyse(AcrPainter.Series(volume, tilted: true)));
        // an MR image can only be a coil element or noise-scan image, never the ACR MRI phantom
        Assert.Equal(new[] { Olympus.PhantomQa.Mr.CoilElementAnalyzer.AnalyzerId, Olympus.PhantomQa.Mr.RfInterferenceAnalyzer.AnalyzerId },
            PhantomAnalyzers.For(AcrPainter.Series(volume) with { Modality = "MR" }).Select(a => a.Id));
        // a CT series can be the ACR phantom or the water phantom (the user's or PhantomAnalyzers.Choose's pick)
        Assert.Equal(new[] { AcrCt464Analyzer.AnalyzerId, WaterCtAnalyzer.AnalyzerId, CatphanAnalyzer.AnalyzerId }, PhantomAnalyzers.For(AcrPainter.Series(volume)).Select(a => a.Id));
    }

    [Fact]
    public void Duplicate_images_are_kept_once()
    {
        var series = AcrPainter.Series(AcrPainter.Paint(AcrPainter.Pose(), [0.0, 40], size: 32, spacingMm: 7));
        var doubled = series with { Slices = series.Slices.Concat(series.Slices.Select(s => s with { ViewerIndex = s.ViewerIndex + 2 })).ToList() };
        var volume = CtSeriesVolume.From(doubled);
        Assert.Equal(2, volume.Volume.SliceCentresZMm.Count);
        Assert.Null(volume.SliceOf(3));
    }
}
