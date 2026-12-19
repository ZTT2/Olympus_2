using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus.Sync.Contracts;

/// <summary>
/// One model's values of one test in one full year, as a practice sends them to the benchmark commons (B3.34): one value per unit (its mean
/// that year, 3 significant figures), sorted, with nothing that says which unit, site or person it came from.
/// </summary>
public sealed record CommonsGroup(string Modality, string Manufacturer, string Model, string TestId, string ResultUnit, int Year, double[] Values);

/// <summary>A practice's whole contribution. The practice is the one whose commons key signs the request; nothing in the body names it.</summary>
public sealed record CommonsContribution(IReadOnlyList<CommonsGroup> Groups);

/// <summary>
/// One test of a model in the commons. <see cref="Enough"/> false: only "not enough data", with no counts. True: the deciles (10th to 90th
/// percentile) of the latest year that meets every rule, how many units and practices that is, and the year.
/// </summary>
public sealed record CommonsBenchmark(string TestId, string ResultUnit, bool Enough, int? Year = null, int? Units = null, int? Practices = null,
    double[]? Deciles = null);

public sealed record CommonsBenchmarks(IReadOnlyList<CommonsBenchmark>? Tests);

/// <summary>The commons operator's answer when it enrols a practice: its id and its key, shown once.</summary>
public sealed record CommonsEnrolment(string PracticeId, string Key);

public sealed record CommonsEnrolRequest(string? Name);

/// <summary>
/// The benchmark commons (glossary: Benchmark commons, B3.34): an opt-in pool of anonymised results by make and model across practices,
/// kept on a sync service that turns it on. Rules both sides share.
/// </summary>
public static class BenchmarkCommons
{
    public const string ContributePath = "/commons/contribute";
    public const string BenchmarksPath = "/commons/benchmarks";
    public const string PracticesPath = "/commons/practices";

    /// <summary>The header that carries a practice's commons key.</summary>
    public const string KeyHeader = "X-Commons-Key";

    /// <summary>The header that carries the operator's key (enrol and revoke practices only).</summary>
    public const string AdminKeyHeader = "X-Commons-Admin-Key";

    /// <summary>A cell (model, test, result unit, year) is shown only with this many practices…</summary>
    public const int MinimumPractices = 5;

    /// <summary>…and this many units…</summary>
    public const int MinimumUnits = 10;

    /// <summary>…and no practice holding more than this share of its values (dominance).</summary>
    public const double MaxPracticeShare = 0.5;

    public const int MaxGroups = 2000, MaxValuesPerGroup = 300, MaxTextLength = 80, MaxResultUnitLength = 20;

    /// <summary>A key that ignores case and spacing ("GE HealthCare" = "ge  healthcare").</summary>
    public static string Norm(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>A value rounded to 3 significant figures.</summary>
    public static double Round3(double value)
    {
        if (value == 0 || !double.IsFinite(value)) return value;
        var digits = 2 - (int)Math.Floor(Math.Log10(Math.Abs(value)));
        return digits >= 0 ? Math.Round(value, Math.Min(digits, 15)) : Math.Round(value / Math.Pow(10, -digits)) * Math.Pow(10, -digits);
    }

    /// <summary>Why a contribution is refused, or null. Texts short, values finite, the year a full year before <paramref name="thisYear"/>.</summary>
    public static string? Problem(CommonsContribution? c, int thisYear)
    {
        if (c?.Groups is null || c.Groups.Count > MaxGroups) return "too_many_groups";
        foreach (var g in c.Groups)
        {
            if (g is null) return "invalid_group";
            if (new[] { g.Modality, g.Manufacturer, g.Model, g.TestId }.Any(t => string.IsNullOrWhiteSpace(t) || t.Length > MaxTextLength)
                || g.ResultUnit is null || g.ResultUnit.Length > MaxResultUnitLength)
                return "invalid_group";
            if (g.Year < 1990 || g.Year >= thisYear) return "invalid_year";
            if (g.Values is null || g.Values.Length == 0 || g.Values.Length > MaxValuesPerGroup || g.Values.Any(v => !double.IsFinite(v)))
                return "invalid_values";
        }

        return null;
    }

    /// <summary>The deciles (10th … 90th percentile, linear between the sorted values); fewer than 2 values give none.</summary>
    public static double[] Deciles(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).OrderBy(v => v).ToArray();
        if (sorted.Length < 2) return Array.Empty<double>();
        var cuts = new double[9];
        for (var i = 0; i < 9; i++)
        {
            var at = (i + 1) / 10.0 * (sorted.Length - 1);
            var low = (int)Math.Floor(at);
            var high = Math.Min(low + 1, sorted.Length - 1);
            cuts[i] = Round3(sorted[low] + (sorted[high] - sorted[low]) * (at - low));
        }

        return cuts;
    }

    /// <summary>
    /// Whether a cell may be shown: enough practices and units, and no practice holding more than half the values.
    /// <paramref name="valuesPerPractice"/>: how many values each practice sent to the cell.
    /// </summary>
    public static bool MayShow(IReadOnlyCollection<int> valuesPerPractice)
    {
        var units = valuesPerPractice.Sum();
        return valuesPerPractice.Count >= MinimumPractices && units >= MinimumUnits && valuesPerPractice.Max() <= units * MaxPracticeShare;
    }

    /// <summary>
    /// Roughly what share of the cell's units have a lower value, 0 to 100, from the deciles: linear between deciles, the middle of the
    /// tied deciles when the value equals some, 50 when every decile is equal, 5 below the 10th and 95 above the 90th. Null without deciles.
    /// </summary>
    public static int? Percentile(IReadOnlyList<double>? deciles, double value)
    {
        if (deciles is not { Count: 9 } || !double.IsFinite(value)) return null;
        if (deciles[0] == deciles[8]) return 50;
        var tied = Enumerable.Range(0, 9).Where(i => deciles[i] == value).ToList();
        if (tied.Count > 0) return (int)Math.Round((tied[0] + 1 + tied[^1] + 1) * 5.0);
        if (value < deciles[0]) return 5;
        if (value > deciles[8]) return 95;
        for (var i = 1; i < 9; i++)
        {
            if (value > deciles[i]) continue;
            var share = (value - deciles[i - 1]) / (deciles[i] - deciles[i - 1]);
            return (int)Math.Round((i + share) * 10);
        }

        return 95;
    }

    /// <summary>"higher than about 40 % of 23 units at 6 practices (yours included), 2025"; the ends say "fewer than 10 %" / "more than 90 %".</summary>
    public static string PlaceText(int percentile, int units, int practices, int year)
    {
        var share = percentile switch
        {
            <= 5 => "fewer than 10 %",
            >= 95 => "more than 90 %",
            _ => $"about {percentile.ToString(CultureInfo.InvariantCulture)} %"
        };
        return $"Higher than {share} of {units} units at {practices} practices (yours included), {year.ToString(CultureInfo.InvariantCulture)}";
    }
}
