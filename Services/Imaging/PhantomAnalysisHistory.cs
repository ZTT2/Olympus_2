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

    private static DateTime DateOf(ImageSeries s) => s.AcquisitionDate ?? s.CreatedAt;
}
