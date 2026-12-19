using System;

namespace Olympus_2.Models;

/// <summary>
/// Student's t distribution (pure): the cumulative probability and its inverse, for confidence bands (B3.21) and two-sample tests
/// (B3.22). The CDF is written with the regularized incomplete beta function, P(T ≤ t) = 1 − ½·I<sub>ν/(ν+t²)</sub>(ν/2, ½) for t ≥ 0
/// (Abramowitz and Stegun, Handbook of Mathematical Functions, 26.7.1 and 26.5.27); the incomplete beta is evaluated by its continued
/// fraction (modified Lentz) and ln Γ by the Lanczos approximation, as in Press et al., Numerical Recipes, 3rd ed., §6.1 and §6.4.
/// The quantile is found by bisection on the CDF, so it is as exact as the CDF (better than 1e-9 in t).
/// </summary>
public static class StudentT
{
    /// <summary>P(T ≤ <paramref name="t"/>) with <paramref name="df"/> degrees of freedom (df may be fractional, as Welch's is).</summary>
    public static double Cdf(double t, double df)
    {
        if (!(df > 0)) throw new ArgumentOutOfRangeException(nameof(df), "Degrees of freedom must be positive.");
        if (double.IsNaN(t)) return double.NaN;
        if (double.IsPositiveInfinity(t)) return 1;
        if (double.IsNegativeInfinity(t)) return 0;
        var tail = 0.5 * RegularizedBeta(df / (df + t * t), df / 2, 0.5);
        return t >= 0 ? 1 - tail : tail;
    }

    /// <summary>The two-sided p-value of <paramref name="t"/>: P(|T| ≥ |t|).</summary>
    public static double TwoSidedP(double t, double df) => double.IsNaN(t) ? double.NaN : 2 * (1 - Cdf(Math.Abs(t), df));

    /// <summary>The t with P(T ≤ t) = <paramref name="p"/> (0 &lt; p &lt; 1).</summary>
    public static double Quantile(double p, double df)
    {
        if (!(p > 0 && p < 1)) throw new ArgumentOutOfRangeException(nameof(p), "The probability must lie between 0 and 1.");
        if (p == 0.5) return 0;
        if (p < 0.5) return -Quantile(1 - p, df);
        double low = 0, high = 1;
        while (Cdf(high, df) < p) high *= 2;   // df = 1 at p = 0.9995 needs t ≈ 637: a few doublings
        for (var i = 0; i < 200 && high - low > 1e-12 * Math.Max(1, high); i++)
        {
            var mid = 0.5 * (low + high);
            if (Cdf(mid, df) < p) low = mid;
            else high = mid;
        }

        return 0.5 * (low + high);
    }

    /// <summary>The two-sided critical value t<sub>1−α/2, df</sub> of a <paramref name="confidence"/> interval (0.95 gives 2.776 at df 4).</summary>
    public static double Critical(double confidence, double df) => Quantile(1 - (1 - confidence) / 2, df);

    /// <summary>The regularized incomplete beta I<sub>x</sub>(a, b) (Numerical Recipes 3rd ed. §6.4: the continued fraction on the side where it converges fast).</summary>
    internal static double RegularizedBeta(double x, double a, double b)
    {
        if (x <= 0) return 0;
        if (x >= 1) return 1;
        var front = Math.Exp(LogGamma(a + b) - LogGamma(a) - LogGamma(b) + a * Math.Log(x) + b * Math.Log(1 - x));
        return x < (a + 1) / (a + b + 2)
            ? front * BetaFraction(x, a, b) / a
            : 1 - front * BetaFraction(1 - x, b, a) / b;
    }

    /// <summary>The continued fraction of the incomplete beta, by the modified Lentz method (Numerical Recipes 3rd ed. §5.2, §6.4).</summary>
    private static double BetaFraction(double x, double a, double b)
    {
        const double Tiny = 1e-300, Eps = 1e-15;
        double qab = a + b, qap = a + 1, qam = a - 1, c = 1, d = 1 - qab * x / qap;
        if (Math.Abs(d) < Tiny) d = Tiny;
        d = 1 / d;
        var h = d;
        for (var m = 1; m <= 10000; m++)
        {
            int m2 = 2 * m;
            var aa = m * (b - m) * x / ((qam + m2) * (a + m2));
            d = 1 + aa * d;
            if (Math.Abs(d) < Tiny) d = Tiny;
            c = 1 + aa / c;
            if (Math.Abs(c) < Tiny) c = Tiny;
            d = 1 / d;
            h *= d * c;
            aa = -(a + m) * (qab + m) * x / ((a + m2) * (qap + m2));
            d = 1 + aa * d;
            if (Math.Abs(d) < Tiny) d = Tiny;
            c = 1 + aa / c;
            if (Math.Abs(c) < Tiny) c = Tiny;
            d = 1 / d;
            var del = d * c;
            h *= del;
            if (Math.Abs(del - 1) < Eps) break;
        }

        return h;
    }

    private static readonly double[] Lanczos =
    [
        57.1562356658629235, -59.5979603554754912, 14.1360979747417471, -0.491913816097620199, 0.339946499848118887e-4,
        0.465236289270485756e-4, -0.983744753048795646e-4, 0.158088703224912494e-3, -0.210264441724104883e-3,
        0.217439618115212643e-3, -0.164318106536763890e-3, 0.844182239838527433e-4, -0.261908384015814087e-4,
        0.368991826595316234e-5
    ];

    /// <summary>ln Γ(x) for x &gt; 0 (Lanczos, g = 671/128, 14 terms: Numerical Recipes 3rd ed. §6.1, relative error below 1e-15).</summary>
    internal static double LogGamma(double x)
    {
        if (!(x > 0)) throw new ArgumentOutOfRangeException(nameof(x));
        double y = x, tmp = x + 5.24218750000000000;
        tmp = (x + 0.5) * Math.Log(tmp) - tmp;
        var ser = 0.999999999999997092;
        foreach (var c in Lanczos) ser += c / ++y;
        return tmp + Math.Log(2.5066282746310005 * ser / x);
    }
}
