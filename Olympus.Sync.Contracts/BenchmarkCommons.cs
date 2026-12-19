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
/// One test of a model in the commons, as one practice reads it: always from the other practices' values only. <see cref="Enough"/> false:
/// only "not enough data", with no counts. True: the latest year that meets every rule, how many units and other practices that is, and
/// either the deciles (10th to 90th percentile, <see cref="BenchmarkCommons.DecileUnits"/> units or more) or, for a smaller cell, only the
/// quartiles (25th, 50th, 75th).
/// </summary>
public sealed record CommonsBenchmark(string TestId, string ResultUnit, bool Enough, int? Year = null, int? Units = null, int? Practices = null,
    double[]? Deciles = null, double[]? Quartiles = null)
{
    /// <summary>The cuts to place a value against: the deciles, else the quartiles, else none.</summary>
    public double[]? Cuts => Deciles ?? Quartiles;
}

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

    /// <summary>…and no practice holding more than this share of its values (dominance), and this many units again from everyone but the largest.</summary>
    public const double MaxPracticeShare = 0.5;

    /// <summary>Below this many units a shown cell gives only its quartiles, not its deciles.</summary>
    public const int DecileUnits = 20;

    /// <summary>No value may be larger than this in magnitude.</summary>
    public const double MaxMagnitude = 1e6;

    /// <summary>Once other practices have a cell, a value more than this many times their median (in magnitude) is dropped.</summary>
    public const double MaxTimesMedian = 100;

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
            if (g.Values is null || g.Values.Length == 0 || g.Values.Length > MaxValuesPerGroup || g.Values.Any(v => !double.IsFinite(v) || Math.Abs(v) > MaxMagnitude))
                return "invalid_values";
        }

        return null;
    }

    /// <summary>The deciles (10th … 90th percentile, linear between the sorted values); fewer than 2 values give none.</summary>
    public static double[] Deciles(IEnumerable<double> values) => Cuts([values.ToArray()], 9, equalPractices: false);

    /// <summary>
    /// <paramref name="count"/> evenly spaced cuts (9: deciles, 3: quartiles, 1: the median) of the practices' values, at 3 significant
    /// figures. With <paramref name="equalPractices"/> every practice weighs the same however many values it sent, so one practice cannot
    /// move the cuts by sending more; otherwise every value weighs the same. Linear between the values; fewer than 2 values give none.
    /// </summary>
    public static double[] Cuts(IEnumerable<double[]> perPractice, int count, bool equalPractices = true)
    {
        var points = perPractice.Select(p => p.Where(double.IsFinite).ToArray()).Where(p => p.Length > 0)
            .SelectMany(p => p.Select(v => (Value: v, Weight: equalPractices ? 1.0 / p.Length : 1.0)))
            .OrderBy(p => p.Value).ToArray();
        if (points.Length < 2) return Array.Empty<double>();
        // Each value sits at the middle of its weight, scaled so the first is at 0 and the last at 1 (equal weights: rank / (n - 1)).
        var at = new double[points.Length];
        var sum = 0.0;
        for (var i = 0; i < points.Length; i++)
        {
            at[i] = sum + points[i].Weight / 2;
            sum += points[i].Weight;
        }

        double first = at[0], span = at[^1] - at[0];
        var cuts = new double[count];
        for (var c = 0; c < count; c++)
        {
            var target = first + (c + 1.0) / (count + 1) * span;
            var high = 1;
            while (high < at.Length - 1 && at[high] < target) high++;
            var low = high - 1;
            var share = at[high] == at[low] ? 0 : Math.Clamp((target - at[low]) / (at[high] - at[low]), 0, 1);
            cuts[c] = Round3(points[low].Value + (points[high].Value - points[low].Value) * share);
        }

        return cuts;
    }

    /// <summary>The practices' equal-weight median, or null with no values (one value: itself).</summary>
    public static double? Median(IEnumerable<double[]> perPractice)
    {
        var lists = perPractice.Where(p => p.Length > 0).ToList();
        if (lists.Count == 0) return null;
        return lists.Sum(p => p.Length) == 1 ? lists[0][0] : Cuts(lists, 1)[0];
    }

    /// <summary>Whether a value is plausible beside the other practices' <paramref name="median"/> (null: nothing to compare with yet).</summary>
    public static bool Plausible(double value, double? median) =>
        median is not { } m || m == 0 || Math.Abs(value) <= MaxTimesMedian * Math.Abs(m);

    /// <summary>
    /// Whether a cell may be shown: enough practices and units, no practice holding more than half the values, and enough units again from
    /// everyone but the largest. <paramref name="valuesPerPractice"/>: how many values each practice (the reader never among them) sent to the cell.
    /// </summary>
    public static bool MayShow(IReadOnlyCollection<int> valuesPerPractice)
    {
        if (valuesPerPractice.Count < MinimumPractices) return false;
        var units = valuesPerPractice.Sum();
        var largest = valuesPerPractice.Max();
        return units >= MinimumUnits && largest <= units * MaxPracticeShare && units - largest >= MinimumUnits;
    }

    /// <summary>
    /// Roughly what share of the cell's units have a lower value, 0 to 100, from evenly spaced cuts (9 deciles or 3 quartiles): linear
    /// between cuts, the middle of the tied cuts when the value equals some, 50 when every cut is equal, and half the first cut's share below
    /// it (5 for deciles) or above the last (95). Null without cuts.
    /// </summary>
    public static int? Percentile(IReadOnlyList<double>? cuts, double value)
    {
        if (cuts is not { Count: 9 or 3 } || !double.IsFinite(value)) return null;
        var n = cuts.Count;
        var step = 100.0 / (n + 1);
        if (cuts[0] == cuts[n - 1]) return 50;
        var tied = Enumerable.Range(0, n).Where(i => cuts[i] == value).ToList();
        if (tied.Count > 0) return (int)Math.Round((tied[0] + 1 + tied[^1] + 1) * step / 2);
        if (value < cuts[0]) return (int)Math.Floor(step / 2);
        if (value > cuts[n - 1]) return (int)Math.Ceiling(100 - step / 2);
        for (var i = 1; i < n; i++)
        {
            if (value > cuts[i]) continue;
            var share = (value - cuts[i - 1]) / (cuts[i] - cuts[i - 1]);
            return (int)Math.Round((i + share) * step);
        }

        return (int)Math.Ceiling(100 - step / 2);
    }

    /// <summary>
    /// "Higher than about 40 % of 23 units at 6 other practices, 2025"; below the first cut "fewer than 10 %" (quartiles: 25 %), above the
    /// last "more than 90 %" (75 %). <paramref name="cuts"/>: how many cuts the percentile came from.
    /// </summary>
    public static string PlaceText(int percentile, int units, int practices, int year, int cuts = 9)
    {
        var first = (int)Math.Round(100.0 / (cuts + 1));
        var share = percentile < first ? $"fewer than {first.ToString(CultureInfo.InvariantCulture)} %"
            : percentile > 100 - first ? $"more than {(100 - first).ToString(CultureInfo.InvariantCulture)} %"
            : $"about {percentile.ToString(CultureInfo.InvariantCulture)} %";
        return $"Higher than {share} of {units} units at {practices} other practices, {year.ToString(CultureInfo.InvariantCulture)}";
    }
}
