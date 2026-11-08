using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>One function of the formula language, for autocomplete, validation and the reference panel.</summary>
public sealed record FunctionInfo(string Name, string Signature, string Description, int MinArgs, int MaxArgs, bool ListFirstArg);

/// <summary>
/// The function library of the formula language (guide §3 and §3.1). Every problem is returned as
/// <see cref="FormulaResult.Problem"/>; nothing escapes as an exception.
/// </summary>
public static class FormulaFunctions
{
    /// <summary>The message used whenever a result is infinite or undefined.</summary>
    internal const string NotANumber = "The result is not a number (division by zero?)";

    private const int Variadic = int.MaxValue;

    private sealed class FunctionProblem : Exception
    {
        public FunctionProblem(string message) : base(message) { }
    }

    public static IReadOnlyList<FunctionInfo> All { get; } = new List<FunctionInfo>
    {
        new("sqrt", "sqrt(a)", "square root", 1, 1, false),
        new("root", "root(n, a)", "nth root", 2, 2, false),
        new("abs", "abs(a)", "absolute value", 1, 1, false),
        new("floor", "floor(a)", "round down to a whole number", 1, 1, false),
        new("ceil", "ceil(a)", "round up to a whole number", 1, 1, false),
        new("round", "round(a, d)", "round to d decimals (0 to 15), halves away from zero", 2, 2, false),
        new("exp", "exp(a)", "e to the power a", 1, 1, false),
        new("ln", "ln(a)", "natural logarithm", 1, 1, false),
        new("log", "log(a)", "logarithm to base 10", 1, 1, false),
        new("max", "max(x) or max(a, b, …)", "largest of a list or of the arguments", 1, Variadic, true),
        new("min", "min(x) or min(a, b, …)", "smallest of a list or of the arguments", 1, Variadic, true),
        new("avg", "avg(x) or avg(a, b, …)", "average of a list or of the arguments", 1, Variadic, true),
        new("sd", "sd(x) or sd(a, b, …)", "sample standard deviation of a list or of the arguments", 1, Variadic, true),
        new("median", "median(x) or median(a, b, …)", "median of a list or of the arguments", 1, Variadic, true),
        new("count", "count(x)", "number of readings", 1, Variadic, true),
        new("percenterror", "percenterror(x, t)", "worst (reading − target) / target × 100, sign kept", 2, 2, true),
        new("deviation", "deviation(x, t)", "worst reading − target, sign kept", 2, 2, true),
        new("cov", "cov(x)", "sd ÷ mean of the readings", 1, 1, true),
        new("linearity", "linearity(x, t)", "(max − min) / (max + min) of reading ÷ target", 2, 2, true),
        new("worst", "worst(x)", "the value of largest magnitude, sign kept", 1, 1, true),
        new("interpolate", "interpolate(xs, ys, at)", "linear interpolation of ys against xs at at", 3, 3, true),
        new("halfvalue", "halfvalue(thickness, reading)",
            "thickness at which the reading falls to half of the unattenuated value, log-linear interpolation", 2, 2, true),
        new("linfit", "linfit(xs, ys)", "least-squares line; linfit(…)_1 slope, _2 intercept, _3 r²", 2, 2, true),
    };

    private static readonly Dictionary<string, FunctionInfo> ByName = All.ToDictionary(f => f.Name, StringComparer.Ordinal);

    public static IReadOnlyList<string> GreekSymbols { get; } = new[]
    {
        "alpha", "beta", "gamma", "delta", "epsilon", "zeta", "eta", "theta", "iota", "kappa", "lambda", "mu",
        "nu", "xi", "omicron", "pi", "rho", "sigma", "tau", "upsilon", "phi", "chi", "psi", "omega",
    };

    public static bool TryGet(string name, out FunctionInfo info)
    {
        if (name is not null && ByName.TryGetValue(name, out var found))
        {
            info = found;
            return true;
        }
        info = null!;
        return false;
    }

    /// <summary>The "Unknown function" message, with the nearest name (distance ≤ 2) as a suggestion.</summary>
    public static string UnknownFunctionMessage(string name)
    {
        var best = NearestName(name, All.Select(f => f.Name));
        return best is not null
            ? $"Unknown function \"{name}\" — did you mean \"{best}\"?"
            : $"Unknown function \"{name}\"";
    }

    /// <summary>
    /// The candidate closest to <paramref name="name"/> by edit distance, when it is within
    /// min(2, length / 2) edits; otherwise null. Shared by every "did you mean" suggestion.
    /// </summary>
    internal static string? NearestName(string name, IEnumerable<string> candidates)
    {
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var candidate in candidates)
        {
            var d = Levenshtein(name, candidate);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = candidate;
            }
        }
        return best is not null && bestDistance <= Math.Min(2, name.Length / 2) ? best : null;
    }

    public static FormulaResult Invoke(string name, IReadOnlyList<FormulaValue> args) => InvokeNamed(name, args, null);

    /// <summary>
    /// Like <see cref="Invoke"/>; <paramref name="inputNames"/> holds, per argument, the input id when the
    /// argument was a direct input reference (used to name the input in "needs at least 2 readings").
    /// </summary>
    internal static FormulaResult InvokeNamed(string name, IReadOnlyList<FormulaValue> args, IReadOnlyList<string?>? inputNames)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        if (!TryGet(name, out var info))
            return Fail(UnknownFunctionMessage(name));
        if (args.Count < info.MinArgs || args.Count > info.MaxArgs)
            return Fail(ArityMessage(info));
        try
        {
            var value = Compute(info.Name, args, inputNames);
            if (value is NumberValue n && !double.IsFinite(n.Value))
                return Fail(NotANumber);
            return new FormulaResult(value, null);
        }
        catch (FunctionProblem p)
        {
            return Fail(p.Message);
        }
    }

    private static FormulaResult Fail(string problem) => new(null, problem);

    private static string ArityMessage(FunctionInfo info)
    {
        if (info.MaxArgs == Variadic)
            return $"\"{info.Name}\" needs at least {info.MinArgs.ToString(CultureInfo.InvariantCulture)} " +
                   (info.MinArgs == 1 ? "argument" : "arguments");
        var n = info.MinArgs.ToString(CultureInfo.InvariantCulture);
        return $"\"{info.Name}\" needs {n} {(info.MinArgs == 1 ? "argument" : "arguments")}";
    }

    // ------------------------------------------------------------------ the functions

    private static FormulaValue Compute(string name, IReadOnlyList<FormulaValue> args, IReadOnlyList<string?>? names)
    {
        switch (name)
        {
            case "sqrt":
            {
                var a = Scalar(args[0], name);
                if (a < 0) throw new FunctionProblem(NotANumber);
                return Num(Math.Sqrt(a));
            }
            case "root":
            {
                var n = Scalar(args[0], name);
                var a = Scalar(args[1], name);
                if (n == 0) throw new FunctionProblem(NotANumber);
                if (a >= 0) return Num(Math.Pow(a, 1.0 / n));
                var isOddWhole = n == Math.Floor(n) && Math.Abs(n % 2) == 1;
                if (!isOddWhole) throw new FunctionProblem(NotANumber);
                return Num(-Math.Pow(-a, 1.0 / n));
            }
            case "abs": return Num(Math.Abs(Scalar(args[0], name)));
            case "floor": return Num(Math.Floor(Scalar(args[0], name)));
            case "ceil": return Num(Math.Ceiling(Scalar(args[0], name)));
            case "round":
            {
                var a = Scalar(args[0], name);
                var d = Scalar(args[1], name);
                if (d != Math.Floor(d) || d < 0 || d > 15)
                    throw new FunctionProblem("\"round\" needs a whole number of decimals from 0 to 15");
                return Num(Math.Round(a, (int)d, MidpointRounding.AwayFromZero));
            }
            case "exp": return Num(Math.Exp(Scalar(args[0], name)));
            case "ln":
            {
                var a = Scalar(args[0], name);
                if (a <= 0) throw new FunctionProblem(NotANumber);
                return Num(Math.Log(a));
            }
            case "log":
            {
                var a = Scalar(args[0], name);
                if (a <= 0) throw new FunctionProblem(NotANumber);
                return Num(Math.Log10(a));
            }
            case "max": return Num(NonEmpty(Flatten(args, name), name).Max());
            case "min": return Num(NonEmpty(Flatten(args, name), name).Min());
            case "avg": return Num(Mean(NonEmpty(Flatten(args, name), name)));
            case "count": return Num(Flatten(args, name).Count);
            case "median":
            {
                var sorted = NonEmpty(Flatten(args, name), name).OrderBy(x => x).ToArray();
                var mid = sorted.Length / 2;
                return Num(sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0);
            }
            case "sd":
                return Num(Sd(AtLeastTwo(Flatten(args, name), name, args.Count == 1 ? NameAt(names, 0) : null)));
            case "cov":
            {
                var r = AtLeastTwo(Flatten(args, name), name, NameAt(names, 0));
                var mean = Mean(r);
                if (mean == 0) throw new FunctionProblem(NotANumber);
                return Num(Sd(r) / mean);
            }
            case "worst":
            {
                var r = NonEmpty(Flatten(args[0], name), name);
                var worst = r[0];
                for (var k = 1; k < r.Count; k++)
                {
                    if (Math.Abs(r[k]) > Math.Abs(worst)) worst = r[k];
                }
                return Num(worst);
            }
            case "percenterror":
            {
                var r = NonEmpty(Flatten(args[0], name), name);
                var t = Targets(args[1], r.Count, name);
                var worst = 0.0;
                for (var k = 0; k < r.Count; k++)
                {
                    if (t[k] == 0) throw new FunctionProblem("\"percenterror\" needs a non-zero target");
                    var error = (r[k] - t[k]) / t[k] * 100;
                    if (k == 0 || Math.Abs(error) > Math.Abs(worst)) worst = error;
                }
                return Num(worst);
            }
            case "deviation":
            {
                var r = NonEmpty(Flatten(args[0], name), name);
                var t = Targets(args[1], r.Count, name);
                var worst = 0.0;
                for (var k = 0; k < r.Count; k++)
                {
                    var difference = r[k] - t[k];
                    if (k == 0 || Math.Abs(difference) > Math.Abs(worst)) worst = difference;
                }
                return Num(worst);
            }
            case "linearity":
            {
                var r = Flatten(args[0], name);
                if (r.Count < 2) throw new FunctionProblem("linearity needs at least 2 values");
                var t = Targets(args[1], r.Count, name);
                if (t.Any(x => x <= 0)) throw new FunctionProblem("\"linearity\" needs positive targets");
                var perUnit = r.Select((x, k) => x / t[k]).ToList();
                var max = perUnit.Max();
                var min = perUnit.Min();
                return Num(max + min == 0 ? 0 : (max - min) / (max + min));
            }
            case "interpolate": return Num(Interpolate(args, name));
            case "halfvalue": return Num(HalfValue(args, name));
            case "linfit": return LinFit(args, name, names);
            default:
                throw new FunctionProblem(UnknownFunctionMessage(name));
        }
    }

    private static double Interpolate(IReadOnlyList<FormulaValue> args, string name)
    {
        var xs = Flatten(args[0], name);
        var ys = Flatten(args[1], name);
        var at = Scalar(args[2], name);
        if (xs.Count != ys.Count)
            throw new FunctionProblem("\"interpolate\" needs as many y values as x values");
        if (xs.Count < 2)
            throw new FunctionProblem("\"interpolate\" needs at least 2 points");

        for (var k = 0; k < xs.Count; k++)
        {
            if (xs[k] == at) return ys[k];
        }
        for (var k = 0; k + 1 < xs.Count; k++)
        {
            var x0 = xs[k];
            var x1 = xs[k + 1];
            if (at > Math.Min(x0, x1) && at < Math.Max(x0, x1))
                return ys[k] + (ys[k + 1] - ys[k]) * (at - x0) / (x1 - x0);
        }
        throw new FunctionProblem(
            $"\"interpolate\" cannot go outside the range {xs.Min().ToString(CultureInfo.InvariantCulture)} " +
            $"to {xs.Max().ToString(CultureInfo.InvariantCulture)} (asked for {at.ToString(CultureInfo.InvariantCulture)})");
    }

    private static double HalfValue(IReadOnlyList<FormulaValue> args, string name)
    {
        var thickness = Flatten(args[0], name);
        var reading = Flatten(args[1], name);
        if (thickness.Count != reading.Count)
            throw new FunctionProblem("\"halfvalue\" needs as many readings as thicknesses");
        if (thickness.Count < 2)
            throw new FunctionProblem("\"halfvalue\" needs at least 2 points");
        if (reading[0] <= 0)
            throw new FunctionProblem("\"halfvalue\" needs a positive first reading");

        var target = reading[0] / 2;
        for (var k = 0; k + 1 < reading.Count; k++)
        {
            var r0 = reading[k];
            var r1 = reading[k + 1];
            if (r0 < target || r1 > target) continue;
            if (r1 == target) return thickness[k + 1];
            if (r0 == target) return thickness[k];
            // r0 > target > r1
            double fraction;
            if (r1 > 0)
                fraction = (Math.Log(target) - Math.Log(r0)) / (Math.Log(r1) - Math.Log(r0));
            else
                fraction = (target - r0) / (r1 - r0);
            return thickness[k] + fraction * (thickness[k + 1] - thickness[k]);
        }
        throw new FunctionProblem("\"halfvalue\" never reaches half of the first reading within the readings given");
    }

    private static FormulaValue LinFit(IReadOnlyList<FormulaValue> args, string name, IReadOnlyList<string?>? names)
    {
        var xs = Flatten(args[0], name);
        var ys = Flatten(args[1], name);
        if (xs.Count != ys.Count)
            throw new FunctionProblem("\"linfit\" needs as many y values as x values");
        AtLeastTwo(xs, name, NameAt(names, 0));

        var meanX = Mean(xs);
        var meanY = Mean(ys);
        double sxx = 0, sxy = 0, syy = 0;
        for (var k = 0; k < xs.Count; k++)
        {
            var dx = xs[k] - meanX;
            var dy = ys[k] - meanY;
            sxx += dx * dx;
            sxy += dx * dy;
            syy += dy * dy;
        }
        if (sxx == 0) throw new FunctionProblem("\"linfit\" needs x values that are not all the same");
        var slope = sxy / sxx;
        var intercept = meanY - slope * meanX;
        var r2 = syy == 0 ? 1.0 : sxy * sxy / (sxx * syy);
        if (!double.IsFinite(slope) || !double.IsFinite(intercept) || !double.IsFinite(r2))
            throw new FunctionProblem(NotANumber);
        return new ListValue(new[] { slope, intercept, r2 });
    }

    // ------------------------------------------------------------------ helpers

    private static string? NameAt(IReadOnlyList<string?>? names, int index) =>
        names is not null && index < names.Count ? names[index] : null;

    private static FormulaValue Num(double value) => new NumberValue(value);

    private static double Mean(IReadOnlyList<double> r) => r.Sum() / r.Count;

    private static double Sd(IReadOnlyList<double> r)
    {
        var mean = Mean(r);
        var sumSq = 0.0;
        foreach (var x in r) sumSq += (x - mean) * (x - mean);
        return Math.Sqrt(sumSq / (r.Count - 1));
    }

    private static IReadOnlyList<double> NonEmpty(IReadOnlyList<double> values, string name)
    {
        if (values.Count == 0)
            throw new FunctionProblem($"\"{name}\" needs at least one value");
        return values;
    }

    private static IReadOnlyList<double> AtLeastTwo(IReadOnlyList<double> values, string name, string? inputName)
    {
        if (values.Count < 2)
        {
            throw new FunctionProblem(inputName is not null
                ? $"\"{inputName}\" needs at least 2 readings for {name}"
                : $"{name} needs at least 2 values");
        }
        return values;
    }

    private static double Scalar(FormulaValue value, string name)
    {
        switch (value)
        {
            case NumberValue n:
                return n.Value;
            case ListValue { Values.Count: 1 } l:
                return l.Values[0];
            case ListValue:
                throw new FunctionProblem($"\"{name}\" needs a single number, not a list of readings");
            case BoolValue:
                throw new FunctionProblem($"\"{name}\" cannot use a true/false value as a number");
            default:
                throw new FunctionProblem($"\"{name}\" cannot use text as a number");
        }
    }

    private static List<double> Flatten(FormulaValue value, string name)
    {
        var result = new List<double>();
        AddValues(result, value, name);
        return result;
    }

    private static List<double> Flatten(IReadOnlyList<FormulaValue> args, string name)
    {
        var result = new List<double>();
        foreach (var a in args) AddValues(result, a, name);
        return result;
    }

    private static void AddValues(List<double> into, FormulaValue value, string name)
    {
        switch (value)
        {
            case NumberValue n:
                into.Add(n.Value);
                break;
            case ListValue l:
                into.AddRange(l.Values);
                break;
            case BoolValue:
                throw new FunctionProblem($"\"{name}\" cannot use a true/false value as a number");
            default:
                throw new FunctionProblem($"\"{name}\" cannot use text as a number");
        }
    }

    /// <summary>A target given as one number (for every reading) or as a list aligned with the readings.</summary>
    private static IReadOnlyList<double> Targets(FormulaValue value, int count, string name)
    {
        var t = Flatten(value, name);
        if (t.Count == count) return t;
        if (t.Count == 1) return Enumerable.Repeat(t[0], count).ToList();
        throw new FunctionProblem($"\"{name}\" needs one target or one target per reading");
    }

    private static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
