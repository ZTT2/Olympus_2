using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus.Sync.Contracts;

/// <summary>
/// One model's values of one test in one year, as a practice sends them to the benchmark commons (B3.34): the yearly mean of each unit,
/// sorted, with nothing that says which unit, site or person they came from.
/// </summary>
public sealed record CommonsGroup(string Modality, string Manufacturer, string Model, string TestId, int Year, double[] Values);

/// <summary>A practice's whole contribution. <see cref="PracticeKey"/> is a one-way hash, the same on every computer of the practice.</summary>
public sealed record CommonsContribution(string PracticeKey, IReadOnlyList<CommonsGroup> Groups);

/// <summary>
/// One test of a model across the commons: how many practices and units sent it, and the 21 cut points (0th, 5th … 100th percentile) only
/// once <see cref="BenchmarkCommons.MinimumPractices"/> practices have; null before that.
/// </summary>
public sealed record CommonsBenchmark(string TestId, int Practices, int Units, double[]? Cuts);

public sealed record CommonsBenchmarks(IReadOnlyList<CommonsBenchmark> Tests);

/// <summary>
/// The benchmark commons (glossary: Benchmark commons, B3.34): an opt-in pool of anonymised results by make and model across practices,
/// kept on a sync service that turns it on. Rules both sides share.
/// </summary>
public static class BenchmarkCommons
{
    public const string ContributePath = "/commons/contribute";
    public const string BenchmarksPath = "/commons/benchmarks";

    /// <summary>The header that carries the commons key; a service with no key set answers 404 to both paths.</summary>
    public const string KeyHeader = "X-Commons-Key";

    /// <summary>k-anonymity: a percentile is shown only when this many practices sent the model's test.</summary>
    public const int MinimumPractices = 5;

    /// <summary>The cut points of a distribution: every 5th percentile, 0 to 100.</summary>
    public const int CutCount = 21;

    public const int MaxGroups = 5000, MaxValuesPerGroup = 500, MaxTextLength = 80;

    /// <summary>A model key that ignores case and spacing ("GE HealthCare" = "ge  healthcare").</summary>
    public static string Norm(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>Why a contribution is refused, or null. Every text is short, every value finite, the year plausible.</summary>
    public static string? Problem(CommonsContribution? c, int thisYear)
    {
        if (c is null || string.IsNullOrWhiteSpace(c.PracticeKey) || c.PracticeKey.Length != 64 || !c.PracticeKey.All(Uri.IsHexDigit))
            return "invalid_practice";
        if (c.Groups is null || c.Groups.Count > MaxGroups) return "too_many_groups";
        foreach (var g in c.Groups)
        {
            if (g is null) return "invalid_group";
            if (new[] { g.Modality, g.Manufacturer, g.Model, g.TestId }.Any(t => string.IsNullOrWhiteSpace(t) || t.Length > MaxTextLength))
                return "invalid_group";
            if (g.Year < 1990 || g.Year > thisYear) return "invalid_year";
            if (g.Values is null || g.Values.Length == 0 || g.Values.Length > MaxValuesPerGroup || g.Values.Any(v => !double.IsFinite(v)))
                return "invalid_values";
        }

        return null;
    }

    /// <summary>The <see cref="CutCount"/> cut points of the values (linear between the sorted values); empty values give none.</summary>
    public static double[] Cuts(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).OrderBy(v => v).ToArray();
        if (sorted.Length == 0) return Array.Empty<double>();
        var cuts = new double[CutCount];
        for (var i = 0; i < CutCount; i++)
        {
            var at = i / (double)(CutCount - 1) * (sorted.Length - 1);
            var low = (int)Math.Floor(at);
            var high = Math.Min(low + 1, sorted.Length - 1);
            cuts[i] = sorted[low] + (sorted[high] - sorted[low]) * (at - low);
        }

        return cuts;
    }

    /// <summary>Where a value falls among the cut points, 0 to 100 (rounded); null without cut points.</summary>
    public static int? Percentile(IReadOnlyList<double>? cuts, double value)
    {
        if (cuts is not { Count: CutCount } || !double.IsFinite(value)) return null;
        if (value <= cuts[0]) return 0;
        if (value >= cuts[^1]) return 100;
        for (var i = 1; i < cuts.Count; i++)
        {
            if (value > cuts[i]) continue;
            var span = cuts[i] - cuts[i - 1];
            var share = span <= 0 ? 1 : (value - cuts[i - 1]) / span;
            return (int)Math.Round((i - 1 + share) * 100.0 / (CutCount - 1));
        }

        return 100;
    }
}
