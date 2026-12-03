using System.IO.Compression;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Reading a BrainWeb anatomical model (Aubert-Broche et al. 2006): 16-bit little-endian fuzzy memberships 0-4095 in RAS, x fastest,
/// become byte fractions in LPS, with classes sharing a tissue key summed. Checked on a tiny grid written here.
/// </summary>
public sealed class BrainWebModelTests : IDisposable
{
    private const int X = 3, Y = 4, Z = 2;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-brainweb-" + Guid.NewGuid().ToString("N"));

    public BrainWebModelTests()
    {
        Directory.CreateDirectory(_folder);
        foreach (var (tissueClass, _) in BrainWebModel.Classes) Write(tissueClass, new Dictionary<(int, int, int), ushort>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    /// <summary>Writes one class volume with <paramref name="values"/> at RAS voxels (x, y, z), zero elsewhere.</summary>
    private void Write(string tissueClass, Dictionary<(int X, int Y, int Z), ushort> values)
    {
        var raw = new byte[X * Y * Z * 2];
        foreach (var ((x, y, z), v) in values)
        {
            int i = ((z * Y + y) * X + x) * 2;
            raw[i] = (byte)(v & 0xFF);
            raw[i + 1] = (byte)(v >> 8);
        }
        using var gz = new GZipStream(File.Create(Path.Combine(_folder, BrainWebModel.FileName("04", tissueClass))), CompressionLevel.Fastest);
        gz.Write(raw);
    }

    private static byte At(MrHeadModel model, string key, int x, int y, int z) =>
        model.Fractions(model.TissueKeys.ToList().IndexOf(key))[(int)model.Index(x, y, z)];

    [Fact]
    public void Memberships_become_byte_fractions_in_LPS()
    {
        Write("gry", new() { [(0, 0, 0)] = 4095, [(2, 3, 1)] = 2048 });

        MrHeadModel model = BrainWebModel.Load(_folder, "04", (X, Y, Z), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(255, At(model, "brain-grey", X - 1, Y - 1, 0)); // RAS (0, 0, 0): x and y flipped, z kept
        Assert.Equal(128, At(model, "brain-grey", 0, 0, 1));         // 2048 / 4095 of 255, rounded
        Assert.Equal(0, At(model, "brain-grey", 0, 0, 0));
        Assert.Equal(BrainWebModel.SpacingMm, model.SpacingMm);
        Assert.Equal((-(X - 1) * 0.25, -(Y - 1) * 0.25, -(Z - 1) * 0.25), model.OriginMm); // centred on the grid
    }

    [Fact]
    public void Classes_sharing_a_tissue_are_summed_and_capped()
    {
        Write("fat", new() { [(1, 1, 0)] = 2000, [(1, 2, 0)] = 4000 });
        Write("fat2", new() { [(1, 1, 0)] = 2095, [(1, 2, 0)] = 4000 });

        MrHeadModel model = BrainWebModel.Load(_folder, "04", (X, Y, Z), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(255, At(model, "adipose", 1, 2, 0)); // RAS (1, 1, 0): 2000 + 2095 = 4095
        Assert.Equal(255, At(model, "adipose", 1, 1, 0)); // RAS (1, 2, 0): 8000 caps at 255
        Assert.Equal(0, At(model, "adipose", 0, 0, 0));
        Assert.Equal(BrainWebModel.Classes.Select(c => c.TissueKey).Distinct().Count(), model.TissueKeys.Count);
    }

    [Fact]
    public void Extra_keys_are_empty_maps_after_the_class_keys()
    {
        MrHeadModel model = BrainWebModel.Load(_folder, "04", (X, Y, Z), ["brain-grey#infarct"], TestContext.Current.CancellationToken);

        Assert.Equal("brain-grey#infarct", model.TissueKeys[^1]);
        Assert.All(model.Fractions(model.TissueKeys.Count - 1).ToArray(), b => Assert.Equal(0, b));
    }

    [Fact]
    public void A_missing_class_file_is_reported()
    {
        File.Delete(Path.Combine(_folder, BrainWebModel.FileName("04", "dura")));

        var e = Assert.Throws<FileNotFoundException>(() => BrainWebModel.Load(_folder, "04", (X, Y, Z), cancellationToken: TestContext.Current.CancellationToken));
        Assert.EndsWith("subject04_dura.rawb.gz", e.FileName, StringComparison.Ordinal);
    }
}
