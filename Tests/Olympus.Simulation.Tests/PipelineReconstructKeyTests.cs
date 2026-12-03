using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// WP-11a (A11-01): the reconstruct key of a SAFIRE-style or ADMIRE-style run with quantum noise off holds the noise map's inputs (mAs,
/// the sub-slice thickness and the electronic noise; not the seed), and every other reconstruct key is byte-identical to the one before
/// the fix (pinned hashes of FBP with noise on and off and of SAFIRE-style and ADMIRE-style with noise on), so no cached reconstruction is invalidated.
/// The pins hash the physics data version too: only a deliberate simulation-version bump (code-review plan rule 9) re-pins them.
/// </summary>
public class PipelineReconstructKeyTests
{
    private static readonly SimulationRecipe Fast = new("Test", 256, 120, true, 1, 1, false, false, ScatterModel.Off, true);

    private static CtAcquisitionRequest Request(ReconstructionMethod method, bool noise, double mAs = 200, ulong seed = 11, double? electronicCounts = null) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = Unit,
        Kv = 120,
        MAs = mAs,
        Recipe = Fast with { Method = method, QuantumNoise = noise },
        Kernel = KernelCatalogue.For(Unit).Resolve("Br40"),
        SliceThicknessMm = 5.0,
        Seed = seed,
        Detector = EnergyIntegratingDetector.GenericGos with
        {
            ElectronicNoiseSigmaCounts = electronicCounts ?? EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts,
        },
    };

    private static CtAcquisitionPipeline Pipeline() => new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static StageFingerprint Reconstruct(CtAcquisitionResult r) => r.Fingerprint.Stages[6];

    [Theory]
    [InlineData(ReconstructionMethod.Fbp, true, "5afdf0a7b7a999d5a15ff2cac364304493923cf65e1b503a0a82a2805e50db99")]
    [InlineData(ReconstructionMethod.Fbp, false, "9cedb80019c5b8800bc94a311d4e732b16d26dd81caf79436c758d99804a8221")]
    [InlineData(ReconstructionMethod.SafireStyle, true, "fc540f2b23e860b1234896356eb68b62e7411cd8d4f579e22c982e452807ddb5")]
    [InlineData(ReconstructionMethod.AdmireStyle, true, "ddb0fdb7eaddee231e0f85e9ef5afe8613b1de24e521dfbdce672a4c914a8cba")]
    public void Every_reconstruct_key_outside_iterative_with_noise_off_is_unchanged(ReconstructionMethod method, bool noise, string pinned)
    {
        // Pinned on the code before WP-11a: a change here re-runs every stored study's reconstruction (rule 9 forbids it in WP-11a).
        CtAcquisitionResult r = Pipeline().Run(Request(method, noise), null, Ct);
        Assert.Equal("reconstruct", Reconstruct(r).Stage);
        Assert.Equal(pinned, Reconstruct(r).CacheKey);
    }

    [Theory]
    [InlineData(ReconstructionMethod.SafireStyle)]
    [InlineData(ReconstructionMethod.AdmireStyle)]
    public void An_iterative_run_with_noise_off_keys_its_reconstruction_on_mAs_and_electronic_noise_but_not_the_seed(ReconstructionMethod method)
    {
        // A11-01: the noise map (and so the prior's knee) scales with mAs × sub-slice thickness and the electronic noise even with noise off
        CtAcquisitionPipeline pipeline = Pipeline();
        CtAcquisitionResult first = pipeline.Run(Request(method, noise: false), null, Ct);
        CtAcquisitionResult moreMAs = pipeline.Run(Request(method, noise: false, mAs: 400), null, Ct);
        Assert.NotEqual(Reconstruct(first).CacheKey, Reconstruct(moreMAs).CacheKey);
        Assert.False(Reconstruct(moreMAs).CacheHit);
        Assert.NotEqual(first.Volume.Hu, moreMAs.Volume.Hu);
        Assert.Equal(first.Fingerprint.Stages[5].CacheKey, moreMAs.Fingerprint.Stages[5].CacheKey); // the (skipped) noise stage still ignores mAs

        CtAcquisitionResult electronic = pipeline.Run(Request(method, noise: false, electronicCounts: 2.0 * EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts + 1.0), null, Ct);
        Assert.NotEqual(Reconstruct(first).CacheKey, Reconstruct(electronic).CacheKey);

        CtAcquisitionResult reseeded = pipeline.Run(Request(method, noise: false, seed: 99), null, Ct); // the noise map does not use the seed
        Assert.Equal(Reconstruct(first).CacheKey, Reconstruct(reseeded).CacheKey);
        Assert.True(Reconstruct(reseeded).CacheHit);
        Assert.Same(first.Volume, reseeded.Volume);
    }

    /// <summary>D185: cubic rebinning keys its reconstruction and the HU calibration apart from linear, and changes the image only slightly.</summary>
    [Fact]
    public void Cubic_rebinning_has_its_own_reconstruct_key_and_a_close_image()
    {
        CtAcquisitionPipeline pipeline = Pipeline();
        CtAcquisitionRequest linear = Request(ReconstructionMethod.Fbp, noise: false);
        CtAcquisitionResult a = pipeline.Run(linear, null, Ct);
        CtAcquisitionResult b = pipeline.Run(linear with { Recipe = linear.Recipe with { Rebinning = RebinInterpolation.Cubic } }, null, Ct);
        Assert.Equal("9cedb80019c5b8800bc94a311d4e732b16d26dd81caf79436c758d99804a8221", Reconstruct(a).CacheKey); // the pin above
        Assert.NotEqual(Reconstruct(a).CacheKey, Reconstruct(b).CacheKey);
        Assert.False(Reconstruct(b).CacheHit);
        Assert.Equal(a.Fingerprint.Stages[5].CacheKey, b.Fingerprint.Stages[5].CacheKey); // nothing upstream changes
        Assert.NotEqual(a.Volume.Hu, b.Volume.Hu);
        int n = a.Volume.Columns * a.Volume.Rows, c = a.Volume.Columns / 2 * a.Volume.Columns + a.Volume.Columns / 2;
        Assert.InRange(Math.Abs(a.Volume.Hu[c] - b.Volume.Hu[c]), 0.0, 1.0); // water stays water (the calibration is rebinned the same way)
        Assert.Equal(n, b.Volume.Hu.Length / b.Volume.SliceCount);
    }
}