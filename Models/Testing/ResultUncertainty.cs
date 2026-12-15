using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>One contribution to a result's uncertainty: where it comes from and its standard uncertainty in the result's unit.</summary>
public sealed record UncertaintyPart(string Source, double Standard);

/// <summary>
/// The measurement uncertainty of a result (Q40, glossary "Measurement uncertainty"): the instrument's calibration uncertainty and the spread
/// of the repeats, combined in quadrature and expanded with <see cref="Coverage"/>. It never changes the result or its status.
/// </summary>
public sealed record ResultUncertainty(double Expanded, double Coverage, IReadOnlyList<UncertaintyPart> Parts)
{
    /// <summary>Combines standard uncertainties in quadrature; null when they come to nothing.</summary>
    public static ResultUncertainty? Combine(IEnumerable<UncertaintyPart> parts, double coverage = CalibrationUncertainty.DefaultCoverage)
    {
        var list = parts.Where(p => double.IsFinite(p.Standard) && p.Standard > 0).ToList();
        var combined = Math.Sqrt(list.Sum(p => p.Standard * p.Standard));
        return combined > 1e-12 ? new ResultUncertainty(combined * coverage, coverage, list) : null;
    }

    /// <summary>
    /// A failing result whose distance outside its limit is not more than its uncertainty: the result may be inside the limit, so it is
    /// marginal. The status stays Fail.
    /// </summary>
    public static bool IsMarginalFail(string status, double? value, double? min, double? max, double? expanded) =>
        status == TestStatus.Fail && expanded is { } u && ResultMargin.Distance(value, min, max) is { } distance && distance <= 0 && -distance <= u;

    /// <summary>"± 1.2 kV (k=2)".</summary>
    public static string Format(double expanded, double coverage, string? unit) =>
        $"± {Number(expanded)}{(string.IsNullOrWhiteSpace(unit) ? string.Empty : " " + unit.Trim())} (k={coverage.ToString("0.##", CultureInfo.CurrentCulture)})";

    /// <summary>Two significant figures, never scientific ("1.2", "0.034", "15").</summary>
    internal static string Number(double value)
    {
        if (!(value > 0)) return "0";
        var decimals = Math.Clamp(1 - (int)Math.Floor(Math.Log10(value)), 0, 8);
        return Math.Round(value, decimals).ToString("F" + decimals, CultureInfo.CurrentCulture);
    }

    /// <summary>"1.2;2" (value;coverage), as stored with the result.</summary>
    public string ToStored() => $"{Expanded.ToString("R", CultureInfo.InvariantCulture)};{Coverage.ToString("R", CultureInfo.InvariantCulture)}";

    /// <summary>The stored text read back (without its parts), or null.</summary>
    public static ResultUncertainty? FromStored(string? text)
    {
        var parts = (text ?? string.Empty).Split(';');
        return parts.Length == 2
               && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var expanded) && expanded > 0 && double.IsFinite(expanded)
               && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var coverage) && coverage > 0 && double.IsFinite(coverage)
            ? new ResultUncertainty(expanded, coverage, Array.Empty<UncertaintyPart>())
            : null;
    }
}
