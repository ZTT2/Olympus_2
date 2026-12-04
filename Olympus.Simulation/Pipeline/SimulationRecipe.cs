using Olympus.Simulation.Compute;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// How a CT acquisition is simulated: image matrix, views per rotation, slices, sub-rays, spectrum handling, corrections and which
/// physics stages run: the scatter model (Monte Carlo, kernel or off) with the kernel scatter correction, the detector response and noise
/// (<see cref="EnergyIntegratingDetector"/>, <see cref="QuantumNoise"/>).
/// </summary>
/// <param name="Name">Recipe name ("Preview", "Realistic").</param>
/// <param name="Matrix">Image matrix (columns = rows).</param>
/// <param name="Views">Views per rotation (overrides the simulated unit's).</param>
/// <param name="CentralSliceOnly">True to reconstruct only the central requested slice.</param>
/// <param name="DetectorSubRays">Sub-rays across each channel (see <see cref="SubRayPattern"/>).</param>
/// <param name="FocalSpotSubRays">Sub-rays across the focal spot.</param>
/// <param name="UseSpectralQuadrature">True to project with <see cref="SpectralQuadrature"/> nodes instead of the 1 keV grid.</param>
/// <param name="WaterBeamHardeningCorrection">True to apply <see cref="Physics.Ct.WaterBeamHardeningCorrection"/> before reconstruction.</param>
/// <param name="Scatter">The scatter model of the scatter stage (<see cref="ScatterModel.Off"/> skips it).</param>
/// <param name="QuantumNoise">True to add quantum noise.</param>
public sealed record SimulationRecipe(string Name, int Matrix, int Views, bool CentralSliceOnly, int DetectorSubRays, int FocalSpotSubRays,
    bool UseSpectralQuadrature, bool WaterBeamHardeningCorrection, ScatterModel Scatter, bool QuantumNoise)
{
    /// <summary>Monte Carlo and kernel scatter settings: sparse views, coarse bins, stopping rule and transport.</summary>
    public CtScatterOptions ScatterOptions { get; init; } = new();

    /// <summary>
    /// The kernel scatter correction before the log (on by default, as on real scanners; off is the teaching case, scatter cupping left
    /// in). It applies only when the scatter stage runs; <see cref="ScatterCorrectionOptions.ViewStride"/> is not used (the estimate is
    /// made at the scatter stage's sparse views).
    /// </summary>
    public ScatterCorrectionOptions ScatterCorrection { get; init; } = new();

    /// <summary>
    /// Rows projected across each reconstructed slice's thickness and averaged in intensity (the slice sensitivity profile). Null (the
    /// default) = the detector rows the slice covers, round(thickness / row width) at the isocentre (5 mm on 0.625 mm rows → 8), each
    /// sampled at its row centre, as a real scanner sums the rows of a thick slice; rows that cut the same z-invariant cross-section share
    /// one projection (<see cref="Physics.Ct.ZInvariantRows"/>), so it costs extra only near z-varying features (ramps, beads, BBs). 1 = a
    /// single row at the slice centre (no slice width: a 0.28 mm bead or a 1 mm BB is cut at full strength); a larger count samples the
    /// profile more finely (the slice-width check uses 50).
    /// </summary>
    public int? SliceProfileSamples { get; init; }

    /// <summary>
    /// The shape of the slice sensitivity profile (D170). <see cref="SliceProfileShape.Box"/> (the default): the rows the slice covers,
    /// equally weighted. <see cref="SliceProfileShape.Gaussian"/>: a Gaussian of FWHM <see cref="GaussianSliceFwhmRatio"/> × the slice
    /// thickness, sampled at the row width over ±1.25 FWHM and combined after the log (line integrals, not intensities), as a real multi-row scanner's thick slice is: thin rows measured, logged and combined (each row's own spread and the
    /// reconstruction's z interpolation round the box; fitted on CQ500-CT-98, a GE 5 mm head: FWHM 5.25 mm, 1.05 × nominal). Ignored
    /// when <see cref="SliceProfileSamples"/> is 1 (centre row only).
    /// </summary>
    public SliceProfileShape SliceProfile { get; init; } = SliceProfileShape.Box;

    /// <summary>The Gaussian profile's FWHM over the nominal slice thickness (<see cref="SliceProfile"/>).</summary>
    public double GaussianSliceFwhmRatio { get; init; } = 1.05;

    /// <summary>
    /// Voxel phantoms with the Gaussian profile only (D178): weight the profile's rows on the water and bone basis images and project
    /// once per slice (the projection is linear), instead of projecting every row and combining their line integrals. One projection
    /// per slice instead of ~23, for Sim Med's CT wait; the polyenergetic step then sees the profile-weighted path, so beam hardening
    /// across the rows is averaged before it, not after (measured on CQ500-CT-98: architecture D178). False (the default): every row.
    /// </summary>
    public bool SliceProfileInBasis { get; init; }

    /// <summary>
    /// The FBP rebinner's interpolation (<see cref="RebinInterpolation"/>): linear (the default, every validated result) or Keys cubic in fan
    /// and view angle, which removes fine fringes the linear rebinning draws across a detailed voxel head (D185). OS-SART keeps linear.
    /// </summary>
    public RebinInterpolation Rebinning { get; init; } = RebinInterpolation.Linear;

    /// <summary>
    /// FBP only: the filtered views come out on bins this many times finer (a power of two; band-limited interpolation in the ramp filter)
    /// before the linear backprojector reads them. 1 (the default, every validated result) is off; 4 removes the fine 9–14 lp/cm hatch the
    /// backprojector's linear interpolation draws on a detailed voxel head (D185).
    /// </summary>
    public int FilteredUpsampling { get; init; } = 1;

    /// <summary>
    /// True (the default) to add the two-pass bone beam-hardening correction (<see cref="BoneBeamHardeningCorrection"/>) after the water
    /// one; it needs <see cref="WaterBeamHardeningCorrection"/>. False is the teaching case (bone reads low, streaks between dense objects).
    /// </summary>
    public bool BoneBeamHardeningCorrection { get; init; } = true;

    /// <summary>
    /// True to project with the two-material basis lookup (<see cref="ProjectorOptions.UseBasisLookup"/>; step 5.6) instead of the
    /// per-energy sum where it applies; materials with a K-edge in the beam fall back to the sum automatically. Opt-in, off in every
    /// built-in recipe: it meets its gate (inserts within 1 HU of the exact sum) only marginally, polyethylene at 80 kV reading 0.98–1.00 HU off
    /// (a water/bone basis fits a hydrocarbon poorly at low kV), for 38 % of the quadrature primary of one slice (at most 56 %, the
    /// monoenergetic bound; step 5.6).
    /// </summary>
    public bool UseBasisLookup { get; init; }

    /// <summary>The reconstruction method: FBP (the default, with the request's kernel) or OS-SART (<see cref="Physics.Ct.OsSart"/>, which uses <see cref="OsSart"/> and no kernel).</summary>
    public ReconstructionMethod Method { get; init; } = ReconstructionMethod.Fbp;

    /// <summary>OS-SART subsets, iterations, relaxation and TV settings (used when <see cref="Method"/> is <see cref="ReconstructionMethod.OsSart"/>).</summary>
    public OsSartSettings OsSart { get; init; } = OsSartSettings.Default;

    /// <summary>The iterative strength 1–5 (used when <see cref="Method"/> is SAFIRE-style or ADMIRE-style; default 3, Siemens' default).</summary>
    public int IrStrength { get; init; } = SiemensStyleIrSettings.DefaultStrength;

    /// <summary>
    /// True to run both iterative profiles on SAFIRE-style's 2D path, slice by slice, with no thin sub-slice stack (addendum §2.6: Preview,
    /// labelled "IR preview (2D)"); Preview sets it.
    /// </summary>
    public bool IterativeIn2D { get; init; }

    /// <summary>
    /// Preview: 256², 360 views, central slice, 3 × 3 sub-rays, spectral quadrature, water BHC, no scatter, quantum noise; the slice from
    /// its centre row only (<see cref="SliceProfileSamples"/> = 1: a slice through the ACR ramps would otherwise cast 8 rows and miss the
    /// 2 s budget).
    /// </summary>
    public static SimulationRecipe Preview { get; } = new("Preview", 256, 360, true, 3, 3, true, true, ScatterModel.Off, true) { SliceProfileSamples = 1, IterativeIn2D = true };

    /// <summary>
    /// Realistic: 512², 1000 views, every requested slice, 5 × 5 sub-rays, spectral quadrature (step 5.6: the ACR inserts within
    /// 0.01 HU of the 1 keV sum at 80–140 kV, gate 0.5 HU; 58 % less primary time), water and bone BHC, Monte Carlo scatter with the
    /// kernel scatter correction (the stopping rule from <see cref="RealisticMinHistoriesPerView"/> histories per sparse view to the
    /// noise target <see cref="RealisticScatterTargetHu"/>, σ the least that meets it up to the history rule's, applied as ratio smoothing
    /// against the kernel estimate with aspect <see cref="RealisticRowSmoothingAspect"/>; Phase 5 review, ACR bone insert against a dense
    /// unsmoothed run, correction on: isotropic Gaussian −4.7 HU, ratio smoothing −1.2 HU, ratio smoothing at aspect 1.5 −0.9 HU (gate 1 HU;
    /// aspect 2 gave −0.6 HU but 1.8× the histories, 433 s cold), the slice profile from
    /// the slice thickness, and quantum noise.
    /// </summary>
    public static SimulationRecipe Realistic { get; } = new("Realistic", 512, 1000, false, 5, 5, true, true, ScatterModel.MonteCarlo, true)
    {
        ScatterOptions = new CtScatterOptions
        {
            MinHistoriesPerView = RealisticMinHistoriesPerView, MaxHistoriesPerView = RealisticMaxHistoriesPerView, TargetHu = RealisticScatterTargetHu,
            RatioSmoothing = true, RowSmoothingAspect = RealisticRowSmoothingAspect,
        },
    };

    /// <summary>
    /// Realistic's floor of Monte Carlo histories per sparse view. It fixes the history rule's cap on σ at ≈ 1.5 coarse bins
    /// (<see cref="ScatterSmoothing.AdaptiveSigmaBins"/>), which bounds the smoothing bias (∝ σ²) at ≈ 0.2 HU central and 0.7 HU at the
    /// edge (the 5.2 check's 0.36 and 1.17 HU at σ = 2); at the floor and that σ the scatter noise of the uniformity ROI measured
    /// 0.24 HU (two independent runs, Phase 5), so the views run on to <see cref="RealisticScatterTargetHu"/>. The transport default
    /// (2 × 10⁵) left 6 HU of structure when the old proxy chose σ = 0.
    /// </summary>
    public const long RealisticMinHistoriesPerView = 1_000_000;

    /// <summary>
    /// Realistic's cap of histories per sparse view: 8 × the floor (noise at most 1/√8 of the floor's at the same σ), so a phantom much
    /// larger than the ACR cannot keep a view running for the transport default's 10⁸.
    /// </summary>
    public const long RealisticMaxHistoriesPerView = 8_000_000;

    /// <summary>
    /// Realistic's scatter noise target, HU: the noise proxy (<see cref="ScatterSmoothing.NoiseProxyHu"/>, slice-averaged and Standard-
    /// windowed since the Phase 5 review) reads 0.94–1.08× the scatter noise of 5 mm images measured on two pairs of independent runs
    /// reconstructed through FBP over the central 50 mm disc (2 × 10⁵ to 10⁶ histories, σ 0–1.53 bins), so 0.18 HU keeps the Monte Carlo
    /// noise of the uniformity module under plan 5.2's 0.25 HU.
    /// </summary>
    public const double RealisticScatterTargetHu = 0.18;

    /// <summary>Realistic's smoothing aspect (<see cref="CtScatterOptions.RowSmoothingAspect"/>): 1.5 × the σ along rows as across channels.</summary>
    public const double RealisticRowSmoothingAspect = 1.5;
}

/// <summary>The slice sensitivity profile's shape (<see cref="SimulationRecipe.SliceProfile"/>).</summary>
public enum SliceProfileShape
{
    /// <summary>The rows the slice covers, equally weighted.</summary>
    Box,

    /// <summary>A multi-row scanner's thick slice: thin rows combined after the log, Gaussian weights of FWHM <see cref="SimulationRecipe.GaussianSliceFwhmRatio"/> × the thickness (measured on a real scanner).</summary>
    Gaussian,
}

/// <summary>One simulated CT acquisition and its reconstruction.</summary>
public sealed record CtAcquisitionRequest
{
    /// <summary>The synthetic phantom.</summary>
    public required PhantomDefinition Phantom { get; init; }

    /// <summary>
    /// A patient-derived voxel phantom (D170) projected instead of <see cref="Phantom"/>'s regions, placed by <see cref="Placement"/>; the
    /// definition then only names the run and its world material. Null for an analytic phantom. Its scatter (D218) is transported on a
    /// grid of its CT numbers (<see cref="Physics.Transport.TransportGrid.FromCtVoxels"/>).
    /// </summary>
    public Phantoms.Voxel.CtVoxelVolume? VoxelBase { get; init; }

    /// <summary>
    /// The voxel phantom's organ labels (D209), used by its scatter's tissue map (D218: an enhanced organ is soft tissue, not bone); null maps
    /// by CT number alone. Only read when the scatter stage runs, and keyed only then.
    /// </summary>
    public Phantoms.Voxel.BodyLabels? VoxelLabels { get; init; }

    /// <summary>
    /// The water path (mm) that hardens the spectrum at which the voxel phantom's anchor tissues get their CT numbers
    /// (<see cref="Physics.Ct.VoxelProjector"/>, D208). Null (the default, every earlier result and cache key) is
    /// <see cref="Physics.Ct.CtNumberReference.HardeningWaterMm"/> (100 mm, a head-sized object); a body-sized source needs a longer path,
    /// or the simulated beam, hardened by the whole body, reads every CT number closer to water than the source did.
    /// </summary>
    public double? VoxelAnchorHardeningWaterMm { get; init; }

    /// <summary>
    /// The iodine of <see cref="VoxelBase"/> (D217, <see cref="Phantoms.Voxel.ContrastPhases"/>): projected as iodine instead of the water and
    /// bone its CT numbers stand for. Null (the default, every earlier result and cache key): no iodine material.
    /// </summary>
    public Phantoms.Voxel.IodineMap? VoxelIodine { get; init; }

    /// <summary>The phantom's placement in the scanner.</summary>
    public PhantomPlacement Placement { get; init; } = PhantomPlacement.Default;

    /// <summary>The CT simulated unit.</summary>
    public required SimulatedUnitDefinition Unit { get; init; }

    /// <summary>Tube voltage, kV.</summary>
    public required double Kv { get; init; }

    /// <summary>Tube current-time product per rotation, mAs.</summary>
    public required double MAs { get; init; }

    /// <summary>Bowtie name (the unit's default when null).</summary>
    public string? Bowtie { get; init; }

    /// <summary>Requested slice centres, scanner z (mm).</summary>
    public IReadOnlyList<double> SliceZMm { get; init; } = [0.0];

    /// <summary>The simulation recipe.</summary>
    public required SimulationRecipe Recipe { get; init; }

    /// <summary>The reconstruction kernel: a generic <see cref="FbpKernel"/> or a <see cref="Physics.Ct.ReconKernels.SiemensStyleKernel"/> (calibrated to the unit by the pipeline).</summary>
    public Physics.Ct.ReconKernels.IReconKernel Kernel { get; init; } = FbpKernel.Standard;

    /// <summary>Display field of view, mm.</summary>
    public double FieldOfViewMm { get; init; } = Fbp.DefaultFieldOfViewMm;

    /// <summary>Seed of every random stream of the run.</summary>
    public ulong Seed { get; init; } = 1;

    /// <summary>The phantom-material library.</summary>
    public PhantomMaterialLibrary Materials { get; init; } = PhantomMaterialLibrary.BuiltIn;

    /// <summary>Reconstructed slice thickness at the isocentre, mm (the photons per channel scale with it); the unit's row width when null.</summary>
    public double? SliceThicknessMm { get; init; }

    /// <summary>The detector (energy weighting, Swank factor, electronic noise).</summary>
    public EnergyIntegratingDetector Detector { get; init; } = EnergyIntegratingDetector.GenericGos;

    /// <summary>The slices the recipe reconstructs (all, or the central requested one), mm.</summary>
    public IReadOnlyList<double> ReconstructedSlicesZMm =>
        SliceZMm.Count == 0 ? throw new InvalidOperationException("At least one slice is needed.")
        : Recipe.CentralSliceOnly ? [SliceZMm[SliceZMm.Count / 2]] : SliceZMm;
}
