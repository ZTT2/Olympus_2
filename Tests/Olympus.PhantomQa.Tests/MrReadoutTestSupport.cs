namespace Olympus.PhantomQa.Tests;

/// <summary>Painted MR images for the readout analyses: magnitude noise (the Rayleigh distribution of two Gaussian channels) and signal.</summary>
internal static class MrPainter
{
    public static double Gaussian(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    /// <summary>A magnitude image: sqrt((signal + n1)² + n2²), n ~ N(0, sigma²) per channel.</summary>
    public static float[] Magnitude(int rows, int cols, Func<int, int, double> signal, double sigma, Random random)
    {
        var v = new float[rows * cols];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                double re = signal(c, r) + sigma * Gaussian(random), im = sigma * Gaussian(random);
                v[r * cols + c] = (float)Math.Sqrt(re * re + im * im);
            }
        return v;
    }

    public static QaSlice Slice(float[] values, int rows, int cols, int viewer, double z = 0, double spacing = 2.0) =>
        new(values, rows, cols, spacing, spacing, [0, 0, z], [1, 0, 0, 0, 1, 0], viewer);

    public static QaSeries Series(IReadOnlyList<QaSlice> slices, IReadOnlyDictionary<string, string>? attributes = null) =>
        new("MR", string.Empty, slices, attributes ?? new Dictionary<string, string>());
}
