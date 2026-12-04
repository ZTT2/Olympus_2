using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Patient size on a voxel body (D226): a fat layer grown (heavier) or the body scaled across (lighter) until a region's mean water-equivalent diameter is the one
/// the patient's weight and height give (Hoerner et al. 2022). On a synthetic torso: a muscle core (r 80 mm), fat to 100 mm, a skin voxel.
/// </summary>
public class VoxelBodySizeTests(ITestOutputHelper output)
{
    private const short Muscle = 50, Fat = -100, Skin = 20;
    private const int Lung = 1, Hip = 2;

    // 50 slices of 5 mm: hips 0-9, lungs 19-29 (apex at 29), neck and head above. Labels at 2 × 2 × 10 mm.
    private static (CtVoxelVolume Body, BodyLabels Labels) Torso(int n = 260, double core = 80, double fat = 100)
    {
        const int nz = 50;
        var hu = new short[n * n * nz];
        double c = (n - 1) / 2.0;
        for (int k = 0; k < nz; k++)
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double r = Math.Sqrt((i - c) * (i - c) + (j - c) * (j - c));
                    hu[((long)k * n + j) * n + i] = r <= core ? Muscle : r <= fat - 1 ? Fat : r <= fat ? Skin : CtVoxelVolume.AirHu;
                }
        var body = new CtVoxelVolume("test-torso", 1, n, n, nz, 1, 1, 5, new Vec3(-c, -c, 0), 120, hu);
        int ln = n / 2, lz = nz / 2;
        var ids = new byte[ln * ln * lz];
        for (int cz = 0; cz < lz; cz++)
        {
            byte id = cz < 5 ? (byte)Hip : cz >= 10 && cz < 15 ? (byte)Lung : (byte)0;
            if (id == 0) continue;
            ids[((long)cz * ln + ln / 2) * ln + ln / 2] = id; // one voxel on the axis is enough to mark the slices
        }
        var labels = new BodyLabels(ln, ln, lz, 2, 2, 10, ids, new Dictionary<int, string> { [Lung] = "lung_upper_lobe_left", [Hip] = "hip_left" });
        return (body, labels);
    }

    [Fact]
    public void Target_is_hoerners_square_root_of_weight_over_height()
    {
        // Hoerner, Grizzard & Moroz 2022, Eq. 3 and Fig. 3: WED = C·√(W/H), W kg, H mm; C 1140 chest, 1154 abdomen.
        Assert.Equal(1140 * Math.Sqrt(80.0 / 1750), VoxelBodySize.TargetWedMm(BodySizeRegion.Chest, 80, 175), 9);
        Assert.Equal(1154 * Math.Sqrt(80.0 / 1750), VoxelBodySize.TargetWedMm(BodySizeRegion.AbdomenPelvis, 80, 175), 9);
        Assert.Equal(243.7, VoxelBodySize.TargetWedMm(BodySizeRegion.Chest, 80, 175), 1);
    }

    [Fact]
    public void A_water_disk_has_its_own_diameter_as_wed()
    {
        // AAPM Report 220: A_w of water is its area, so WED is the disk's diameter.
        const int n = 260;
        var hu = new short[n * n];
        double c = (n - 1) / 2.0;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                hu[j * n + i] = (i - c) * (i - c) + (j - c) * (j - c) <= 100 * 100 ? (short)0 : CtVoxelVolume.AirHu;
        var disk = new CtVoxelVolume("disk", 1, n, n, 1, 1, 1, 1, new Vec3(0, 0, 0), 120, hu);
        Assert.Equal(200, VoxelBodySize.SliceWedMm(disk, 0), 0);
    }

    [Fact]
    public void Regions_come_from_the_lung_and_hip_labels()
    {
        var (body, labels) = Torso();
        Assert.Equal((19, 29), VoxelBodySize.RegionSlices(body, labels, BodySizeRegion.Chest)); // slice 19 rounds to label slice 10, as AtBodyVoxel does
        Assert.Equal((0, 18), VoxelBodySize.RegionSlices(body, labels, BodySizeRegion.AbdomenPelvis));
    }

    [Fact]
    public void A_heavier_patient_gets_fat_on_the_outside_and_keeps_the_organs()
    {
        var (body, labels) = Torso();
        double before = VoxelBodySize.MeanWedMm(body, labels, BodySizeRegion.Chest);
        // A patient whose chest WED is 30 mm more than the torso's.
        double weight = Math.Pow((before + 30) / VoxelBodySize.ChestWedCoefficient, 2) * 1750;

        BodySizeResult r = VoxelBodySize.Fit(body, labels, BodySizeRegion.Chest, weight, 175);

        output.WriteLine($"WED {r.SourceWedMm:F1} -> {r.ResultWedMm:F1} (target {r.TargetWedMm:F1}), shell {r.ShellMm:F1} mm, grid {body.Nx} -> {r.Body.Nx}");
        Assert.False(r.Capped);
        Assert.Equal(r.TargetWedMm, r.ResultWedMm, 0.5);
        Assert.InRange(r.ShellMm, 10, 40);
        Assert.Equal(VoxelBodySize.MeanWedMm(r.Body, r.Labels, BodySizeRegion.Chest), r.ResultWedMm, 0.5);
        // The core is untouched; along +x from the axis: muscle, then fat, then ~3 mm of skin, then air.
        int k = 25, cy = r.Body.Ny / 2, cx = r.Body.Nx / 2;
        Assert.Equal(Muscle, r.Body.At(cx + 40, cy, k));
        int edge = cx;
        while (r.Body.At(edge + 1, cy, k) != CtVoxelVolume.AirHu) edge++;
        Assert.Equal(Skin, r.Body.At(edge, cy, k));
        Assert.Equal(Skin, r.Body.At(edge - 2, cy, k)); // a skin layer of the dermis' depth (2.1 mm) plus a voxel
        Assert.Equal(Fat, r.Body.At(edge - 4, cy, k));
        Assert.Equal(Fat, r.Body.At(229 + (r.Body.Nx - body.Nx) / 2, 130 + (r.Body.Ny - body.Ny) / 2, k)); // the old skin voxel (r 99.5) is under the fat now
    }

    [Fact]
    public void A_lighter_patient_is_the_body_scaled_down_across()
    {
        var (body, labels) = Torso();
        double before = VoxelBodySize.MeanWedMm(body, labels, BodySizeRegion.AbdomenPelvis);
        double weight = Math.Pow((before - 15) / VoxelBodySize.AbdomenWedCoefficient, 2) * 1750;

        BodySizeResult r = VoxelBodySize.Fit(body, labels, BodySizeRegion.AbdomenPelvis, weight, 175);

        output.WriteLine($"WED {r.SourceWedMm:F1} -> {r.ResultWedMm:F1} (target {r.TargetWedMm:F1}), scale {r.Scale:F3}");
        Assert.False(r.Capped);
        Assert.Equal(0, r.ShellMm);
        Assert.Equal(r.TargetWedMm, r.ResultWedMm, 6);
        Assert.Equal(r.TargetWedMm, VoxelBodySize.MeanWedMm(r.Body, r.Labels, BodySizeRegion.AbdomenPelvis), 0.5); // every slice, not only the solve ones
        Assert.Same(body.Hu, r.Body.Hu);                                     // the same CT numbers on a finer spacing
        Assert.Equal(body.DxMm * r.Scale, r.Body.DxMm, 12);
        Assert.Equal(labels.DxMm * r.Scale, r.Labels.DxMm, 12);              // the labels stay on their voxels
        Assert.Equal(body.DzMm, r.Body.DzMm);
        Assert.Equal(body.Bounds.Min.X + body.Bounds.Max.X, r.Body.Bounds.Min.X + r.Body.Bounds.Max.X, 9); // about the middle
    }

    [Fact]
    public void A_patient_far_smaller_than_the_body_is_capped_at_the_least_scale()
    {
        var (body, labels) = Torso();

        BodySizeResult r = VoxelBodySize.Fit(body, labels, BodySizeRegion.Chest, 20, 190);

        Assert.True(r.Capped);
        Assert.Equal(VoxelBodySize.MinScale, r.Scale);
        Assert.Equal(r.SourceWedMm * VoxelBodySize.MinScale, r.ResultWedMm, 9);
    }
    [Fact]
    public void The_grid_grows_when_the_shell_needs_room_and_the_labels_stay_in_place()
    {
        var (body, labels) = Torso(n: 210);

        BodySizeResult r = VoxelBodySize.Fit(body, labels, BodySizeRegion.Chest, 140, 160);

        output.WriteLine($"shell {r.ShellMm:F1} mm, grid {body.Nx} -> {r.Body.Nx}, labels {labels.Nx} -> {r.Labels.Nx}");
        Assert.True(r.Body.Nx > body.Nx && r.Body.Ny > body.Ny);
        Assert.Equal(r.TargetWedMm, r.ResultWedMm, 0.5);
        // The lung marker sits on the axis at world (0, 0, z) before and after.
        int pad = (r.Body.Nx - body.Nx) / 2, ci = body.Nx / 2 - 1 + pad;
        Assert.Equal(-((body.Nx - 1) / 2.0) - pad, r.Body.OriginMm.X, 9);
        bool found = false;
        for (int di = -2; di <= 2 && !found; di++)
            for (int dj = -2; dj <= 2 && !found; dj++)
                found = r.Labels.AtBodyVoxel(r.Body, ci + di, ci + dj, 25) == Lung;
        Assert.True(found);
    }

    [Fact]
    public void The_head_keeps_its_size()
    {
        var (body, labels) = Torso();
        BodySizeResult r = VoxelBodySize.Fit(body, labels, BodySizeRegion.Chest, 120, 175);

        // 55 mm and more above the apex (slice 29): untouched; just above it: most of the shell.
        for (int k = 41; k < body.Nz; k++) Assert.Equal(VoxelBodySize.SliceWedMm(body, k), VoxelBodySize.SliceWedMm(r.Body, k), 6);
        double top = VoxelBodySize.SliceWedMm(r.Body, 29) - VoxelBodySize.SliceWedMm(body, 29);
        double neck = VoxelBodySize.SliceWedMm(r.Body, 35) - VoxelBodySize.SliceWedMm(body, 35);
        output.WriteLine($"shell {r.ShellMm:F1} mm: WED +{top:F1} at the apex, +{neck:F1} 30 mm above");
        Assert.True(neck > 0 && neck < top);
    }
}
