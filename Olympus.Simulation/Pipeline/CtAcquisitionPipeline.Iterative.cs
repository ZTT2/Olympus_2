using System.Globalization;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// The Siemens-style iterative methods in the pipeline (plan step 5.9b3): SAFIRE-style and ADMIRE-style reconstruct the final image with
/// <see cref="SiemensStyleIr"/> from the corrected projections and the rays' noise variance (the noise stage's counts, folded through the
/// water correction), on a grid that covers the object (<see cref="SupportGrid"/>), cropped to the field. They need a Siemens-style
/// kernel (the engine's I-kernel is derived from its calibration). ADMIRE-style projects and adds noise to
/// <see cref="SiemensStyleIr.AdmireSubSliceMm"/> sub-slices and combines them after the image loops; a recipe with
/// <see cref="SimulationRecipe.IterativeIn2D"/> (Preview) runs SAFIRE-style's 2D path for both profiles ("IR preview (2D)"). The HU
/// calibration and the bone correction's first pass use FBP with the same kernel (the engine keeps FBP's means). A unit the strength
/// table was not calibrated on, a pixel outside its span, a documented kernel-and-pixel deviation or an ADMIRE-style slice of another
/// sub-slice count gets the one-point water check (<see cref="IrStrengthCalibration.WaterCheck"/>, <see cref="IrStrengthTable.CheckNeeded"/>),
/// cached (as a stage file) by unit, kernel, pixel size, profile, table and sub-slices. Every output slice is reconstructed on its own
/// (<see cref="SupportGrid"/>). The noise map folds the water, scatter and bone corrections' variance gains. Cancellation and progress run
/// per loop through the reconstruct stage's progress.
/// </summary>
public sealed partial class CtAcquisitionPipeline
{
    /// <summary>The progress name of the one-point water check (on-screen "Check strength"), reported at the reconstruct stage's position.</summary>
    public const string StrengthCheckStage = "check strength";

    /// <summary>True for SAFIRE-style and ADMIRE-style.</summary>
    internal static bool IsIterative(SimulationRecipe recipe) => recipe.Method is ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle;

    /// <summary>The profile the user chose.</summary>
    private static IrProfile ChosenProfile(SimulationRecipe recipe) => recipe.Method == ReconstructionMethod.AdmireStyle ? IrProfile.AdmireStyle : IrProfile.SafireStyle;

    /// <summary>The profile the engine runs: the chosen one, or SAFIRE-style's 2D path for a 2D recipe (addendum §2.6: Preview).</summary>
    private static IrProfile EngineProfile(SimulationRecipe recipe) => recipe.IterativeIn2D ? IrProfile.SafireStyle : ChosenProfile(recipe);

    /// <summary>True when the run projects sub-slices (ADMIRE-style in 3D).</summary>
    private static bool UsesSubSlices(SimulationRecipe recipe) => IsIterative(recipe) && EngineProfile(recipe) == IrProfile.AdmireStyle;

    /// <summary>Sub-slices per slice of <paramref name="sliceMm"/>; throws <see cref="ArgumentOutOfRangeException"/> when the slice is not a whole number of them.</summary>
    private static int IterativeSubSlicesPerSlice(double sliceMm)
    {
        try
        {
            return AdmireNoiseProbe.SubSlicesPerSlice(sliceMm);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ArgumentOutOfRangeException(nameof(sliceMm), sliceMm,
                string.Create(CultureInfo.InvariantCulture, $"ADMIRE-style needs a slice thickness that is a whole number of {SiemensStyleIr.AdmireSubSliceMm} mm sub-slices; {sliceMm} mm is not."));
        }
    }

    private static string MethodName(SimulationRecipe r) => r.Method switch
    {
        ReconstructionMethod.OsSart => "OS-SART",
        ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle => SiemensStyleIrNames.ProfileName(ChosenProfile(r)),
        _ => "FBP",
    };

    /// <summary>The method part of the reconstruct key: FBP, OS-SART's settings, or the iterative plan (profile, strength, κ, Ni, table).</summary>
    private static string MethodText(RunContext run) => run.Request.Recipe.Method switch
    {
        ReconstructionMethod.OsSart => run.Request.Recipe.OsSart.KeyText(),
        ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle when run.Iterative is { } it => string.Create(CultureInfo.InvariantCulture,
            $"ir:{it.Profile}:{EngineProfile(run.Request.Recipe)}:s{it.Strength}:k={it.Kappa:R}:nr={it.RawLoops}:ni={it.ImageLoops}:{it.StrengthTable}:sub={it.SubSlicesPerSlice}"),
        _ => "fbp",
    };

    /// <summary>The method part of the HU-calibration key: OS-SART's settings, else FBP (the iterative methods calibrate with FBP).</summary>
    private static string CalibrationMethodText(SimulationRecipe r) => r.Method == ReconstructionMethod.OsSart ? r.OsSart.KeyText() : "fbp";

    /// <summary>The volume's kernel: the FBP kernel's name, the iterative Convolution Kernel value, or none for OS-SART.</summary>
    private static string VolumeKernelName(RunContext run) => run.Request.Recipe.Method switch
    {
        ReconstructionMethod.Fbp => run.Request.Kernel.Name,
        ReconstructionMethod.SafireStyle or ReconstructionMethod.AdmireStyle => SiemensStyleIrNames.ConvolutionKernel(run.Request.Kernel.Name),
        _ => "",
    };

    /// <summary>The iterative plan of <paramref name="run"/>: κ (with the water check's scale on a unit without a table), loops, I-kernel and notes.</summary>
    private IterativeFingerprint PlanIterative(RunContext run)
    {
        CtAcquisitionRequest request = run.Request;
        if (!UsesSiemensStyleKernel(run, out SiemensStyleKernel? s))
            throw new ArgumentException($"{MethodName(request.Recipe)} needs a Siemens-style kernel (e.g. Br40); '{request.Kernel.Name}' has no calibration the I-kernel can be derived from.", nameof(run));
        KernelCalibration kernel = CalibrateReconKernel(run, s);
        IrProfile profile = EngineProfile(request.Recipe);
        ReconstructionGrid grid = ReconstructionGrid.ForFieldOfView(request.Recipe.Matrix, request.FieldOfViewMm);
        double px = grid.PixelSpacingMm;
        double binSpacing = FanToParallelRebinning.Taps(run.Geometry).BinSpacingMm;
        IterativeKernel iKernel = SiemensStyleIr.IKernelFor(kernel, px, binSpacing, SiemensStyleIrSettings.DefaultRawLoops); // refuses before any water check
        IrStrengthTable table = IrStrengthTable.BuiltIn;
        int sub = run.SubSlicesPerSlice;
        bool calibrated = IrStrengthCalibration.IsCalibratedFor(table, profile, IrWaterPhantom.SystemFor(request.Unit, IrCalibrationSettings.Default));
        // 5B review findings 2, 3 and 8: a pixel outside the table's span, a documented kernel-and-pixel deviation or an ADMIRE-style slice
        // of another sub-slice count gets the water check too, as a unit without a table does.
        IrStrengthCheck check = table.CheckNeeded(profile, kernel, px, sub) | (calibrated ? IrStrengthCheck.None : IrStrengthCheck.Unit);
        double scale = check == IrStrengthCheck.None ? 1.0 : WaterCheck(run, s, px, profile, table, sub).Scale;
        var settings = new SiemensStyleIrSettings(request.Recipe.IrStrength, Profile: profile, KappaScale: scale);
        settings.Validate();
        double kappa = settings.EffectiveKappa(kernel, px, table);
        IrLoopPlan plan = profile == IrProfile.AdmireStyle
            ? SiemensStyleIr.PlanAdmire(kernel, grid, settings.RawLoops, null, kappa)
            : SiemensStyleIr.PlanFor(kernel, grid, settings.RawLoops, null, kappa);
        string iKernelKey = StageKey.Sha256(string.Create(CultureInfo.InvariantCulture,
            $"{PixelLimitedKernel.KeyOf(SiemensStyleIr.EngineKernel(kernel, px))}|px={px:R}|ds={binSpacing:R}|nr={settings.RawLoops}|transfer={iKernel.LargestLoopTransfer:R}"));
        return new IterativeFingerprint
        {
            Method = SiemensStyleIrNames.MethodFamily, Profile = SiemensStyleIrNames.ProfileName(ChosenProfile(request.Recipe)), Strength = settings.Strength,
            IKernelKey = iKernelKey, RawLoops = plan.RawLoops, ImageLoops = plan.ImageLoops, PriorWeight = plan.PriorWeight, Kappa = kappa, PixelMm = px,
            StrengthTable = table.KeyAtVersion, TableCalibratedForUnit = calibrated, KappaScale = scale, SubSlicesPerSlice = sub,
            NoiseRatioBasis = plan.NoiseRatioBasis ?? SiemensStyleIr.NoiseRatioBasis(kernel, px), LimitedNote = plan.LimitedNote,
            SeriesDescription = SiemensStyleIrNames.SeriesSuffix(s.Kernel.ShortName, settings.Strength, ChosenProfile(request.Recipe)),
            Preview2D = request.Recipe.IterativeIn2D, StrengthNote = IrStrengthCalibration.CheckNote(check),
        };
    }

    /// <summary>
    /// The cached one-point water check of <paramref name="kernel"/> at <paramref name="pixelMm"/> on the request's unit (ADMIRE-style: for
    /// <paramref name="subSlicesPerSlice"/> sub-slices per slice), or a new one (reported as <see cref="StrengthCheckStage"/>). The cache
    /// keeps the <see cref="IrWaterCheckResult"/>, which the disk cache stores as a stage file (5B review finding 9), so a restart does not
    /// repeat the probe.
    /// </summary>
    private IrWaterCheckResult WaterCheck(RunContext run, SiemensStyleKernel kernel, double pixelMm, IrProfile profile, IrStrengthTable table, int subSlicesPerSlice)
    {
        int sub = profile == IrProfile.AdmireStyle ? subSlicesPerSlice : 1;
        string key = new StageKey("ir-water-check").Add("unit", UnitHash(run.Request.Unit)).Add("kernel", kernel.KeyText()).Add("calibrator", KernelCalibrator.Version)
            .Add("pixelMm", pixelMm).Add("profile", profile.ToString()).Add("table", table.KeyAtVersion).Add("subSlices", sub).Hash();
        if (_cache.TryGet(key, out object? hit) && hit is IrWaterCheckResult cached) return cached;
        run.ReportNamed(StrengthCheckStage, StageNames.Count - 1, 0.0);
        IrWaterPhantom phantom = profile == IrProfile.AdmireStyle
            ? AdmireNoiseProbe.Phantom(run.Request.Unit, IrCalibrationSettings.Default with { SliceMm = sub * SiemensStyleIr.AdmireSubSliceMm }, _maxThreads, run.CancellationToken)
            : IrWaterPhantom.Build(run.Request.Unit, IrCalibrationSettings.Default, _maxThreads, run.CancellationToken);
        KernelCalibration onWater = KernelCalibrator.Calibrate(kernel, phantom.System, maxThreads: _maxThreads, cancellationToken: run.CancellationToken);
        IrWaterCheckResult result = IrStrengthCalibration.WaterCheck(phantom, onWater, pixelMm, table, profile, _maxThreads, run.CancellationToken, sub);
        _cache.Set(key, result);
        return result;
    }

    /// <summary>The final image (1/mm, one slice per reconstructed slice) of the iterative method from the corrected projections <paramref name="corrected"/>.</summary>
    private float[] ReconstructIterative(RunContext run, Sinogram corrected, ReconstructionGrid grid, IProgress<double> progress)
    {
        CtAcquisitionRequest request = run.Request;
        IterativeFingerprint plan = run.Iterative ?? throw new InvalidOperationException("The iterative plan is made before the reconstruct stage.");
        KernelCalibration kernel = run.ReconKernelCalibration ?? throw new InvalidOperationException("The kernel is calibrated before the reconstruct stage.");
        Sinogram variance = NoiseVarianceMap.FanVariance(run.NoiseFreeMean!, run.Quanta!, run.NoiseSettings!, _maxThreads, run.CancellationToken);
        Sinogram mean = run.NoiseFreeMean!;
        // 5B review finding 5: the scatter correction's gain (I/(I − Ŝ))² before the water correction's, at the scatter-corrected mean.
        // On the 200 mm water cylinder (Realistic, grid) Ŝ/I is 4 % at the centre: variance × 1.087 there, × 1.025 on average; a near-uniform
        // scale of σ² cancels in the prior's quadratic part (only the knee moves), so S3 read 0.662 with and without it (5B review).
        if (UsesScatterCorrection(run)) (variance, mean) = FoldScatterCorrection(run, variance, mean);
        if (request.Recipe.WaterBeamHardeningCorrection) variance = SiemensStyleIr.FoldWaterCorrection(variance, mean, run.Bhc());
        // and the bone correction's (1 + ∂Δ/∂p_w)² on the rays through bone, at the water-corrected mean (2–9 %: IrNoiseMapBoneTests)
        if (run.BoneLengths is { } boneMm) variance = run.BoneBhc().FoldVariance(variance, run.Bhc().Apply(mean, run.CancellationToken), boneMm);
        var settings = new SiemensStyleIrSettings(plan.Strength, Kappa: plan.Kappa, Profile: EngineProfile(request.Recipe));
        progress = LoopProgress.For(run, plan, EngineProfile(request.Recipe), corrected.RowZMm.Count, progress);
        return EngineProfile(request.Recipe) == IrProfile.AdmireStyle
            ? SupportGrid.ReconstructAdmireMu(corrected, run.Geometry, variance, grid, kernel, settings, run.SubSlicesPerSlice, null, _maxThreads, progress, run.CancellationToken)
            : SupportGrid.ReconstructSafireMu(corrected, run.Geometry, variance, grid, kernel, settings, _maxThreads, progress, run.CancellationToken);
    }

    private sealed partial class RunContext
    {
        /// <summary>The detector stage's noise-free line integrals (the rays' variance comes from them).</summary>
        public Sinogram? NoiseFreeMean { get; set; }

        /// <summary>The detector stage's quanta tables.</summary>
        public DetectorQuanta? Quanta { get; set; }

        /// <summary>The noise stage's settings (mAs, row thickness, seed, electronic noise).</summary>
        public NoiseSettings? NoiseSettings { get; set; }

        /// <summary>The iterative plan, once made (null for FBP and OS-SART).</summary>
        public IterativeFingerprint? Iterative { get; set; }

        /// <summary>The bone correction's bone length per ray, mm, once it has run and found bone (the iterative noise map folds its gain).</summary>
        public Sinogram? BoneLengths { get; set; }
    }
}
