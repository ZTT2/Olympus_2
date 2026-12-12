using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>What a saved run showed at one moment (SMD.04): the vitals from the trend, the rhythm and the events so far.</summary>
public sealed record ReplayFrame(
    double Seconds,
    int HeartRate,
    int Systolic,
    int Diastolic,
    int SpO2,
    int RespiratoryRate,
    int EtCo2,
    double Temperature,
    string Rhythm,
    IReadOnlyList<SimEvent> RecentEvents)
{
    public string BloodPressureText => $"{Systolic}/{Diastolic}";
    public string TemperatureText => Temperature.ToString("0.0", CultureInfo.CurrentCulture);
}

/// <summary>
/// Plays a saved run back (SMD.04, pure): the trend sample at or before a moment (the trend is one sample a second) and the
/// newest events up to it. Nothing is simulated again; the replay shows what was recorded.
/// </summary>
public static class SimRunReplay
{
    public const int RecentCount = 8;

    public static readonly IReadOnlyList<int> Speeds = [1, 4, 16];

    /// <summary>The frame at <paramref name="seconds"/>; null when the run has no trend.</summary>
    public static ReplayFrame? At(SimRunRecord run, double seconds)
    {
        var trend = run.Trend;
        if (trend.Count == 0) return null;
        var i = Index(trend.T, seconds);
        var rhythm = Enum.TryParse<CardiacRhythm>(trend.Rhythm.ElementAtOrDefault(i), out var r) ? CardiacRhythms.Info(r).Name : string.Empty;
        var events = run.Events.Where(e => e.Seconds <= seconds).Reverse().Take(RecentCount).ToList();
        return new ReplayFrame(seconds, trend.Hr[i], trend.Sys[i], trend.Dia[i], trend.SpO2[i], trend.Rr[i],
            trend.EtCo2.ElementAtOrDefault(i), trend.Temp.ElementAtOrDefault(i), rhythm, events);
    }

    /// <summary>The run's length for the scrub bar: the stored duration, else the last sample or event.</summary>
    public static double Length(SimRunRecord run) => Math.Max(run.DurationSeconds,
        Math.Max(run.Trend.T.LastOrDefault(), run.Events.Count == 0 ? 0 : run.Events.Max(e => e.Seconds)));

    // The last sample at or before the moment (binary search; the trend is in time order).
    private static int Index(List<double> t, double seconds)
    {
        var i = t.BinarySearch(seconds);
        if (i < 0) i = ~i - 1;
        return Math.Clamp(i, 0, t.Count - 1);
    }
}
