using System.Text;

namespace Olympus.Simulation.Raster;

/// <summary>Up to <see cref="MaxLabels"/> (label, volume fraction) pairs of one boundary voxel, largest fraction first; fractions sum to 1.</summary>
public readonly struct MixedVoxel
{
    /// <summary>Most labels a mixed voxel keeps (the smallest fractions beyond this are dropped and the rest renormalised).</summary>
    public const int MaxLabels = 4;

    private readonly ushort _l0, _l1, _l2, _l3;
    private readonly float _f0, _f1, _f2, _f3;

    internal MixedVoxel(ReadOnlySpan<ushort> labels, ReadOnlySpan<float> fractions)
    {
        if (labels.Length is < 2 or > MaxLabels || fractions.Length != labels.Length)
            throw new ArgumentException("A mixed voxel holds 2 to 4 label/fraction pairs.", nameof(labels));
        Count = labels.Length;
        _l0 = labels[0]; _f0 = fractions[0];
        _l1 = labels[1]; _f1 = fractions[1];
        if (Count > 2) { _l2 = labels[2]; _f2 = fractions[2]; }
        if (Count > 3) { _l3 = labels[3]; _f3 = fractions[3]; }
    }

    /// <summary>Number of pairs (2 to 4).</summary>
    public int Count { get; }

    /// <summary>Label of pair <paramref name="i"/>.</summary>
    public ushort Label(int i) => i switch { 0 => _l0, 1 => _l1, 2 when Count > 2 => _l2, 3 when Count > 3 => _l3, _ => throw new ArgumentOutOfRangeException(nameof(i)) };

    /// <summary>Volume fraction of pair <paramref name="i"/>.</summary>
    public float Fraction(int i) => i switch { 0 => _f0, 1 => _f1, 2 when Count > 2 => _f2, 3 when Count > 3 => _f3, _ => throw new ArgumentOutOfRangeException(nameof(i)) };

    /// <summary>Fraction of <paramref name="label"/> in this voxel (0 when absent).</summary>
    public double FractionOf(ushort label)
    {
        for (int i = 0; i < Count; i++) if (Label(i) == label) return Fraction(i);
        return 0.0;
    }
}

/// <summary>
/// A rasterised synthetic phantom: one 16-bit label per voxel (the dominant label for a boundary voxel), a sparse table of mixed
/// voxels sorted by voxel index, and an optional density-scale volume (fraction-weighted region density scales).
/// </summary>
public sealed class VoxelGrid
{
    private const int FormatVersion = 1;
    private static readonly byte[] Magic = "OVXG"u8.ToArray();

    private readonly ushort[] _labels;
    private readonly float[]? _density;
    private readonly int[] _mixedIndex;
    private readonly MixedVoxel[] _mixed;

    internal VoxelGrid(VoxelGridGeometry geometry, IReadOnlyList<RasterLabel> labelTable, ushort[] labels, float[]? density,
        int[] mixedIndex, MixedVoxel[] mixed)
    {
        Geometry = geometry;
        LabelTable = labelTable;
        _labels = labels;
        _density = density;
        _mixedIndex = mixedIndex;
        _mixed = mixed;
    }

    /// <summary>The grid geometry.</summary>
    public VoxelGridGeometry Geometry { get; }

    /// <summary>Label table; index = label (0 = world).</summary>
    public IReadOnlyList<RasterLabel> LabelTable { get; }

    /// <summary>Label per voxel (dominant label for a mixed voxel).</summary>
    public ReadOnlySpan<ushort> Labels => _labels;

    /// <summary>Density scale per voxel, or empty when not requested.</summary>
    public ReadOnlySpan<float> DensityScale => _density;

    /// <summary>True when the density-scale volume was built.</summary>
    public bool HasDensityScale => _density is not null;

    /// <summary>Voxel indices of the mixed voxels, ascending.</summary>
    public ReadOnlySpan<int> MixedVoxelIndices => _mixedIndex;

    /// <summary>Mixed-voxel entries, parallel to <see cref="MixedVoxelIndices"/>.</summary>
    public ReadOnlySpan<MixedVoxel> MixedVoxels => _mixed;

    /// <summary>Volume fraction of <paramref name="label"/> in voxel <paramref name="voxelIndex"/>.</summary>
    public double Fraction(int voxelIndex, ushort label)
    {
        int m = Array.BinarySearch(_mixedIndex, voxelIndex);
        return m >= 0 ? _mixed[m].FractionOf(label) : _labels[voxelIndex] == label ? 1.0 : 0.0;
    }

    /// <summary>Fraction-weighted volume of <paramref name="label"/>, mm³.</summary>
    public double LabelVolumeMm3(ushort label)
    {
        long pure = 0;
        foreach (ushort l in _labels) if (l == label) pure++;
        double sum = pure;
        for (int m = 0; m < _mixed.Length; m++)
        {
            if (_labels[_mixedIndex[m]] == label) sum -= 1.0;
            sum += _mixed[m].FractionOf(label);
        }
        return sum * Geometry.VoxelVolumeMm3;
    }

    /// <summary>Writes the grid in a fixed little-endian binary layout (same grid → same bytes).</summary>
    public void WriteTo(Stream stream)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(FormatVersion);
        VoxelGridGeometry g = Geometry;
        w.Write(g.Nx); w.Write(g.Ny); w.Write(g.Nz);
        w.Write(g.OriginMm.X); w.Write(g.OriginMm.Y); w.Write(g.OriginMm.Z);
        w.Write(g.SpacingMm.X); w.Write(g.SpacingMm.Y); w.Write(g.SpacingMm.Z);
        w.Write(LabelTable.Count);
        foreach (RasterLabel l in LabelTable) { w.Write(l.Label); w.Write(l.RegionId); w.Write(l.MaterialKey); w.Write(l.DensityScale); }
        foreach (ushort l in _labels) w.Write(l);
        w.Write(_density is not null);
        if (_density is not null) foreach (float d in _density) w.Write(d);
        w.Write(_mixed.Length);
        for (int m = 0; m < _mixed.Length; m++)
        {
            w.Write(_mixedIndex[m]);
            w.Write((byte)_mixed[m].Count);
            for (int i = 0; i < _mixed[m].Count; i++) { w.Write(_mixed[m].Label(i)); w.Write(_mixed[m].Fraction(i)); }
        }
    }

    /// <summary>The bytes of <see cref="WriteTo"/>.</summary>
    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        WriteTo(ms);
        return ms.ToArray();
    }
}
