using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

public class SusceptibilityFieldTests
{
    private const double Air = 0.36;

    // Volume fraction of a sphere in each voxel, from 4 × 4 × 4 sub-samples, so the test sees a smooth sphere.
    private static float[] Sphere(int n, double radius, double deltaChi)
    {
        var chi = new float[n * n * n];
        double c = (n - 1) / 2.0;
        for (int z = 0; z < n; z++)
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int inside = 0;
                    for (int s = 0; s < 64; s++)
                    {
                        double sx = x - 0.375 + 0.25 * (s & 3) - c, sy = y - 0.375 + 0.25 * ((s >> 2) & 3) - c, sz = z - 0.375 + 0.25 * (s >> 4) - c;
                        if (sx * sx + sy * sy + sz * sz <= radius * radius) inside++;
                    }
                    chi[(z * n + y) * n + x] = (float)(Air + deltaChi * inside / 64.0);
                }
        return chi;
    }

    [Fact]
    public void A_sphere_gives_the_dipole_field_outside_and_none_inside()
    {
        const int N = 64;
        const double R = 10, DeltaChi = 1.0;
        float[] field = SusceptibilityField.RelativeFieldPpm(Sphere(N, R, DeltaChi), N, N, N, 1, 1, 1, Air, margin: 32, cancellationToken: TestContext.Current.CancellationToken);
        double c = (N - 1) / 2.0;
        int centre = N / 2; // voxel centre at c + 0.5
        double At(int x, int y, int z) => field[(z * N + y) * N + x];

        // On the B0 axis the dipole field is +2·Δχ/3·(R/r)³; across it, −Δχ/3·(R/r)³ (outside a sphere, Lorentz-corrected).
        int off = 16;
        double r = off + centre - c;
        double alongB0 = 2.0 / 3.0 * DeltaChi * Math.Pow(R / r, 3);
        double across = -1.0 / 3.0 * DeltaChi * Math.Pow(R / r, 3);
        Assert.Equal(alongB0, At(centre, centre, centre + off), 0.006);
        Assert.Equal(across, At(centre + off, centre, centre), 0.004);
        Assert.Equal(0, At(centre, centre, centre), 0.01);
    }

    [Fact]
    public void A_long_cylinder_along_b0_is_shifted_by_a_third_of_its_susceptibility()
    {
        // No margin and power-of-two sizes: the grid repeats, so the cylinder along z is infinite.
        const int N = 64;
        const double R = 8, DeltaChi = 0.9;
        var chi = new float[N * N * N];
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double dx = x - N / 2, dy = y - N / 2;
                    chi[(z * N + y) * N + x] = (float)(Air + (dx * dx + dy * dy <= R * R ? DeltaChi : 0));
                }
        float[] field = SusceptibilityField.RelativeFieldPpm(chi, N, N, N, 1, 1, 1, Air, margin: 0, cancellationToken: TestContext.Current.CancellationToken);
        double inside = field[(5 * N + N / 2) * N + N / 2], outside = field[(5 * N + 2) * N + 2];
        Assert.Equal(DeltaChi / 3, inside - outside, 0.01);
    }

    [Fact]
    public void Uniform_susceptibility_gives_no_field_and_the_mean_can_be_removed()
    {
        const int N = 16;
        var chi = Enumerable.Repeat((float)Air, N * N * N).ToArray();
        float[] field = SusceptibilityField.RelativeFieldPpm(chi, N, N, N, 1, 1, 1, Air, cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(field, f => Assert.Equal(0, f, 6));

        var values = new float[] { 1, 2, 3, 10 };
        double removed = SusceptibilityField.RemoveMean(values, new[] { true, true, true, false });
        Assert.Equal(2, removed, 6);
        Assert.Equal(new float[] { -1, 0, 1, 8 }, values);
        Assert.Equal(63.87, SusceptibilityField.OffResonanceHz(1, 1.5), 2);
    }
}
