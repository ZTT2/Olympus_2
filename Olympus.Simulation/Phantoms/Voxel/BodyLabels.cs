using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;

namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>
/// Organ labels of a voxel body (TotalSegmentator v2 "total" classes: liver, spleen, kidneys, bowel, vessels, bones …) on their own
/// coarse grid that covers the body's grid from the same first voxel: label voxel (a, b, c) is centred on body index
/// i = a·<see cref="DxMm"/>/body.DxMm (and likewise j, k), so a body voxel's label is the one whose centre is nearest. Read from a
/// uint8 NIfTI-1 file (.nii or .nii.gz; axes x, y, z = the body's i, j, k) with its class names from the sibling
/// <c>&lt;name&gt;.classes.json</c> ({"5": "liver", …}). Small (the body at 1.5 mm is about 20 MB) and cached per file by
/// <see cref="Load"/>. Used by <see cref="BodyLesions"/> to find the organs to injure and the spaces free blood may fill.
/// </summary>
public sealed class BodyLabels
{
    public BodyLabels(int nx, int ny, int nz, double dxMm, double dyMm, double dzMm, byte[] ids, IReadOnlyDictionary<int, string> classes)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(classes);
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(nx), "Every dimension needs at least one voxel.");
        if (!(dxMm > 0) || !(dyMm > 0) || !(dzMm > 0)) throw new ArgumentOutOfRangeException(nameof(dxMm), "Voxel sizes must be positive.");
        if (ids.LongLength != (long)nx * ny * nz) throw new ArgumentException("The labels do not match the dimensions.", nameof(ids));
        Nx = nx; Ny = ny; Nz = nz; DxMm = dxMm; DyMm = dyMm; DzMm = dzMm; Ids = ids;
        Classes = classes;
        _byName = classes.GroupBy(c => c.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Min(c => c.Key), StringComparer.OrdinalIgnoreCase);
    }

    public int Nx { get; }
    public int Ny { get; }
    public int Nz { get; }
    public double DxMm { get; }
    public double DyMm { get; }
    public double DzMm { get; }

    /// <summary>The class id of every label voxel, slice-major (c, b, a); 0 = no class.</summary>
    public byte[] Ids { get; }

    /// <summary>Class names by id (TotalSegmentator's, e.g. 5 "liver").</summary>
    public IReadOnlyDictionary<int, string> Classes { get; }

    private readonly Dictionary<string, int> _byName;

    /// <summary>The id of the class named <paramref name="name"/>, or −1 when the labels have none.</summary>
    public int IdOf(string name) => _byName.TryGetValue(name, out int id) ? id : -1;

    /// <summary>The ids of every class whose name starts with one of <paramref name="prefixes"/> (e.g. "rib_", "vertebrae_").</summary>
    public IReadOnlyList<int> IdsStartingWith(params string[] prefixes) =>
        Classes.Where(c => prefixes.Any(p => c.Value.StartsWith(p, StringComparison.OrdinalIgnoreCase))).Select(c => c.Key).Order().ToList();

    /// <summary>The class id of label voxel (a, b, c); 0 outside the grid.</summary>
    public byte At(int a, int b, int c) =>
        (uint)a < (uint)Nx && (uint)b < (uint)Ny && (uint)c < (uint)Nz ? Ids[((long)c * Ny + b) * Nx + a] : (byte)0;

    /// <summary>The class id at body voxel (i, j, k) of <paramref name="body"/>: the label voxel whose centre is nearest.</summary>
    public byte AtBodyVoxel(CtVoxelVolume body, int i, int j, int k) =>
        At((int)Math.Round(i * body.DxMm / DxMm), (int)Math.Round(j * body.DyMm / DyMm), (int)Math.Round(k * body.DzMm / DzMm));

    /// <summary>
    /// Label slices <paramref name="c0"/> to <paramref name="c0"/> + <paramref name="count"/> − 1 (clipped to the grid) with the same classes:
    /// the labels of a body <see cref="CtVoxelVolume.Slab"/> that starts exactly on label slice <paramref name="c0"/> (D231). Itself when
    /// that is all of it.
    /// </summary>
    public BodyLabels Slab(int c0, int count)
    {
        if (c0 < 0 || c0 >= Nz || count < 1) throw new ArgumentOutOfRangeException(nameof(c0), "The slab must start inside the labels.");
        count = Math.Min(count, Nz - c0);
        if (c0 == 0 && count == Nz) return this;
        long plane = (long)Nx * Ny;
        var ids = new byte[plane * count];
        Array.Copy(Ids, c0 * plane, ids, 0, ids.LongLength);
        return new BodyLabels(Nx, Ny, count, DxMm, DyMm, DzMm, ids, Classes);
    }

    private static readonly ConcurrentDictionary<string, (DateTime Stamp, BodyLabels Labels)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The labels in <paramref name="niftiPath"/> (.nii or .nii.gz) with the class names of the sibling <c>.classes.json</c> (the file name
    /// without .nii/.nii.gz, plus .classes.json); cached per path until the file changes.
    /// </summary>
    public static BodyLabels Load(string niftiPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(niftiPath);
        string full = Path.GetFullPath(niftiPath);
        DateTime stamp = File.GetLastWriteTimeUtc(full);
        if (Cache.TryGetValue(full, out var hit) && hit.Stamp == stamp) return hit.Labels;
        string stem = full.EndsWith(".nii.gz", StringComparison.OrdinalIgnoreCase) ? full[..^7] : full.EndsWith(".nii", StringComparison.OrdinalIgnoreCase) ? full[..^4] : full;
        string classesPath = stem + ".classes.json";
        IReadOnlyDictionary<int, string> classes = File.Exists(classesPath) ? ReadClasses(File.ReadAllText(classesPath)) : new Dictionary<int, string>();
        BodyLabels labels;
        using (FileStream f = File.OpenRead(full)) labels = ReadNifti(f, classes);
        Cache[full] = (stamp, labels);
        return labels;
    }

    /// <summary>Class names from TotalSegmentator's JSON map ({"1": "spleen", …}).</summary>
    public static IReadOnlyDictionary<int, string> ReadClasses(string json)
    {
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
        return map.ToDictionary(p => int.Parse(p.Key, System.Globalization.CultureInfo.InvariantCulture), p => p.Value);
    }

    /// <summary>
    /// Reads a NIfTI-1 label volume (gzip-compressed or not; integer or float data rounded to 0–255) from <paramref name="stream"/>. Only
    /// the dimensions, voxel sizes (|pixdim|), data type, offset and scaling are used: the axes must already be the body's i, j, k.
    /// </summary>
    public static BodyLabels ReadNifti(Stream stream, IReadOnlyDictionary<int, string> classes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var head = new byte[2];
        stream.ReadExactly(head);
        Stream src = head[0] == 0x1F && head[1] == 0x8B
            ? new GZipStream(new PrefixedStream(head, stream), CompressionMode.Decompress, leaveOpen: true)
            : new PrefixedStream(head, stream);
        using (src)
        {
            var hdr = new byte[348];
            src.ReadExactly(hdr);
            if (BitConverter.ToInt32(hdr, 0) != 348) throw new InvalidDataException("Not a little-endian NIfTI-1 file.");
            short ndim = BitConverter.ToInt16(hdr, 40);
            int nx = BitConverter.ToInt16(hdr, 42), ny = ndim >= 2 ? BitConverter.ToInt16(hdr, 44) : 1, nz = ndim >= 3 ? BitConverter.ToInt16(hdr, 46) : 1;
            short dt = BitConverter.ToInt16(hdr, 70);
            double dx = Math.Abs(BitConverter.ToSingle(hdr, 80)), dy = Math.Abs(BitConverter.ToSingle(hdr, 84)), dz = Math.Abs(BitConverter.ToSingle(hdr, 88));
            long offset = (long)BitConverter.ToSingle(hdr, 108);
            float slope = BitConverter.ToSingle(hdr, 112), inter = BitConverter.ToSingle(hdr, 116);
            int bytes = dt switch { 2 or 256 => 1, 4 or 512 => 2, 8 or 16 or 768 => 4, 64 => 8, _ => throw new InvalidDataException($"Unsupported NIfTI data type {dt}.") };
            for (long skip = offset - 348; skip > 0; skip--) if (src.ReadByte() < 0) throw new EndOfStreamException();
            long n = (long)nx * ny * nz;
            var raw = new byte[n * bytes];
            src.ReadExactly(raw);
            byte[] ids = dt == 2 && (slope == 0 || slope == 1) && inter == 0 ? raw : new byte[n];
            if (!ReferenceEquals(ids, raw))
                for (long i = 0; i < n; i++)
                {
                    double v = dt switch
                    {
                        2 => raw[i], 256 => (sbyte)raw[i], 4 => BitConverter.ToInt16(raw, (int)(i * 2)), 512 => BitConverter.ToUInt16(raw, (int)(i * 2)),
                        8 => BitConverter.ToInt32(raw, (int)(i * 4)), 768 => BitConverter.ToUInt32(raw, (int)(i * 4)), 16 => BitConverter.ToSingle(raw, (int)(i * 4)),
                        _ => BitConverter.ToDouble(raw, (int)(i * 8)),
                    };
                    if (slope != 0) v = v * slope + inter;
                    ids[i] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                }
            return new BodyLabels(nx, ny, nz, dx > 0 ? dx : 1, dy > 0 ? dy : 1, dz > 0 ? dz : 1, ids, classes);
        }
    }

    /// <summary>A read-only stream that replays a few already-read bytes before the rest of another stream.</summary>
    private sealed class PrefixedStream(byte[] prefix, Stream inner) : Stream
    {
        private int _at;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_at < prefix.Length)
            {
                int n = Math.Min(count, prefix.Length - _at);
                Array.Copy(prefix, _at, buffer, offset, n);
                _at += n;
                return n;
            }
            return inner.Read(buffer, offset, count);
        }
    }
}
