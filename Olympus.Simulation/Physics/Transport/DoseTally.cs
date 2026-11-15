using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// The scoring interface of a dose run (<see cref="DoseSimulation"/>): every straight flight of a photon (from a start or a real
/// collision to the next real collision or to infinity), every local energy deposit at a real collision, and every photon that leaves
/// the transport grid. Positions and directions are in the scanner frame, mm; energies in keV; weights in the run's units (photons per
/// steradian of the reference spectrum bin, <see cref="ScatterSource"/>).
/// </summary>
public interface IDoseTally
{
    /// <summary>A flight from <paramref name="from"/> along unit <paramref name="u"/> of <paramref name="lengthMm"/> (∞ after the last collision).</summary>
    void Flight(Vec3 from, Vec3 u, double lengthMm, double keV, double weight);

    /// <summary>Energy <paramref name="keVTimesWeight"/> (keV × weight) left in voxel <paramref name="voxel"/> of the transport grid.</summary>
    void Deposit(int voxel, double keVTimesWeight);

    /// <summary>A photon leaving the grid at <paramref name="p"/> along <paramref name="u"/>; <paramref name="scattered"/> when it has interacted.</summary>
    /// <param name="p">Exit point, in the frame of the source at view 0 (the run undoes the gantry rotation).</param>
    /// <param name="u">Direction in the same frame.</param>
    /// <param name="keV">Photon energy.</param>
    /// <param name="weight">Photon weight.</param>
    /// <param name="scattered">True once the photon has scattered.</param>
    void Escape(Vec3 p, Vec3 u, double keV, double weight, bool scattered);

    /// <summary>Histories scored (the run adds a batch's count when the batch ends).</summary>
    long Histories { get; set; }
}

/// <summary>
/// A cylindrical air cavity along z (an ionisation chamber in a CTDI hole): centre (x, y), radius and z range in mm, split into
/// <see cref="Bins"/> equal z bins for a dose profile. Its kerma is scored by track length (<see cref="DoseTally"/>), so the cavity is a
/// scoring volume only: the material the photons see there is whatever the transport grid holds (air in the CTDI phantoms' holes).
/// </summary>
public sealed record AirCavity(string Name, double CentreXMm, double CentreYMm, double RadiusMm, double ZMinMm, double ZMaxMm, int Bins = 1)
{
    /// <summary>Length along z, mm.</summary>
    public double LengthMm => ZMaxMm - ZMinMm;

    /// <summary>Volume of one z bin, mm³.</summary>
    public double BinVolumeMm3 => Math.PI * RadiusMm * RadiusMm * LengthMm / Bins;

    /// <summary>Centre z of bin <paramref name="bin"/>, mm.</summary>
    public double BinCentreZMm(int bin) => ZMinMm + (bin + 0.5) * LengthMm / Bins;

    /// <summary>Throws when the geometry is not usable.</summary>
    public void Validate()
    {
        if (!(RadiusMm > 0) || !(ZMaxMm > ZMinMm) || Bins < 1)
            throw new ArgumentOutOfRangeException(nameof(RadiusMm), $"Air cavity '{Name}' needs a positive radius, z max above z min and at least one bin.");
    }

    /// <summary>
    /// Adds to <paramref name="perBin"/> the track length (mm) of the segment p + t·u, t ∈ [0, <paramref name="lengthMm"/>], inside each
    /// z bin of the cavity, times <paramref name="scale"/>.
    /// </summary>
    internal void AddTrackLength(Vec3 p, Vec3 u, double lengthMm, double scale, Span<double> perBin)
    {
        double dx = p.X - CentreXMm, dy = p.Y - CentreYMm, a = u.X * u.X + u.Y * u.Y;
        double t0 = 0.0, t1 = lengthMm;
        if (a > 0)
        {
            double b = dx * u.X + dy * u.Y, c = dx * dx + dy * dy - RadiusMm * RadiusMm, disc = b * b - a * c;
            if (!(disc > 0)) return;
            double s = Math.Sqrt(disc);
            t0 = Math.Max(t0, (-b - s) / a);
            t1 = Math.Min(t1, (-b + s) / a);
        }
        else if (dx * dx + dy * dy >= RadiusMm * RadiusMm) return;
        if (!(t1 > t0)) return;
        // clip to the z range
        if (u.Z != 0)
        {
            double za = (ZMinMm - p.Z) / u.Z, zb = (ZMaxMm - p.Z) / u.Z;
            if (za > zb) (za, zb) = (zb, za);
            t0 = Math.Max(t0, za);
            t1 = Math.Min(t1, zb);
            if (!(t1 > t0)) return;
        }
        else if (p.Z < ZMinMm || p.Z >= ZMaxMm) return;
        if (Bins == 1)
        {
            perBin[0] += (t1 - t0) * scale;
            return;
        }
        double binLength = LengthMm / Bins;
        if (u.Z == 0)
        {
            perBin[Math.Clamp((int)((p.Z - ZMinMm) / binLength), 0, Bins - 1)] += (t1 - t0) * scale;
            return;
        }
        // walk the z bins between the two ends; the track length per unit z is 1/|u_z|
        double zStart = p.Z + u.Z * t0, zEnd = p.Z + u.Z * t1, lo = Math.Min(zStart, zEnd), hi = Math.Max(zStart, zEnd);
        double perZ = (t1 - t0) / (hi - lo);
        int first = Math.Clamp((int)((lo - ZMinMm) / binLength), 0, Bins - 1), last = Math.Clamp((int)((hi - ZMinMm) / binLength), 0, Bins - 1);
        for (int k = first; k <= last; k++)
        {
            double b0 = Math.Max(lo, ZMinMm + k * binLength), b1 = Math.Min(hi, ZMinMm + (k + 1) * binLength);
            if (b1 > b0) perBin[k] += (b1 - b0) * perZ * scale;
        }
    }
}

/// <summary>
/// E·(μen/ρ) of dry air (keV·cm²/g) on the transport energy grid (<see cref="TransportMaterial.EnergyStepKeV"/>): the air-kerma factor
/// of the track-length estimator, from the NISTIR 5632 μen/ρ in the shipped cross-section table.
/// </summary>
public static class AirKermaFactors
{
    private static readonly Lazy<double[]> Table = new(() =>
    {
        CrossSectionTables tables = CrossSectionTables.Load();
        var t = new double[TransportMaterial.EnergyCount];
        for (int i = 0; i < t.Length; i++)
        {
            double e = Math.Max(MinKeV, i * TransportMaterial.EnergyStepKeV);
            t[i] = e * MaterialMixing.MassEnergyAbsorption(BuiltInMaterials.Air.MassFractions, e, tables);
        }
        return t;
    });

    /// <summary>Lowest tabulated energy, keV; grid points below use its value.</summary>
    private const double MinKeV = 1.0;

    /// <summary>E·(μen/ρ)_air at <paramref name="keV"/>, keV·cm²/g (linear on the grid).</summary>
    public static double At(double keV)
    {
        double[] a = Table.Value;
        double t = keV / TransportMaterial.EnergyStepKeV;
        if (t <= 0) return a[0];
        int i = (int)t;
        if (i >= a.Length - 1) return a[^1];
        return a[i] + (t - i) * (a[i + 1] - a[i]);
    }
}

/// <summary>
/// The standard tally of a dose run, one per batch, summed in batch order: (1) air kerma in each <see cref="AirCavity"/> z bin by track
/// length, K = Σ w·ℓ·E·(μen/ρ)_air(E) / V (keV/g per unit weight with ℓ in cm, V in cm³); (2) optionally the energy left in each voxel
/// of the transport grid (keV·weight: photoelectric absorption, the Compton electron's E − E′ and photons below the cut-off, all
/// deposited locally — no electron transport); (3) optionally the fluence of escaping photons on a <see cref="ScatterDetector"/> in the
/// view-0 frame, primary and scattered apart (weight per mm² of bin). Divide by <see cref="Histories"/> for means.
/// </summary>
public sealed class DoseTally : IDoseTally
{
    /// <summary>mm² per cm²: track length (mm) over volume (mm³) is a fluence per mm²; ×100 gives it per cm².</summary>
    private const double Mm2PerCm2 = 100.0;

    private readonly IReadOnlyList<AirCavity> _cavities;
    private readonly ScatterDetector? _detector;

    /// <summary>An empty tally for <paramref name="cavities"/>; <paramref name="voxels"/> &gt; 0 adds the voxel tally, <paramref name="detector"/> the fluence tally.</summary>
    public DoseTally(IReadOnlyList<AirCavity> cavities, int voxels = 0, ScatterDetector? detector = null)
    {
        ArgumentNullException.ThrowIfNull(cavities);
        _cavities = cavities;
        _detector = detector;
        CavityKerma = cavities.Select(c => new double[c.Bins]).ToArray();
        CavityKermaSquares = cavities.Select(c => new double[c.Bins]).ToArray();
        VoxelEnergy = voxels > 0 ? new double[voxels] : null;
        if (detector is not null)
        {
            PrimaryFluence = new double[detector.BinCount];
            ScatterFluence = new double[detector.BinCount];
        }
    }

    /// <summary>Summed air kerma per cavity and z bin, keV/g × weight.</summary>
    public double[][] CavityKerma { get; }

    /// <summary>Σ over the summed batches of (batch kerma per history)² per cavity bin, for the batch-to-batch standard error.</summary>
    public double[][] CavityKermaSquares { get; }

    /// <summary>Energy left per voxel, keV × weight (null when not tallied).</summary>
    public double[]? VoxelEnergy { get; }

    /// <summary>Uncollided escaping photons per detector bin, weight per mm² (null when not tallied).</summary>
    public double[]? PrimaryFluence { get; }

    /// <summary>Scattered escaping photons per detector bin, weight per mm² (null when not tallied).</summary>
    public double[]? ScatterFluence { get; }

    /// <summary>Histories summed.</summary>
    public long Histories { get; set; }

    /// <summary>Batches summed.</summary>
    public int Batches { get; private set; }

    /// <inheritdoc />
    public void Flight(Vec3 from, Vec3 u, double lengthMm, double keV, double weight)
    {
        if (_cavities.Count == 0) return;
        double scale = weight * AirKermaFactors.At(keV);
        for (int c = 0; c < _cavities.Count; c++)
        {
            AirCavity cav = _cavities[c];
            // ℓ (mm) / V (mm³) · 100 mm²/cm² = fluence per cm²
            cav.AddTrackLength(from, u, lengthMm, scale * Mm2PerCm2 / cav.BinVolumeMm3, CavityKerma[c]);
        }
    }

    /// <inheritdoc />
    public void Deposit(int voxel, double keVTimesWeight)
    {
        if (VoxelEnergy is not null && voxel >= 0) VoxelEnergy[voxel] += keVTimesWeight;
    }

    /// <inheritdoc />
    public void Escape(Vec3 p, Vec3 u, double keV, double weight, bool scattered)
    {
        if (_detector is null || !_detector.TryCross(p, u, out int bin)) return;
        (scattered ? ScatterFluence! : PrimaryFluence!)[bin] += weight / _detector.BinAreaMm2(bin);
    }

    /// <summary>Adds <paramref name="other"/> (one batch or a sum of batches); callers add in batch order so the sum is reproducible.</summary>
    public void Add(DoseTally other)
    {
        ArgumentNullException.ThrowIfNull(other);
        bool single = other.Batches == 0;
        for (int c = 0; c < CavityKerma.Length; c++)
            for (int b = 0; b < CavityKerma[c].Length; b++)
            {
                CavityKerma[c][b] += other.CavityKerma[c][b];
                if (single)
                {
                    double m = other.Histories > 0 ? other.CavityKerma[c][b] / other.Histories : 0.0;
                    CavityKermaSquares[c][b] += m * m;
                }
                else CavityKermaSquares[c][b] += other.CavityKermaSquares[c][b];
            }
        AddArray(VoxelEnergy, other.VoxelEnergy);
        AddArray(PrimaryFluence, other.PrimaryFluence);
        AddArray(ScatterFluence, other.ScatterFluence);
        Histories += other.Histories;
        Batches += single ? 1 : other.Batches;
    }

    /// <summary>Mean air kerma per history of cavity <paramref name="cavity"/>, per z bin, keV/g per unit weight.</summary>
    public double[] MeanKerma(int cavity) => CavityKerma[cavity].Select(v => Histories > 0 ? v / Histories : 0.0).ToArray();

    /// <summary>
    /// Standard error of <see cref="MeanKerma"/> from the spread of the batch means (equal-sized batches), keV/g per unit weight; 0 with
    /// fewer than two batches.
    /// </summary>
    public double[] KermaStandardError(int cavity)
    {
        int n = Batches;
        var se = new double[CavityKerma[cavity].Length];
        if (n < 2) return se;
        for (int b = 0; b < se.Length; b++)
        {
            double mean = CavityKerma[cavity][b] / Histories, meanSq = CavityKermaSquares[cavity][b] / n;
            se[b] = Math.Sqrt(Math.Max(0.0, meanSq - mean * mean) / (n - 1));
        }
        return se;
    }

    /// <summary>Mean energy per history left in each voxel, keV per unit weight (null when not tallied).</summary>
    public double[]? MeanVoxelEnergy() => VoxelEnergy?.Select(v => Histories > 0 ? v / Histories : 0.0).ToArray();

    private static void AddArray(double[]? into, double[]? from)
    {
        if (into is null || from is null) return;
        for (int i = 0; i < into.Length; i++) into[i] += from[i];
    }
}
