using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// Polychromatic fan-beam projection of a patient-derived voxel phantom (<see cref="CtVoxelVolume"/>). Each voxel's CT number,
/// measured at the source scan's kV, is turned into a water and a bone basis density (a, b per mm) by piecewise-linear
/// interpolation through anchor tissues (air, fat, water, muscle, cortical bone) whose CT numbers at the source kV come from
/// <see cref="CtNumberReference"/> and whose basis coefficients are fitted to this beam's spectrum exactly as the analytic
/// projector's basis lookup does (<see cref="AnalyticProjector.FitWaterMm"/>). Simulating at the source kV therefore reproduces
/// the source's CT numbers, and another kV gets bone and fat their proper energy dependence. Per detector row the two basis
/// images are resampled from the volume (trilinear) onto a square grid at the source's in-plane spacing and forward projected
/// with Joseph's method (<see cref="ImageForwardProjector"/>, nominal rays); each ray's polyenergetic line integral is
/// −ln Σ_E w_E exp(−A μ_w(E) − B μ_b(E)), read from a per-channel table (exact sum outside it). Air is the reference: air
/// voxels add nothing.
/// <para><b>Iodine (D217).</b> With an <see cref="IodineMap"/> each voxel's tissue is its CT number less the map's iodine
/// (HU − k·c, k = <see cref="IodineMap.SourceHuPerMgPerMl"/>), through the anchors as above, and the iodine is a third basis image (mg/mL)
/// projected beside the other two; a ray that crosses iodine (C = ∫c dl &gt; 0) gets the exact −ln Σ_E w_E exp(−A μ_w − B μ_b − C μ_I) with
/// μ_I from NIST XCOM (<see cref="VoxelIodine"/>), so iodine hardens and changes with kV as iodine does, not as water and bone.</para>
/// </summary>
/// <summary>Projects image slices along a fan geometry's rays as <see cref="ImageForwardProjector.Project"/> does (a GPU twin may stand in, D249).</summary>
public delegate Sinogram ImageProjection(float[] image, ReconstructionGrid grid, FanBeamGeometry geometry, IReadOnlyList<double> rowZMm, CancellationToken cancellationToken);

public sealed class VoxelProjector
{
    private const double MmPerCm = 10.0;
    private const double AMinMm = -16.0, AMaxMm = 704.0, AStepMm = 8.0, BMinMm = -60.0, BMaxMm = 240.0, BStepMm = 4.0;
    private const int LutMinHu = -1024, LutMaxHu = 4000;

    /// <summary>The method and its version for cache keys: bump it whenever the projection of a given volume changes.</summary>
    public const string KeyText = "voxel-joseph-basis@1";

    /// <summary>The anchor tissues (material keys of <see cref="PhantomMaterialLibrary"/>) the CT-number-to-basis map runs through.</summary>
    public static readonly IReadOnlyList<string> AnchorMaterials = ["air-dry", "icru44-adipose", "water", "icru44-muscle", "icru44-cortical-bone"];

    private readonly CtVoxelVolume _volume;
    private readonly Transform3 _scannerToPhantom;
    private readonly FanBeamGeometry _geometry;
    private readonly ProjectorSpectrum _spectrum;
    private readonly int _maxThreads;
    private readonly float[] _lutA, _lutB;       // per HU from LutMinHu: basis densities relative to air
    private readonly float[][] _table;           // per channel: −ln T over [ia·nB + ib]
    private readonly double[][] _muWater, _muBone; // per channel, per energy (1/mm)
    private readonly int _na, _nb;
    private readonly IodineMap? _iodine;
    private readonly double[][]? _muIodine;     // per channel, per energy: 1/mm per mg/mL
    private readonly ImageProjection _imageProjection;

    /// <summary>
    /// A projector for <paramref name="volume"/> placed in the scanner by <paramref name="phantomToScanner"/>, through
    /// <paramref name="geometry"/> with the detected <paramref name="spectrum"/>; <paramref name="materials"/> resolves the anchors.
    /// <paramref name="iodine"/> (D217), when given, is the volume's iodine, projected as its own material. <paramref name="imageProjection"/>
    /// (D249) projects the basis images (the CPU's <see cref="ImageForwardProjector"/> by default; the GPU twin when the GPU runs it).
    /// </summary>
    public VoxelProjector(CtVoxelVolume volume, Transform3 phantomToScanner, FanBeamGeometry geometry, ProjectorSpectrum spectrum,
        PhantomMaterialLibrary materials, int maxThreads = 0, double anchorHardeningWaterMm = CtNumberReference.HardeningWaterMm,
        IodineMap? iodine = null, ImageProjection? imageProjection = null)
    {
        _imageProjection = imageProjection ?? ((image, grid, geometry, rows, ct) => ImageForwardProjector.Project(image, grid, geometry, rows, maxThreads, ct));
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(spectrum);
        ArgumentNullException.ThrowIfNull(materials);
        if (iodine is not null && !iodine.Fits(volume))
            throw new ArgumentException("The iodine map does not fit the volume's grid.", nameof(iodine));
        _iodine = iodine;
        if (spectrum.Channels != geometry.Channels)
            throw new ArgumentException($"The spectrum has {spectrum.Channels} channels but the geometry {geometry.Channels}.", nameof(spectrum));
        _volume = volume;
        _scannerToPhantom = phantomToScanner.Inverse();
        _geometry = geometry;
        _spectrum = spectrum;
        _maxThreads = maxThreads;
        PhantomMaterial water = BuiltInMaterials.Water, bone = BuiltInMaterials.CorticalBone;
        _muWater = Enumerable.Range(0, spectrum.Channels).Select(c => MuPerMm(water, spectrum.ChannelEnergiesKeV(c).ToArray())).ToArray();
        _muBone = Enumerable.Range(0, spectrum.Channels).Select(c => MuPerMm(bone, spectrum.ChannelEnergiesKeV(c).ToArray())).ToArray();
        if (iodine is not null)
            _muIodine = Enumerable.Range(0, spectrum.Channels)
                .Select(c => spectrum.ChannelEnergiesKeV(c).ToArray().Select(VoxelIodine.MuPerMmPerMgPerMl).ToArray()).ToArray();
        Anchors = BuildAnchors(materials, volume.SourceKv, anchorHardeningWaterMm);
        (_lutA, _lutB) = BuildLut(Anchors);
        _na = (int)Math.Round((AMaxMm - AMinMm) / AStepMm) + 1;
        _nb = (int)Math.Round((BMaxMm - BMinMm) / BStepMm) + 1;
        _table = new float[spectrum.Channels][];
        Parallel.For(0, spectrum.Channels, Compute.ParallelLimits.Options(maxThreads), c =>
        {
            var t = new float[_na * _nb];
            for (int ia = 0; ia < _na; ia++)
                for (int ib = 0; ib < _nb; ib++)
                    t[ia * _nb + ib] = (float)ExactLineIntegral(c, AMinMm + ia * AStepMm, BMinMm + ib * BStepMm);
            _table[c] = t;
        });
    }

    /// <summary>The CT-number-to-basis anchors: material key, its CT number at the source kV, and its water and bone densities (per mm, air subtracted).</summary>
    public IReadOnlyList<(string MaterialKey, double Hu, double A, double B)> Anchors { get; }

    /// <summary>The water and bone basis densities (per mm, air subtracted) of a voxel of CT number <paramref name="hu"/>.</summary>
    public (double A, double B) Basis(double hu)
    {
        double x = Math.Clamp(hu, LutMinHu, LutMaxHu) - LutMinHu;
        int i = Math.Min((int)x, _lutA.Length - 2);
        double f = x - i;
        return (_lutA[i] + f * (_lutA[i + 1] - _lutA[i]), _lutB[i] + f * (_lutB[i + 1] - _lutB[i]));
    }

    /// <summary>Line integrals (−ln of the relative transmission) of every view and channel for detector rows at scanner z <paramref name="rowZMm"/>.</summary>
    /// <remarks>
    /// With <paramref name="profile"/> (D178) each entry of <paramref name="rowZMm"/> is a slice centre whose basis images are the
    /// profile-weighted sum of the rows at its offsets, projected once (the projection is linear in the basis images).
    /// </remarks>
    public Sinogram Project(IReadOnlyList<double> rowZMm, CancellationToken cancellationToken = default, Compute.VoxelRowProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (rowZMm.Count == 0) throw new ArgumentException("At least one detector row is needed.", nameof(rowZMm));
        if (profile is not null && (profile.OffsetsMm.Count == 0 || profile.OffsetsMm.Count != profile.Weights.Count))
            throw new ArgumentException("A row profile needs one weight per offset.", nameof(profile));
        double[] offsets = profile?.OffsetsMm.ToArray() ?? [0.0], weights = profile?.Weights.ToArray() ?? [1.0];
        ReconstructionGrid grid = SamplingGrid();
        int m = grid.Matrix;
        var a = new float[(long)rowZMm.Count * m * m];
        var b = new float[a.LongLength];
        float[]? iod = _iodine is null ? null : new float[a.LongLength];
        double k = _iodine?.SourceHuPerMgPerMl ?? 0.0;
        var po = Compute.ParallelLimits.Options(_maxThreads, cancellationToken);
        Parallel.For(0, rowZMm.Count * m, po, sr =>
        {
            int s = sr / m, row = sr % m;
            double y = grid.Y(row);
            long o = ((long)s * m + row) * m;
            for (int col = 0; col < m; col++)
            {
                double wa = 0.0, wb = 0.0, wi = 0.0;
                for (int q = 0; q < offsets.Length; q++)
                {
                    Vec3 p = _scannerToPhantom.TransformPoint(new Vec3(grid.X(col), y, rowZMm[s] + offsets[q]));
                    double hu = _volume.Sample(p);
                    if (hu <= CtVoxelVolume.AirHu + 0.5) continue;
                    if (_iodine is not null)
                    {
                        double c = _iodine.Sample(_volume, p);
                        hu -= k * c;   // the tissue under the iodine
                        wi += weights[q] * c;
                    }
                    (double ba, double bb) = Basis(hu);
                    wa += weights[q] * ba;
                    wb += weights[q] * bb;
                }
                a[o + col] = (float)wa;
                b[o + col] = (float)wb;
                if (iod is not null) iod[o + col] = (float)wi;
            }
        });
        Sinogram sa = _imageProjection(a, grid, _geometry, rowZMm, cancellationToken);
        Sinogram sb = _imageProjection(b, grid, _geometry, rowZMm, cancellationToken);
        Sinogram? si = iod is null ? null : _imageProjection(iod, grid, _geometry, rowZMm, cancellationToken);
        var result = new Sinogram(rowZMm, _geometry.ViewsPerRotation, _geometry.Channels);
        int channels = _geometry.Channels;
        Parallel.For(0, rowZMm.Count * _geometry.ViewsPerRotation, po, rv =>
        {
            long o = (long)rv * channels;
            for (int c = 0; c < channels; c++)
            {
                double ci = si is null ? 0.0 : si.Values[o + c];
                result.Values[o + c] = ci > MinIodineLineIntegral
                    ? (float)ExactLineIntegral(c, sa.Values[o + c], sb.Values[o + c], ci)
                    : (float)LineIntegral(c, sa.Values[o + c], sb.Values[o + c]);
            }
        });
        return result;
    }

    /// <summary>Iodine line integral (mg/mL · mm) below which a ray is treated as iodine-free (adds under 10⁻⁶ to −ln T).</summary>
    private const double MinIodineLineIntegral = 1e-3;

    /// <summary>The polyenergetic line integral of channel <paramref name="channel"/> through water, bone and iodine basis path lengths.</summary>
    private double ExactLineIntegral(int channel, double aMm, double bMm, double iodineMgPerMlMm)
    {
        ReadOnlySpan<double> w = _spectrum.Weights(channel);
        double[] mw = _muWater[channel], mb = _muBone[channel], mi = _muIodine![channel];
        double sum = 0.0, total = 0.0;
        for (int e = 0; e < w.Length; e++)
        {
            if (w[e] == 0.0) continue;
            sum += w[e] * Math.Exp(-aMm * mw[e] - bMm * mb[e] - iodineMgPerMlMm * mi[e]);
            total += w[e];
        }
        return -Math.Log(sum / total);
    }

    /// <summary>The square scanner-frame grid the basis images are sampled on: the source's finest in-plane spacing, covering the placed volume.</summary>
    public ReconstructionGrid SamplingGrid()
    {
        Transform3 toScanner = _scannerToPhantom.Inverse();
        Box3 bx = _volume.Bounds;
        double half = 0.0;
        foreach (double x in new[] { bx.Min.X, bx.Max.X })
            foreach (double y in new[] { bx.Min.Y, bx.Max.Y })
                foreach (double z in new[] { bx.Min.Z, bx.Max.Z })
                {
                    Vec3 p = toScanner.TransformPoint(new Vec3(x, y, z));
                    half = Math.Max(half, Math.Max(Math.Abs(p.X), Math.Abs(p.Y)));
                }
        double spacing = Math.Min(_volume.DxMm, _volume.DyMm);
        int matrix = (int)Math.Ceiling(2.0 * half / spacing) + 2;
        return new ReconstructionGrid(matrix, spacing);
    }

    private double LineIntegral(int channel, double aMm, double bMm)
    {
        double x = (aMm - AMinMm) / AStepMm, y = (bMm - BMinMm) / BStepMm;
        int ia = (int)Math.Floor(x), ib = (int)Math.Floor(y);
        if (ia < 0 || ib < 0 || ia >= _na - 1 || ib >= _nb - 1) return ExactLineIntegral(channel, aMm, bMm);
        double fx = x - ia, fy = y - ib;
        float[] v = _table[channel];
        int i = ia * _nb + ib;
        return (1 - fx) * ((1 - fy) * v[i] + fy * v[i + 1]) + fx * ((1 - fy) * v[i + _nb] + fy * v[i + _nb + 1]);
    }

    private double ExactLineIntegral(int channel, double aMm, double bMm)
    {
        ReadOnlySpan<double> w = _spectrum.Weights(channel);
        double[] mw = _muWater[channel], mb = _muBone[channel];
        double sum = 0.0, total = 0.0;
        for (int k = 0; k < w.Length; k++)
        {
            if (w[k] == 0.0) continue;
            sum += w[k] * Math.Exp(-aMm * mw[k] - bMm * mb[k]);
            total += w[k];
        }
        return -Math.Log(sum / total);
    }

    private IReadOnlyList<(string, double, double, double)> BuildAnchors(PhantomMaterialLibrary materials, double sourceKv, double hardeningWaterMm)
    {
        // D208: the anchors' CT numbers under a beam hardened by an object of the source's size (100 mm water, head-sized, unless set)
        Xray.XraySpectrum reference = hardeningWaterMm == CtNumberReference.HardeningWaterMm ? CtNumberReference.Spectrum(sourceKv)
            : CtNumberReference.Spectrum(sourceKv, hardeningWaterMm);
        int centre = _spectrum.Channels / 2;
        double[] e0 = _spectrum.ChannelEnergiesKeV(centre).ToArray(), w0 = _spectrum.Weights(centre).ToArray();
        double[] water0 = _muWater[centre], bone0 = _muBone[centre];
        double[] fw = w0.Select((w, i) => w * Math.Exp(-water0[i] * AnalyticProjector.FitWaterMm)).ToArray();
        (double A, double B) Fit(double[] mu)
        {
            double sww = 0, swb = 0, sbb = 0, swm = 0, sbm = 0;
            for (int i = 0; i < mu.Length; i++)
            {
                double f = fw[i];
                sww += f * water0[i] * water0[i]; swb += f * water0[i] * bone0[i]; sbb += f * bone0[i] * bone0[i];
                swm += f * water0[i] * mu[i]; sbm += f * bone0[i] * mu[i];
            }
            double det = sww * sbb - swb * swb;
            // One energy (or a spectrum too narrow to tell water from bone): water alone matches μ exactly there.
            if (!(det > 1e-9 * sww * sbb)) return (swm / sww, 0.0);
            return ((swm * sbb - sbm * swb) / det, (sbm * sww - swm * swb) / det);
        }
        var anchors = AnchorMaterials.Select(key =>
        {
            PhantomMaterial m = materials.Resolve(key);
            (double a, double b) = Fit(MuPerMm(m, e0));
            return (key, CtNumberReference.Hu(m, reference), a, b);
        }).ToList();
        (_, _, double airA, double airB) = anchors[0];
        return anchors.Select(t => (t.key, t.Item2, t.a - airA, t.b - airB)).OrderBy(t => t.Item2).ToArray();
    }

    private static (float[] A, float[] B) BuildLut(IReadOnlyList<(string Key, double Hu, double A, double B)> anchors)
    {
        int n = LutMaxHu - LutMinHu + 1;
        var la = new float[n];
        var lb = new float[n];
        for (int i = 0; i < n; i++)
        {
            double hu = LutMinHu + i;
            int s = 0;
            while (s < anchors.Count - 2 && hu > anchors[s + 1].Hu) s++;
            var (h0, h1) = (anchors[s], anchors[s + 1]);
            double f = (hu - h0.Hu) / (h1.Hu - h0.Hu);
            if (hu < anchors[0].Hu) f = 0.0;   // below air: air
            la[i] = (float)Math.Max(0.0, h0.A + f * (h1.A - h0.A));
            lb[i] = (float)(h0.B + f * (h1.B - h0.B));
        }
        return (la, lb);
    }

    private static double[] MuPerMm(PhantomMaterial m, double[] energies) =>
        energies.Select(e => MaterialMixing.LinearAttenuationPerCm(m, e) / MmPerCm).ToArray();
}
