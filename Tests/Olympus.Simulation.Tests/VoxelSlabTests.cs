using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>Slabs of a long voxel body (D231): a scan of part of it projects only those slices, and labels and blush stay aligned.</summary>
public sealed class VoxelSlabTests
{
    private static CtVoxelVolume Volume(int nz = 10)
    {
        var hu = new short[3 * 2 * nz];
        for (int n = 0; n < hu.Length; n++) hu[n] = (short)n;
        return new CtVoxelVolume("v", 3, 3, 2, nz, 1.0, 1.0, 0.7, new Vec3(-1, -0.5, -100), 120, hu);
    }

    [Fact]
    public void A_slab_keeps_every_voxel_in_its_place()
    {
        CtVoxelVolume v = Volume();
        CtVoxelVolume s = v.Slab(4, 3);
        Assert.Equal((3, 2, 3), (s.Nx, s.Ny, s.Nz));
        Assert.Equal(("v", 3), (s.Key, s.Version));
        Assert.Equal(-100 + 4 * 0.7, s.OriginMm.Z, 9);
        for (int k = 0; k < 3; k++)
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 3; i++) Assert.Equal(v.At(i, j, k + 4), s.At(i, j, k));
        Assert.NotEqual(v.ContentHash, s.ContentHash);
        Assert.Same(v, v.Slab(0, v.Nz));
        Assert.Throws<ArgumentOutOfRangeException>(() => v.Slab(8, 3));
    }

    [Fact]
    public void A_slab_put_back_changes_only_its_slices()
    {
        CtVoxelVolume v = Volume();
        CtVoxelVolume s = v.Slab(2, 2);
        var painted = new CtVoxelVolume(s.Key, s.Version, s.Nx, s.Ny, s.Nz, s.DxMm, s.DyMm, s.DzMm, s.OriginMm, s.SourceKv, [.. s.Hu.Select(h => (short)(h + 1000))]);
        CtVoxelVolume back = v.WithSlab(2, painted);
        for (int k = 0; k < v.Nz; k++) Assert.Equal(v.At(1, 1, k) + (k is 2 or 3 ? 1000 : 0), back.At(1, 1, k));
        Assert.Equal(16, v.At(1, 1, 2)); // the original is untouched
    }

    [Fact]
    public void Label_and_blush_slabs_follow_the_body()
    {
        var ids = new byte[2 * 2 * 6];
        for (int n = 0; n < ids.Length; n++) ids[n] = (byte)(n / 4 + 1);
        var labels = new BodyLabels(2, 2, 6, 1.5, 1.5, 1.5, ids, new Dictionary<int, string> { [1] = "liver" });
        BodyLabels l = labels.Slab(2, 10);
        Assert.Equal(4, l.Nz);
        Assert.Equal(3, l.At(0, 0, 0));
        Assert.Same(labels.Classes, l.Classes);

        CtVoxelVolume v = Volume();
        long plane = 6;
        var painted = new PaintedBody(v, []) { Blush = [new BlushVoxel(1 * plane + 2, 1, 1, 0, 0, 0), new BlushVoxel(5 * plane + 1, 1, 1, 0, 0, 0)] };
        PaintedBody s = painted.Slab(4, 3);
        BlushVoxel b = Assert.Single(s.Blush);
        Assert.Equal(1 * plane + 1, b.Index);
    }
}
