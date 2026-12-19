using Olympus.Simulation.Numerics;

namespace Olympus.Simulation.Tests;

public class FftTests
{
    private static (double[] Re, double[] Im) NaiveDft(double[] xr, double[] xi, bool inverse)
    {
        int n = xr.Length;
        double sign = inverse ? 1.0 : -1.0;
        var re = new double[n];
        var im = new double[n];
        for (int k = 0; k < n; k++)
        {
            double sr = 0, si = 0;
            for (int j = 0; j < n; j++)
            {
                double ang = sign * Math.Tau * ((long)j * k % n) / n;
                double c = Math.Cos(ang), s = Math.Sin(ang);
                sr += xr[j] * c - xi[j] * s;
                si += xr[j] * s + xi[j] * c;
            }
            re[k] = inverse ? sr / n : sr;
            im[k] = inverse ? si / n : si;
        }
        return (re, im);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(256)]
    [InlineData(1024)]
    [InlineData(4096)]
    public void Transform_MatchesNaiveDft(int n)
    {
        var rng = new System.Random(n);
        var xr = Enumerable.Range(0, n).Select(_ => rng.NextDouble() * 2 - 1).ToArray();
        var xi = Enumerable.Range(0, n).Select(_ => rng.NextDouble() * 2 - 1).ToArray();
        foreach (bool inverse in new[] { false, true })
        {
            var (er, ei) = NaiveDft(xr, xi, inverse);
            var re = (double[])xr.Clone();
            var im = (double[])xi.Clone();
            Fft.Transform(re, im, inverse);
            double maxErr = 0;
            for (int k = 0; k < n; k++)
                maxErr = Math.Max(maxErr, Math.Max(Math.Abs(re[k] - er[k]), Math.Abs(im[k] - ei[k])));
            Assert.True(maxErr <= 1e-9, $"n={n} inverse={inverse} maxErr={maxErr}");
        }
    }

    [Fact]
    public void Transform_RoundTripRestoresInput()
    {
        var rng = new System.Random(5);
        var xr = Enumerable.Range(0, 512).Select(_ => rng.NextDouble()).ToArray();
        var re = (double[])xr.Clone();
        var im = new double[512];
        Fft.Transform(re, im);
        Fft.Transform(re, im, inverse: true);
        for (int i = 0; i < xr.Length; i++)
        {
            Assert.Equal(xr[i], re[i], 12);
            Assert.Equal(0.0, im[i], 12);
        }
    }

    [Fact]
    public void RealHelpers_GiveConjugateSymmetricSpectrumAndRoundTrip()
    {
        var rng = new System.Random(9);
        var x = Enumerable.Range(0, 64).Select(_ => rng.NextDouble()).ToArray();
        var re = new double[64];
        var im = new double[64];
        Fft.ForwardReal(x, re, im);
        for (int k = 1; k < 64; k++)
        {
            Assert.Equal(re[k], re[64 - k], 12);
            Assert.Equal(im[k], -im[64 - k], 12);
        }
        var back = new double[64];
        Fft.InverseReal(re, im, back);
        for (int i = 0; i < 64; i++)
            Assert.Equal(x[i], back[i], 12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(1000)]
    public void Transform_RejectsNonPowerOfTwo(int n)
    {
        var ex = Assert.Throws<ArgumentException>(() => Fft.Transform(new double[n], new double[n]));
        Assert.Contains("power of two", ex.Message);
    }
}

public class InterpTests
{
    private static readonly double[] LinX = [0.0, 1.0, 3.0];
    private static readonly double[] LinY = [0.0, 10.0, 30.0];

    [Theory]
    [InlineData(0.5, 5.0)]
    [InlineData(2.0, 20.0)]
    [InlineData(1.0, 10.0)] // exact node
    [InlineData(-4.0, 0.0)] // clamped low
    [InlineData(9.0, 30.0)] // clamped high
    public void Linear_HandValues(double x, double expected) =>
        Assert.Equal(expected, Interp.Linear(LinX, LinY, x), 12);

    [Fact]
    public void Linear_SinglePointAndBadInput()
    {
        Assert.Equal(7.0, Interp.Linear([2.0], [7.0], 100.0));
        Assert.Throws<ArgumentException>(() => Interp.Linear([], [], 1.0));
        Assert.Throws<ArgumentException>(() => Interp.Linear([1.0, 2.0], [1.0], 1.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => Interp.Linear(LinX, LinY, double.NaN));
    }

    [Fact]
    public void LogLog_ReproducesPowerLawExactly()
    {
        double[] xs = [1.0, 10.0, 100.0];
        double[] ys = [1.0, 100.0, 10.0]; // y = x^2 up to 10, then y = 1000 / x
        Assert.Equal(9.0, Interp.LogLog(xs, ys, 3.0), 12);
        Assert.Equal(100.0 * 10.0 / 30.0, Interp.LogLog(xs, ys, 30.0), 10);
        Assert.Equal(100.0, Interp.LogLog(xs, ys, 10.0), 12);
    }

    [Fact]
    public void LogLog_ClampsAndFallsBackToLinearForNonPositiveValues()
    {
        double[] xs = [1.0, 10.0, 100.0];
        double[] ys = [1.0, 100.0, 10.0];
        Assert.Equal(1.0, Interp.LogLog(xs, ys, 0.001));
        Assert.Equal(10.0, Interp.LogLog(xs, ys, 1e6));
        // A zero value (cross-section below a threshold) makes that segment linear.
        Assert.Equal(0.5, Interp.LogLog([1.0, 3.0], [0.0, 1.0], 2.0), 12);
        Assert.Throws<ArgumentException>(() => Interp.LogLog([0.0, 1.0], [1.0, 2.0], 0.5));
    }
}

public class FastFloorTests
{
    /// <summary>FastFloor.ToInt is (int)Math.Floor wherever the floor is an int: integers, ±0, one ulp either side, random values.</summary>
    [Fact]
    public void Matches_int_math_floor_wherever_the_floor_is_an_int()
    {
        var values = new List<double> { 0.0, -0.0, 0.5, -0.5, 1.0, -1.0, 1e-300, -1e-300, int.MaxValue - 0.5, int.MinValue, int.MinValue + 0.5, 2147483646.9999998 };
        foreach (double k in new[] { 0.0, 1.0, -1.0, 7.0, -7.0, 1730.0, -1731.0, 1e6, -1e6, 1e9, -1e9 })
            values.AddRange([k, Math.BitDecrement(k), Math.BitIncrement(k)]);
        var random = new Random(7);
        for (int i = 0; i < 100_000; i++) values.Add((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(0, 10)));
        foreach (double x in values)
            Assert.True((int)Math.Floor(x) == FastFloor.ToInt(x), FormattableString.Invariant($"x = {x:R}"));
    }
}
