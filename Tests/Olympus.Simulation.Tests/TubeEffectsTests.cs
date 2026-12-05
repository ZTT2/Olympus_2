using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Radiography;

namespace Olympus.Simulation.Tests;

/// <summary>The anode heel effect and focal-spot blur (D250).</summary>
public class TubeEffectsTests(ITestOutputHelper output)
{
    // A 43 cm tall panel at the given SID, pitch 1 mm, rows toward the feet.
    private static ProjectionGeometry Panel(double sid) =>
        new(new Vec3(0, -sid, 0), new Vec3(0, 0, 0), new Vec3(1, 0, 0), new Vec3(0, 0, -1), 1.0, 10, 431);

    [Theory]
    [InlineData(1828.8, 14.0, 110.0)] // the mobile chest: 72 in, 14° (DRX-Revolution Plus)
    [InlineData(1016.0, 12.0, 80.0)]  // the room pelvis: 40 in, 12° (DRX-Evolution Plus)
    public void The_heel_weakens_and_hardens_the_beam_toward_the_anode(double sid, double anode, double kvp)
    {
        double[] energies = [30, 45, 60, 75];
        double[] t = TubeEffects.HeelTable(Panel(sid), kvp, anode, energies);
        double At(int row, int k) => t[row * energies.Length + k];
        output.WriteLine($"{sid:F0} mm, {anode}°: at 45 keV head edge {At(0, 1):F3}, centre {At(215, 1):F3}, feet edge {At(430, 1):F3}; " +
                         $"head edge 30/75 keV {At(0, 0):F3}/{At(0, 3):F3}");
        Assert.Equal(1.0, At(215, 1), 6);                  // the central ray is the reference
        Assert.True(At(0, 1) < 1 && At(430, 1) > 1);       // anode (head) side weaker, cathode (feet) side stronger
        Assert.True(At(0, 0) < At(0, 3));                  // and harder toward the anode: low energies lose more
        for (int r = 1; r < 431; r++) Assert.True(At(r, 1) >= At(r - 1, 1) - 1e-12); // steadily stronger toward the cathode
    }

    [Fact]
    public void Beyond_the_tables_the_fluence_carries_on_smoothly()
    {
        double[] e = [50];
        double f15 = TubeEffects.Fluence(80, 15.9, e)[0], f16 = TubeEffects.Fluence(80, 16.0, e)[0], f17 = TubeEffects.Fluence(80, 16.1, e)[0];
        Assert.True(f16 > f15 && f17 > f16);
        Assert.Equal(f16 - f15, f17 - f16, f16 * 0.02); // no step at the table's end
        double f7 = TubeEffects.Fluence(80, 7.0, e)[0], f6 = TubeEffects.Fluence(80, 6.0, e)[0];
        Assert.True(f6 < f7 && f6 > 0);
        double f2 = TubeEffects.Fluence(80, 2.0, e)[0];
        Assert.True(f2 < f6 * 0.9);                       // a grazing angle loses much more
    }

    [Fact]
    public void The_penumbra_is_the_focal_spot_scaled_by_the_planes_magnification_less_one()
    {
        // f·OID/SOD: a 1.2 mm focus, the plane 150 mm from a 1016 mm SID's panel
        Assert.Equal(1.2 * 150 / 866, TubeEffects.PenumbraMm(1.2, 866, 1016), 12);
        Assert.Equal(0, TubeEffects.PenumbraMm(1.2, 1016, 1016), 12); // a plane on the panel is sharp
    }

    [Fact]
    public void The_box_blur_keeps_the_signal_and_spreads_a_point()
    {
        var img = new float[21 * 21];
        img[10 * 21 + 10] = 1;
        TubeEffects.BoxBlur(img, 21, 21, 3.0);
        Assert.Equal(1.0, img.Sum(), 5);
        Assert.Equal(1.0 / 9, img[10 * 21 + 10], 5);   // 3 × 3 box
        Assert.Equal(1.0 / 9, img[11 * 21 + 11], 5);
        Assert.Equal(0, img[12 * 21 + 10], 6);
        var same = new float[] { 1, 2, 3, 4 };
        TubeEffects.BoxBlur(same, 2, 2, 0.01);          // under a twentieth of a pixel: untouched
        Assert.Equal([1f, 2f, 3f, 4f], same);
    }
}
