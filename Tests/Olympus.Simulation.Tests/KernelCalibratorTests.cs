using Olympus.Simulation.Compute;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7c2 (default tier): the analytic step and reachability of <see cref="KernelCalibrator"/>, the calibrated window, and the
/// pipeline's kernel calibration: its cache key (every M_sys parameter, never mAs or seed), its reuse, the fingerprint and the
/// "calibrate kernel" stage that shows only when slow. The wire-measured checks are in <see cref="KernelCalibratorPhysicsTests"/>.
/// </summary>
public class KernelCalibratorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SimulationRecipe Tiny = new("Test", 32, 64, true, 3, 1, false, false, ScatterModel.Off, false);

    private static SimulatedUnitDefinition Edit(Func<CtUnitParameters, CtUnitParameters> edit) => Unit with { Ct = edit(Unit.Ct!) };

    private static SimulatedUnitDefinition WithAperture(double apertureMm) => Edit(ct => ct with { Detector = ct.Detector with { ApertureMm = apertureMm } });

    private static SystemMtf Realistic(SimulatedUnitDefinition unit)
    {
        FanBeamGeometry g = FanBeamGeometry.FromUnit(unit);
        return SystemMtf.For(g, SimulationRecipe.Realistic.DetectorSubRays, SimulationRecipe.Realistic.FocalSpotSubRays);
    }

    private static CtAcquisitionRequest Request(IReconKernel kernel, SimulatedUnitDefinition? unit = null, SimulationRecipe? recipe = null, double mAs = 100, ulong seed = 1) => new()
    {
        Phantom = BuiltInDefinitions.Phantoms.Get(CtAcquisitionPipeline.CalibrationPhantomKeyAtVersion),
        Unit = unit ?? Unit,
        Kv = 120,
        MAs = mAs,
        Seed = seed,
        Recipe = recipe ?? Tiny,
        Kernel = kernel,
    };

    private static CtAcquisitionPipeline Pipeline() => new(ComputeResolver.Resolve(new ComputeOptions(ComputePolicy.CpuOnly, null, 0)), new InMemoryStageCache());

    [Fact]
    public void An_unlimited_kernel_reaches_its_target_analytically_with_a_modest_gain()
    {
        KernelCalibration c = KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br40f"), Realistic(Unit));
        Assert.False(c.Limited);
        Assert.Equal(1.0, c.FrequencyScale);
        Assert.Equal(c.TargetRho50LpPerCm, c.ReachedRho50LpPerCm, 3);
        Assert.Equal(c.TargetRho10LpPerCm, c.ReachedRho10LpPerCm, 2);
        Assert.InRange(c.PeakGain, 1.0, 1.1);
        Assert.Null(c.LimitedNote);
        Assert.Null(c.LimitedSentence);
        // the window: 1 at DC, continuous at f_s, zero above the taper's end
        double fs = c.StopLpPerCm / FbpKernel.MmPerCm, nyquist = c.System.NyquistLpPerCm / FbpKernel.MmPerCm;
        Assert.Equal(1.0, c.WindowGain(0.0, nyquist), 9);
        Assert.Equal(c.WindowGain(fs * (1 - 1e-9), nyquist), c.WindowGain(fs * (1 + 1e-9), nyquist), 6);
        Assert.Equal(0.0, c.WindowGain(Math.Min(nyquist, KernelCalibrator.TaperEndOverStop * fs) * 1.001, nyquist));
    }

    [Fact]
    public void Br69_is_limited_by_its_rho10_on_the_generic_unit_and_says_so_in_ascii()
    {
        KernelCalibration c = KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br69"), Realistic(Unit));
        Assert.True(c.Limited);
        Assert.True(c.FrequencyScale < 1.0);
        Assert.Equal(c.AimRho50LpPerCm, c.ReachedRho50LpPerCm, 2);
        Assert.InRange(c.FrequencyScale * c.TargetRho10LpPerCm, KernelCalibrator.MaxTargetRho10LpPerCm - 0.01, KernelCalibrator.MaxTargetRho10LpPerCm);
        Assert.Equal("Br69 limited to MTF50 7.5 of 8.7 lp/cm", c.LimitedNote);
        Assert.Equal("Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)", c.LimitedSentence);
        Assert.False(KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br64"), Realistic(Unit)).Limited); // the presets' range and beyond is unlimited
    }

    [Fact]
    public void A_1_2_mm_aperture_limits_sharp_kernels_by_the_gain_limit()
    {
        SystemMtf wide = Realistic(WithAperture(1.2));
        KernelCalibration br60 = KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br60"), wide);
        Assert.True(br60.Limited);
        Assert.True(br60.PeakGain > KernelCalibrator.MaxGain - 0.01, $"peak {br60.PeakGain}");
        Assert.True(br60.AimRho50LpPerCm < br60.TargetRho50LpPerCm);
        Assert.False(KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br40"), wide).Limited);
    }

    [Fact]
    public void The_calibration_key_follows_every_m_sys_parameter_and_not_mas_seed_or_reconstruction_settings()
    {
        CtAcquisitionPipeline p = Pipeline();
        var br40 = SiemensStyleKernel.Parse("Br40f");
        string baseKey = p.ReconKernelCalibrationKey(Request(br40))!;
        Assert.Equal(baseKey, p.ReconKernelCalibrationKey(Request(br40, mAs: 250, seed: 99)));
        Assert.Equal(baseKey, p.ReconKernelCalibrationKey(Request(br40, recipe: Tiny with { Matrix = 64 }) with { FieldOfViewMm = 180, Kv = 100 }));
        Assert.Equal(baseKey, p.ReconKernelCalibrationKey(Request(SiemensStyleKernel.Parse("Br40s")))); // the scan-mode letter is not the filter
        var changed = new Dictionary<string, CtAcquisitionRequest>
        {
            ["kernel index"] = Request(SiemensStyleKernel.Parse("Br41f")),
            ["kernel sub-type"] = Request(SiemensStyleKernel.Parse("Bf40f")),
            ["views"] = Request(br40, recipe: Tiny with { Views = 48 }),
            ["detector sub-rays"] = Request(br40, recipe: Tiny with { DetectorSubRays = 5 }),
            ["focal sub-rays"] = Request(br40, recipe: Tiny with { FocalSpotSubRays = 3 }),
            ["aperture"] = Request(br40, WithAperture(0.6)),
            ["focal spot"] = Request(br40, Edit(ct => ct with { Source = ct.Source with { FocalSpotFwhmMm = 1.0 } })),
            ["source to isocentre"] = Request(br40, Edit(ct => ct with { Geometry = ct.Geometry with { SourceToIsocentreMm = 600 } })),
            ["source to detector"] = Request(br40, Edit(ct => ct with { Geometry = ct.Geometry with { SourceToDetectorMm = 1100 } })),
            ["quarter offset"] = Request(br40, Edit(ct => ct with { Detector = ct.Detector with { QuarterDetectorOffset = false } })),
            ["channels"] = Request(br40, Edit(ct => ct with { Detector = ct.Detector with { Channels = 800 } })),
        };
        foreach ((string what, CtAcquisitionRequest r) in changed)
            Assert.True(p.ReconKernelCalibrationKey(r) != baseKey, $"{what} did not change the calibration key");
        Assert.Null(p.ReconKernelCalibrationKey(Request(FbpKernel.Standard)));
        Assert.Null(p.ReconKernelCalibrationKey(Request(br40, recipe: Tiny with { Method = ReconstructionMethod.OsSart })));
    }

    [Fact]
    public void A_siemens_style_run_names_its_kernel_with_style_and_fingerprints_the_calibration()
    {
        CtAcquisitionResult r = Pipeline().Run(Request(SiemensStyleKernel.Parse("Br40f")), null, Ct);
        Assert.Equal("Br40f-style", r.Volume.Kernel);
        Assert.Equal("Br40f-style", r.Fingerprint.Kernel);
        ReconKernelFingerprint k = r.Fingerprint.ReconKernel!;
        Assert.Equal(ReconKernelFingerprint.SiemensStyleFamily, k.Family);
        Assert.Equal("siemens-style@1", k.TableVersion);
        Assert.Equal(KernelCalibrator.Version, k.CalibratorVersion);
        Assert.False(string.IsNullOrEmpty(k.CalibrationKey));
        Assert.False(k.Limited);
        Assert.Null(k.ImageComments);
        // 64 views are too few for the wire's 8 mm region at 1 % (the physics tier checks that); the analytic step is exact
        Assert.InRange(k.WireRho50LpPerCm!.Value, k.TargetRho50LpPerCm!.Value * 0.9, k.TargetRho50LpPerCm.Value * 1.1);
        Assert.Equal(k.TargetRho50LpPerCm.Value, KernelCalibrator.Analytic(SiemensStyleKernel.Parse("Br40f"), Realistic(Unit)).ReachedRho50LpPerCm, 3);
        Assert.True(k.CutoffLpPerCm > 0 && k.PeakGain >= 1.0 && k.ReachedRho10LpPerCm > k.ReachedRho50LpPerCm);
        string json = r.Fingerprint.ToJson();
        Assert.Contains("\"reconKernel\"", json);
        Assert.Contains("\"calibrationKey\"", json);

        CtAcquisitionResult limited = Pipeline().Run(Request(SiemensStyleKernel.Parse("Br69")), null, Ct);
        Assert.True(limited.Fingerprint.ReconKernel!.Limited);
        Assert.StartsWith("Br69 limited to MTF50 ", limited.Fingerprint.ReconKernel.ImageComments);

        CtAcquisitionResult generic = Pipeline().Run(Request(FbpKernel.Standard), null, Ct);
        Assert.Equal(ReconKernelFingerprint.GenericFamily, generic.Fingerprint.ReconKernel!.Family);
        Assert.Null(generic.Fingerprint.ReconKernel.CalibrationKey);
        Assert.InRange(generic.Fingerprint.ReconKernel.ReachedRho50LpPerCm!.Value, 2.5, 4.5);
    }

    [Fact]
    public void The_calibrate_kernel_stage_shows_only_when_the_calibration_is_slow_and_a_cached_one_never()
    {
        CtAcquisitionPipeline p = Pipeline();
        var stages = new List<string>();
        var progress = new SyncProgress<PipelineProgress>(x => stages.Add(x.Stage));
        p.KernelCalibrationThreshold = TimeSpan.MaxValue;
        p.Run(Request(SiemensStyleKernel.Parse("Hr56")), progress, Ct);
        Assert.DoesNotContain(CtAcquisitionPipeline.KernelCalibrationStage, stages);

        stages.Clear();
        p.KernelCalibrationThreshold = TimeSpan.Zero; // every calibration counts as slow
        p.Run(Request(SiemensStyleKernel.Parse("Br40")), progress, Ct);
        int calibrate = stages.IndexOf(CtAcquisitionPipeline.KernelCalibrationStage), reconstruct = stages.LastIndexOf("reconstruct");
        Assert.True(calibrate >= 0 && calibrate < stages.IndexOf("reconstruct") && reconstruct > calibrate, string.Join(",", stages.Distinct()));
        Assert.Equal(CtAcquisitionPipeline.StageNames, stages.Where(s => s != CtAcquisitionPipeline.KernelCalibrationStage).Distinct());

        stages.Clear();
        p.Run(Request(SiemensStyleKernel.Parse("Br40"), mAs: 300), progress, Ct); // the calibration is cached: no stage
        Assert.DoesNotContain(CtAcquisitionPipeline.KernelCalibrationStage, stages);
        stages.Clear();
        p.Run(Request(FbpKernel.Standard), progress, Ct); // generic kernels need none
        Assert.DoesNotContain(CtAcquisitionPipeline.KernelCalibrationStage, stages);
    }
}
