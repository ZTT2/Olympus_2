using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>The water-equivalent diameter of one image (AAPM Report 220, Eq. 2–3), on painted discs whose answer is known.</summary>
public class WaterEquivalentDiameterTests
{
    private const int N = 300;
    private const double Pixel = 1.0;

    // A disc of radius r (mm) at hu, centred; optionally a 300 × 20 mm table of 0 HU 30 mm below it; air (−1000) elsewhere.
    private static float[] Disc(double r, float hu, bool table = false)
    {
        var v = new float[N * N];
        double c = (N - 1) / 2.0;
        for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                double x = (i - c) * Pixel, y = (j - c) * Pixel;
                bool inDisc = x * x + y * y <= r * r;
                bool inTable = table && y > r + 30 && y < r + 50 && Math.Abs(x) < 140;
                v[j * N + i] = inDisc ? hu : inTable ? 0f : -1000f;
            }
        return v;
    }

    [Fact]
    public void A_water_disc_has_its_own_diameter()
    {
        var m = WaterEquivalentDiameter.Measure<float>(Disc(100, 0), N, N, Pixel, Pixel);
        Assert.InRange(m.WedMm, 199, 201);
        Assert.InRange(m.ObjectAreaMm2, Math.PI * 100 * 100 * 0.99, Math.PI * 100 * 100 * 1.01);
        Assert.False(m.TouchesEdge);
    }

    [Fact]
    public void A_denser_disc_is_wider_by_the_root_of_its_relative_attenuation()
    {
        // 1000 HU: twice water's attenuation, so A_w doubles and D_w grows by √2
        double wed = WaterEquivalentDiameter.OfImage(Disc(80, 1000), N, N, Pixel, Pixel);
        Assert.InRange(wed, 160 * Math.Sqrt(2) * 0.99, 160 * Math.Sqrt(2) * 1.01);
    }

    [Fact]
    public void The_table_counts_unless_only_the_largest_object_is_kept()
    {
        var image = Disc(100, 0, table: true);
        double all = WaterEquivalentDiameter.OfImage(image, N, N, Pixel, Pixel);
        double phantom = WaterEquivalentDiameter.OfImage(image, N, N, Pixel, Pixel, largestObjectOnly: true);
        Assert.InRange(phantom, 199, 201);
        Assert.True(all > phantom + 10);   // 280 × 20 mm of table adds about 17 mm
    }

    [Fact]
    public void An_object_cut_off_by_the_field_of_view_is_flagged()
    {
        var m = WaterEquivalentDiameter.Measure<float>(Disc(200, 0), N, N, Pixel, Pixel);
        Assert.True(m.TouchesEdge);
        Assert.True(m.WedMm < 400);
    }

    [Fact]
    public void Short_and_float_images_agree()
    {
        var f = Disc(90, 40);
        var s = f.Select(v => (short)v).ToArray();
        Assert.Equal(WaterEquivalentDiameter.OfImage(f, N, N, Pixel, Pixel), WaterEquivalentDiameter.OfImage(s, N, N, Pixel, Pixel), 9);
    }
}
