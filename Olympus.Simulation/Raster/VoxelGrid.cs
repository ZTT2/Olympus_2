using System.Text;
using Olympus.Simulation.Geometry;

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

    /// <summary>
    /// A crisp labelled grid (no mixed voxels), e.g. a segmented real CT. <paramref name="labelTable"/>[l] describes label l (0 =
    /// world); <paramref name="densityScale"/> (optional) is a per-voxel density scale relative to each label's material.
    /// </summary>
    public static VoxelGrid FromLabels(VoxelGridGeometry geometry, IReadOnlyList<RasterLabel> labelTable, ushort[] labels, float[]? densityScale = null)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(labelTable);
        ArgumentNullException.ThrowIfNull(labels);
        geometry.Validate();
        if (labels.LongLength != geometry.VoxelCount) throw new ArgumentException("One label per voxel.", nameof(labels));
        if (densityScale is not null && densityScale.LongLength != geometry.VoxelCount) throw new ArgumentException("One density scale per voxel.", nameof(densityScale));
        if (labelTable.Count == 0) throw new ArgumentException("The label table needs the world label 0.", nameof(labelTable));
        for (int l = 0; l < labelTable.Count; l++)
            if (labelTable[l].Label != l) throw new ArgumentException($"Label table entry {l} has label {labelTable[l].Label}.", nameof(labelTable));
        foreach (ushort l in labels)
            if (l >= labelTable.Count) throw new ArgumentException($"Label {l} is not in the label table.", nameof(labels));
        return new VoxelGrid(geometry, labelTable, labels, densityScale, [], []);
    }

    /// <summary>
    /// This grid resampled onto <paramref name="target"/> by nearest neighbour (dominant labels; mixed voxels become crisp).
    /// Target voxels outside this grid get the world label.
    /// </summary>
    public VoxelGrid Resampled(VoxelGridGeometry target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.Validate();
        VoxelGridGeometry g = Geometry;
        var labels = new ushort[target.VoxelCount];
        float[]? density = _density is null ? null : new float[target.VoxelCount];
        Parallel.For(0, target.Nz, k =>
        {
            for (int j = 0; j < target.Ny; j++)
                for (int i = 0; i < target.Nx; i++)
                {
                    Vec3 c = target.VoxelCentre(i, j, k);
                    int si = (int)Math.Round((c.X - g.OriginMm.X) / g.SpacingMm.X), sj = (int)Math.Round((c.Y - g.OriginMm.Y) / g.SpacingMm.Y),
                        sk = (int)Math.Round((c.Z - g.OriginMm.Z) / g.SpacingMm.Z);
                    int t = target.Index(i, j, k);
                    if (si < 0 || sj < 0 || sk < 0 || si >= g.Nx || sj >= g.Ny || sk >= g.Nz) { if (density is not null) density[t] = 1f; continue; }
                    int src = g.Index(si, sj, sk);
                    labels[t] = _labels[src];
                    if (density is not null) density[t] = _density![src];
                }
        });
        return new VoxelGrid(target, LabelTable, labels, density, [], []);
    }

    /// <summary>A crisp copy of this grid with every voxel whose (dominant) label is in <paramref name="cleared"/> set to the world label.</summary>
    public VoxelGrid WithLabelsCleared(IReadOnlySet<ushort> cleared)
    {
        ArgumentNullException.ThrowIfNull(cleared);
        var labels = (ushort[])_labels.Clone();
        for (int i = 0; i < labels.Length; i++) if (cleared.Contains(labels[i])) labels[i] = 0;
        return new VoxelGrid(Geometry, LabelTable, labels, _density is null ? null : (float[])_density.Clone(), [], []);
    }

    /// <summary>Writes the grid in a fixed little-endian binary layout (same grid → same bytes).</summary>
    public void WriteTo(Stream stream)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Voxel grids are written on little-endian machines only.");
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(FormatVersion);
        VoxelGridGeometry g = Geometry;
        w.Write(g.Nx); w.Write(g.Ny); w.Write(g.Nz);
        w.Write(g.OriginMm.X); w.Write(g.OriginMm.Y); w.Write(g.OriginMm.Z);
        w.Write(g.SpacingMm.X); w.Write(g.SpacingMm.Y); w.Write(g.SpacingMm.Z);
        w.Write(LabelTable.Count);
        foreach (RasterLabel l in LabelTable) { w.Write(l.Label); w.Write(l.RegionId); w.Write(l.MaterialKey); w.Write(l.DensityScale); }
        w.Flush();
        stream.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_labels.AsSpan())); // little-endian, as BinaryWriter writes
        w.Write(_density is not null);
        if (_density is not null) { w.Flush(); stream.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_density.AsSpan())); }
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

    /// <summary>
    /// Reads a grid written by <see cref="WriteTo"/> (labels' minimum features are not stored and come back null); throws
    /// <see cref="InvalidDataException"/> when the stream is not such a grid or is inconsistent.
    /// </summary>
    public static VoxelGrid ReadFrom(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Voxel grids are read on little-endian machines only.");
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("Not a voxel grid (wrong signature).");
        int version = r.ReadInt32();
        if (version != FormatVersion) throw new InvalidDataException($"Voxel grid version {version}; this program reads version {FormatVersion}.");
        int nx = r.ReadInt32(), ny = r.ReadInt32(), nz = r.ReadInt32();
        var origin = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
        var spacing = new Vec3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
        var geometry = new VoxelGridGeometry(origin, spacing, nx, ny, nz);
        try { geometry.Validate(); }
        catch (ArgumentException e) { throw new InvalidDataException("The voxel grid's geometry is invalid.", e); }
        if (geometry.VoxelCount > Array.MaxLength) throw new InvalidDataException("The voxel grid is too large.");
        int labelCount = r.ReadInt32();
        if (labelCount < 1 || labelCount > ushort.MaxValue) throw new InvalidDataException("The voxel grid's label table is invalid.");
        var table = new RasterLabel[labelCount];
        for (int i = 0; i < labelCount; i++) table[i] = new RasterLabel(r.ReadUInt16(), r.ReadString(), r.ReadString(), r.ReadDouble(), null);
        var labels = new ushort[geometry.VoxelCount];
        r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(labels.AsSpan()));
        float[]? density = null;
        if (r.ReadBoolean())
        {
            density = new float[geometry.VoxelCount];
            r.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(density.AsSpan()));
        }
        int mixedCount = r.ReadInt32();
        if (mixedCount < 0 || mixedCount > labels.Length) throw new InvalidDataException("The voxel grid's mixed table is invalid.");
        var mixedIndex = new int[mixedCount];
        var mixed = new MixedVoxel[mixedCount];
        Span<ushort> l = stackalloc ushort[MixedVoxel.MaxLabels];
        Span<float> f = stackalloc float[MixedVoxel.MaxLabels];
        for (int m = 0; m < mixedCount; m++)
        {
            mixedIndex[m] = r.ReadInt32();
            int count = r.ReadByte();
            if (count is < 2 or > MixedVoxel.MaxLabels || (uint)mixedIndex[m] >= (uint)labels.Length || (m > 0 && mixedIndex[m] <= mixedIndex[m - 1]))
                throw new InvalidDataException("The voxel grid's mixed table is invalid.");
            for (int i = 0; i < count; i++) { l[i] = r.ReadUInt16(); f[i] = r.ReadSingle(); }
            mixed[m] = new MixedVoxel(l[..count], f[..count]);
        }
        return new VoxelGrid(geometry, table, labels, density, mixedIndex, mixed);
    }
}
