using System.Runtime.CompilerServices;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Analytic projector settings.</summary>
public sealed record ProjectorOptions
{
    /// <summary>Sub-rays across each channel's aperture (1 = the nominal ray only). See <see cref="SubRayPattern"/> for the default.</summary>
    public int DetectorSubRays { get; init; } = SubRayPattern.DefaultDetectorCount;

    /// <summary>Sub-rays across the focal spot (1 = a point source).</summary>
    public int FocalSpotSubRays { get; init; } = SubRayPattern.DefaultFocalCount;

    /// <summary>At most this many threads (≤ 0 = all cores). The output does not depend on it.</summary>
    public int MaxDegreeOfParallelism { get; init; }

    /// <summary>Views per parallel work item (fixed chunks).</summary>
    public int ViewsPerChunk { get; init; } = 4;

    /// <summary>True to use the two-material (water/bone) basis lookup instead of the per-energy sum where it applies (see <see cref="AnalyticProjector"/>.Basis).</summary>
    public bool UseBasisLookup { get; init; }
}

/// <summary>One material's share of a ray: geometric chord length and density-scale-weighted length, mm.</summary>
public readonly record struct MaterialChord(string MaterialKey, double LengthMm, double DensityWeightedLengthMm);

/// <summary>
/// Noise-free analytic CT projector. Each ray is intersected exactly with every phantom region's solid (quadrics, boxes, CSG); where
/// regions overlap the ray is split into sub-intervals and each goes to the highest-priority region covering it (on a tie the region
/// declared later, as in <see cref="CompiledPhantom"/>). The phantom's placement is already in the <see cref="CompiledPhantom"/>
/// (phantom frame to scanner frame). Per energy E the line integral is Σ_m μ_m(E)·L_m − μ_world(E)·L_regions: the scanner is
/// air-calibrated, i.e. the blank scan has the world material (air) along the whole ray, so a region only counts by how much it
/// differs from the world material it displaces. A channel's value is
/// p = −ln( Σ_s w_s Σ_E w_E(channel) exp(−LI_s(E)) ) over sub-rays s (<see cref="SubRayPattern"/>) and energies, so the averaging
/// is in the intensity domain and non-linear partial volume (and beam hardening) appear. Views run in parallel in fixed chunks;
/// every value is computed by one thread in a fixed order, so the output is bit-identical for any thread count.
/// </summary>
public sealed partial class AnalyticProjector
{
    private const double MmPerCm = 10.0;

    private readonly ProjectedRegion[] _regions;
    private readonly string[] _materialKeys;
    private readonly double[][][] _muPerMm; // [energy group][material][energy]
    private readonly double[][] _worldMuPerMm; // [energy group][energy]
    private readonly int[] _groupOfChannel; // a shared spectrum has one energy group, a reduced one a group per channel
    private readonly ProjectorSpectrum _spectrum;
    private readonly SubRayPattern _pattern;
    private readonly double[] _subRayWeights; // [focal * DetectorCount + detector]
    private readonly ProjectorOptions _options;

    /// <summary>
    /// Creates a projector for <paramref name="phantom"/> (placed), with material properties from <paramref name="materials"/>, the
    /// gantry <paramref name="geometry"/> and the detected <paramref name="spectrum"/> (one weight set per channel).
    /// </summary>
    public AnalyticProjector(CompiledPhantom phantom, PhantomMaterialLibrary materials, FanBeamGeometry geometry, ProjectorSpectrum spectrum,
        ProjectorOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(spectrum);
        if (spectrum.Channels != geometry.Channels)
            throw new ArgumentException($"The spectrum has {spectrum.Channels} channels but the geometry {geometry.Channels}.", nameof(spectrum));
        _options = options ?? new ProjectorOptions();
        if (_options.ViewsPerChunk < 1) throw new ArgumentOutOfRangeException(nameof(options), "ViewsPerChunk must be positive.");
        Geometry = geometry;
        _spectrum = spectrum;
        _pattern = new SubRayPattern(_options.DetectorSubRays, _options.FocalSpotSubRays, geometry.DetectorApertureRad, geometry.FocalSpotFwhmMm);
        _subRayWeights = new double[_pattern.FocalCount * _pattern.DetectorCount];
        for (int f = 0; f < _pattern.FocalCount; f++)
            for (int d = 0; d < _pattern.DetectorCount; d++)
                _subRayWeights[f * _pattern.DetectorCount + d] = _pattern.FocalWeights[f] / _pattern.DetectorCount;

        var keys = new List<string>();
        int IndexOf(string key)
        {
            int i = keys.IndexOf(key);
            if (i >= 0) return i;
            keys.Add(key);
            return keys.Count - 1;
        }
        string worldKey = phantom.Labels[0].MaterialKey;
        _regions = phantom.ByPriority.Select(r =>
        {
            RasterLabel label = phantom.Labels[r.Label];
            return new ProjectedRegion(r.Solid, r.Bounds, IndexOf(label.MaterialKey), label.DensityScale);
        }).ToArray();
        _materialKeys = keys.ToArray();
        PhantomMaterial[] resolved = _materialKeys.Select(materials.Resolve).ToArray();
        PhantomMaterial world = materials.Resolve(worldKey);
        int groups = spectrum.HasSharedEnergies ? 1 : spectrum.Channels;
        _groupOfChannel = Enumerable.Range(0, spectrum.Channels).Select(c => spectrum.HasSharedEnergies ? 0 : c).ToArray();
        _muPerMm = new double[groups][][];
        _worldMuPerMm = new double[groups][];
        Parallel.For(0, groups, Compute.ParallelLimits.Options(_options.MaxDegreeOfParallelism), g =>
        {
            double[] energies = spectrum.ChannelEnergiesKeV(g).ToArray();
            _muPerMm[g] = resolved.Select(m => MuPerMm(m, energies)).ToArray();
            _worldMuPerMm[g] = MuPerMm(world, energies);
        });
        if (_options.UseBasisLookup) BuildBasis();
    }

    /// <summary>The gantry geometry.</summary>
    public FanBeamGeometry Geometry { get; }

    /// <summary>The sub-ray pattern in use.</summary>
    public SubRayPattern Pattern => _pattern;

    /// <summary>Projects every view and channel of the geometry for detector rows at isocentre z positions <paramref name="rowZMm"/> (mm).</summary>
    public Sinogram Project(IReadOnlyList<double> rowZMm, CancellationToken cancellationToken = default) => Project(rowZMm, null, cancellationToken);

    /// <summary>As <see cref="Project(IReadOnlyList{double}, CancellationToken)"/>, reporting the fraction of view chunks done (0–1) to <paramref name="progress"/>.</summary>
    public Sinogram Project(IReadOnlyList<double> rowZMm, IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rowZMm);
        if (rowZMm.Count == 0) throw new ArgumentException("At least one detector row is needed.", nameof(rowZMm));
        var sino = new Sinogram(rowZMm, Geometry.ViewsPerRotation, Geometry.Channels);
        int chunks = (Geometry.ViewsPerRotation + _options.ViewsPerChunk - 1) / _options.ViewsPerChunk;
        var po = Compute.ParallelLimits.Options(_options.MaxDegreeOfParallelism, cancellationToken);
        ProjectedRegion[][] byRow = rowZMm.Select(RegionsAtZ).ToArray();
        var chunkProgress = new Compute.ChunkProgress(progress, chunks);
        Parallel.For(0, chunks, po, chunk =>
        {
            var scratch = new Scratch(_materialKeys.Length);
            int v0 = chunk * _options.ViewsPerChunk, v1 = Math.Min(v0 + _options.ViewsPerChunk, Geometry.ViewsPerRotation);
            for (int view = v0; view < v1; view++)
            {
                po.CancellationToken.ThrowIfCancellationRequested();
                for (int row = 0; row < rowZMm.Count; row++)
                    for (int c = 0; c < Geometry.Channels; c++)
                        sino.Values[sino.Index(row, view, c)] = (float)ProjectRay(view, c, rowZMm[row], byRow[row], scratch);
            }
            chunkProgress.ChunkDone();
        });
        return sino;
    }

    /// <summary>The projection value of one channel at <paramref name="view"/> for a detector row at isocentre z <paramref name="zMm"/>.</summary>
    public double ProjectRay(int view, int channel, double zMm)
    {
        if (view < 0 || view >= Geometry.ViewsPerRotation) throw new ArgumentOutOfRangeException(nameof(view), view, "No such view.");
        if (channel < 0 || channel >= Geometry.Channels) throw new ArgumentOutOfRangeException(nameof(channel), channel, "No such channel.");
        return ProjectRay(view, channel, zMm, RegionsAtZ(zMm), new Scratch(_materialKeys.Length));
    }

    /// <summary>Per-material chord lengths (mm) of the segment [0, <paramref name="lengthMm"/>] of <paramref name="ray"/>, after priority resolution; the world material is not listed.</summary>
    public IReadOnlyList<MaterialChord> MaterialChords(in Ray ray, double lengthMm)
    {
        var s = new Scratch(_materialKeys.Length);
        Trace(ray, lengthMm, _regions, s);
        var result = new List<MaterialChord>();
        for (int m = 0; m < _materialKeys.Length; m++)
            if (s.Length[m] > 0.0) result.Add(new MaterialChord(_materialKeys[m], s.Length[m], s.Weighted[m]));
        return result;
    }

    /// <summary>
    /// The regions whose bounds contain the plane z = <paramref name="zMm"/> (in winning order). Every ray of a detector row lies in its
    /// plane (no cone angle), so the others can never be hit: dropping them changes no value, only the time.
    /// A solid that can (<see cref="IAxialSectionable"/>, a mesh) is replaced by its outline in that plane, which gives the same
    /// intervals for those rays at a fraction of the cost (D161); one the plane misses is dropped.
    /// </summary>
    private ProjectedRegion[] RegionsAtZ(double zMm)
    {
        var inPlane = _regions.Where(r => !r.Bounds.IsEmpty && r.Bounds.Min.Z <= zMm && zMm <= r.Bounds.Max.Z).ToArray();
        var result = new ProjectedRegion?[inPlane.Length];
        Parallel.For(0, inPlane.Length, Compute.ParallelLimits.Options(_options.MaxDegreeOfParallelism), i =>
        {
            ProjectedRegion r = inPlane[i];
            if (r.Solid is not IAxialSectionable sectionable) { result[i] = r; return; }
            ISolid? section = sectionable.SectionAtZ(zMm);
            result[i] = section is null ? null : r with { Solid = section, Bounds = section.Bounds };
        });
        return result.OfType<ProjectedRegion>().ToArray();
    }

    private double ProjectRay(int view, int channel, double zMm, ProjectedRegion[] regions, Scratch s)
    {
        double gamma = Geometry.ChannelAngleRad(channel);
        ReadOnlySpan<double> w = _spectrum.Weights(channel);
        double intensity = 0.0;
        for (int f = 0; f < _pattern.FocalCount; f++)
        {
            Vec3 from = Geometry.SourcePosition(view, zMm, _pattern.FocalOffsetsMm[f]);
            for (int d = 0; d < _pattern.DetectorCount; d++)
            {
                Vec3 to = Geometry.DetectorPoint(view, gamma + _pattern.DetectorOffsetsRad[d], zMm);
                (Ray ray, double length) = FanBeamGeometry.RayBetween(from, to);
                double covered = Trace(ray, length, regions, s);
                double t = _basis is null ? double.NaN : BasisTransmission(channel, covered, s);
                if (double.IsNaN(t)) t = Transmission(w, _groupOfChannel[channel], covered, s);
                intensity += _subRayWeights[f * _pattern.DetectorCount + d] * t;
            }
        }
        return -Math.Log(intensity);
    }

    /// <summary>
    /// Σ_E w_E exp(−LI(E)) for the lengths in <paramref name="s"/>. Never inlined: inlined into <see cref="ProjectRay(int, int, double, ProjectedRegion[], Scratch)"/>
    /// its exponentials ran after that method's 256-bit stack zeroing had left the upper vector registers dirty, and the C library's
    /// SSE exp paid the AVX-to-SSE transition on every call (about 8 times slower on x64 Linux); its own frame starts with vzeroupper.
    /// Same arithmetic in the same order, so the same values.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private double Transmission(ReadOnlySpan<double> w, int group, double coveredMm, Scratch s)
    {
        double[][] mu = _muPerMm[group];
        double[] worldMu = _worldMuPerMm[group];
        int active = 0;
        for (int m = 0; m < s.Weighted.Length; m++) if (s.Weighted[m] > 0.0) s.Active[active++] = m;
        double sum = 0.0;
        for (int e = 0; e < w.Length; e++)
        {
            if (w[e] == 0.0) continue;
            double li = -worldMu[e] * coveredMm;
            for (int k = 0; k < active; k++) li += mu[s.Active[k]][e] * s.Weighted[s.Active[k]];
            sum += w[e] * Math.Exp(-li);
        }
        return sum;
    }


    private static double[] MuPerMm(PhantomMaterial m, IReadOnlyList<double> energies) =>
        energies.Select(e => MaterialMixing.LinearAttenuationPerCm(m, e) / MmPerCm).ToArray();

    /// <summary>A region ready for ray tracing: its placed solid, bounds, material index and density scale.</summary>
    private sealed record ProjectedRegion(ISolid Solid, Box3 Bounds, int Material, double DensityScale);

    /// <summary>Per-thread scratch buffers (never shared between threads).</summary>
    private sealed class Scratch(int materials)
    {
        public readonly double[] Length = new double[materials];
        public readonly double[] Weighted = new double[materials];
        public readonly int[] Active = new int[materials];
        public List<Interval> Hits = [];
        public List<Interval> Clipped = [];
        public List<Interval> Covered = [];
        public List<Interval> Fresh = [];
        public List<Interval> Merged = [];
    }
}
