using Olympus.Simulation.Geometry;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Chest lesions on a labelled CT body (D246): on a box chest, 2 mm voxels, two lungs (−850 HU) either side of a heart (40 HU) with the
/// trachea above it and the aorta in front and behind.
/// </summary>
public class VoxelChestLesionsTests(ITestOutputHelper output)
{
    private const byte LungL = 1, LungR = 2, Heart = 3, Trachea = 4, Aorta = 5;
    private const int N = 100, Nz = 100;

    // x 0..99 (+x the patient's left), y 0..99 (+y anterior), z 0..99 (+z head); 2 mm voxels; labels on the same grid.
    private static (CtVoxelVolume Body, BodyLabels Labels) Chest()
    {
        var hu = new short[N * N * Nz];
        var ids = new byte[N * N * Nz];
        for (int k = 0; k < Nz; k++)
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    long p = ((long)k * N + j) * N + i;
                    hu[p] = 40; // soft tissue round everything
                    if (k < 10 || k >= 90 || j < 10 || j >= 90) continue;
                    if (i >= 10 && i < 40) { hu[p] = -850; ids[p] = LungR; }
                    else if (i >= 60 && i < 90) { hu[p] = -850; ids[p] = LungL; }
                    else if (i >= 42 && i < 58 && j >= 50 && j < 80 && k < 60) ids[p] = Heart;
                    else if (i >= 47 && i < 53 && j >= 47 && j < 53 && k >= 60) { hu[p] = -1000; ids[p] = Trachea; }
                    else if (i >= 47 && i < 53 && (j >= 60 && j < 66 || j >= 20 && j < 26) && k >= 60) ids[p] = Aorta;
                }
        var body = new CtVoxelVolume("chest", 1, N, N, Nz, 2, 2, 2, new Vec3(0, 0, 0), 120, hu);
        var labels = new BodyLabels(N, N, Nz, 2, 2, 2, ids, new Dictionary<int, string>
        {
            [LungL] = "lung_upper_lobe_left", [LungR] = "lung_upper_lobe_right", [Heart] = "heart", [Trachea] = "trachea", [Aorta] = "aorta",
        });
        return (body, labels);
    }

    private static short At(CtVoxelVolume v, int i, int j, int k) => v.At(i, j, k);

    [Fact]
    public void A_tension_pneumothorax_collapses_the_lung_keeping_its_mass_and_pushes_the_mediastinum_over()
    {
        var (body, labels) = Chest();

        CtVoxelVolume v = VoxelChestLesions.Apply(body, labels, [ChestLesion.Pneumothorax(patientLeft: false)], supine: false);

        // the right lung's voxels: air, or collapsed lung at 40 HU keeping the lung's mass (1.05·(−850 + 1000)/1040 per voxel)
        int air = 0, collapsed = 0;
        for (int k = 10; k < 90; k++) for (int j = 10; j < 90; j++) for (int i = 10; i < 40; i++)
            if (At(v, i, j, k) == CtVoxelVolume.AirHu) air++; else if (At(v, i, j, k) == VoxelChestLesions.CollapsedLungHu) collapsed++;
        int lung = 30 * 80 * 80;
        output.WriteLine($"right lung: {air} air, {collapsed} collapsed of {lung}");
        Assert.Equal(lung, air + collapsed);
        Assert.Equal(150.0 / 1040, (double)collapsed / lung, 2);
        // the heart moved 20 mm (10 voxels) to the patient's left; where it was is air
        Assert.Equal(40, At(v, 52 + 10, 65, 30));
        Assert.Equal(CtVoxelVolume.AirHu, At(v, 43, 65, 30));
        // the aorta in front of the trachea moves, the one behind it stays
        Assert.Equal(CtVoxelVolume.AirHu, At(v, 48, 62, 70));
        Assert.Equal(40, At(v, 48, 22, 70));
        Assert.Equal(-850, At(v, 75, 30, 50)); // the left lung, away from the shift, is untouched
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_haemothorax_lies_where_gravity_puts_it_with_the_lung_lifted(bool supine)
    {
        var (body, labels) = Chest();

        CtVoxelVolume v = VoxelChestLesions.Apply(body, labels, [ChestLesion.Haemothorax(patientLeft: true, volumeMl: 500)], supine);

        int blood = 0;
        double sumZ = 0, sumY = 0;
        for (int k = 10; k < 90; k++) for (int j = 10; j < 90; j++) for (int i = 60; i < 90; i++)
            if (At(v, i, j, k) == (short)BodyLesions.HaematomaHu) { blood++; sumZ += k; sumY += j; }
        double ml = blood * 0.008;
        output.WriteLine($"{(supine ? "supine" : "erect")}: {ml:F0} mL, mean z {sumZ / blood:F1}, mean y {sumY / blood:F1}");
        Assert.InRange(ml, 500, 500 + 30 * 80 * 0.008); // whole voxel layers: at most one layer over
        if (supine) Assert.True(sumY / blood < 36);    // along the back (the lung's back third)
        else Assert.True(sumZ / blood < 36);           // under the base (its lowest third)
        Assert.Equal(-850, At(v, 20, 50, 50));          // the other lung is untouched
    }

    [Fact]
    public void With_both_the_moved_heart_is_whole_and_the_trachea_moves_with_it()
    {
        var (body, labels) = Chest();

        CtVoxelVolume v = VoxelChestLesions.Apply(body, labels,
            [ChestLesion.Pneumothorax(patientLeft: false), ChestLesion.Haemothorax(patientLeft: true, volumeMl: 500)], supine: false);

        for (int k = 10; k < 60; k += 7) Assert.Equal(40, At(v, 66, 65, k)); // the heart's left edge, moved over the left lung: not lifted with it
        Assert.Equal(CtVoxelVolume.AirHu, At(v, 49 + 10, 49, 85));              // the trachea's air, moved with it
    }

    [Fact]
    public void No_lesions_return_the_same_body()
    {
        var (body, labels) = Chest();
        Assert.Same(body, VoxelChestLesions.Apply(body, labels, [], supine: true));
    }
    [Fact(Explicit = true)]
    public void The_whole_body_phantoms_lungs_keep_this_much_when_collapsed()
    {
        const string folder = @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms";
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(Path.Combine(folder, "female-whole-5.ovox"))) body = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(Path.Combine(folder, "female-whole-5.labels15.nii.gz"));
        foreach (bool left in new[] { false, true })
        {
            var (fraction, voxels) = VoxelChestLesions.KeptFraction(body, labels, left);
            double ml = voxels * body.DxMm * body.DyMm * body.DzMm / 1000;
            output.WriteLine($"{(left ? "left" : "right")} lung {ml:F0} mL: keeps {fraction:P0}, {fraction * ml:F0} mL airless");
        }
    }
}
