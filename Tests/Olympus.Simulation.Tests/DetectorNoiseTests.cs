using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Rng;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.1a (fast): the GOS detector's response and Swank factor, the quanta tables, and the noise operator's determinism and floors.</summary>
public class DetectorNoiseTests
{
    private static readonly Lazy<DetectorQuanta> Quanta120 = new(() =>
        DetectorQuanta.Build(CtBeam.ForUnit(Unit, 120), UnitGeometry(100), EnergyIntegratingDetector.GenericGos, AntiScatterGrid.GenericCt(1.0)));

    [Theory]
    [InlineData(0.01, 4.037929576538113, 0.9496705379837869)]
    [InlineData(0.5, 0.5597735947761608, 0.3266438623245532)]
    [InlineData(1.0, 0.2193839343955205, 0.14849550677592194)]
    [InlineData(2.0, 0.048900510708061146, 0.03753426182049047)]
    [InlineData(5.0, 0.0011482955912753255, 0.0009964690427088378)]
    public void Exponential_integrals_match_reference_values(double x, double e1, double e2)
    {
        // Reference values: scipy.special.expn (Cephes).
        Assert.Equal(e1, ExponentialIntegral.E1(x), 1e-9);
        Assert.Equal(e2, ExponentialIntegral.E2(x), 1e-9);
        Assert.Equal(1.0, ExponentialIntegral.E2(0.0));
    }

    [Fact]
    public void Gos_absorbs_nearly_every_photon_and_k_escape_lowers_the_swank_factor_above_the_gd_edge()
    {
        EnergyIntegratingDetector d = EnergyIntegratingDetector.GenericGos;
        Assert.Equal(1.0, d.MassFractions.Values.Sum(), 12);
        DetectorPhotonResponse below = d.Response(45), above = d.Response(60), high = d.Response(140);
        Assert.True(below.AbsorptionEfficiency > 0.98, $"A_Q(45) {below.AbsorptionEfficiency}");
        Assert.Equal(0.0, below.KEscapeProbability);
        Assert.Equal(1.0, below.SwankFactor, 12);
        Assert.InRange(above.KEscapeProbability, 0.01, 0.5);
        Assert.InRange(above.SwankFactor, 0.7, 0.999);
        Assert.True(above.FirstMomentKeV < above.AbsorptionEfficiency * 60.0);
        Assert.True(high.AbsorptionEfficiency < above.AbsorptionEfficiency);
        Assert.InRange(high.AbsorptionEfficiency, 0.5, 0.99);
    }

    [Fact]
    public void Quanta_fall_with_attenuation_and_the_bowtie_lowers_edge_fluence()
    {
        DetectorQuanta q = Quanta120.Value;
        int centre = q.Channels / 2;
        double q0 = q.QuantaPerIncidentPhoton(centre, 0.0), q4 = q.QuantaPerIncidentPhoton(centre, 4.0);
        Assert.InRange(q0, 0.5, 1.0);
        Assert.InRange(q4 / q0, Math.Exp(-4.0) * 0.8, Math.Exp(-4.0) * 1.5);
        // the body bowtie: 3.5 mm Al at the centre, 14 mm cap at the fan edge (Phase 5 retune; 3x with the former 6 to 30 mm profile)
        Assert.True(q.IncidentPhotonsPerMasPerMm(centre) > 1.5 * q.IncidentPhotonsPerMasPerMm(0));
        Assert.True(double.IsFinite(q.QuantaPerIncidentPhoton(centre, 60.0)) && q.QuantaPerIncidentPhoton(centre, 60.0) >= 0.0);
    }

    private static Sinogram Uniform(float p, int views = 40, int channels = 896, int rows = 2)
    {
        var s = new Sinogram(Enumerable.Range(0, rows).Select(r => (double)r).ToArray(), views, channels);
        Array.Fill(s.Values, p);
        return s;
    }

    [Fact]
    public void Same_seed_gives_bit_identical_noise_for_any_thread_count()
    {
        Sinogram s = Uniform(3.0f);
        var settings = new NoiseSettings(100, 5, 11, 2.0);
        CancellationToken ct = TestContext.Current.CancellationToken;
        Sinogram one = QuantumNoise.Apply(s, Quanta120.Value, settings, 1, ct);
        Sinogram many = QuantumNoise.Apply(s, Quanta120.Value, settings, 8, ct);
        Sinogram viaOperator = new CpuQuantumNoise(3).Apply(new DetectedSinogram(s, Quanta120.Value), settings, ct);
        Assert.Equal(one.Values, many.Values);
        Assert.Equal(one.Values, viaOperator.Values);
        Sinogram other = QuantumNoise.Apply(s, Quanta120.Value, settings with { Seed = 12 }, 8, ct);
        Assert.NotEqual(one.Values, other.Values);
        Sinogram rotation = QuantumNoise.Apply(s, Quanta120.Value, settings with { Rotation = 1 }, 8, ct);
        Assert.NotEqual(one.Values, rotation.Values);
    }

    [Fact]
    public void Photon_starved_rays_never_give_nan_or_infinity()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        foreach (float p in new[] { 12f, 25f, 60f, 300f })
            foreach (double sigma in new[] { 0.0, 2.0, 50.0 })
            {
                Sinogram noisy = QuantumNoise.Apply(Uniform(p, 10), Quanta120.Value, new NoiseSettings(1, 0.625, 3, sigma), 0, ct);
                Assert.All(noisy.Values, v => Assert.True(float.IsFinite(v), $"p {p}, σ {sigma}: {v}"));
            }
    }

    [Fact]
    public void Exact_poisson_draws_have_the_right_mean_and_variance()
    {
        var rng = new PhiloxStream(5, 0);
        foreach (double lambda in new[] { 0.3, 3.0, 40.0 })
        {
            const int n = 200_000;
            double sum = 0.0, sum2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                int k = QuantumNoise.Poisson(lambda, rng.NextDouble());
                sum += k;
                sum2 += (double)k * k;
            }
            double mean = sum / n, variance = sum2 / n - mean * mean;
            Assert.InRange(mean, lambda * 0.98 - 0.003, lambda * 1.02 + 0.003);
            Assert.InRange(variance, lambda * 0.97 - 0.005, lambda * 1.03 + 0.005);
        }
    }

    [Fact]
    public void Gaussian_regime_sd_is_one_over_root_quanta_and_halves_with_four_times_the_mas()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        DetectorQuanta q = Quanta120.Value;
        int c = q.Channels / 2;
        double Sd(double mAs)
        {
            Sinogram noisy = QuantumNoise.Apply(Uniform(2.0f, 200), q, new NoiseSettings(mAs, 5, 21, 0.0), 0, ct);
            var v = Enumerable.Range(0, noisy.RowZMm.Count * noisy.Views).Select(rv => (double)noisy.Values[(long)rv * noisy.Channels + c]).ToArray();
            double m = v.Average();
            return Math.Sqrt(v.Select(x => (x - m) * (x - m)).Sum() / (v.Length - 1));
        }
        double expected = 1.0 / Math.Sqrt(q.IncidentPhotonsPerMasPerMm(c) * 100 * 5 * q.QuantaPerIncidentPhoton(c, 2.0));
        double sd100 = Sd(100), sd400 = Sd(400);
        Assert.InRange(sd100 / expected, 0.9, 1.1); // 400 samples: ±3.5 % (1σ)
        Assert.InRange(sd400 / sd100, 0.5 * 0.85, 0.5 * 1.15);
    }

    [Fact]
    public void Grid_transmits_its_open_fraction_and_blocks_oblique_scatter()
    {
        AntiScatterGrid g = AntiScatterGrid.GenericCt(1.053);
        Assert.Equal(g.OpenFraction, g.PrimaryTransmission(), 12);
        Assert.InRange(g.Ratio, 15.0, 30.0);
        double acceptance = Math.Atan(g.InterspaceWidthMm / g.HeightMm);
        Assert.Equal(0.0, g.ScatterTransmission(1.01 * acceptance));
        Assert.Equal(g.OpenFraction * 0.5, g.ScatterTransmission(Math.Atan(0.5 * g.InterspaceWidthMm / g.HeightMm)), 1e-9);
        double tp60 = g.PrimaryTransmission(60.0);
        Assert.Equal(g.OpenFraction, tp60, 0.005); // along the lamellae: 20 mm of tungsten stops the photon (midpoint rule ±1/512)
        Assert.True(g.ScatterTransmission(0.2, 60.0) < 0.01);
        AntiScatterGrid thin = AntiScatterGrid.Radiographic(8, 40, 0.05, BuiltInMaterials.Pmma);
        Assert.True(thin.ScatterTransmission(0.3, 100.0) > thin.ScatterTransmission(0.3, 50.0)); // septum penetration grows with energy
        Assert.True(thin.ScatterTransmission(0.3, 50.0, 0.5) <= thin.ScatterTransmission(0.3, 50.0));
    }

    [Fact]
    public void Bone_correction_fits_the_spectrum_and_reads_bone_low_before_it()
    {
        ProjectorSpectrum s = SpectralQuadrature.Reduce(DetectorQuanta.DetectedSpectrum(CtBeam.ForUnit(Unit, 120), EnergyIntegratingDetector.GenericGos, null));
        double muRef = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(120)) / 10.0;
        double muBone = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.CorticalBone, CtNumberReference.Spectrum(120)) / 10.0;
        var water = new WaterBeamHardeningCorrection(s, muRef);
        var bone = new BoneBeamHardeningCorrection(s, water, BuiltInMaterials.CorticalBone, muBone);
        Assert.True(bone.MaxRelativeFitError < 0.01, $"fit error {bone.MaxRelativeFitError:P2}");
        Assert.InRange(bone.FirstPassBoneMuPerMm, muRef, muBone); // a water-only correction reads bone low
        int c = s.Channels / 2;
        Assert.True(bone.Correction(c, muRef * 200, 20) > 0.0);
        Assert.Equal(0.0, bone.Correction(c, muRef * 200, 0));
    }
}
