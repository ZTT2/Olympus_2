using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Settings of the strength calibration (plan step 5.9c, addendum §2.5): the water cylinder and technique, the noise seeds, the ROI, the
/// solver and the grid. Distances in mm, ρ50 in lp/cm.
/// </summary>
/// <param name="PhantomDiameterMm">Water cylinder diameter (200 mm, addendum §2.5).</param>
/// <param name="Kv">Tube voltage.</param>
/// <param name="MAs">Exposure (the ratio does not depend on it: the prior is normalised by σ).</param>
/// <param name="SliceMm">Slice thickness (counts at the final slice).</param>
/// <param name="Views">Views per rotation (Realistic's).</param>
/// <param name="DetectorSubRays">Detector sub-rays of the unit blur the kernels are calibrated to (Realistic's).</param>
/// <param name="FocalSpotSubRays">Focal-spot sub-rays of that blur (Realistic's).</param>
/// <param name="FirstSeed">First noise seed; <paramref name="Seeds"/> consecutive seeds are used.</param>
/// <param name="Seeds">Noise realisations per ratio (two, addendum §4 5.9c).</param>
/// <param name="RoiRadiusMm">Radius of the central ROI the noise SD is taken over (30 mm inside the cylinder's edge).</param>
/// <param name="FieldMarginMm">The reconstruction field is the cylinder plus this margin (the projector needs the whole object).</param>
/// <param name="RawLoops">Raw-data loops Nr.</param>
/// <param name="Bisections">Bisection steps per strength after the bracket is found (then a final linear interpolation in the bracket).</param>
/// <param name="GridRho50LpPerCm">The grid's ρ50 values.</param>
/// <param name="GridPixelMm">The grid's pixel sizes.</param>
public sealed record IrCalibrationSettings(double PhantomDiameterMm, double Kv, double MAs, double SliceMm, int Views, int DetectorSubRays,
    int FocalSpotSubRays, ulong FirstSeed, int Seeds, double RoiRadiusMm, double FieldMarginMm, int RawLoops, int Bisections,
    IReadOnlyList<double> GridRho50LpPerCm, IReadOnlyList<double> GridPixelMm)
{
    /// <summary>Grid ρ50 values: 8, log-spaced from Br32's to Br69's target (addendum §2.6 and §4 5.9c: 2.9–8.7 lp/cm).</summary>
    public const int GridRho50Count = 8;

    /// <summary>Lowest grid ρ50 (lp/cm).</summary>
    public const double GridRho50MinLpPerCm = 2.9;

    /// <summary>Highest grid ρ50 (lp/cm).</summary>
    public const double GridRho50MaxLpPerCm = 8.7;

    /// <summary>
    /// Bisection steps per strength: the bracket (≈ 0.3–0.7 κ wide) shrinks 16-fold and the final linear interpolation in it lands within
    /// 0.001 of the target ratio (each point's reached ratios are stored; 6 steps cost 25 % more runs for no visible gain).
    /// </summary>
    public const int DefaultBisections = 4;

    /// <summary>The settings of the shipped table (addendum §4 5.9c): 200 mm water, 120 kV, 200 mAs, 5 mm, Realistic's views and sub-rays, two seeds.</summary>
    public static IrCalibrationSettings Default { get; } = new(200.0, 120.0, 200.0, 5.0, 1000, 5, 5, 5_930_001, 2, 70.0, 4.0,
        SiemensStyleIrSettings.DefaultRawLoops, DefaultBisections, LogSpaced(GridRho50MinLpPerCm, GridRho50MaxLpPerCm, GridRho50Count), [0.4, 0.6, 0.8, 1.0]);

    /// <summary><paramref name="n"/> values from <paramref name="lo"/> to <paramref name="hi"/>, evenly spaced in the logarithm, rounded to 0.01.</summary>
    public static double[] LogSpaced(double lo, double hi, int n) =>
        Enumerable.Range(0, n).Select(i => Math.Round(lo * Math.Pow(hi / lo, i / (n - 1.0)), 2)).ToArray();

    /// <summary>The reconstruction grid at <paramref name="pixelMm"/>: an even matrix covering the cylinder and the margin.</summary>
    public ReconstructionGrid GridFor(double pixelMm) => new((int)Math.Ceiling((PhantomDiameterMm + 2.0 * FieldMarginMm) / pixelMm / 2.0) * 2, pixelMm);

    /// <summary>Throws when a setting is out of range.</summary>
    public void Validate()
    {
        if (!(PhantomDiameterMm > 0 && Kv > 0 && MAs > 0 && SliceMm > 0 && Views > 0 && DetectorSubRays > 0 && FocalSpotSubRays > 0 && Seeds > 0))
            throw new ArgumentOutOfRangeException(nameof(PhantomDiameterMm), "The phantom, technique, views, sub-rays and seeds must be positive.");
        if (!(RoiRadiusMm > 0 && RoiRadiusMm < PhantomDiameterMm / 2.0 && FieldMarginMm >= 0))
            throw new ArgumentOutOfRangeException(nameof(RoiRadiusMm), "The ROI must lie inside the cylinder.");
        if (Bisections < 1 || GridRho50LpPerCm.Count == 0 || GridPixelMm.Count == 0 || GridPixelMm.Any(p => !(p > 0)) || GridRho50LpPerCm.Any(r => !(r > 0)))
            throw new ArgumentOutOfRangeException(nameof(GridPixelMm), "The solver needs bisection steps and a grid of positive values.");
    }
}

/// <summary>
/// The calibration's water cylinder on one unit: its geometry (with the settings' views), the unit blur M_sys, the noise-free fan
/// sinogram (closed-form chords, μ of water at the settings' kV), each ray's variance and the rebinned noisy sinograms per seed.
/// </summary>
public sealed class IrWaterPhantom
{
    private IrWaterPhantom(IrCalibrationSettings settings, FanBeamGeometry geometry, SystemMtf system, Sinogram mean, Sinogram fanVariance,
        ParallelSinogram meanParallel, IReadOnlyList<ParallelSinogram> noisy, double huPerMu)
    {
        Settings = settings;
        Geometry = geometry;
        System = system;
        Mean = mean;
        FanVariance = fanVariance;
        MeanParallel = meanParallel;
        Noisy = noisy;
        HuPerMu = huPerMu;
    }

    /// <summary>The settings it was built with.</summary>
    public IrCalibrationSettings Settings { get; }

    /// <summary>The unit's geometry with the settings' views.</summary>
    public FanBeamGeometry Geometry { get; }

    /// <summary>The unit blur the kernels are calibrated to (the unit calibration key is its <see cref="SystemMtf.KeyText"/>).</summary>
    public SystemMtf System { get; }

    /// <summary>Noise-free line integrals (fan).</summary>
    public Sinogram Mean { get; }

    /// <summary>Each ray's variance (fan).</summary>
    public Sinogram FanVariance { get; }

    /// <summary>The noise-free sinogram, rebinned.</summary>
    public ParallelSinogram MeanParallel { get; }

    /// <summary>The noisy sinograms, rebinned, one per seed.</summary>
    public IReadOnlyList<ParallelSinogram> Noisy { get; }

    /// <summary>HU per 1/mm (1000 / μ_water).</summary>
    public double HuPerMu { get; }

    /// <summary>Builds the cylinder on <paramref name="unit"/> (its geometry and aperture, the generic GOS detector and a 1:1 grid).</summary>
    public static IrWaterPhantom Build(SimulatedUnitDefinition unit, IrCalibrationSettings settings, int maxThreads = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        FanBeamGeometry g = GeometryFor(unit, settings);
        double muWater = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(settings.Kv)) / FbpKernel.MmPerCm;
        Sinogram mean = CylinderSinogram(g, settings.PhantomDiameterMm / 2.0, muWater);
        DetectorQuanta quanta = DetectorQuanta.Build(CtBeam.ForUnit(unit, settings.Kv), g, EnergyIntegratingDetector.GenericGos,
            AntiScatterGrid.GenericCt(GridPeriodMm), maxThreads);
        var noise = new NoiseSettings(settings.MAs, settings.SliceMm, settings.FirstSeed, EnergyIntegratingDetector.GenericGos.ElectronicNoiseSigmaCounts);
        Sinogram variance = NoiseVarianceMap.FanVariance(mean, quanta, noise, maxThreads, cancellationToken);
        var noisy = new ParallelSinogram[settings.Seeds];
        for (int k = 0; k < settings.Seeds; k++)
        {
            Sinogram fan = QuantumNoise.Apply(mean, quanta, noise with { Seed = settings.FirstSeed + (ulong)k }, maxThreads, cancellationToken);
            noisy[k] = FanToParallelRebinning.Rebin(fan, g, maxThreads, cancellationToken);
        }
        return new IrWaterPhantom(settings, g, SystemMtf.For(g, settings.DetectorSubRays, settings.FocalSpotSubRays), mean, variance,
            FanToParallelRebinning.Rebin(mean, g, maxThreads, cancellationToken), noisy, 1000.0 / muWater);
    }

    /// <summary>The unit's geometry (aperture included) with the settings' views.</summary>
    public static FanBeamGeometry GeometryFor(SimulatedUnitDefinition unit, IrCalibrationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        FanBeamGeometry u = FanBeamGeometry.FromUnit(unit);
        return new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, u.QuarterDetectorOffset, settings.Views,
            u.FocalSpotFwhmMm, u.DetectorApertureMm);
    }

    /// <summary>The unit blur the kernels of <paramref name="unit"/> are calibrated to with <paramref name="settings"/> (its key is the table's unit key).</summary>
    public static SystemMtf SystemFor(SimulatedUnitDefinition unit, IrCalibrationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return SystemMtf.For(GeometryFor(unit, settings), settings.DetectorSubRays, settings.FocalSpotSubRays);
    }

    /// <summary>The anti-scatter grid's period (mm) in the cylinder's quanta (the calibration's noise only needs a plausible efficiency).</summary>
    private const double GridPeriodMm = 1.0;

    private static Sinogram CylinderSinogram(FanBeamGeometry g, double radiusMm, double muPerMm)
    {
        var s = new Sinogram([0.0], g.ViewsPerRotation, g.Channels);
        for (int v = 0; v < g.ViewsPerRotation; v++)
            for (int c = 0; c < g.Channels; c++)
            {
                (Ray ray, _) = g.NominalRay(v, c, 0.0);
                double along = -(ray.Origin.X * ray.Direction.X + ray.Origin.Y * ray.Direction.Y);
                double d2 = ray.Origin.X * ray.Origin.X + ray.Origin.Y * ray.Origin.Y - along * along, q = radiusMm * radiusMm - d2;
                s.Values[s.Index(0, v, c)] = q > 0.0 ? (float)(muPerMm * 2.0 * Math.Sqrt(q)) : 0f;
            }
        return s;
    }
}
