using System.IO.Compression;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Reads a BrainWeb anatomical model of a normal brain (Aubert-Broche B, Griffin M, Pike GB, Evans AC, Collins DL. Twenty new digital
/// brain phantoms for creation of validation image data bases. IEEE Trans Med Imaging 2006;25:1410-1416; brainweb.bic.mni.mcgill.ca)
/// as an <see cref="MrHeadModel"/>. Each tissue class is one gzip'd fuzzy membership volume, <c>subjectNN_&lt;class&gt;.rawb.gz</c>:
/// 362 x 434 x 362 voxels of 0.5 mm, x fastest, RAS in ICBM space, 16-bit little-endian, 0-4095 for membership 0-1. Classes that map
/// to the same tissue-library key are summed, RAS becomes LPS (x and y flipped, z kept) and memberships are stored as bytes (0-255).
/// </summary>
public static class BrainWebModel
{
    /// <summary>The 20-subject grid (x fastest).</summary>
    public const int Nx = 362, Ny = 434, Nz = 362;

    /// <summary>Voxel size of the 20-subject grid.</summary>
    public const double SpacingMm = 0.5;

    /// <summary>
    /// BrainWeb fuzzy classes and the tissue-library keys they become (classes sharing a key are summed). Proxies: connective tissue
    /// around fat (<c>fat2</c>) as adipose, muscle/skin as skeletal muscle, dura as tendon (plan D4); background (<c>bck</c>) is air.
    /// </summary>
    public static IReadOnlyList<(string Class, string TissueKey)> Classes { get; } =
    [
        ("csf", "csf"), ("gry", "brain-grey"), ("wht", "brain-white"), ("fat", "adipose"), ("fat2", "adipose"),
        ("mus", "muscle-skeletal"), ("m-s", "muscle-skeletal"), ("skl", "bone-cortical"), ("ves", "blood-venous"),
        ("dura", "tendon"), ("mrw", "marrow-yellow"),
    ];

    /// <summary>The file name of <paramref name="tissueClass"/> for <paramref name="subject"/> (two digits, e.g. "04").</summary>
    public static string FileName(string subject, string tissueClass) => $"subject{subject}_{tissueClass}.rawb.gz";

    /// <summary>
    /// Subject <paramref name="subject"/> from <paramref name="folder"/>. <paramref name="extraKeys"/> add empty maps after the class keys
    /// (lesion maps such as <c>brain-grey#infarct</c>, D23).
    /// </summary>
    public static MrHeadModel Load(string folder, string subject, IReadOnlyList<string>? extraKeys = null, CancellationToken cancellationToken = default) =>
        Load(folder, subject, (Nx, Ny, Nz), extraKeys, cancellationToken);

    /// <summary>As <see cref="Load(string, string, IReadOnlyList{string}?, CancellationToken)"/> on a grid of <paramref name="size"/> (tests).</summary>
    public static MrHeadModel Load(string folder, string subject, (int X, int Y, int Z) size, IReadOnlyList<string>? extraKeys = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        (int nx, int ny, int nz) = size;
        if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentOutOfRangeException(nameof(size));
        foreach (var (tissueClass, _) in Classes)
        {
            string path = Path.Combine(folder, FileName(subject, tissueClass));
            if (!File.Exists(path)) throw new FileNotFoundException("A BrainWeb tissue file is missing.", path);
        }

        string[] keys = Classes.Select(c => c.TissueKey).Distinct().Concat(extraKeys ?? []).ToArray();
        long voxels = (long)nx * ny * nz;
        var maps = keys.Select(_ => new byte[voxels]).ToArray();
        var options = new ParallelOptions { CancellationToken = cancellationToken };
        Parallel.ForEach(Classes.GroupBy(c => c.TissueKey), options, group =>
        {
            byte[] map = maps[Array.IndexOf(keys, group.Key)];
            string[] files = group.Select(c => Path.Combine(folder, FileName(subject, c.Class))).ToArray();
            if (files.Length == 1)
            {
                Read(files[0], nx, ny, nz, (i, v) => map[i] = Scale(v), cancellationToken);
                return;
            }
            var sum = new ushort[voxels]; // two classes of at most 4095 each fit
            foreach (string file in files) Read(file, nx, ny, nz, (i, v) => sum[i] += v, cancellationToken);
            for (long i = 0; i < voxels; i++) map[i] = Scale(sum[i]);
        });
        var origin = (-(nx - 1) * SpacingMm / 2, -(ny - 1) * SpacingMm / 2, -(nz - 1) * SpacingMm / 2);
        return new MrHeadModel(nx, ny, nz, SpacingMm, origin, keys, maps);
    }

    /// <summary>Membership 0-4095 (summed classes may exceed it) to a byte fraction, rounded, at most 255.</summary>
    private static byte Scale(int value) => (byte)Math.Min(255, (value * 255 + 2047) / 4095);

    /// <summary>Streams one gzip'd volume a z-slice at a time, handing each voxel's LPS index and value to <paramref name="put"/>.</summary>
    private static void Read(string path, int nx, int ny, int nz, Action<long, ushort> put, CancellationToken cancellationToken)
    {
        using var gz = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        var slice = new byte[(long)nx * ny * 2];
        for (int z = 0; z < nz; z++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            gz.ReadExactly(slice);
            for (int y = 0; y < ny; y++)
            {
                long row = ((long)z * ny + (ny - 1 - y)) * nx;
                int src = y * nx * 2;
                for (int x = 0; x < nx; x++, src += 2)
                    put(row + (nx - 1 - x), (ushort)(slice[src] | (slice[src + 1] << 8)));
            }
        }
    }
}
