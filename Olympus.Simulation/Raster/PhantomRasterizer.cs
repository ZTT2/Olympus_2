using Olympus.Simulation.Geometry;

namespace Olympus.Simulation.Raster;

/// <summary>Rasteriser settings.</summary>
public sealed record RasterOptions
{
    /// <summary>Voxel layers (z) per slab; slabs are the unit of lazy building and of parallel work.</summary>
    public int SlabDepth { get; init; } = 8;

    /// <summary>First supersampling level: a voxel that needs it is split into this many sub-cells per axis (4 → 4³).</summary>
    public int SubcellsPerAxis { get; init; } = 4;

    /// <summary>Second level: each sub-cell still mixed is split again this many times per axis (2 → 8³ overall).</summary>
    public int RefinePerAxis { get; init; } = 2;

    /// <summary>
    /// A region whose declared minimum feature or smallest bounds extent is below this many voxel sizes forces supersampling of every voxel its bounds touch.
    /// The cheap corner-plus-centre purity probe (the voxel's corners and its centre) can miss a region thinner than a voxel that lies between probe points,
    /// unless the region declares <c>MinFeatureMm</c>: generated regions do; a region built by hand that can be thinner than a voxel must.
    /// </summary>
    public double SmallFeatureVoxels { get; init; } = 2.0;

    /// <summary>Also build the density-scale volume.</summary>
    public bool IncludeDensityScale { get; init; }
}

/// <summary>One z-slab of a voxel grid: labels, optional density scale and the slab's mixed voxels (local indices, ascending).</summary>
public sealed class VoxelSlab
{
    internal VoxelSlab(int k0, int depth, ushort[] labels, float[]? density, int[] mixedLocalIndex, MixedVoxel[] mixed)
    {
        K0 = k0; Depth = depth; LabelsArray = labels; DensityArray = density; MixedLocalIndex = mixedLocalIndex; Mixed = mixed;
    }

    /// <summary>First z layer of the slab.</summary>
    public int K0 { get; }

    /// <summary>Number of z layers.</summary>
    public int Depth { get; }

    internal ushort[] LabelsArray { get; }
    internal float[]? DensityArray { get; }
    internal int[] MixedLocalIndex { get; }
    internal MixedVoxel[] Mixed { get; }

    /// <summary>Labels of the slab, x fastest, then y, then local z.</summary>
    public ReadOnlySpan<ushort> Labels => LabelsArray;
}

/// <summary>
/// Rasterises a compiled synthetic phantom onto a voxel grid. Per point the highest-priority region wins. Fractions: each voxel is
/// first probed at its 8 corners and its centre; when all nine agree (and no small region touches it) the voxel is pure. Otherwise
/// it is split into <see cref="RasterOptions.SubcellsPerAxis"/>³ sub-cells sampled at their centres; a sub-cell whose label differs
/// from a face neighbour inside the voxel (or every sub-cell, when a small region touches the voxel) is split again into
/// <see cref="RasterOptions.RefinePerAxis"/>³ samples. Each sample carries an integer weight (a whole sub-cell = RefinePerAxis³), so the
/// weights of a voxel sum exactly to (4·2)³ = 512. The 4 largest labels are kept (ties: lower label first) and renormalised.
/// Slabs are built lazily and independently; <see cref="Build"/> runs them in parallel and joins them in slab order, so the output
/// does not depend on the thread count.
/// </summary>
public sealed class PhantomRasterizer
{
    private readonly CompiledPhantom _phantom;
    private readonly RasterOptions _options;
    private readonly VoxelSlab?[] _slabs;

    /// <summary>Creates a rasteriser; nothing is computed until a slab is asked for.</summary>
    public PhantomRasterizer(CompiledPhantom phantom, VoxelGridGeometry grid, RasterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(grid);
        grid.Validate();
        _options = options ?? new RasterOptions();
        if (_options.SlabDepth < 1 || _options.SubcellsPerAxis < 1 || _options.RefinePerAxis < 1)
            throw new ArgumentOutOfRangeException(nameof(options), "Slab depth and subdivisions must be at least 1.");
        _phantom = phantom;
        Grid = grid;
        _slabs = new VoxelSlab?[(grid.Nz + _options.SlabDepth - 1) / _options.SlabDepth];
    }

    /// <summary>The voxel grid geometry.</summary>
    public VoxelGridGeometry Grid { get; }

    /// <summary>Number of z-slabs.</summary>
    public int SlabCount => _slabs.Length;

    /// <summary>Slab <paramref name="slabIndex"/>, built on first use and cached; throws <see cref="OperationCanceledException"/> when cancelled.</summary>
    public VoxelSlab GetSlab(int slabIndex, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slabIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slabIndex, _slabs.Length);
        VoxelSlab? cached = Volatile.Read(ref _slabs[slabIndex]);
        if (cached is not null) return cached;
        VoxelSlab built = new SlabBuilder(this, slabIndex * _options.SlabDepth, cancellationToken).Run();
        return Interlocked.CompareExchange(ref _slabs[slabIndex], built, null) ?? built; // same input → same slab, so a race is harmless
    }

    /// <summary>Builds every slab (in parallel, at most <paramref name="maxDegreeOfParallelism"/> threads; ≤ 0 = all cores) and joins them.</summary>
    public VoxelGrid Build(int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        var po = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism > 0 ? maxDegreeOfParallelism : Environment.ProcessorCount,
            CancellationToken = cancellationToken,
        };
        try
        {
            Parallel.For(0, _slabs.Length, po, s => GetSlab(s, cancellationToken));
        }
        catch (AggregateException e) when (cancellationToken.IsCancellationRequested && e.InnerExceptions.All(x => x is OperationCanceledException))
        {
            throw new OperationCanceledException(cancellationToken);
        }
        return Join();
    }

    private VoxelGrid Join()
    {
        int plane = Grid.Nx * Grid.Ny;
        var labels = new ushort[(int)Grid.VoxelCount];
        float[]? density = _options.IncludeDensityScale ? new float[labels.Length] : null;
        var mixedIndex = new List<int>();
        var mixed = new List<MixedVoxel>();
        foreach (VoxelSlab? s in _slabs)
        {
            VoxelSlab slab = s ?? throw new InvalidOperationException("A slab was not built.");
            int offset = slab.K0 * plane;
            slab.LabelsArray.CopyTo(labels, offset);
            slab.DensityArray?.CopyTo(density!, offset);
            foreach (int local in slab.MixedLocalIndex) mixedIndex.Add(offset + local);
            mixed.AddRange(slab.Mixed);
        }
        return new VoxelGrid(Grid, _phantom.Labels, labels, density, mixedIndex.ToArray(), mixed.ToArray());
    }

    /// <summary>Builds one slab; holds the per-slab scratch arrays.</summary>
    private sealed class SlabBuilder
    {
        private readonly PhantomRasterizer _r;
        private readonly VoxelGridGeometry _g;
        private readonly int _k0, _depth, _n1, _n2, _totalWeight;
        private readonly CancellationToken _ct;
        private readonly CompiledRegion[] _candidates;
        private readonly bool[] _forced;
        private readonly List<CompiledRegion> _scratch = [];
        private readonly ushort[] _sub;
        private readonly ushort[] _accLabel;
        private readonly int[] _accWeight;
        private int _accCount;

        public SlabBuilder(PhantomRasterizer r, int k0, CancellationToken ct)
        {
            _r = r;
            _g = r.Grid;
            _k0 = k0;
            _depth = Math.Min(r._options.SlabDepth, _g.Nz - k0);
            _ct = ct;
            _n1 = r._options.SubcellsPerAxis;
            _n2 = r._options.RefinePerAxis;
            int samples = _n1 * _n2;
            _totalWeight = samples * samples * samples;
            _sub = new ushort[_n1 * _n1 * _n1];
            _accLabel = new ushort[_totalWeight];
            _accWeight = new int[_totalWeight];
            Box3 slabBox = VoxelBox(0, 0, k0, _g.Nx - 1, _g.Ny - 1, k0 + _depth - 1);
            _candidates = r._phantom.ByPriority.Where(c => Overlaps(c.Bounds, slabBox)).ToArray();
            _forced = new bool[_g.Nx * _g.Ny * _depth];
            MarkSmallRegions();
        }

        public VoxelSlab Run()
        {
            int nx = _g.Nx, ny = _g.Ny, cx = nx + 1, cy = ny + 1;
            var corners = new ushort[cx * cy * (_depth + 1)];
            for (int kk = 0; kk <= _depth; kk++)
                for (int j = 0; j <= ny; j++)
                {
                    _ct.ThrowIfCancellationRequested();
                    double y = _g.OriginMm.Y + (j - 0.5) * _g.SpacingMm.Y, z = _g.OriginMm.Z + (_k0 + kk - 0.5) * _g.SpacingMm.Z;
                    ReadOnlySpan<CompiledRegion> row = RowCandidates(y, z);
                    for (int i = 0; i <= nx; i++)
                        corners[i + cx * (j + cy * kk)] = CompiledPhantom.LabelAt(new Vec3(_g.OriginMm.X + (i - 0.5) * _g.SpacingMm.X, y, z), row);
                }
            var labels = new ushort[nx * ny * _depth];
            float[]? density = _r._options.IncludeDensityScale ? new float[labels.Length] : null;
            var mixedIndex = new List<int>();
            var mixed = new List<MixedVoxel>();
            Span<ushort> keepLabels = stackalloc ushort[MixedVoxel.MaxLabels];
            Span<float> keepFractions = stackalloc float[MixedVoxel.MaxLabels];
            for (int kk = 0; kk < _depth; kk++)
                for (int j = 0; j < ny; j++)
                {
                    _ct.ThrowIfCancellationRequested();
                    Vec3 rowCentre = _g.VoxelCentre(0, j, _k0 + kk);
                    ReadOnlySpan<CompiledRegion> row = RowCandidates(rowCentre.Y, rowCentre.Z);
                    for (int i = 0; i < nx; i++)
                    {
                        int local = i + nx * (j + ny * kk);
                        ushort centre = CompiledPhantom.LabelAt(_g.VoxelCentre(i, j, _k0 + kk), row);
                        if (!_forced[local] && CornersAgree(corners, i, j, kk, cx, cy, centre))
                        {
                            labels[local] = centre;
                            if (density is not null) density[local] = DensityOf(centre);
                            continue;
                        }
                        Supersample(i, j, _k0 + kk, _forced[local]);
                        int kept = Finish(keepLabels, keepFractions);
                        labels[local] = keepLabels[0];
                        if (density is not null)
                        {
                            double d = 0.0;
                            for (int n = 0; n < kept; n++) d += keepFractions[n] * DensityOf(keepLabels[n]);
                            density[local] = (float)d;
                        }
                        if (kept > 1)
                        {
                            mixedIndex.Add(local);
                            mixed.Add(new MixedVoxel(keepLabels[..kept], keepFractions[..kept]));
                        }
                    }
                }
            return new VoxelSlab(_k0, _depth, labels, density, mixedIndex.ToArray(), mixed.ToArray());
        }

        private static bool CornersAgree(ushort[] corners, int i, int j, int kk, int cx, int cy, ushort centre)
        {
            for (int c = 0; c < 8; c++)
                if (corners[(i + (c & 1)) + cx * ((j + ((c >> 1) & 1)) + cy * (kk + ((c >> 2) & 1)))] != centre) return false;
            return true;
        }

        private float DensityOf(ushort label) => (float)_r._phantom.Labels[label].DensityScale;

        /// <summary>Fills the accumulator with integer weights summing to <see cref="_totalWeight"/>.</summary>
        private void Supersample(int i, int j, int k, bool forced)
        {
            _accCount = 0;
            Box3 box = VoxelBox(i, j, k, i, j, k);
            _scratch.Clear();
            foreach (CompiledRegion c in _candidates) if (Overlaps(c.Bounds, box)) _scratch.Add(c);
            ReadOnlySpan<CompiledRegion> local = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_scratch);
            int n1 = _n1, fine = _n1 * _n2;
            for (int c = 0; c < n1; c++)
                for (int b = 0; b < n1; b++)
                    for (int a = 0; a < n1; a++)
                        _sub[a + n1 * (b + n1 * c)] = CompiledPhantom.LabelAt(Sample(box, (a + 0.5) / n1, (b + 0.5) / n1, (c + 0.5) / n1), local);
            int coarseWeight = _n2 * _n2 * _n2;
            for (int c = 0; c < n1; c++)
                for (int b = 0; b < n1; b++)
                    for (int a = 0; a < n1; a++)
                    {
                        ushort l = _sub[a + n1 * (b + n1 * c)];
                        if (!forced && !DiffersFromNeighbour(a, b, c, l))
                        {
                            Add(l, coarseWeight);
                            continue;
                        }
                        for (int cc = 0; cc < _n2; cc++)
                            for (int bb = 0; bb < _n2; bb++)
                                for (int aa = 0; aa < _n2; aa++)
                                    Add(CompiledPhantom.LabelAt(Sample(box, (a * _n2 + aa + 0.5) / fine, (b * _n2 + bb + 0.5) / fine,
                                        (c * _n2 + cc + 0.5) / fine), local), 1);
                    }
        }

        private bool DiffersFromNeighbour(int a, int b, int c, ushort l)
        {
            int n1 = _n1;
            return (a > 0 && _sub[a - 1 + n1 * (b + n1 * c)] != l) || (a < n1 - 1 && _sub[a + 1 + n1 * (b + n1 * c)] != l)
                || (b > 0 && _sub[a + n1 * (b - 1 + n1 * c)] != l) || (b < n1 - 1 && _sub[a + n1 * (b + 1 + n1 * c)] != l)
                || (c > 0 && _sub[a + n1 * (b + n1 * (c - 1))] != l) || (c < n1 - 1 && _sub[a + n1 * (b + n1 * (c + 1))] != l);
        }

        private static Vec3 Sample(Box3 box, double u, double v, double w) => new(
            box.Min.X + u * (box.Max.X - box.Min.X), box.Min.Y + v * (box.Max.Y - box.Min.Y), box.Min.Z + w * (box.Max.Z - box.Min.Z));

        private void Add(ushort label, int weight)
        {
            for (int n = 0; n < _accCount; n++)
                if (_accLabel[n] == label) { _accWeight[n] += weight; return; }
            _accLabel[_accCount] = label;
            _accWeight[_accCount++] = weight;
        }

        /// <summary>Sorts the accumulator (weight descending, label ascending), keeps ≤ 4 and renormalises; returns the count kept.</summary>
        private int Finish(Span<ushort> labels, Span<float> fractions)
        {
            for (int a = 1; a < _accCount; a++)
                for (int b = a; b > 0 && Before(b, b - 1); b--)
                {
                    (_accLabel[b], _accLabel[b - 1]) = (_accLabel[b - 1], _accLabel[b]);
                    (_accWeight[b], _accWeight[b - 1]) = (_accWeight[b - 1], _accWeight[b]);
                }
            int kept = Math.Min(_accCount, MixedVoxel.MaxLabels);
            int sum = 0;
            for (int n = 0; n < kept; n++) sum += _accWeight[n];
            for (int n = 0; n < kept; n++)
            {
                labels[n] = _accLabel[n];
                fractions[n] = (float)((double)_accWeight[n] / sum);
            }
            return kept;
        }

        private bool Before(int x, int y) => _accWeight[x] > _accWeight[y] || (_accWeight[x] == _accWeight[y] && _accLabel[x] < _accLabel[y]);

        private ReadOnlySpan<CompiledRegion> RowCandidates(double y, double z)
        {
            _scratch.Clear();
            foreach (CompiledRegion c in _candidates)
                if (y >= c.Bounds.Min.Y && y <= c.Bounds.Max.Y && z >= c.Bounds.Min.Z && z <= c.Bounds.Max.Z) _scratch.Add(c);
            return _scratch.ToArray(); // a copy: the scratch list is reused inside the row
        }

        /// <summary>
        /// Forces supersampling for every voxel touched by a region that is small (by its declared <c>MinFeatureMm</c> or its bounds). The
        /// corner-plus-centre purity probe in the main loop can miss a region thinner than a voxel, so a user-built thin region must declare
        /// <c>MinFeatureMm</c> (generated regions do) or it may vanish from voxels whose probe points all fall outside it.
        /// </summary>
        private void MarkSmallRegions()
        {
            Vec3 s = _g.SpacingMm;
            double limit = _r._options.SmallFeatureVoxels * Math.Max(s.X, Math.Max(s.Y, s.Z));
            foreach (CompiledRegion c in _candidates)
            {
                Vec3 ext = c.Bounds.Max - c.Bounds.Min;
                if (!(c.MinFeatureMm < limit || Math.Min(ext.X, Math.Min(ext.Y, ext.Z)) < limit)) continue;
                int i0 = VoxelOf(c.Bounds.Min.X, _g.OriginMm.X, s.X, _g.Nx), i1 = VoxelOf(c.Bounds.Max.X, _g.OriginMm.X, s.X, _g.Nx);
                int j0 = VoxelOf(c.Bounds.Min.Y, _g.OriginMm.Y, s.Y, _g.Ny), j1 = VoxelOf(c.Bounds.Max.Y, _g.OriginMm.Y, s.Y, _g.Ny);
                int k0 = Math.Max(VoxelOf(c.Bounds.Min.Z, _g.OriginMm.Z, s.Z, _g.Nz), _k0), k1 = Math.Min(VoxelOf(c.Bounds.Max.Z, _g.OriginMm.Z, s.Z, _g.Nz), _k0 + _depth - 1);
                for (int k = k0; k <= k1; k++)
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++) _forced[i + _g.Nx * (j + _g.Ny * (k - _k0))] = true;
            }
        }

        /// <summary>Index of the voxel whose extent holds coordinate <paramref name="v"/> along one axis (clamped to the grid).</summary>
        private static int VoxelOf(double v, double origin, double spacing, int n) => Math.Clamp((int)Math.Floor((v - origin) / spacing + 0.5), 0, n - 1);

        private Box3 VoxelBox(int i0, int j0, int k0, int i1, int j1, int k1)
        {
            Vec3 h = _g.SpacingMm * 0.5;
            return new Box3(_g.VoxelCentre(i0, j0, k0) - h, _g.VoxelCentre(i1, j1, k1) + h);
        }

        private static bool Overlaps(Box3 a, Box3 b) =>
            !a.IsEmpty && a.Min.X <= b.Max.X && a.Max.X >= b.Min.X && a.Min.Y <= b.Max.Y && a.Max.Y >= b.Min.Y && a.Min.Z <= b.Max.Z && a.Max.Z >= b.Min.Z;
    }
}
