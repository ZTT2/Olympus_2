using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// How a CT acquisition is simulated: image matrix, views per rotation, slices, sub-rays, spectrum handling, corrections and which
/// physics stages run. Scatter is a pass-through placeholder until the Monte Carlo stage lands; the detector response and noise are
/// the Phase 5 models (<see cref="EnergyIntegratingDetector"/>, <see cref="QuantumNoise"/>).
/// </summary>
/// <param name="Name">Recipe name ("Preview", "Realistic").</param>
/// <param name="Matrix">Image matrix (columns = rows).</param>
/// <param name="Views">Views per rotation (overrides the simulated unit's).</param>
/// <param name="CentralSliceOnly">True to reconstruct only the central requested slice.</param>
/// <param name="DetectorSubRays">Sub-rays across each channel (see <see cref="SubRayPattern"/>).</param>
/// <param name="FocalSpotSubRays">Sub-rays across the focal spot.</param>
/// <param name="UseSpectralQuadrature">True to project with <see cref="SpectralQuadrature"/> nodes instead of the 1 keV grid.</param>
/// <param name="WaterBeamHardeningCorrection">True to apply <see cref="Physics.Ct.WaterBeamHardeningCorrection"/> before reconstruction.</param>
/// <param name="Scatter">True to run the scatter stage (a pass-through placeholder until Phase 5).</param>
/// <param name="QuantumNoise">True to add quantum noise.</param>
public sealed record SimulationRecipe(string Name, int Matrix, int Views, bool CentralSliceOnly, int DetectorSubRays, int FocalSpotSubRays,
    bool UseSpectralQuadrature, bool WaterBeamHardeningCorrection, bool Scatter, bool QuantumNoise)
{
    /// <summary>
    /// True (the default) to add the two-pass bone beam-hardening correction (<see cref="BoneBeamHardeningCorrection"/>) after the water
    /// one; it needs <see cref="WaterBeamHardeningCorrection"/>. False is the teaching case (bone reads low, streaks between dense objects).
    /// </summary>
    public bool BoneBeamHardeningCorrection { get; init; } = true;

    /// <summary>The reconstruction method: FBP (the default, with the request's kernel) or OS-SART (<see cref="Physics.Ct.OsSart"/>, which uses <see cref="OsSart"/> and no kernel).</summary>
    public ReconstructionMethod Method { get; init; } = ReconstructionMethod.Fbp;

    /// <summary>OS-SART subsets, iterations, relaxation and TV settings (used when <see cref="Method"/> is <see cref="ReconstructionMethod.OsSart"/>).</summary>
    public OsSartSettings OsSart { get; init; } = OsSartSettings.Default;

    /// <summary>Preview: 256², 360 views, central slice, 3 × 3 sub-rays, spectral quadrature, water BHC, no scatter, quantum noise.</summary>
    public static SimulationRecipe Preview { get; } = new("Preview", 256, 360, true, 3, 3, true, true, false, true);

    /// <summary>
    /// Realistic: 512², 1000 views, every requested slice, 5 × 5 sub-rays, the full 1 keV spectrum, water BHC, scatter (placeholder) and
    /// quantum noise.
    /// </summary>
    public static SimulationRecipe Realistic { get; } = new("Realistic", 512, 1000, false, 5, 5, false, true, true, true);
}

/// <summary>One simulated CT acquisition and its reconstruction.</summary>
public sealed record CtAcquisitionRequest
{
    /// <summary>The synthetic phantom.</summary>
    public required PhantomDefinition Phantom { get; init; }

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

    /// <summary>The reconstruction kernel.</summary>
    public FbpKernel Kernel { get; init; } = FbpKernel.Standard;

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
