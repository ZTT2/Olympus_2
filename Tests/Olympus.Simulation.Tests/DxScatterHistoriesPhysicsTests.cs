using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// How much Monte Carlo noise the DX scatter image leaves in a radiograph (explicit, a few minutes on the CPU): two noise-free PA
/// chests that differ only in the Monte Carlo seed, compared in blocks inside the lungs; the relative RMS difference / sqrt(2) is the
/// scatter's noise in the image. Reported next to the quantum noise of the same blocks, at 1.2 mm and 9.6 mm blocks.
/// </summary>
public class DxScatterHistoriesPhysicsTests(ITestOutputHelper output)
{
    private static RadiographResult Run(long histories, ulong seed, bool noise) =>
        new RadiographPipeline().Run(new RadiographRequest(AnatomicalPhantom.AdultMale, RadiographView.ChestPa)
        {
            ScatterHistories = histories, Seed = seed, Noise = noise,
        }, TestContext.Current.CancellationToken);

    /// <summary>Block means (b x b) of the for-processing image; the lungs are the blocks above the image's 70th percentile.</summary>
    private static (double[] Means, bool[] Lung) Blocks(RadiographResult r, int b, bool[]? lung = null)
    {
        int bc = r.Columns / b, br = r.Rows / b;
        var means = new double[bc * br];
        for (int y = 0; y < br; y++)
            for (int x = 0; x < bc; x++)
            {
                double s = 0;
                for (int j = 0; j < b; j++)
                    for (int i = 0; i < b; i++) s += r.ForProcessing[(y * b + j) * r.Columns + x * b + i];
                means[y * bc + x] = s / (b * b);
            }
        if (lung is null)
        {
            double p70 = means.Order().ElementAt((int)(means.Length * 0.7));
            lung = means.Select(m => m > p70).ToArray();
        }
        return (means, lung);
    }

    /// <summary>
    /// RMS of the relative block differences / sqrt(2), each image first scaled to its own lung mean (AEC sets a slightly different mAs
    /// for each seed: a uniform scale, not mottle).
    /// </summary>
    private static double RelativeRms(double[] a, double[] b, bool[] keep)
    {
        double ma = 0, mb = 0;
        for (int i = 0; i < a.Length; i++)
            if (keep[i]) { ma += a[i]; mb += b[i]; }
        double scale = ma / mb, s = 0;
        int n = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (!keep[i]) continue;
            double bi = b[i] * scale, m = (a[i] + bi) / 2, d = (a[i] - bi) / m;
            s += d * d;
            n++;
        }
        return Math.Sqrt(s / n) / Math.Sqrt(2);
    }

    [Fact(Explicit = true)]
    public void Scatter_noise_in_the_chest_at_300k_and_600k_histories()
    {
        RadiographResult reference = Run(600_000, 1, noise: false), noisy = Run(600_000, 1, noise: true);
        var pairs = new Dictionary<long, (RadiographResult A, RadiographResult B)>
        {
            [600_000] = (reference, Run(600_000, 2, noise: false)),
            [300_000] = (Run(300_000, 1, noise: false), Run(300_000, 2, noise: false)),
        };
        var mc = new Dictionary<(long, int), double>();
        foreach (int b in new[] { 8, 64 }) // 1.2 mm and 9.6 mm blocks (0.15 mm pixels)
        {
            bool[] lung = Blocks(reference, b).Lung;
            double quantum = RelativeRms(Blocks(reference, b, lung).Means, Blocks(noisy, b, lung).Means, lung) * Math.Sqrt(2); // one image is noise-free
            output.WriteLine($"{b}x{b} blocks in the lungs: quantum noise {100 * quantum:F3} %");
            foreach (var (histories, (a, c)) in pairs)
            {
                mc[(histories, b)] = RelativeRms(Blocks(a, b, lung).Means, Blocks(c, b, lung).Means, lung);
                output.WriteLine($"  {histories / 1000}k histories: scatter noise {100 * mc[(histories, b)]:F3} % ({mc[(histories, b)] / quantum:F2} x quantum)");
            }
        }
        // Monte Carlo noise goes as 1/sqrt(histories): halving them gives sqrt(2) more (within 25 %).
        Assert.InRange(mc[(300_000, 64)] / mc[(600_000, 64)], 1.414 * 0.75, 1.414 * 1.25);
    }
}
