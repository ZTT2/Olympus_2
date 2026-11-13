using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>Why a <see cref="FormulaMath"/> helper could not produce a value; the evaluator maps each to an error code.</summary>
public enum MathProblem
{
    /// <summary>No problem: the value is valid.</summary>
    None,

    /// <summary>Too few values for the statistic (E304).</summary>
    TooFewValues,

    /// <summary>A value lies outside the measured range (E309).</summary>
    OutOfRange,

    /// <summary>Two lists that must match have different numbers of readings (E312).</summary>
    LengthMismatch,

    /// <summary>The result is not a number: a zero divisor, a logarithm of zero, identical x values.</summary>
    NotANumber,

    /// <summary>An argument value is not allowed, such as a non-whole number of decimals in <c>round</c>.</summary>
    BadArgument
}

/// <summary>
/// The outcome of a <see cref="FormulaMath"/> helper: a value, or a <see cref="MathProblem"/> with a plain-English message.
/// For a length mismatch <see cref="CountA"/> and <see cref="CountB"/> hold the two counts.
/// </summary>
public readonly record struct MathResult<T>(T? Value, MathProblem Problem, string Message, int CountA = 0, int CountB = 0)
{
    /// <summary>True when the helper produced a value.</summary>
    public bool Ok => Problem == MathProblem.None;

    internal static MathResult<T> Success(T value) => new(value, MathProblem.None, "");

    internal static MathResult<T> Fail(MathProblem problem, string message, int countA = 0, int countB = 0) =>
        new(default, problem, message, countA, countB);
}

/// <summary>The slope, intercept and r² of a least-squares line (<c>linfit(xs, ys)_1/_2/_3</c>).</summary>
public readonly record struct LinFitValues(double Slope, double Intercept, double RSquared);

/// <summary>
/// Pure numeric helpers behind the formula functions of the suite engine. Nothing here throws for bad input:
/// every problem comes back as a <see cref="MathResult{T}"/> with a <see cref="MathProblem"/>.
/// </summary>
public static class FormulaMath
{
    private const string DivisionMessage = "The result is not a number (division by zero?)";

    private static string Fmt(double v) => v.ToString("G15", CultureInfo.InvariantCulture);

    private static MathResult<double> Ok(double v) =>
        double.IsFinite(v) ? MathResult<double>.Success(v) : MathResult<double>.Fail(MathProblem.NotANumber, DivisionMessage);

    private static MathResult<double> TooFew(string name, int needed) =>
        MathResult<double>.Fail(MathProblem.TooFewValues, $"{name} needs at least {needed} {(needed == 1 ? "value" : "values")}");

    // ------------------------------------------------------------------ rounding

    /// <summary>The largest whole number not above <paramref name="a"/>.</summary>
    public static MathResult<double> Floor(double a) => Ok(Math.Floor(a));

    /// <summary>The smallest whole number not below <paramref name="a"/>.</summary>
    public static MathResult<double> Ceil(double a) => Ok(Math.Ceiling(a));

    /// <summary>
    /// <c>round(a, d)</c>: rounds to <paramref name="decimals"/> places (a whole number, 0 to 15), a half to the even digit, the
    /// same rule the suite engine uses for a result (decided 2026-11-12, backlog CHG-005).
    /// </summary>
    public static MathResult<double> Round(double a, double decimals)
    {
        if (decimals != Math.Floor(decimals) || decimals < 0 || decimals > 15)
            return MathResult<double>.Fail(MathProblem.BadArgument, "round needs a whole number of decimals from 0 to 15");
        return Ok(Math.Round(a, (int)decimals, MidpointRounding.ToEven));
    }

    // ------------------------------------------------------------------ statistics of one list

    /// <summary>The arithmetic mean (<c>mean</c>, <c>avg</c>); at least 1 value.</summary>
    public static MathResult<double> Mean(IReadOnlyList<double> x) =>
        x.Count < 1 ? TooFew("mean", 1) : Ok(x.Sum() / x.Count);

    /// <summary>The smallest value; at least 1 value.</summary>
    public static MathResult<double> Min(IReadOnlyList<double> x) => x.Count < 1 ? TooFew("min", 1) : Ok(x.Min());

    /// <summary>The largest value; at least 1 value.</summary>
    public static MathResult<double> Max(IReadOnlyList<double> x) => x.Count < 1 ? TooFew("max", 1) : Ok(x.Max());

    /// <summary>The number of values (never a problem).</summary>
    public static double Count(IReadOnlyList<double> x) => x.Count;

    /// <summary>The median; the mean of the two middle values for an even count; at least 1 value.</summary>
    public static MathResult<double> Median(IReadOnlyList<double> x)
    {
        if (x.Count < 1) return TooFew("median", 1);
        var s = x.OrderBy(v => v).ToArray();
        var mid = s.Length / 2;
        return Ok(s.Length % 2 == 1 ? s[mid] : (s[mid - 1] + s[mid]) / 2.0);
    }

    /// <summary>The sample standard deviation (divides by n − 1); at least 2 values.</summary>
    public static MathResult<double> Sd(IReadOnlyList<double> x)
    {
        if (x.Count < 2) return TooFew("sd", 2);
        var mean = x.Sum() / x.Count;
        var sumSq = 0.0;
        foreach (var v in x) sumSq += (v - mean) * (v - mean);
        return Ok(Math.Sqrt(sumSq / (x.Count - 1)));
    }

    /// <summary><c>cov(x)</c>: sd ÷ mean; at least 2 values; a zero mean is a problem.</summary>
    public static MathResult<double> Cov(IReadOnlyList<double> x)
    {
        var sd = Sd(x);
        if (!sd.Ok) return sd;
        var mean = x.Sum() / x.Count;
        return mean == 0 ? MathResult<double>.Fail(MathProblem.NotANumber, DivisionMessage) : Ok(sd.Value / mean);
    }

    /// <summary><c>worst(x)</c>: the value of largest magnitude, sign kept (the first on a tie); at least 1 value.</summary>
    public static MathResult<double> Worst(IReadOnlyList<double> x)
    {
        if (x.Count < 1) return TooFew("worst", 1);
        var worst = x[0];
        for (var k = 1; k < x.Count; k++)
        {
            if (Math.Abs(x[k]) > Math.Abs(worst)) worst = x[k];
        }
        return Ok(worst);
    }

    // ------------------------------------------------------------------ comparison with a target

    /// <summary><c>percenterror(x, t)</c> with one target for every reading.</summary>
    public static MathResult<double> PercentError(IReadOnlyList<double> x, double target) =>
        PercentError(x, Enumerable.Repeat(target, x.Count).ToArray());

    /// <summary>
    /// <c>percenterror(x, t)</c>: the worst (xᵢ − tᵢ) / tᵢ × 100, sign kept. The two lists must have the same length;
    /// a zero target is a problem.
    /// </summary>
    public static MathResult<double> PercentError(IReadOnlyList<double> x, IReadOnlyList<double> targets)
    {
        if (x.Count < 1) return TooFew("percenterror", 1);
        if (x.Count != targets.Count) return Mismatch(x.Count, targets.Count);
        var errors = new double[x.Count];
        for (var k = 0; k < x.Count; k++)
        {
            if (targets[k] == 0)
                return MathResult<double>.Fail(MathProblem.NotANumber, "percenterror needs a non-zero target");
            errors[k] = (x[k] - targets[k]) / targets[k] * 100;
        }
        return Worst(errors);
    }

    /// <summary><c>deviation(x, t)</c> with one target for every reading.</summary>
    public static MathResult<double> Deviation(IReadOnlyList<double> x, double target) =>
        Deviation(x, Enumerable.Repeat(target, x.Count).ToArray());

    /// <summary><c>deviation(x, t)</c>: the worst xᵢ − tᵢ, sign kept. The two lists must have the same length.</summary>
    public static MathResult<double> Deviation(IReadOnlyList<double> x, IReadOnlyList<double> targets)
    {
        if (x.Count < 1) return TooFew("deviation", 1);
        if (x.Count != targets.Count) return Mismatch(x.Count, targets.Count);
        var differences = new double[x.Count];
        for (var k = 0; k < x.Count; k++) differences[k] = x[k] - targets[k];
        return Worst(differences);
    }

    /// <summary><c>linearity(x, t)</c> with one target for every reading.</summary>
    public static MathResult<double> Linearity(IReadOnlyList<double> x, double target) =>
        Linearity(x, Enumerable.Repeat(target, x.Count).ToArray());

    /// <summary>
    /// <c>linearity(x, t)</c>: (max − min) / (max + min) of xᵢ / tᵢ. At least 2 values, the two lists the same length;
    /// a target of zero or less, or ratios whose largest and smallest sum to zero, is a problem.
    /// </summary>
    public static MathResult<double> Linearity(IReadOnlyList<double> x, IReadOnlyList<double> targets)
    {
        if (x.Count < 2) return TooFew("linearity", 2);
        if (x.Count != targets.Count) return Mismatch(x.Count, targets.Count);
        var ratios = new double[x.Count];
        for (var k = 0; k < x.Count; k++)
        {
            if (!(targets[k] > 0))
                return MathResult<double>.Fail(MathProblem.NotANumber, "linearity needs a target above zero");
            ratios[k] = x[k] / targets[k];
        }
        var max = ratios.Max();
        var min = ratios.Min();
        if (max + min == 0) return MathResult<double>.Fail(MathProblem.NotANumber, DivisionMessage);
        return Ok((max - min) / (max + min));
    }

    private static MathResult<double> Mismatch(int a, int b) =>
        MathResult<double>.Fail(MathProblem.LengthMismatch,
            $"The two lists need the same number of readings ({a} and {b})", a, b);

    // ------------------------------------------------------------------ curves

    /// <summary>
    /// <c>interpolate(xs, ys, at)</c>: linear interpolation of ys against xs at <paramref name="at"/>. At least 2 points,
    /// equal lengths; an <paramref name="at"/> outside the range of xs is <see cref="MathProblem.OutOfRange"/>.
    /// </summary>
    public static MathResult<double> Interpolate(IReadOnlyList<double> xs, IReadOnlyList<double> ys, double at)
    {
        if (xs.Count != ys.Count) return Mismatch(xs.Count, ys.Count);
        if (xs.Count < 2) return TooFew("interpolate", 2);
        for (var k = 0; k < xs.Count; k++)
        {
            if (xs[k] == at) return Ok(ys[k]);
        }
        for (var k = 0; k + 1 < xs.Count; k++)
        {
            var x0 = xs[k];
            var x1 = xs[k + 1];
            if (at > Math.Min(x0, x1) && at < Math.Max(x0, x1))
                return Ok(ys[k] + (ys[k + 1] - ys[k]) * (at - x0) / (x1 - x0));
        }
        return OutOfRange(at, xs.Min(), xs.Max());
    }

    /// <summary>
    /// <c>halfvalue(thickness, reading)</c>: the thickness at which the reading falls to half of the first reading,
    /// interpolating log-linearly between the two readings that bracket it. At least 2 points, equal lengths,
    /// a positive first reading; never reaching half is <see cref="MathProblem.OutOfRange"/>.
    /// </summary>
    public static MathResult<double> HalfValue(IReadOnlyList<double> thickness, IReadOnlyList<double> reading)
    {
        if (thickness.Count != reading.Count) return Mismatch(thickness.Count, reading.Count);
        if (thickness.Count < 2) return TooFew("halfvalue", 2);
        if (reading[0] <= 0)
            return MathResult<double>.Fail(MathProblem.BadArgument, "halfvalue needs a positive first reading");

        var target = reading[0] / 2;
        for (var k = 0; k + 1 < reading.Count; k++)
        {
            var r0 = reading[k];
            var r1 = reading[k + 1];
            if (r0 < target || r1 > target) continue;
            if (r1 == target) return Ok(thickness[k + 1]);
            if (r0 == target) return Ok(thickness[k]);
            var fraction = r1 > 0
                ? (Math.Log(target) - Math.Log(r0)) / (Math.Log(r1) - Math.Log(r0))
                : (target - r0) / (r1 - r0);
            return Ok(thickness[k] + fraction * (thickness[k + 1] - thickness[k]));
        }
        return OutOfRange(target, reading.Min(), reading.Max());
    }

    private static MathResult<double> OutOfRange(double value, double low, double high) =>
        MathResult<double>.Fail(MathProblem.OutOfRange,
            $"The value {Fmt(value)} is outside the measured range {Fmt(low)} to {Fmt(high)}");

    /// <summary>
    /// <c>linfit(xs, ys)</c>: the least-squares line. At least 2 points, equal lengths, x values that are not all the same.
    /// r² is 1 when the y values are all the same.
    /// </summary>
    public static MathResult<LinFitValues> LinFit(IReadOnlyList<double> xs, IReadOnlyList<double> ys)
    {
        if (xs.Count != ys.Count)
            return MathResult<LinFitValues>.Fail(MathProblem.LengthMismatch,
                $"The two lists need the same number of readings ({xs.Count} and {ys.Count})", xs.Count, ys.Count);
        if (xs.Count < 2)
            return MathResult<LinFitValues>.Fail(MathProblem.TooFewValues, "linfit needs at least 2 values");

        var meanX = xs.Sum() / xs.Count;
        var meanY = ys.Sum() / ys.Count;
        double sxx = 0, sxy = 0, syy = 0;
        for (var k = 0; k < xs.Count; k++)
        {
            var dx = xs[k] - meanX;
            var dy = ys[k] - meanY;
            sxx += dx * dx;
            sxy += dx * dy;
            syy += dy * dy;
        }
        if (sxx == 0)
            return MathResult<LinFitValues>.Fail(MathProblem.NotANumber, "linfit needs x values that are not all the same");
        var slope = sxy / sxx;
        var intercept = meanY - slope * meanX;
        var r2 = syy == 0 ? 1.0 : sxy * sxy / (sxx * syy);
        if (!double.IsFinite(slope) || !double.IsFinite(intercept) || !double.IsFinite(r2))
            return MathResult<LinFitValues>.Fail(MathProblem.NotANumber, DivisionMessage);
        return MathResult<LinFitValues>.Success(new LinFitValues(slope, intercept, r2));
    }

    /// <summary>The highest degree <see cref="PolyFit"/> accepts.</summary>
    public const int MaxPolyDegree = 4;

    /// <summary>
    /// <c>polyval</c>, <c>polyrsq</c>, <c>polycoef</c>: the least-squares polynomial of a degree from 1 to
    /// <see cref="MaxPolyDegree"/>. It needs equal lengths and at least degree + 1 different x values. The fit is solved
    /// on x centred and scaled to unit spread (so kVp to the 4th power stays well conditioned), then expanded back to
    /// coefficients of x itself. r² is 1 when the y values are all the same.
    /// </summary>
    public static MathResult<PolyFitValues> PolyFit(IReadOnlyList<double> xs, IReadOnlyList<double> ys, double degree)
    {
        if (xs.Count != ys.Count)
            return MathResult<PolyFitValues>.Fail(MathProblem.LengthMismatch,
                $"The two lists need the same number of readings ({xs.Count} and {ys.Count})", xs.Count, ys.Count);
        if (degree != Math.Floor(degree) || degree < 1 || degree > MaxPolyDegree)
            return MathResult<PolyFitValues>.Fail(MathProblem.NotANumber,
                $"The degree of a polynomial fit must be a whole number from 1 to {MaxPolyDegree}");
        var d = (int)degree;
        if (xs.Distinct().Count() < d + 1)
            return MathResult<PolyFitValues>.Fail(MathProblem.TooFewValues,
                $"A degree {d} fit needs at least {d + 1} different x values");

        var n = xs.Count;
        var mean = xs.Sum() / n;
        var spread = Math.Sqrt(xs.Sum(x => (x - mean) * (x - mean)) / n);
        var u = xs.Select(x => (x - mean) / spread).ToArray();

        // Normal equations A c = b for the polynomial in u.
        var size = d + 1;
        var a = new double[size, size + 1];
        for (var row = 0; row < size; row++)
        {
            for (var col = 0; col < size; col++)
                for (var k = 0; k < n; k++) a[row, col] += Math.Pow(u[k], row + col);
            for (var k = 0; k < n; k++) a[row, size] += ys[k] * Math.Pow(u[k], row);
        }

        // Gaussian elimination with partial pivoting.
        for (var col = 0; col < size; col++)
        {
            var pivot = col;
            for (var row = col + 1; row < size; row++)
                if (Math.Abs(a[row, col]) > Math.Abs(a[pivot, col])) pivot = row;
            if (Math.Abs(a[pivot, col]) < 1e-12)
                return MathResult<PolyFitValues>.Fail(MathProblem.NotANumber, "The x values do not support a fit of this degree");
            if (pivot != col)
                for (var k = 0; k <= size; k++) (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            for (var row = 0; row < size; row++)
            {
                if (row == col) continue;
                var factor = a[row, col] / a[col, col];
                for (var k = col; k <= size; k++) a[row, k] -= factor * a[col, k];
            }
        }

        var scaled = new double[size];
        for (var j = 0; j < size; j++) scaled[j] = a[j, size] / a[j, j];

        // Expand sum c'_j ((x - mean) / spread)^j into coefficients of x^k.
        var coefficients = new double[size];
        for (var j = 0; j < size; j++)
        {
            var factor = scaled[j] / Math.Pow(spread, j);
            for (var k = 0; k <= j; k++)
                coefficients[k] += factor * Binomial(j, k) * Math.Pow(-mean, j - k);
        }

        var meanY = ys.Sum() / n;
        double ssTot = 0, ssRes = 0;
        for (var k = 0; k < n; k++)
        {
            var fitted = Horner(scaled, u[k]);
            ssRes += (ys[k] - fitted) * (ys[k] - fitted);
            ssTot += (ys[k] - meanY) * (ys[k] - meanY);
        }

        var r2 = ssTot == 0 ? 1.0 : 1 - ssRes / ssTot;
        if (coefficients.Any(c => !double.IsFinite(c)) || !double.IsFinite(r2))
            return MathResult<PolyFitValues>.Fail(MathProblem.NotANumber, DivisionMessage);
        return MathResult<PolyFitValues>.Success(new PolyFitValues(coefficients, r2));
    }

    /// <summary>The value of a polynomial (coefficients from x^0 up) at x.</summary>
    public static double Horner(IReadOnlyList<double> coefficients, double x)
    {
        var value = 0.0;
        for (var k = coefficients.Count - 1; k >= 0; k--) value = value * x + coefficients[k];
        return value;
    }

    private static double Binomial(int n, int k)
    {
        var result = 1.0;
        for (var i = 1; i <= k; i++) result = result * (n - k + i) / i;
        return result;
    }
}

/// <summary>A least-squares polynomial: <see cref="Coefficients"/> of x^0, x^1 … and its r².</summary>
public sealed record PolyFitValues(IReadOnlyList<double> Coefficients, double RSquared)
{
    /// <summary>The fitted value at x.</summary>
    public double At(double x) => FormulaMath.Horner(Coefficients, x);
}
