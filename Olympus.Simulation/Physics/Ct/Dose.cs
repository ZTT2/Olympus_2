using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>The CTDI reference phantom a CTDIvol refers to (and so the SSDE conversion that applies to it).</summary>
public enum CtdiPhantomSize
{
    /// <summary>160 mm PMMA (head): CTDIvol,16.</summary>
    Head16,

    /// <summary>320 mm PMMA (body): CTDIvol,32.</summary>
    Body32,
}

/// <summary>A CTDIvol with the phantom it refers to; always shown as "CTDIvol,32" or "CTDIvol,16" (digest B §3).</summary>
public sealed record CtdiVolume(double ValueMGy, CtdiPhantomSize Phantom)
{
    /// <summary>"CTDIvol,16" or "CTDIvol,32".</summary>
    public string Label => Ctdi.Label(Phantom);

    /// <summary>The phantom diameter, mm.</summary>
    public double PhantomDiameterMm => Phantom == CtdiPhantomSize.Head16 ? CtdiPhantoms.HeadDiameterMm : CtdiPhantoms.BodyDiameterMm;
}

/// <summary>
/// The CTDI quantities (AAPM Report 96 Eq. 3, 7–11; ICRU Report 87 Eq. 4.7). CTDI100 = (1/NT)·∫₋₅₀⁺⁵⁰ K_air(z) dz for one axial
/// rotation; CTDIw = ⅓ CTDI100,centre + ⅔ mean of the four peripheral CTDI100; CTDIvol = CTDIw / pitch with pitch = table feed per
/// rotation / NT (axial: NT / table increment, so contiguous axial scans have pitch 1). DLP convention: CTDIvol × the nominal scanned
/// length — for axial scans the number of rotations × the table increment (equal to n·NT when contiguous), for helical scans the
/// planned length — without the helical over-ranging (≈ 1.5 × NT extra, AAPM 96 §3.6), in mGy·cm.
/// </summary>
public static class Ctdi
{
    /// <summary>Weight of the centre in CTDIw (AAPM 96 Eq. 7).</summary>
    public const double CentreWeight = 1.0 / 3.0;

    /// <summary>Weight of the peripheral mean in CTDIw (AAPM 96 Eq. 7).</summary>
    public const double PeripheryWeight = 2.0 / 3.0;

    /// <summary>mm per cm (DLP is reported in mGy·cm).</summary>
    private const double MmPerCm = 10.0;

    /// <summary>"CTDIvol,16" or "CTDIvol,32".</summary>
    public static string Label(CtdiPhantomSize phantom) => phantom == CtdiPhantomSize.Head16 ? "CTDIvol,16" : "CTDIvol,32";

    /// <summary>CTDIw from the centre CTDI100 and the mean of the peripheral CTDI100 (any one unit).</summary>
    public static double Weighted(double centre, double peripheryMean) => CentreWeight * centre + PeripheryWeight * peripheryMean;

    /// <summary>CTDIw from the centre and the four peripheral CTDI100 values.</summary>
    public static double Weighted(double centre, IReadOnlyList<double> periphery)
    {
        ArgumentNullException.ThrowIfNull(periphery);
        if (periphery.Count == 0) throw new ArgumentException("At least one peripheral value is needed.", nameof(periphery));
        return Weighted(centre, periphery.Average());
    }

    /// <summary>CTDIvol = CTDIw / pitch.</summary>
    public static double Volume(double ctdiw, double pitch)
    {
        if (!(pitch > 0)) throw new ArgumentOutOfRangeException(nameof(pitch), pitch, "Pitch must be positive.");
        return ctdiw / pitch;
    }

    /// <summary>Axial pitch NT / table increment (both mm).</summary>
    public static double AxialPitch(double totalCollimationMm, double tableIncrementMm)
    {
        if (!(totalCollimationMm > 0) || !(tableIncrementMm > 0)) throw new ArgumentOutOfRangeException(nameof(tableIncrementMm), "Collimation and table increment must be positive (mm).");
        return totalCollimationMm / tableIncrementMm;
    }

    /// <summary>DLP (mGy·cm) = CTDIvol (mGy) × the nominal scanned length (mm, see the class remarks for which length).</summary>
    public static double Dlp(double ctdiVolMGy, double scanLengthMm) => ctdiVolMGy * scanLengthMm / MmPerCm;

    /// <summary>The nominal scanned length of an axial series: rotations × table increment, mm.</summary>
    public static double AxialScanLengthMm(int rotations, double tableIncrementMm) => rotations * tableIncrementMm;
}

/// <summary>Settings of a CTDI dose run.</summary>
public sealed record CtdiDoseOptions
{
    /// <summary>Batches per phantom run (each of <see cref="DoseSimulationOptions.HistoriesPerBatch"/> histories).</summary>
    public int Batches { get; init; } = 512;

    /// <summary>Batches of the free-in-air run.</summary>
    public int AirBatches { get; init; } = 64;

    /// <summary>Random seed.</summary>
    public ulong Seed { get; init; } = 1;

    /// <summary>Transport voxel edge, mm (the holes are 12.7 mm across, so 1–2 mm).</summary>
    public double VoxelMm { get; init; } = 1.5;

    /// <summary>Total nominal collimation NT at the isocentre, mm; null = the unit's rows × row width.</summary>
    public double? TotalCollimationMm { get; init; }

    /// <summary>Spectrum bins across the fan (bowtie hardening).</summary>
    public int SpectrumBins { get; init; } = 48;

    /// <summary>Transport settings (batch size, cut-off, threads).</summary>
    public DoseSimulationOptions Transport { get; init; } = new();
}

/// <summary>A CTDI100 value per mAs with its Monte Carlo standard error.</summary>
public readonly record struct DoseValue(double MGyPerMas, double StandardErrorMGyPerMas)
{
    /// <summary>Relative standard error.</summary>
    public double RelativeError => MGyPerMas != 0 ? StandardErrorMGyPerMas / MGyPerMas : 0.0;
}

/// <summary>
/// A simulated CTDI measurement, normalised per mAs of one axial rotation: CTDI100 at the centre and the four peripheral holes (12, 3,
/// 6, 9 o'clock), CTDIw, and CTDI100 free in air at the isocentre.
/// </summary>
public sealed record CtdiMeasurement(string UnitKeyAtVersion, double Kv, string Bowtie, CtdiPhantomSize Phantom, double TotalCollimationMm,
    DoseValue Centre, IReadOnlyList<DoseValue> Periphery, DoseValue FreeInAir, long Histories)
{
    /// <summary>Mean of the four peripheral CTDI100, mGy/mAs.</summary>
    public double PeripheryMeanMGyPerMas => Periphery.Average(p => p.MGyPerMas);

    /// <summary>CTDIw per mAs, mGy/mAs.</summary>
    public double CtdiwMGyPerMas => Ctdi.Weighted(Centre.MGyPerMas, PeripheryMeanMGyPerMas);

    /// <summary>Periphery / centre CTDI100 ratio.</summary>
    public double PeripheryToCentre => PeripheryMeanMGyPerMas / Centre.MGyPerMas;

    /// <summary>CTDIvol for <paramref name="mAsPerRotation"/> and <paramref name="pitch"/>.</summary>
    public CtdiVolume Volume(double mAsPerRotation, double pitch) => new(Ctdi.Volume(CtdiwMGyPerMas * mAsPerRotation, pitch), Phantom);
}

/// <summary>The air-kerma profile along z of each hole of a CTDI phantom for one axial rotation at z = 0, mGy/mAs per bin.</summary>
public sealed record CtdiProfile(double TotalCollimationMm, double BinMm, IReadOnlyList<double> BinCentresZMm, IReadOnlyList<double[]> KermaMGyPerMas,
    IReadOnlyList<double[]> StandardErrorMGyPerMas)
{
    /// <summary>(1/NT)·∫ K dz of hole <paramref name="hole"/> over |z| ≤ <paramref name="halfLengthMm"/> (bins whose centre lies inside), mGy/mAs.</summary>
    public double Integral(int hole, double halfLengthMm)
    {
        double sum = 0.0;
        for (int b = 0; b < BinCentresZMm.Count; b++)
            if (Math.Abs(BinCentresZMm[b]) <= halfLengthMm) sum += KermaMGyPerMas[hole][b] * BinMm;
        return sum / TotalCollimationMm;
    }
}

/// <summary>
/// CTDI by Monte Carlo (plan step 5.4a): the unit's beam (spectrum, filtration, bowtie per fan angle) with ideal collimation NT at the
/// isocentre, one full axial rotation at z = 0 (gantry angle uniform per history), primary and scatter through the PMMA phantom on a
/// <see cref="TransportGrid"/>, air kerma by track length in each 12.7 mm hole over the 100 mm chamber. Normalisation: the SpekPy
/// tables are photons/cm²/keV/mAs at 100 cm, so the reference spectrum bin carries Φ·10⁴ photons per steradian per mAs. Not modelled:
/// z penumbra (over-beaming), heel effect, the table, focal-spot extent, and electron transport (kerma = dose for the chamber air).
/// </summary>
public static class CtdiDose
{
    /// <summary>cm² per steradian at 100 cm (the SpekPy reference distance): photons/cm² × 10⁴ = photons/sr.</summary>
    public const double Cm2PerSrAt100Cm = 1.0e4;

    /// <summary>mGy per keV/g: 1.602176634e-16 J per keV (SI 2019) / 1e-3 kg × 1e3 mGy/Gy.</summary>
    public const double MGyPerKeVPerGram = 1.602176634e-10;

    /// <summary>Margin added to the phantom radius when the fan is clipped to the phantom, mm (photons that miss it never interact).</summary>
    private const double FanClipMarginMm = 5.0;

    /// <summary>Stream groups of the runs (phantom, free in air, profile), so the runs are independent.</summary>
    private const int PhantomGroup = 1, AirGroup = 2, ProfileGroup = 3;

    /// <summary>z bin of the long-phantom profile, mm.</summary>
    public const double ProfileBinMm = 10.0;

    /// <summary>
    /// The view-0 source of <paramref name="beam"/> with total collimation <paramref name="totalCollimationMm"/> at the isocentre and the
    /// fan clipped to a centred object of <paramref name="objectRadiusMm"/> (null = the full fan), and the photons per steradian per mAs
    /// that a tally weight of 1 stands for.
    /// </summary>
    public static (ScatterSource Source, double PhotonsPerSrPerMas) Source(CtBeam beam, double totalCollimationMm, double? objectRadiusMm, int spectrumBins)
    {
        ArgumentNullException.ThrowIfNull(beam);
        FanBeamGeometry g = beam.Geometry;
        double sid = g.SourceToIsocentreMm;
        double halfFan = Math.Abs(g.ChannelAngleRad(0)) + g.ChannelPitchRad;
        if (objectRadiusMm is { } r) halfFan = Math.Min(halfFan, Math.Asin(Math.Min(1.0, (r + FanClipMarginMm) / sid)));
        double halfWidth = sid * Math.Tan(halfFan);
        ScatterSpectrum spectrum = ScatterSpectrum.ByFanAngle(beam.AtFanAngle, sid, halfWidth, spectrumBins);
        // the bin of relative fluence 1 is the brightest one (the thinnest bowtie): the same bin centres as ByFanAngle
        double reference = 0.0;
        for (int b = 0; b < spectrumBins; b++)
        {
            double a = -halfWidth + (b + 0.5) * 2.0 * halfWidth / spectrumBins;
            reference = Math.Max(reference, beam.AtFanAngle(Math.Atan2(a, sid)).TotalFluence);
        }
        var source = new ScatterSource(new Vec3(sid, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1), sid, halfWidth,
            totalCollimationMm / 2.0, spectrum);
        return (source, reference * Cm2PerSrAt100Cm);
    }

    /// <summary>The air cavities of the five holes of a phantom of <paramref name="diameterMm"/> over |z| ≤ <paramref name="halfLengthMm"/>.</summary>
    public static AirCavity[] HoleCavities(double diameterMm, double halfLengthMm, int bins)
    {
        var list = new AirCavity[CtdiPhantoms.HoleNames.Count];
        for (int h = 0; h < list.Length; h++)
        {
            (double x, double y) = CtdiPhantoms.HoleCentreMm(h, diameterMm);
            list[h] = new AirCavity(CtdiPhantoms.HoleNames[h], x, y, CtdiPhantoms.HoleDiameterMm / 2.0, -halfLengthMm, halfLengthMm, bins);
        }
        return list;
    }

    /// <summary>The built-in CTDI phantom of <paramref name="size"/>.</summary>
    public static PhantomDefinition Phantom(CtdiPhantomSize size) =>
        BuiltInDefinitions.Phantoms.Get((size == CtdiPhantomSize.Head16 ? CtdiPhantoms.HeadKey : CtdiPhantoms.BodyKey) + "@1");

    /// <summary>Simulated CTDI100 (centre, periphery, free in air) and CTDIw of <paramref name="unit"/> at <paramref name="kv"/>.</summary>
    public static CtdiMeasurement Measure(SimulatedUnitDefinition unit, double kv, string? bowtie, CtdiPhantomSize phantom, CtdiDoseOptions? options = null,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unit);
        CtdiDoseOptions o = options ?? new CtdiDoseOptions();
        CtBeam beam = CtBeam.ForUnit(unit, kv, bowtie);
        double nt = o.TotalCollimationMm ?? TotalCollimationMm(unit);
        double diameter = phantom == CtdiPhantomSize.Head16 ? CtdiPhantoms.HeadDiameterMm : CtdiPhantoms.BodyDiameterMm;
        TransportGrid grid = TransportGrid.FromPhantom(CompiledPhantom.Compile(Phantom(phantom), PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn,
            o.VoxelMm, o.Transport.MaxDegreeOfParallelism, cancellationToken);
        (ScatterSource src, double perSr) = Source(beam, nt, diameter / 2.0, o.SpectrumBins);
        AirCavity[] holes = HoleCavities(diameter, CtdiPhantoms.ChamberLengthMm / 2.0, 1);
        var run = new DoseSimulation(grid, src, o.Transport);
        var scaled = new Progress<double>(p => progress?.Report(p * o.Batches / (o.Batches + o.AirBatches)));
        DoseTally t = run.Run(o.Seed, PhantomGroup, o.Batches, () => new DoseTally(holes), progress is null ? null : scaled, cancellationToken);
        double toCtdi = perSr * MGyPerKeVPerGram * CtdiPhantoms.ChamberLengthMm / nt;
        DoseValue Value(int h) => new(t.MeanKerma(h)[0] * toCtdi, t.KermaStandardError(h)[0] * toCtdi);
        DoseValue air = FreeInAir(beam, nt, o, cancellationToken);
        progress?.Report(1.0);
        return new CtdiMeasurement(unit.KeyAtVersion, kv, beam.Bowtie.Spec.Name, phantom, nt, Value(0), [Value(1), Value(2), Value(3), Value(4)], air,
            t.Histories);
    }

    /// <summary>CTDI100 free in air at the isocentre (a 12.7 mm × 100 mm cavity, no phantom), mGy/mAs.</summary>
    public static DoseValue FreeInAir(CtBeam beam, double totalCollimationMm, CtdiDoseOptions o, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(beam);
        ArgumentNullException.ThrowIfNull(o);
        TransportGrid vacuum = TransportGrid.FromFunction(new Vec3(-1, -1, -1), 1.0, 1, 1, 1, [BuiltInMaterials.Air], (_, _, _) => (-1, 0.0));
        (ScatterSource src, double perSr) = Source(beam, totalCollimationMm, CtdiPhantoms.HoleDiameterMm, o.SpectrumBins);
        AirCavity[] cavity = [new("air", 0, 0, CtdiPhantoms.HoleDiameterMm / 2.0, -CtdiPhantoms.ChamberLengthMm / 2.0, CtdiPhantoms.ChamberLengthMm / 2.0)];
        DoseTally t = new DoseSimulation(vacuum, src, o.Transport).Run(o.Seed, AirGroup, o.AirBatches, () => new DoseTally(cavity), null, cancellationToken);
        double toCtdi = perSr * MGyPerKeVPerGram * CtdiPhantoms.ChamberLengthMm / totalCollimationMm;
        return new DoseValue(t.MeanKerma(0)[0] * toCtdi, t.KermaStandardError(0)[0] * toCtdi);
    }

    /// <summary>
    /// The kerma profile along every hole of <paramref name="phantom"/> (e.g. the test-only long body phantom) for one rotation at z = 0,
    /// in <see cref="ProfileBinMm"/> bins over the phantom length.
    /// </summary>
    public static CtdiProfile Profile(SimulatedUnitDefinition unit, double kv, string? bowtie, PhantomDefinition phantom, double diameterMm,
        double lengthMm, CtdiDoseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(phantom);
        CtdiDoseOptions o = options ?? new CtdiDoseOptions();
        CtBeam beam = CtBeam.ForUnit(unit, kv, bowtie);
        double nt = o.TotalCollimationMm ?? TotalCollimationMm(unit);
        TransportGrid grid = TransportGrid.FromPhantom(CompiledPhantom.Compile(phantom, PhantomPlacement.Default), PhantomMaterialLibrary.BuiltIn, o.VoxelMm,
            o.Transport.MaxDegreeOfParallelism, cancellationToken);
        (ScatterSource src, double perSr) = Source(beam, nt, diameterMm / 2.0, o.SpectrumBins);
        int bins = (int)Math.Round(lengthMm / ProfileBinMm);
        AirCavity[] holes = HoleCavities(diameterMm, lengthMm / 2.0, bins);
        DoseTally t = new DoseSimulation(grid, src, o.Transport).Run(o.Seed, ProfileGroup, o.Batches, () => new DoseTally(holes), null, cancellationToken);
        double toMGy = perSr * MGyPerKeVPerGram;
        double[] centres = Enumerable.Range(0, bins).Select(holes[0].BinCentreZMm).ToArray();
        return new CtdiProfile(nt, lengthMm / bins, centres,
            Enumerable.Range(0, holes.Length).Select(h => t.MeanKerma(h).Select(k => k * toMGy).ToArray()).ToArray(),
            Enumerable.Range(0, holes.Length).Select(h => t.KermaStandardError(h).Select(k => k * toMGy).ToArray()).ToArray());
    }

    /// <summary>The unit's total nominal collimation NT: detector rows × row width at the isocentre, mm.</summary>
    public static double TotalCollimationMm(SimulatedUnitDefinition unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        CtUnitParameters ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        return ct.Detector.Rows * ct.Detector.RowWidthAtIsocentreMm;
    }
}
