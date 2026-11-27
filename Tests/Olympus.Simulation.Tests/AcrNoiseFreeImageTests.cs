using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// A11-04: a real noise-free reconstruction is not flat. Its background ROI keeps a pixel SD (BHC residual, rod-edge ripple), far above
/// <see cref="AcrCtMetrics.NoNoiseSdHu"/>, so the ACR metrics' CNR must decide "noise is off" the way the d' rows do (from the difference to the
/// reference, and the quantum-noise flag), not from that SD.
/// </summary>
public class AcrNoiseFreeImageTests
{
    private static readonly PhantomDefinition Acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");

    private static readonly SimulationRecipe Fast = new("Test", 128, 180, false, 1, 1, false, false, ScatterModel.Off, false);

    private static readonly Lazy<CtImageVolume> NoiseFree = new(() => new CtAcquisitionPipeline(
            ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache())
        .Run(new CtAcquisitionRequest
        {
            Phantom = Acr, Unit = Unit, Kv = 120, MAs = 200, Recipe = Fast, SliceThicknessMm = 5.0, FieldOfViewMm = 250.0, Seed = 3,
            SliceZMm = [0.0, 40.0, 80.0, 120.0],
        }, null, TestContext.Current.CancellationToken).Volume);

    private static AcrMetricInputs Inputs(bool quantumNoise = true) =>
        new(Acr, PhantomPlacement.Default, NoiseFree.Value, NoiseFree.Value, 5.0, QuantumNoise: quantumNoise);

    [Fact]
    public void The_background_SD_of_a_noise_free_pipeline_image_is_above_the_no_noise_limit()
    {
        TruthRoi background = TruthRois.For(Acr, PhantomPlacement.Default, RoiPreset.Acr2017).First(r => r.Id == TruthRois.RodBackground);
        int slice = CtImageMeasure.NearestSlice(NoiseFree.Value, background.ZMm, GroundTruth.ModuleSliceToleranceMm)!.Value;
        double sd = CtImageMeasure.Roi(NoiseFree.Value, slice, background.XMm, background.YMm, background.RadiusMm).SdHu;
        TestContext.Current.TestOutputHelper?.WriteLine($"Noise-free background ROI SD: {sd:G4} HU (limit {AcrCtMetrics.NoNoiseSdHu:G1})");
        Assert.True(sd > AcrCtMetrics.NoNoiseSdHu, $"background SD {sd:G4} HU");
    }

    [Fact]
    public void A_noise_free_pipeline_image_has_no_CNR_and_its_d_prime_rows_agree()
    {
        var metrics = AcrCtMetrics.Compute(Inputs(quantumNoise: false)).ToDictionary(m => m.Test);
        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, metrics["cnr"].Missing);
        Assert.Null(metrics["cnr"].Measured);
        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, metrics[LowContrastDetectability.TestKey(6)].Missing);
    }

    [Fact]
    public void Without_a_reference_the_quantum_noise_flag_decides()
    {
        AcrMetricInputs noReference = Inputs(quantumNoise: false) with { Reference = null };
        Assert.Equal(AcrCtMetrics.NotMeasurableNoNoise, AcrCtMetrics.Compute(noReference).Single(m => m.Test == "cnr").Missing);
        Assert.Null(AcrCtMetrics.Compute(noReference with { QuantumNoise = true }).Single(m => m.Test == "cnr").Missing);
    }

    [Fact]
    public void The_rule_is_the_reference_difference_or_the_flag()
    {
        Assert.True(AcrCtMetrics.NoiseIsOff(quantumNoise: false, differenceRmsHu: 5.0));
        Assert.True(AcrCtMetrics.NoiseIsOff(quantumNoise: true, differenceRmsHu: 0.0));
        Assert.True(AcrCtMetrics.NoiseIsOff(quantumNoise: true, differenceRmsHu: AcrCtMetrics.NoNoiseSdHu));
        Assert.False(AcrCtMetrics.NoiseIsOff(quantumNoise: true, differenceRmsHu: 0.5));
        Assert.False(AcrCtMetrics.NoiseIsOff(quantumNoise: true, differenceRmsHu: null));
    }
}
