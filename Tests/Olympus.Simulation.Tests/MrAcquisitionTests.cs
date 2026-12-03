using System.Numerics;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

public class MrAcquisitionTests
{
    private const int N = 128;      // object 128 × 128 at 1 mm
    private const int M = 64;       // image 64 × 64 over a 128 mm FOV (2 mm pixels)
    private const double Fov = 128;

    private static Complex[] Square(int half)
    {
        var m = new Complex[N * N];
        for (int y = N / 2 - half; y < N / 2 + half; y++)
            for (int x = N / 2 - half; x < N / 2 + half; x++) m[y * N + x] = 1;
        return m;
    }

    private static Complex[] Acquire(Complex[] m, float[] decay, float[] offRes, double[] times, double teMs, double phaseRefMs) =>
        MrAcquisition.Acquire(m, decay, offRes, N, N, 1, 1, M, M, Fov, Fov, times, teMs, phaseRefMs, cancellationToken: TestContext.Current.CancellationToken);

    private static double CentroidRow(Complex[] image)
    {
        double sum = 0, weighted = 0;
        for (int j = 0; j < M; j++)
            for (int i = 0; i < M; i++) { double a = image[j * M + i].Magnitude; sum += a; weighted += a * j; }
        return weighted / sum;
    }

    [Fact]
    public void A_uniform_square_images_at_its_own_value_away_from_its_edges()
    {
        Complex[] image = Acquire(Square(32), [], [], MrAcquisition.SingleEchoLineTimes(M, 10), 10, 10);
        // The centre of a 64 mm square, 16 pixels from each edge: Gibbs ringing has died down to well under 2 %.
        Assert.Equal(1, image[(M / 2) * M + M / 2].Real, 0.02);
        Assert.Equal(0, image[(M / 2) * M + M / 2].Imaginary, 1e-9);
        Assert.Equal(0, image[2 * M + 2].Magnitude, 0.02);
    }

    [Fact]
    public void Epi_off_resonance_shifts_along_phase_encode_by_df_times_the_readout_duration()
    {
        const double Esp = 0.5, Te = 60, Df = 40; // Hz; bandwidth per pixel along PE = 1/(M·ESP) = 31.25 Hz
        double[] times = MrAcquisition.EpiLineTimes(M, Te, Esp);
        var offRes = Enumerable.Repeat((float)Df, N * N).ToArray();
        double still = CentroidRow(Acquire(Square(8), [], [], times, Te, 0));
        double shifted = CentroidRow(Acquire(Square(8), [], offRes, times, Te, 0));
        Assert.Equal(Df * M * Esp * 1e-3, shifted - still, 0.05);
    }

    [Fact]
    public void T2_star_decay_over_the_echo_train_blurs_but_keeps_the_signal_at_the_centre_of_k_space()
    {
        const double Esp = 0.8, Te = 60;
        double[] times = MrAcquisition.EpiLineTimes(M, Te, Esp);
        var decay = Enumerable.Repeat(1f / 30f, N * N).ToArray(); // T2* 30 ms against a 51 ms train
        var point = new Complex[N * N];
        point[(N / 2) * N + N / 2] = 1; // one 1 mm voxel at the centre of a pixel: an ideal acquisition images it as one pixel
        Complex[] sharp = Acquire(point, [], [], times, Te, 0);
        Complex[] blurred = Acquire(point, decay, [], times, Te, 0);
        Complex total(Complex[] im) => im.Aggregate(Complex.Zero, (a, b) => a + b);
        // The image sum is k-space at its centre, read at TE, where the decay is referenced: unchanged.
        Assert.Equal(total(sharp).Real, total(blurred).Real, 1e-9);
        // The decay weights k-space unevenly (early lines up, late lines down), which spreads the point: the peak holds a
        // smaller share of the image.
        double sharpness(Complex[] im) => im.Max(c => c.Magnitude) / im.Sum(c => c.Magnitude);
        Assert.True(sharpness(blurred) < 0.5 * sharpness(sharp), $"{sharpness(blurred)} vs {sharpness(sharp)}");
    }

    [Fact]
    public void Line_timing_helpers()
    {
        double[] epi = MrAcquisition.EpiLineTimes(8, 80, 1.0, acceleration: 2, firstLine: 2);
        Assert.True(double.IsNaN(epi[0]) && double.IsNaN(epi[1]));
        Assert.Equal(80, epi[4]);
        Assert.Equal(80.5, epi[5]);
        double[] tse = MrAcquisition.TurboSpinEchoLineTimes(64, 16, 10, 100);
        Assert.Equal(100, tse[32]);
        Assert.Equal(10, tse.Min());
        Assert.Equal(160, tse.Max());
    }
}
