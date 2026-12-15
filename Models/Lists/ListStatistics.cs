using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Lists;

/// <summary>One figure of the statistics bar: its label ("Mean"), its text as shown, and the number it copies.</summary>
public sealed record ListStatistic(string Label, string Text)
{
    /// <summary>"Mean 12.4", the text a click copies.</summary>
    public string CopyText => $"{Label} {Text}";
}

/// <summary>The figures of the numbers in a selection (QOL Q4): n, mean, SD (sample, n-1), CV, min, max and range.</summary>
public sealed record ListStatistics(int Count, double Mean, double StandardDeviation, double? CoefficientOfVariation, double Min, double Max)
{
    /// <summary>The statistics bar is shown from this many numbers on.</summary>
    public const int MinimumCount = 2;

    public double Range => Max - Min;

    /// <summary>
    /// The figures of the numbers among <paramref name="cells"/>; text that is not a number is ignored. Null for fewer than two numbers.
    /// </summary>
    public static ListStatistics? Of(IEnumerable<string?> cells)
    {
        var values = new List<double>();
        foreach (var cell in cells)
            if (TryParse(cell, out var value))
                values.Add(value);
        return Of(values);
    }

    public static ListStatistics? Of(IReadOnlyCollection<double> values)
    {
        if (values.Count < MinimumCount) return null;
        var spread = TrendStatistics.Spread(values);
        if (spread is null) return null;
        // CV is the SD as a share of the mean's size; it has no meaning for a mean of zero.
        double? cv = Math.Abs(spread.Mean) > 1e-12 ? spread.Sd / Math.Abs(spread.Mean) * 100 : null;
        return new ListStatistics(values.Count, spread.Mean, spread.Sd, cv, values.Min(), values.Max());
    }

    /// <summary>
    /// True when <paramref name="text"/> is a number: plain digits with a sign or a decimal point or comma, a trailing % or a
    /// unit-free value; a date, a word or a value with a unit is not.
    /// </summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim().TrimEnd('%').Trim();
        if (trimmed.Length == 0 || !(char.IsDigit(trimmed[0]) || (trimmed.Length > 1 && "+-.,".Contains(trimmed[0]) && trimmed.Skip(1).Any(char.IsDigit))))
            return false;
        // A value such as 2026-12-15 or 10:30 is a date or a time, not a number to add up.
        if (trimmed.Count(c => c is '-' or ':' or '/') > (trimmed[0] is '-' or '+' ? 1 : 0) && !trimmed.Contains('e', StringComparison.OrdinalIgnoreCase))
            return false;
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value)) return true;
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && double.IsFinite(value);
    }

    /// <summary>The bar's figures in order: n, Mean, SD, CV, Min, Max, Range. Numbers show with up to four decimals.</summary>
    public IReadOnlyList<ListStatistic> Figures()
    {
        var figures = new List<ListStatistic>
        {
            new("n", Count.ToString(CultureInfo.CurrentCulture)),
            new("Mean", Format(Mean)),
            new("SD", Format(StandardDeviation))
        };
        if (CoefficientOfVariation is { } cv) figures.Add(new ListStatistic("CV", Format(cv) + "%"));
        figures.Add(new ListStatistic("Min", Format(Min)));
        figures.Add(new ListStatistic("Max", Format(Max)));
        figures.Add(new ListStatistic("Range", Format(Range)));
        return figures;
    }

    private static string Format(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.CurrentCulture);
}
