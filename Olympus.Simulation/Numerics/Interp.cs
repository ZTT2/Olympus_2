namespace Olympus.Simulation.Numerics;

/// <summary>
/// Table interpolation on a strictly increasing grid. Both methods clamp: x below the first node returns the first value,
/// x above the last node returns the last value (no extrapolation). A NaN x throws.
/// </summary>
public static class Interp
{
    /// <summary>Linear interpolation of ys over xs at <paramref name="x"/>; clamped at both ends.</summary>
    public static double Linear(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double x)
    {
        if (!Bracket(xs, ys, x, out int lo, out double clamped))
            return clamped;
        double t = (x - xs[lo]) / (xs[lo + 1] - xs[lo]);
        return ys[lo] + t * (ys[lo + 1] - ys[lo]);
    }

    /// <summary>
    /// Log-log interpolation (power law between nodes), used for cross-section tables: y = y0 (x/x0)^p.
    /// Clamped like <see cref="Linear"/>. Requires xs &gt; 0. In a segment where either y is not strictly positive
    /// (for example a zero cross-section below a threshold) the segment is interpolated linearly instead.
    /// </summary>
    public static double LogLog(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double x)
    {
        if (xs.Length > 0 && xs[0] <= 0.0)
            throw new ArgumentException("Log-log interpolation needs a strictly positive grid.", nameof(xs));
        if (!Bracket(xs, ys, x, out int lo, out double clamped))
            return clamped;
        double x0 = xs[lo], x1 = xs[lo + 1], y0 = ys[lo], y1 = ys[lo + 1];
        if (y0 <= 0.0 || y1 <= 0.0)
            return y0 + (x - x0) / (x1 - x0) * (y1 - y0);
        double slope = Math.Log(y1 / y0) / Math.Log(x1 / x0);
        return y0 * Math.Exp(slope * Math.Log(x / x0));
    }

    /// <summary>Finds the segment [lo, lo+1] containing x, or returns false with the clamped end value.</summary>
    private static bool Bracket(ReadOnlySpan<double> xs, ReadOnlySpan<double> ys, double x, out int lo, out double clamped)
    {
        if (xs.Length == 0 || xs.Length != ys.Length)
            throw new ArgumentException("Grid and values must be non-empty and the same length.");
        if (double.IsNaN(x))
            throw new ArgumentOutOfRangeException(nameof(x), "x must not be NaN.");
        lo = 0;
        int last = xs.Length - 1;
        if (x <= xs[0]) { clamped = ys[0]; return false; }
        if (x >= xs[last]) { clamped = ys[last]; return false; }
        int idx = xs.BinarySearch(x);
        if (idx >= 0)
        {
            clamped = ys[idx];
            return false; // exact node
        }
        lo = ~idx - 1;
        clamped = 0.0;
        return true;
    }
}
