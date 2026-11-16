using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// 5B review finding 5 (the bone half): the bone correction adds Δ(p_w, L_b) with L_b from the first-pass image (not from the ray's own
/// noise), so a ray's variance changes by (1 + ∂Δ/∂p_w)². Measured at 120 kV on the central channel that gain is not negligible (2 % at
/// 5 mm of bone up to 9 % at 40 mm on short water paths), so the iterative noise map folds it: the analytic slope matches the fit's finite
/// difference and <see cref="BoneBeamHardeningCorrection.FoldVariance"/> applies its square on bone rays only.
/// </summary>
public class IrNoiseMapBoneTests
{
    private static (BoneBeamHardeningCorrection Bone, double MuRef, double MuBone, int Channels) Correction()
    {
        CtBeam beam = CtBeam.ForUnit(Unit, 120.0);
        ProjectorSpectrum spectrum = SpectralQuadrature.Reduce(DetectorQuanta.DetectedSpectrum(beam, EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0)));
        double muRef = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(120.0)) / FbpKernel.MmPerCm;
        double muBone = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.CorticalBone, CtNumberReference.Spectrum(120.0)) / FbpKernel.MmPerCm;
        return (new BoneBeamHardeningCorrection(spectrum, new WaterBeamHardeningCorrection(spectrum, muRef), BuiltInMaterials.CorticalBone, muBone), muRef, muBone, spectrum.Channels);
    }

    [Fact]
    public void The_bone_corrections_variance_gain_is_its_slope_squared_and_is_folded_on_bone_rays()
    {
        (BoneBeamHardeningCorrection bone, double muRef, double muBone, int channels) = Correction();
        const double h = 1e-4;
        double largest = 0.0;
        foreach (int channel in new[] { channels / 2, channels / 8 })
            foreach (double boneMm in new[] { 5.0, 10.0, 20.0, 40.0 })
                for (double waterMm = 20.0; waterMm <= 300.0; waterMm += 40.0)
                {
                    double pw = muRef * waterMm + muBone * boneMm; // about where such a ray lands after the water correction
                    double numeric = (bone.Correction(channel, pw + h, boneMm) - bone.Correction(channel, pw - h, boneMm)) / (2.0 * h);
                    Assert.Equal(numeric, bone.CorrectionSlope(channel, pw, boneMm), 6);
                    largest = Math.Max(largest, Math.Abs(Math.Pow(1.0 + numeric, 2) - 1.0));
                }
        TestContext.Current.TestOutputHelper?.WriteLine($"largest bone-correction variance gain change {largest:P2}");
        Assert.InRange(largest, 0.02, 0.2); // not negligible: hence the fold
        int c = channels / 2;
        var variance = new Sinogram([0.0], 1, channels);
        var mean = new Sinogram([0.0], 1, channels);
        var boneLengths = new Sinogram([0.0], 1, channels);
        variance.Values.AsSpan().Fill(2f);
        mean.Values.AsSpan().Fill((float)(muRef * 200.0));
        boneLengths.Values[c] = 20f;
        Sinogram folded = bone.FoldVariance(variance, mean, boneLengths);
        Assert.Equal(2.0 * Math.Pow(1.0 + bone.CorrectionSlope(c, mean.Values[c], 20.0), 2), folded.Values[c], 4);
        Assert.Equal(2f, folded.Values[c + 1]); // no bone, no change
    }
}
