using System;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// The numeric comparisons <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c>, <c>=</c> and <c>!=</c> under each <see cref="FormulaRuleSet"/>
/// (WP-69, A07-05). The original rules are kept exactly as they were, because signed test sessions are shown with them.
/// </summary>
public static class FormulaComparison
{
    /// <summary>The relative part of the revised tolerance: 1e-9 of the larger magnitude.</summary>
    public const double Relative = 1e-9;

    /// <summary>The absolute part of the revised tolerance, so values next to zero can be equal.</summary>
    public const double Absolute = 1e-12;

    /// <summary>True when <c>l op r</c> holds; <paramref name="op"/> is one of the six comparison operators.</summary>
    public static bool Compare(string op, double l, double r, FormulaRuleSet rules) =>
        rules == FormulaRuleSet.Original ? Original(op, l, r) : Revised(op, l, r);

    /// <summary>
    /// The revised rules: <c>a = b</c> when |a − b| ≤ 1e-9 × max(|a|, |b|) + 1e-12; every other comparison follows from that one
    /// equality (<c>a &lt; b</c> only when they are not equal and a &lt; b; <c>a &lt;= b</c> when equal or less). For finite values only:
    /// <see cref="Compare"/> compares an infinity or NaN exactly.
    /// </summary>
    public static bool Equal(double a, double b) => Math.Abs(a - b) <= Relative * Math.Max(Math.Abs(a), Math.Abs(b)) + Absolute;

    /// <summary>The revised rules; an operand that is not finite (an infinity or NaN) is compared exactly, as IEEE 754 does (WP-69 review F4).</summary>
    private static bool Revised(string op, double l, double r)
    {
        if (!double.IsFinite(l) || !double.IsFinite(r)) return Exact(op, l, r);
        var equal = Equal(l, r);
        return op switch
        {
            "=" => equal,
            "!=" => !equal,
            "<" => !equal && l < r,
            ">" => !equal && l > r,
            "<=" => equal || l < r,
            ">=" => equal || l > r,
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a comparison operator")
        };
    }

    /// <summary>Exact IEEE 754 comparison: an infinity equals itself; NaN is equal to nothing, so only <c>!=</c> holds for it.</summary>
    private static bool Exact(string op, double l, double r) => op switch
    {
        "<" => l < r,
        ">" => l > r,
        "<=" => l <= r,
        ">=" => l >= r,
        "=" => l == r,
        "!=" => l != r,
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a comparison operator")
    };

    /// <summary>The original rules: <c>=</c> and <c>!=</c> within 1e-9 × max(1, |a|, |b|); <c>&lt;</c> and <c>&gt;</c> exact; <c>&lt;=</c> and <c>&gt;=</c> within an absolute 1e-9.</summary>
    private static bool Original(string op, double l, double r) => op switch
    {
        "<" => l < r,
        ">" => l > r,
        "<=" => l <= r + FormulaEvaluator.Tolerance,
        ">=" => l >= r - FormulaEvaluator.Tolerance,
        "=" => OriginalEqual(l, r),
        "!=" => !OriginalEqual(l, r),
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, "Not a comparison operator")
    };

    private static bool OriginalEqual(double a, double b) =>
        Math.Abs(a - b) <= FormulaEvaluator.Tolerance * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
}
