using System.Numerics;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Thermal noise of an MR image: independent zero-mean Gaussian noise of the same standard deviation in the real and the
/// imaginary channel of each reconstructed pixel, so that magnitude images follow the Rician distribution (Rayleigh where there
/// is no signal; Gudbjartsson and Patz, Magn Reson Med 1995;34:910-914). Deterministic for a seed (one generator per row).
/// </summary>
public static class MrNoise
{
    /// <summary>Adds noise of <paramref name="sigma"/> per channel to every pixel of a <paramref name="columns"/>-wide image, in place.</summary>
    public static void AddComplexGaussian(Span<Complex> image, int columns, double sigma, int seed)
    {
        if (columns < 1 || image.Length % columns != 0) throw new ArgumentException("The image length must be a multiple of the column count.", nameof(columns));
        if (!(sigma >= 0)) throw new ArgumentOutOfRangeException(nameof(sigma), sigma, "Sigma must be non-negative.");
        if (sigma == 0) return;
        int rows = image.Length / columns;
        for (int row = 0; row < rows; row++)
        {
            var rng = new Random(HashCode.Combine(seed, row));
            for (int i = row * columns; i < (row + 1) * columns; i++)
            {
                // Box–Muller: one uniform pair gives both channels.
                double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
                double radius = sigma * Math.Sqrt(-2.0 * Math.Log(u1));
                image[i] += new Complex(radius * Math.Cos(2 * Math.PI * u2), radius * Math.Sin(2 * Math.PI * u2));
            }
        }
    }

    /// <summary>The mean magnitude of pure noise of <paramref name="sigma"/> per channel (Rayleigh): σ·√(π/2).</summary>
    public static double RayleighMean(double sigma) => sigma * Math.Sqrt(Math.PI / 2);
}
