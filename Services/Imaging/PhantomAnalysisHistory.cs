using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Reads a saved series' result history (DCM.07): the phantom analyses kept beside the unit's other test series of the same scan
/// setting (<see cref="PhantomAnalysisStore"/>), made by the same analyzer and acquired before it, as <see cref="PhantomHistoryPoint"/>s.
/// Reads files: call it off the UI thread.
/// </summary>
public static class PhantomAnalysisHistory
{
    /// <summary>The earlier analyses of <paramref name="series"/>' unit and scan setting by <paramref name="analyzerId"/>, oldest first.</summary>
    public static IReadOnlyList<PhantomHistoryPoint> Read(ImageSeries series, string analyzerId)
    {
        ArgumentNullException.ThrowIfNull(series);
        return From(series, ImageSeriesManager.ForUnit(series.UnitId), analyzerId, PhantomAnalysisStore.Load);
    }

    /// <summary>
    /// The history from <paramref name="others"/> (the unit's series): test series of the same scan setting acquired before
    /// <paramref name="series"/> whose kept analysis (<paramref name="load"/>) is by <paramref name="analyzerId"/>; a value confirmed by
    /// eye wins over the measured one.
    /// </summary>
    public static IReadOnlyList<PhantomHistoryPoint> From(ImageSeries series, IEnumerable<ImageSeries> others, string analyzerId,
        Func<ImageSeries, StoredPhantomAnalysis?> load)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(load);
        var date = DateOf(series);
        var points = new List<PhantomHistoryPoint>();
        foreach (var other in others)
        {
            if (other.Id == series.Id || other.UnitId != series.UnitId || other.Kind != SeriesKinds.Test
                || !string.Equals(other.ScanSetting.Trim(), series.ScanSetting.Trim(), StringComparison.OrdinalIgnoreCase)
                || DateOf(other) >= date)
                continue;
            if (load(other) is not { } stored || stored.AnalyzerId != analyzerId) continue;
            var values = new Dictionary<string, double>(stored.Measured);
            foreach (var (test, value) in stored.Confirmed) values[test] = value;
            points.Add(new PhantomHistoryPoint(DateOf(other), values));
        }
        return points.OrderBy(p => p.Date).ToList();
    }

    /// <summary>
    /// The latest analysis by <paramref name="analyzerId"/> of each other unit of the same make and model as <paramref name="series"/>
    /// (its images' Manufacturer and Model), one point per unit (B4.02: compare a unit's AEC curve with its sister units). Empty when the
    /// series names no make or model. Reads files: call it off the UI thread.
    /// </summary>
    public static IReadOnlyList<PhantomHistoryPoint> SameModel(ImageSeries series, string analyzerId)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (string.IsNullOrWhiteSpace(series.Manufacturer) || string.IsNullOrWhiteSpace(series.Model)) return [];
        return LatestPerUnit(ImageSeriesManager.SameModelOtherUnits(series.UnitId, series.Manufacturer, series.Model), analyzerId, PhantomAnalysisStore.Load);
    }

    /// <summary>Of <paramref name="others"/>, the newest kept analysis by <paramref name="analyzerId"/> of each unit (a value confirmed by eye wins).</summary>
    public static IReadOnlyList<PhantomHistoryPoint> LatestPerUnit(IEnumerable<ImageSeries> others, string analyzerId, Func<ImageSeries, StoredPhantomAnalysis?> load)
    {
        ArgumentNullException.ThrowIfNull(others);
        ArgumentNullException.ThrowIfNull(load);
        var points = new List<PhantomHistoryPoint>();
        foreach (var unit in others.GroupBy(o => o.UnitId))
            foreach (var other in unit.OrderByDescending(DateOf))
            {
                if (load(other) is not { } stored || stored.AnalyzerId != analyzerId) continue;
                var values = new Dictionary<string, double>(stored.Measured);
                foreach (var (test, value) in stored.Confirmed) values[test] = value;
                points.Add(new PhantomHistoryPoint(DateOf(other), values));
                break;
            }
        return points;
    }

    /// <summary>
    /// The points whose <paramref name="keys"/> agree with <paramref name="current"/> within <paramref name="percent"/> % (B4.04: d′ trends
    /// only at the same CTDIvol); a point or a current value without a key is left out. No keys: every point.
    /// </summary>
    public static IReadOnlyList<PhantomHistoryPoint> Comparable(IReadOnlyList<PhantomHistoryPoint> points, IReadOnlyDictionary<string, double> current,
        IReadOnlyList<string> keys, double percent)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0) return points;
        return points.Where(p => keys.All(k => current.TryGetValue(k, out var c) && p.Values.TryGetValue(k, out var v)
                                                && Math.Abs(v - c) <= percent / 100.0 * Math.Max(Math.Abs(c), 1e-9))).ToList();
    }

    /// <summary>
    /// The newest analysis by <paramref name="analyzerId"/> kept with any of the unit's test series, with the series' date; null when
    /// there is none (B4.03 lays the unit's AEC curve over its patients). Reads files: call it off the UI thread.
    /// </summary>
    public static (StoredPhantomAnalysis Analysis, DateTime Date)? Newest(int unitId, string analyzerId)
    {
        foreach (var series in ImageSeriesManager.ForUnit(unitId).Where(s => s.Kind == SeriesKinds.Test).OrderByDescending(DateOf))
            if (PhantomAnalysisStore.Load(series) is { } stored && stored.AnalyzerId == analyzerId) return (stored, DateOf(series));
        return null;
    }

    private static DateTime DateOf(ImageSeries s) => s.AcquisitionDate ?? s.CreatedAt;
}
