using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 3.4b: the generic kernels behind <see cref="IReconKernel"/> (3.4's analytic-sinogram and HU checks with each of the five), their
/// unchanged key text, the rebinner's weights exposed once (<see cref="FanToParallelRebinning.Taps"/>), and the wave-1 carry-overs: the
/// unit's detector aperture reaches the pipeline, and the quanta scale with the aperture's fill factor.
/// </summary>
public class ReconKernelTests
{
    private const double MuWater60 = 0.020; // a water-like attenuation, 1/mm, as FbpTests
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> GenericNames => new(FbpKernel.All.Select(k => k.Name));

    [Fact]
    public void The_five_generic_kernels_are_recon_kernels_with_their_window_and_their_old_key_text()
    {
        Assert.Equal(["Standard", "Bone", "Hann", "SheppLogan", "RamLak"], FbpKernel.All.Select(k => k.Name));
        foreach (FbpKernel k in FbpKernel.All)
        {
            IReconKernel r = k;
            Assert.IsAssignableFrom<IKernelWindow>(r);
            Assert.Same(k, FbpKernel.ByName(k.Name.ToUpperInvariant()));
        }
        // the text the pipeline keyed generic kernels by before 3.4b ("Name:Window:f½:a", round-trip numbers)
        Assert.Equal("Standard:GeneralisedGaussian:3.642:2.322", FbpKernel.Standard.KeyText());
        Assert.Equal("Bone:GeneralisedGaussian:8:4", FbpKernel.Bone.KeyText());
        Assert.Equal("RamLak:RamLak:0:0", FbpKernel.RamLak.KeyText());
        Assert.Null(FbpKernel.TryByName("Br40"));
    }

    [Theory]
    [MemberData(nameof(GenericNames))]
    public void Each_generic_kernel_as_a_recon_kernel_reconstructs_a_water_cylinder_to_mu_and_flat(string name)
    {
        IReconKernel kernel = FbpKernel.All.Single(k => k.Name == name);
        FanBeamGeometry g = UnitGeometry(1000);
        var grid = ReconstructionGrid.ForFieldOfView(256, Fbp.DefaultFieldOfViewMm);
        float[] img = Fbp.ReconstructMu(FanSinogram(g, new Disc(0, 0, 100, MuWater60)), g, (IKernelWindow)kernel, grid, cancellationToken: Ct);
        double centre = RoiMean(img, grid, 0, 0, 40);
        Assert.True(Math.Abs(centre / MuWater60 - 1.0) < 0.005, $"{name}: central ROI {centre:E5} vs {MuWater60}");
        var means = new List<double> { RoiMean(img, grid, 0, 0, 6) };
        foreach (double r in new[] { 30.0, 60.0, 80.0 })
            for (int k = 0; k < 4; k++)
                means.Add(RoiMean(img, grid, r * Math.Cos(k * Math.PI / 2), r * Math.Sin(k * Math.PI / 2), 6));
        double spreadHu = 1000.0 * (means.Max() - means.Min()) / MuWater60;
        Assert.True(spreadHu <= 1.0, $"{name}: ROI means spread {spreadHu:F2} HU");
    }

    [Fact]
    public void The_rebinner_reads_its_weights_from_the_exposed_taps()
    {
        FanBeamGeometry g = UnitGeometry(60);
        FanToParallelTaps taps = FanToParallelRebinning.Taps(g);
        Assert.Equal(g.SourceToIsocentreMm * g.ChannelPitchRad / 2.0, taps.BinSpacingMm, 12); // quarter offset: interleaved bins
        Assert.Equal(30, taps.ParallelViews);
        Assert.Equal(taps.Bins + 1, taps.TapStart.Count);
        for (int i = 0; i < taps.Bins; i++)
        {
            double sum = 0.0;
            for (int t = taps.TapStart[i]; t < taps.TapStart[i + 1]; t++) sum += taps.TapWeight[t];
            Assert.Equal(1.0, sum, 12);
        }
        var random = new Random(3);
        var fan = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        for (int i = 0; i < fan.Values.Length; i++) fan.Values[i] = (float)random.NextDouble();
        ParallelSinogram par = FanToParallelRebinning.Rebin(fan, g, 0, Ct);
        Assert.Equal(taps.Bins, par.Bins);
        Assert.Equal(taps.FirstBinMm, par.FirstBinMm, 12);
        for (int j = 0; j < par.Views; j += 7)
            for (int i = 0; i < par.Bins; i += 13)
            {
                double sum = 0.0;
                for (int t = taps.TapStart[i]; t < taps.TapStart[i + 1]; t++)
                {
                    double p = j * taps.ViewStep + taps.TapViewAddend[t], fl = Math.Floor(p);
                    int va = (((int)fl % taps.FanViews) + taps.FanViews) % taps.FanViews, vb = (va + 1) % taps.FanViews;
                    double a = fan[0, va, taps.TapChannel[t]], b = fan[0, vb, taps.TapChannel[t]];
                    sum += taps.TapWeight[t] * (a + (p - fl) * (b - a));
                }
                Assert.Equal((float)sum, par[0, j, i]);
            }
    }

    [Fact]
    public void Quanta_scale_with_the_aperture_fill_factor_and_never_above_the_pitch()
    {
        FanBeamGeometry g = UnitGeometry(100);
        double pitchMm = g.SourceToIsocentreMm * g.ChannelPitchRad;
        FanBeamGeometry With(double? apertureMm) => new(g.SourceToIsocentreMm, g.SourceToDetectorMm, g.Channels, g.ChannelPitchRad, g.QuarterDetectorOffset,
            g.ViewsPerRotation, g.FocalSpotFwhmMm, apertureMm);
        CtBeam beam = CtBeam.ForUnit(Unit, 120);
        double Incident(FanBeamGeometry geometry) =>
            DetectorQuanta.Build(beam, geometry, EnergyIntegratingDetector.GenericGos, null).IncidentPhotonsPerMasPerMm(g.Channels / 2);
        double full = Incident(With(null));
        Assert.Equal(0.5, Incident(With(0.5 * pitchMm)) / full, 12); // fill factor 0.5: half the photons
        Assert.Equal(1.0, Incident(With(2.0 * pitchMm)) / full, 12); // a wider aperture blurs, it cannot collect more than its cell
    }

    [Fact]
    public void The_pipeline_passes_the_units_aperture_to_the_projector()
    {
        CtUnitParameters ct = Unit.Ct!;
        SimulatedUnitDefinition wide = Unit with { Ct = ct with { Detector = ct.Detector with { ApertureMm = 1.2 } } };
        var recipe = new SimulationRecipe("Test", 32, 24, true, 3, 1, false, false, ScatterModel.Off, false);
        CtAcquisitionResult Run(SimulatedUnitDefinition unit) =>
            new CtAcquisitionPipeline(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache()).Run(new CtAcquisitionRequest
            {
                Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion), Unit = unit, Kv = 120, MAs = 100, Recipe = recipe,
            }, null, Ct);
        CtAcquisitionResult pitch = Run(Unit), aperture = Run(wide);
        // the blur of the wider aperture lowers the analytic reached ρ50 of the same kernel and changes the projections at the water's edge
        Assert.True(aperture.Fingerprint.ReconKernel!.ReachedRho50LpPerCm < pitch.Fingerprint.ReconKernel!.ReachedRho50LpPerCm);
        float[] a = pitch.NoiseFreeProjections!.Values, b = aperture.NoiseFreeProjections!.Values;
        Assert.Contains(Enumerable.Range(0, a.Length), i => Math.Abs(a[i] - b[i]) > 1e-3);
    }
}
