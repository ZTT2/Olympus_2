using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// One row of the Clinical image noise table (B4.06): the series of one unit with the same protocol, kernel and slice thickness (noise
/// depends on all three, so only like is compared with like), their count, the latest and median global noise level, the median kVp and
/// CTDIvol, and the early drift warning of the shared trend rule on the daily medians.
/// </summary>
public sealed record ClinicalNoiseRow(int UnitId, string UnitLabel, string Protocol, string? Kernel, double? ThicknessMm,
    IReadOnlyList<ClinicalNoiseSeries> Series, TrendDrift? Drift)
{
    public int Count => Series.Count;
    public ClinicalNoiseSeries Last => Series[^1];
    public double Median => DoseMonitoringStats.Percentile(Series.Select(s => s.NoiseHu).ToList(), 50) ?? 0;

    public string ReconText => string.Join(" · ", new[] { Kernel, ThicknessMm is { } t ? ClinicalNoiseTrends.Num(t) + " mm" : null }.Where(s => !string.IsNullOrEmpty(s)));
    public string CountText => Count.ToString(CultureInfo.CurrentCulture);
    public string LastText => $"{ClinicalNoiseTrends.Num(Last.NoiseHu)} ({Last.SeriesDate:yyyy-MM-dd})";
    public string MedianText => ClinicalNoiseTrends.Num(Median);

    public string KvpText => DoseMonitoringStats.Percentile(Series.Where(s => s.Kvp is not null).Select(s => s.Kvp!.Value).ToList(), 50) is { } k
        ? ClinicalNoiseTrends.Num(k) : "—";

    public string CtdivolText => DoseMonitoringStats.Percentile(Series.Where(s => s.CtdivolMgy is not null).Select(s => s.CtdivolMgy!.Value).ToList(), 50) is { } c
        ? ClinicalNoiseTrends.Num(c) : "—";

    /// <summary>"Drifting up", "Drifting down" or "Steady" (fewer than <see cref="ClinicalNoiseTrends.MinDays"/> days: "Too few days").</summary>
    public string DriftState => Drift is { } d ? (d.Up ? "Drifting up" : "Drifting down")
        : Series.Select(s => s.SeriesDate.Date).Distinct().Count() < ClinicalNoiseTrends.MinDays ? "Too few days" : "Steady";

    /// <summary>The status badge class of <see cref="DriftState"/>.</summary>
    public string DriftClass => Drift is null ? "Neutral" : "Warning";

    /// <summary>The drift in words (QcDrift's wording), or empty.</summary>
    public string DriftText => Drift is not { } d ? string.Empty : d.Kind switch
    {
        TrendDriftKind.RunMoving => $"{d.Run} days {(d.Up ? "rising" : "falling")}, all {(d.Up ? "above" : "below")} the mean of the days before ({ClinicalNoiseTrends.Num(d.Mean ?? 0)} HU); last {ClinicalNoiseTrends.Num(d.Last)} HU.",
        _ => $"{d.Run} days in a row {(d.Up ? "above" : "below")} the mean of the days before ({ClinicalNoiseTrends.Num(d.Mean ?? 0)} HU); last {ClinicalNoiseTrends.Num(d.Last)} HU.",
    };
}

/// <summary>The Clinical image noise table and trend (B4.06): pure, from the stored series.</summary>
public static class ClinicalNoiseTrends
{
    /// <summary>The days (daily medians) a row needs before drift is looked for: a baseline of five and a run of five.</summary>
    public const int MinDays = 2 * TrendStatistics.DefaultRun;

    /// <summary>One row per unit, protocol, kernel and slice thickness, most series first.</summary>
    public static List<ClinicalNoiseRow> Rows(IEnumerable<ClinicalNoiseSeries> series, Func<int, string> unitLabel) =>
        series.GroupBy(s => (s.UnitId, Protocol: s.Protocol ?? "(no protocol)", Kernel: s.Kernel ?? string.Empty, s.SliceThicknessMm))
            .Select(g =>
            {
                var list = g.OrderBy(s => s.SeriesDate).ThenBy(s => s.Id).ToList();
                return new ClinicalNoiseRow(g.Key.UnitId, unitLabel(g.Key.UnitId), g.Key.Protocol, g.Key.Kernel.Length == 0 ? null : g.Key.Kernel,
                    g.Key.SliceThicknessMm, list, Drift(list));
            })
            .OrderByDescending(r => r.Count).ThenBy(r => r.UnitLabel, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Protocol, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The daily medians of a row's noise, oldest first.</summary>
    public static List<(DateTime Day, double Noise)> DailyMedians(IEnumerable<ClinicalNoiseSeries> series) =>
        series.GroupBy(s => s.SeriesDate.Date).OrderBy(g => g.Key)
            .Select(g => (g.Key, DoseMonitoringStats.Percentile(g.Select(s => s.NoiseHu).ToList(), 50)!.Value)).ToList();

    /// <summary>
    /// The shared drift rule (<see cref="TrendStatistics.Drift"/>) on the daily medians: the last five days all on one side of the mean of
    /// the days before. One value per day, so a busy day does not outweigh a quiet one; no limits (there is no published tolerance).
    /// </summary>
    public static TrendDrift? Drift(IReadOnlyList<ClinicalNoiseSeries> series)
    {
        var days = DailyMedians(series);
        return days.Count < MinDays ? null : TrendStatistics.Drift(days.Select(d => d.Noise).ToList(), null, null);
    }

    /// <summary>The row's trend: every series as a dot and the daily median as a line, against days since the first series.</summary>
    public static XyChart? Chart(ClinicalNoiseRow row)
    {
        if (row.Count == 0) return null;
        var first = row.Series[0].SeriesDate.Date;
        double Day(DateTime d) => (d.Date - first).TotalDays;
        var series = new List<XySeries>
        {
            new("Series", row.Series.Select(s => (Day(s.SeriesDate), s.NoiseHu)).ToList(), XyStyle.Dots),
        };
        var days = DailyMedians(row.Series);
        if (days.Count >= 2) series.Add(new XySeries("Daily median", days.Select(d => (Day(d.Day), d.Noise)).ToList(), XyStyle.Line));
        var title = $"{row.UnitLabel} · {row.Protocol}" + (row.ReconText.Length > 0 ? $" · {row.ReconText}" : string.Empty);
        return new XyChart(title, $"Days since {first:yyyy-MM-dd}", "Global noise level (HU)", series, row.Median,
            $"Median {Num(row.Median)} HU", row.DriftText);
    }

    internal static string Num(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.CurrentCulture);
}
