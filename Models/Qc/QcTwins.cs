using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>
/// A unit's QC trend beside an annual test result that has a QC twin (QC.15): the twin check, its values over the year before the
/// test (oldest first), their spread, how many were out of limit and any drift (<see cref="TrendStatistics"/>, shared block 6).
/// </summary>
public sealed record QcTwinTrend(string CheckName, string? Units, DateTime From, DateTime To, IReadOnlyList<double> Values, int FailCount,
    TrendSpread? Spread, TrendDrift? Drift)
{
    /// <summary>The most points the sparkline draws: more values are averaged in runs.</summary>
    public const int MaxPoints = 52;

    /// <summary>The values for the sparkline, averaged in equal runs down to <see cref="MaxPoints"/>.</summary>
    public IReadOnlyList<double> Points => QcTwins.Thin(Values, MaxPoints);

    /// <summary>"Daily QC: Water phantom: mean CT number · 238 values in 12 months · mean 0.8 HU (SD 0.6) · 2 out of limit · drifting up".</summary>
    public string Text
    {
        get
        {
            var units = Units.NullIfBlank() is { } u ? $" {u}" : string.Empty;
            var parts = new List<string> { $"QC: {CheckName}", $"{Values.Count.Plural("value")} {From:yyyy-MM-dd} to {To:yyyy-MM-dd}" };
            if (Spread is { } s) parts.Add($"mean {s.Mean.ToString("0.##", CultureInfo.CurrentCulture)}{units} (SD {s.Sd.ToString("0.##", CultureInfo.CurrentCulture)})");
            parts.Add(FailCount == 0 ? "none out of limit" : $"{FailCount} out of limit");
            if (Drift is { } d) parts.Add(d.Up ? "drifting up" : "drifting down");
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// QC twins (QC.15): an annual test whose result a routine QC check also measures (water CT number, noise, uniformity, artifacts,
/// centre frequency, phantom scores, energy peak). A test and a check are twins when both names fall in the same group of key words;
/// the first group that matches a name wins, so "Uniformity (water)" is uniformity, not the water CT number. The testing dialog shows
/// the twin's trend over the year before the test beside the result (an option, on by default).
/// </summary>
public static class QcTwins
{
    /// <summary>How far back the QC values beside a test go.</summary>
    public const int Months = 12;

    /// <summary>The fewest values worth a trend.</summary>
    public const int MinValues = 3;

    // Each group: its key, then its alternatives, each a set of words that must all be in the name (lower case).
    private static readonly (string Key, string[][] Any)[] Groups =
    {
        ("uniformity", new[] { new[] { "uniformity" } }),
        ("noise", new[] { new[] { "noise" } }),
        ("artifacts", new[] { new[] { "artifact" }, new[] { "artefact" } }),
        ("water", new[] { new[] { "water", "ct number" }, new[] { "water", "hu" }, new[] { "water", "mean" }, new[] { "water", "accuracy" } }),
        ("frequency", new[] { new[] { "centre frequency" }, new[] { "center frequency" }, new[] { "resonance frequency" } }),
        ("transmitter", new[] { new[] { "transmitter" }, new[] { "transmit gain" } }),
        ("diameter", new[] { new[] { "diameter" }, new[] { "geometric accuracy" } }),
        ("fibers", new[] { new[] { "fiber" }, new[] { "fibre" } }),
        ("specks", new[] { new[] { "speck" } }),
        ("masses", new[] { new[] { "masses" } }),
        ("energy", new[] { new[] { "energy peak" }, new[] { "photopeak" }, new[] { "energy window" } }),
    };

    /// <summary>The twin group of a test or check name, or null when it has none.</summary>
    public static string? GroupOf(string? name)
    {
        var text = $" {(name ?? string.Empty).Norm()} ";
        foreach (var (key, any) in Groups)
            if (any.Any(words => words.All(w => text.Contains(w, StringComparison.Ordinal)))) return key;
        return null;
    }

    /// <summary>The check that is the twin of a test named <paramref name="testName"/>: active checks first, then by name; null when none.</summary>
    public static QcCheck? TwinOf(string testName, IReadOnlyList<QcCheck> checks)
    {
        if (GroupOf(testName) is not { } group) return null;
        return checks.Where(c => GroupOf(c.Name) == group).OrderByDescending(c => c.Active).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    /// <summary>The trend of <paramref name="check"/> from its records (any order) between <paramref name="from"/> and <paramref name="to"/>; null with too few values.</summary>
    public static QcTwinTrend? Trend(QcCheck check, IEnumerable<QcRecord> records, DateTime from, DateTime to)
    {
        var inRange = records.Where(r => r.Value is not null && r.Performed.Date >= from.Date && r.Performed.Date <= to.Date)
            .OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        if (inRange.Count < MinValues) return null;
        var values = inRange.Select(r => r.Value!.Value).ToList();
        var lastFailed = inRange[^1].Status == QualityControl.Fail;
        return new QcTwinTrend(check.Name, check.Units, from.Date, to.Date, values, inRange.Count(r => r.Status == QualityControl.Fail),
            TrendStatistics.Spread(values), TrendStatistics.Drift(values, check.LowLimit, check.HighLimit, lastFailed));
    }

    /// <summary>
    /// The QC trend beside each test of a unit's session (keyed by the test's key), over the <see cref="Months"/> months up to
    /// <paramref name="testDate"/>: two reads (the unit's checks, then the twins' records in the period).
    /// </summary>
    public static Dictionary<string, QcTwinTrend> For(int unitId, IEnumerable<(string Key, string Name)> tests, DateTime testDate)
    {
        var result = new Dictionary<string, QcTwinTrend>(StringComparer.Ordinal);
        var checks = QualityControl.ChecksFor(unitId, includeRetired: true);
        if (checks.Count == 0) return result;
        var twins = tests.Select(t => (t.Key, Check: TwinOf(t.Name, checks))).Where(t => t.Check?.Id is not null).ToList();
        if (twins.Count == 0) return result;
        var to = testDate.Date;
        var from = to.AddMonths(-Months);
        var ids = string.Join(",", twins.Select(t => t.Check!.Id!.Value).Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var records = Db.Query($"""
                                SELECT ID, CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes FROM QcRecords
                                WHERE CheckID IN ({ids}) AND PerformedDate >= $from AND PerformedDate <= $to
                                """,
                r => new QcRecord(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Date(3) ?? DateTime.MinValue, r.Str(4), r.Real(5), r.Str(6) ?? QualityControl.Recorded, r.Str(7)),
                ("$from", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$to", to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .ToLookup(r => r.CheckId);
        foreach (var (key, check) in twins)
            if (Trend(check!, records[check!.Id!.Value], from, to) is { } trend) result[key] = trend;
        return result;
    }

    /// <summary>The values averaged in equal runs down to <paramref name="max"/> points (as they are when there are no more).</summary>
    public static IReadOnlyList<double> Thin(IReadOnlyList<double> values, int max)
    {
        if (values.Count <= max || max < 1) return values;
        var points = new List<double>(max);
        for (var i = 0; i < max; i++)
        {
            var start = (int)((long)i * values.Count / max);
            var end = (int)((long)(i + 1) * values.Count / max);
            var sum = 0.0;
            for (var j = start; j < end; j++) sum += values[j];
            points.Add(sum / (end - start));
        }

        return points;
    }
}
