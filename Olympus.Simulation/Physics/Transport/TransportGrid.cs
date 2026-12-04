using System.Runtime.CompilerServices;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// The coarse transport grid of a Monte Carlo scatter run: cubic voxels (typically 1–2 mm), each holding up to
/// <see cref="MixedVoxel.MaxLabels"/> (material, partial density) pairs, so a boundary voxel keeps its materials and their
/// volume-fraction-weighted densities (g/cm³) instead of one averaged material. Built from a synthetic phantom through the rasteriser
/// (mixed-voxel fractions) or from a voxel function (tests). The world material (label 0, air) is transported as vacuum: its
/// scatter is negligible and the analytic primary is air-calibrated. Woodcock tracking uses a local majorant per block of
/// <see cref="BlockVoxels"/>³ voxels: Σ_m max_block(ρ_m)·(μ/ρ)_m(E), an upper bound of every voxel's μ in the block.
/// </summary>
public sealed partial class TransportGrid
{
    /// <summary>Voxels per block edge for the local majorants.</summary>
    public const int BlockVoxels = 8;

    /// <summary>Most (material, density) pairs per voxel.</summary>
    public const int SlotsPerVoxel = MixedVoxel.MaxLabels;

    /// <summary>cm per mm: μ/ρ (cm²/g) · ρ (g/cm³) · 0.1 = μ in 1/mm.</summary>
    internal const double CmPerMm = 0.1;

    private static readonly ConditionalWeakTable<PhantomMaterial, TransportMaterial> Prepared = new();

    private readonly int[] _composition; // per voxel: composition index, −1 = vacuum
    private readonly int[] _compCount;
    private readonly int[] _compMaterial; // [c * SlotsPerVoxel + j]
    private readonly double[] _compDensity; // g/cm³, same layout
    private readonly double[] _blockMaxDensity; // [block * M + m], g/cm³
    private readonly bool[] _blockEmpty;

    private TransportGrid(Vec3 minCornerMm, double voxelMm, int nx, int ny, int nz, TransportMaterial[] materials,
        int[] composition, List<(int Material, double Density)[]> compositions)
    {
        if (!(voxelMm > 0) || nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(voxelMm), "Voxel size and counts must be positive.");
        MinCornerMm = minCornerMm;
        VoxelMm = voxelMm;
        Nx = nx;
        Ny = ny;
        Nz = nz;
        Materials = materials;
        _composition = composition;
        int nc = compositions.Count;
        _compCount = new int[nc];
        _compMaterial = new int[nc * SlotsPerVoxel];
        _compDensity = new double[nc * SlotsPerVoxel];
        for (int c = 0; c < nc; c++)
        {
            (int Material, double Density)[] pairs = compositions[c];
            _compCount[c] = pairs.Length;
            for (int j = 0; j < pairs.Length; j++)
            {
                _compMaterial[c * SlotsPerVoxel + j] = pairs[j].Material;
                _compDensity[c * SlotsPerVoxel + j] = pairs[j].Density;
            }
        }
        BlocksX = (nx + BlockVoxels - 1) / BlockVoxels;
        BlocksY = (ny + BlockVoxels - 1) / BlockVoxels;
        BlocksZ = (nz + BlockVoxels - 1) / BlockVoxels;
        int m = materials.Length;
        _blockMaxDensity = new double[BlocksX * BlocksY * BlocksZ * m];
        _blockEmpty = new bool[BlocksX * BlocksY * BlocksZ];
        Array.Fill(_blockEmpty, true);
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int c = composition[i + nx * (j + ny * k)];
                    if (c < 0) continue;
                    int b = i / BlockVoxels + BlocksX * (j / BlockVoxels + BlocksY * (k / BlockVoxels));
                    _blockEmpty[b] = false;
                    for (int s = 0; s < _compCount[c]; s++)
                    {
                        int idx = b * m + _compMaterial[c * SlotsPerVoxel + s];
                        _blockMaxDensity[idx] = Math.Max(_blockMaxDensity[idx], _compDensity[c * SlotsPerVoxel + s]);
                    }
                }
    }

    /// <summary>Minimum corner of the grid (corner of voxel (0, 0, 0)), mm, scanner frame.</summary>
    public Vec3 MinCornerMm { get; }

    /// <summary>Voxel edge, mm.</summary>
    public double VoxelMm { get; }

    /// <summary>Voxels along x.</summary>
    public int Nx { get; }

    /// <summary>Voxels along y.</summary>
    public int Ny { get; }

    /// <summary>Voxels along z.</summary>
    public int Nz { get; }

    /// <summary>Maximum corner of the grid, mm.</summary>
    public Vec3 MaxCornerMm => MinCornerMm + new Vec3(Nx * VoxelMm, Ny * VoxelMm, Nz * VoxelMm);

    /// <summary>The materials referenced by the voxels (index = material slot).</summary>
    public IReadOnlyList<TransportMaterial> Materials { get; }

    internal int BlocksX { get; }
    internal int BlocksY { get; }
    internal int BlocksZ { get; }

    /// <summary>Per voxel (x fastest): its composition index, −1 for vacuum (read by the GPU twin to upload the grid).</summary>
    internal ReadOnlySpan<int> CompositionIndices => _composition;

    /// <summary>An object shared by this grid and every grid moved from it (<see cref="ShiftedZ"/>): the same voxels, compositions and blocks.</summary>
    internal object VoxelsIdentity => _composition;

    /// <summary>Per composition: its number of (material, density) pairs.</summary>
    internal ReadOnlySpan<int> CompositionCounts => _compCount;

    /// <summary>Per composition and slot (<see cref="SlotsPerVoxel"/> slots each): the material slot.</summary>
    internal ReadOnlySpan<int> CompositionMaterials => _compMaterial;

    /// <summary>Per composition and slot: the partial density, g/cm³.</summary>
    internal ReadOnlySpan<double> CompositionDensities => _compDensity;

    /// <summary>Per block and material: the largest partial density in the block, g/cm³ (the local majorant's density).</summary>
    internal ReadOnlySpan<double> BlockMaxDensities => _blockMaxDensity;

    /// <summary>Per block: true when every voxel of the block is vacuum.</summary>
    internal ReadOnlySpan<bool> BlocksEmpty => _blockEmpty;

    /// <summary>
    /// Rasterises <paramref name="phantom"/> (already placed) onto cubic voxels of <paramref name="voxelMm"/> covering its regions; each
    /// voxel keeps its regions' materials with density = material density × region density scale × volume fraction.
    /// </summary>
    public static TransportGrid FromPhantom(CompiledPhantom phantom, PhantomMaterialLibrary materials, double voxelMm = 2.0,
        int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(materials);
        Box3 bounds = Box3.Empty;
        foreach (CompiledRegion r in phantom.ByPriority) bounds = bounds.Union(r.Bounds);
        if (bounds.IsEmpty) throw new ArgumentException("The phantom has no regions to transport through.", nameof(phantom));
        VoxelGridGeometry g = VoxelGridGeometry.Covering(bounds, voxelMm);
        VoxelGrid raster = new PhantomRasterizer(phantom, g).Build(maxDegreeOfParallelism, cancellationToken);
        return FromVoxels(raster, materials);
    }

    /// <summary>
    /// A grid from an already rasterised phantom with cubic voxels (e.g. <see cref="AnatomyVoxeliser"/>): each voxel keeps its labels'
    /// materials with density = material density × region density scale × volume fraction; the world label is vacuum.
    /// </summary>
    public static TransportGrid FromVoxels(VoxelGrid raster, PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(raster);
        ArgumentNullException.ThrowIfNull(materials);
        VoxelGridGeometry g = raster.Geometry;
        if (g.SpacingMm.X != g.SpacingMm.Y || g.SpacingMm.X != g.SpacingMm.Z)
            throw new ArgumentException("Transport needs cubic voxels.", nameof(raster));
        double voxelMm = g.SpacingMm.X;
        var materialSlots = new List<TransportMaterial>();
        var slotByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        int labelCount = raster.LabelTable.Count;
        var labelMaterial = new int[labelCount];
        var labelDensity = new double[labelCount];
        for (int l = 0; l < labelCount; l++)
        {
            RasterLabel label = raster.LabelTable[l];
            if (l == 0) { labelMaterial[l] = -1; continue; } // world: vacuum
            PhantomMaterial pm = materials.Resolve(label.MaterialKey);
            if (!slotByKey.TryGetValue(pm.Key, out int slot))
            {
                slot = materialSlots.Count;
                slotByKey.Add(pm.Key, slot);
                materialSlots.Add(Prepare(pm));
            }
            labelMaterial[l] = slot;
            labelDensity[l] = pm.DensityGPerCm3.Value * label.DensityScale;
        }
        var compositions = new List<(int, double)[]>();
        var pureComposition = new int[labelCount];
        for (int l = 0; l < labelCount; l++)
        {
            if (labelMaterial[l] < 0) { pureComposition[l] = -1; continue; }
            pureComposition[l] = compositions.Count;
            compositions.Add([(labelMaterial[l], labelDensity[l])]);
        }
        ReadOnlySpan<ushort> labels = raster.Labels;
        var composition = new int[labels.Length];
        for (int v = 0; v < labels.Length; v++) composition[v] = pureComposition[labels[v]];
        ReadOnlySpan<int> mixedIndex = raster.MixedVoxelIndices;
        ReadOnlySpan<MixedVoxel> mixed = raster.MixedVoxels;
        var pairs = new List<(int, double)>(SlotsPerVoxel);
        for (int n = 0; n < mixed.Length; n++)
        {
            pairs.Clear();
            for (int s = 0; s < mixed[n].Count; s++)
            {
                int l = mixed[n].Label(s);
                if (labelMaterial[l] < 0) continue;
                double rho = labelDensity[l] * mixed[n].Fraction(s);
                int existing = pairs.FindIndex(p => p.Item1 == labelMaterial[l]);
                if (existing >= 0) pairs[existing] = (labelMaterial[l], pairs[existing].Item2 + rho);
                else pairs.Add((labelMaterial[l], rho));
            }
            if (pairs.Count == 0) { composition[mixedIndex[n]] = -1; continue; }
            composition[mixedIndex[n]] = compositions.Count;
            compositions.Add(pairs.ToArray());
        }
        Vec3 h = g.SpacingMm * 0.5;
        return new TransportGrid(g.OriginMm - h, voxelMm, g.Nx, g.Ny, g.Nz, materialSlots.ToArray(), composition, compositions);
    }

    /// <summary>
    /// A grid from a voxel function (tests and simple slabs): <paramref name="voxel"/> returns, for voxel (i, j, k), an index into
    /// <paramref name="materials"/> (−1 = vacuum) and the density (g/cm³) of that material in the voxel.
    /// </summary>
    public static TransportGrid FromFunction(Vec3 minCornerMm, double voxelMm, int nx, int ny, int nz, IReadOnlyList<PhantomMaterial> materials,
        Func<int, int, int, (int Material, double DensityGPerCm3)> voxel)
    {
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(voxel);
        TransportMaterial[] prepared = materials.Select(Prepare).ToArray();
        var compositions = new List<(int, double)[]>();
        var byKey = new Dictionary<(int, double), int>();
        var composition = new int[nx * ny * nz];
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    (int m, double rho) = voxel(i, j, k);
                    if (m < 0 || !(rho > 0)) { composition[i + nx * (j + ny * k)] = -1; continue; }
                    if (m >= prepared.Length) throw new ArgumentOutOfRangeException(nameof(voxel), m, "Material index out of range.");
                    if (!byKey.TryGetValue((m, rho), out int c))
                    {
                        c = compositions.Count;
                        byKey.Add((m, rho), c);
                        compositions.Add([(m, rho)]);
                    }
                    composition[i + nx * (j + ny * k)] = c;
                }
        return new TransportGrid(minCornerMm, voxelMm, nx, ny, nz, prepared, composition, compositions);
    }

    /// <summary>The transport data of <paramref name="material"/>, prepared once per material instance.</summary>
    public static TransportMaterial Prepare(PhantomMaterial material) => Prepared.GetValue(material, m => new TransportMaterial(m));

    /// <summary>Linear attenuation coefficient (1/mm) of voxel <paramref name="voxel"/> given per-material μ/ρ·0.1 (<paramref name="muPerDensity"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal double VoxelMu(int voxel, ReadOnlySpan<double> muPerDensity)
    {
        int c = _composition[voxel];
        if (c < 0) return 0.0;
        int o = c * SlotsPerVoxel, n = _compCount[c];
        double mu = _compDensity[o] * muPerDensity[_compMaterial[o]];
        for (int s = 1; s < n; s++) mu += _compDensity[o + s] * muPerDensity[_compMaterial[o + s]];
        return mu;
    }

    /// <summary>The (material, density g/cm³) pairs of voxel <paramref name="voxel"/>; count 0 for vacuum.</summary>
    internal int VoxelPairs(int voxel, Span<int> material, Span<double> density)
    {
        int c = _composition[voxel];
        if (c < 0) return 0;
        int o = c * SlotsPerVoxel, n = _compCount[c];
        for (int s = 0; s < n; s++)
        {
            material[s] = _compMaterial[o + s];
            density[s] = _compDensity[o + s];
        }
        return n;
    }

    /// <summary>Mass (g) of material slot <paramref name="material"/> in the grid (tests).</summary>
    public double MaterialMassG(int material)
    {
        double sum = 0.0, cm3 = Math.Pow(VoxelMm * CmPerMm, 3);
        foreach (int c in _composition)
        {
            if (c < 0) continue;
            for (int s = 0; s < _compCount[c]; s++)
                if (_compMaterial[c * SlotsPerVoxel + s] == material) sum += _compDensity[c * SlotsPerVoxel + s] * cm3;
        }
        return sum;
    }
}
