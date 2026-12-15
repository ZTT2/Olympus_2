using System;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing;

/// <summary>How a suite test measures the scatter of repeated readings (Q57).</summary>
public enum ScatterKind
{
    /// <summary>The test does not judge scatter.</summary>
    None,
    /// <summary>The coefficient of variation (<c>{x.cov}</c>).</summary>
    CoefficientOfVariation,
    /// <summary>The standard deviation (<c>{x.sd}</c>).</summary>
    StandardDeviation,
    /// <summary>The range, largest minus smallest (<c>range({x})</c>, <c>{x.max} - {x.min}</c>).</summary>
    Range
}

/// <summary>
/// Q57: whether a test's own spread limit is broken by the repeats just entered. It uses the limit the test already has (a maximum on
/// a CV, a standard deviation or a range) and invents none. A test that does not judge scatter is never flagged. Pure.
/// </summary>
public static partial class RepeatScatter
{
    [GeneratedRegex(@"\.cov\b|\bcov\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Cov();

    [GeneratedRegex(@"\.sd\b|\bsd\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sd();

    [GeneratedRegex(@"\.range\b|\brange\(|\.max\}?\s*-\s*\{?[\w.]*\.min\b|\bmax\([^)]*\)\s*-\s*min\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Range();

    /// <summary>The kind of scatter the test's formula judges, or <see cref="ScatterKind.None"/>.</summary>
    public static ScatterKind KindOf(SuiteTest? test)
    {
        var formula = test?.Formula;
        if (test is null || test.Kind != SuiteTest.Numeric || string.IsNullOrWhiteSpace(formula) || test.IsInformational) return ScatterKind.None;
        // A test with more than one multi-reading input compares them: not a plain scatter test.
        if (test.Inputs.FindAll(i => i.IsMultiReading).Count != 1) return ScatterKind.None;
        if (Cov().IsMatch(formula)) return ScatterKind.CoefficientOfVariation;
        if (Sd().IsMatch(formula)) return ScatterKind.StandardDeviation;
        if (Range().IsMatch(formula)) return ScatterKind.Range;
        return ScatterKind.None;
    }

    /// <summary>
    /// True when the test judges scatter, has failed, and the failing side is its maximum (the spread is above what it allows).
    /// <paramref name="value"/> is the test's result, <paramref name="max"/> its evaluated maximum.
    /// </summary>
    public static bool IsTooWide(SuiteTest? test, string status, double? value, double? max) =>
        KindOf(test) != ScatterKind.None && status == TestStatus.Fail && value is { } v && max is { } m && v > m;

    /// <summary>"CV", "SD" or "range".</summary>
    public static string Word(ScatterKind kind) => kind switch
    {
        ScatterKind.CoefficientOfVariation => "CV",
        ScatterKind.StandardDeviation => "SD",
        ScatterKind.Range => "range",
        _ => ""
    };

    /// <summary>The message: "The repeats spread more than this test allows (CV 3.4 %, limit 2 %)."</summary>
    public static string Message(ScatterKind kind, string valueText, string limitText) =>
        $"The repeats spread more than this test allows ({Word(kind)} {valueText}, limit {limitText}).";
}
