using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>A meter's waveform export read into samples: time (ms), tube voltage (kV) and, when the export has it, the dose rate (its own unit).</summary>
/// <see cref="TimeUnit"/> is the unit the file's time column was read in ("ms", "s" or "µs"); <see cref="TimeUnitAssumed"/>: the header did
/// not say, so it was guessed (the viewer lets the user change it, <see cref="WithTimeUnit"/>).
public sealed record KvWaveform(IReadOnlyList<double> TimeMs, IReadOnlyList<double> Kv, IReadOnlyList<double>? DoseRate, string? DoseRateUnit,
    IReadOnlyList<string> Warnings, string TimeUnit = "ms", bool TimeUnitAssumed = false)
{
    public int Count => TimeMs.Count;
    public bool HasDoseRate => DoseRate is not null;

    /// <summary>The same samples with the time column read in <paramref name="unit"/> ("ms", "s" or "µs") instead.</summary>
    public KvWaveform WithTimeUnit(string unit)
    {
        var scale = KvWaveforms.MsPer(unit) / KvWaveforms.MsPer(TimeUnit);
        return this with { TimeMs = TimeMs.Select(t => t * scale).ToList(), TimeUnit = unit, TimeUnitAssumed = false };
    }
}

/// <summary>A narrow excursion on the kV curve (an arcing spike or a dropout) at a time.</summary>
public sealed record WaveformEvent(double TimeMs, double Kv, bool IsSpike)
{
    public string Text => (IsSpike ? "Spike" : "Dropout") + " at " + TimeMs.ToString("0.#", CultureInfo.CurrentCulture) + " ms";
}

/// <summary>
/// What the kV waveform viewer measures on a curve (B3.26): the plateau's mean and highest kV, the ripple, the rise time, the exposure
/// time and what it was measured on, and the spikes and dropouts. A value that cannot be measured is null.
/// </summary>
public sealed record WaveformMeasures(double PeakKv, double? MeanKv, double? RipplePercent, double? RiseTimeMs, double? ExposureTimeMs,
    string ExposureBasis, double? PlateauStartMs, double? PlateauEndMs, IReadOnlyList<WaveformEvent> Events)
{
    private static readonly CultureInfo C = CultureInfo.CurrentCulture;

    public string MeanText => MeanKv is { } v ? v.ToString("0.0", C) + " kV" : "—";
    public string PeakText => PeakKv.ToString("0.0", C) + " kV";
    public string RippleText => RipplePercent is { } v ? v.ToString("0.0", C) + " %" : "—";
    public string RiseText => RiseTimeMs is { } v ? v.ToString("0.0#", C) + " ms" : "—";
    public string ExposureText => ExposureTimeMs is { } v ? v.ToString("0.0", C) + " ms" : "—";
    public string EventsText => Events.Count == 0 ? "No spike or dropout" : string.Join(" · ", Events.Select(e => e.Text));
}

/// <summary>
/// The kV waveform viewer's reader and measures (B3.26, b2 #13). Reads a meter's waveform export (CSV: a time column, a kV column and
/// optionally a dose-rate column, found by a header that says rate or a per-time unit; the time in ms, s or µs, assumed ms when the
/// header does not say) and measures the curve:
/// <list type="bullet">
/// <item>Peaks: the levels below are fractions of a robust peak, the median of the top tenth of the exposure's samples
/// (<see cref="RobustTop"/>), so one arc or a noisy sample does not move them; Peak kV is the highest plateau sample once spikes are
/// left out.</item>
/// <item>Exposure time: between the first and last crossing of 50 % of the peak dose rate (the convention of non-invasive meters and of
/// IEC 60601-2-54's irradiation time); without a dose rate, of 75 % of the peak kV (kV waveforms rise and fall faster than the
/// output does), and the basis is said.</item>
/// <item>Plateau: the samples between the 75 % kV crossings, less the first and last 10 % of that span (the rise and the tail).</item>
/// <item>Ripple: (kV<sub>max</sub> − kV<sub>min</sub>) ÷ kV<sub>max</sub> × 100 over the plateau, the percentage ripple of IEC 60788
/// (rm-36-17); spikes are left out first so that one arc does not read as ripple.</item>
/// <item>Rise time: from 10 % to 90 % of the plateau's mean kV on the leading edge, interpolated between samples (IEEE Std 181-2011's
/// transition duration); none when the record starts above 10 % (the rise was not recorded).</item>
/// <item>Spikes and dropouts: on the plateau, a sample more than <see cref="SpikePercent"/> % above the median of its 7 neighbours, or
/// below half the plateau's mean (a dropout).</item>
/// </list>
/// </summary>
public static class KvWaveforms
{
    public const double SpikePercent = 10;

    /// <summary>The time units the viewer offers.</summary>
    public static IReadOnlyList<string> TimeUnits { get; } = ["ms", "s", "µs"];

    private static readonly string[] TimeHeaders = ["time", "t", "times", "timems", "ms", "s", "seconds", "milliseconds"];
    private static readonly string[] KvHeaders = ["kv", "kvp", "voltage", "tubevoltage", "u"];

    /// <summary>Milliseconds in one <paramref name="unit"/> of time.</summary>
    public static double MsPer(string unit) => unit switch
    {
        "s" => 1000,
        "µs" => 0.001,
        _ => 1
    };

    /// <summary>"ms", "s" or "µs" for a unit written in a header ("seconds", "msec", "us"), or null.</summary>
    internal static string? TimeUnitOf(string? unit) => unit?.Trim().ToLowerInvariant() switch
    {
        "s" or "sec" or "secs" or "second" or "seconds" => "s",
        "ms" or "msec" or "millisecond" or "milliseconds" => "ms",
        "us" or "µs" or "μs" or "microsecond" or "microseconds" => "µs",
        _ => null
    };

    /// <summary>A dose-rate column: its header says rate, or its unit is per time ("Dose (µGy/s)"); a plain "Dose" is not a rate.</summary>
    private static bool IsRateHeader(string header)
    {
        var key = Key(header);
        if (key.Length == 0 || KvHeaders.Contains(key) || TimeHeaders.Contains(key)) return false;
        if (key.Contains("rate", StringComparison.Ordinal)) return true;
        return UnitIn(header) is { } unit && System.Text.RegularExpressions.Regex.IsMatch(unit, @"/\s*(s|sec|min|h|hr|ms)\b");
    }

    /// <summary>Reads the export; throws <see cref="FormatException"/> with a sentence for the user when it has no time or kV column.</summary>
    public static KvWaveform Parse(string text)
    {
        var lines = (text ?? string.Empty).TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        // the header is the first line with a time and a kV column (exports put a few lines of settings above it)
        var headerIndex = lines.FindIndex(l => Columns(l) is { Time: >= 0, Kv: >= 0 });
        if (headerIndex < 0) throw new FormatException("The file needs a time column and a kV column with headers (for example Time (ms), kV, Dose rate).");
        var delimiter = MeterImport.DetectDelimiter(lines[headerIndex]);
        var headers = MeterImport.Split(lines[headerIndex], delimiter);
        var (time, kv, rate) = Columns(lines[headerIndex]);
        var timeHeader = headers[time];
        // the unit in brackets, or the header itself ("ms", "Seconds"); none said: milliseconds, unless the samples say seconds (below)
        var said = TimeUnitOf(UnitIn(timeHeader)) ?? TimeUnitOf(Key(timeHeader) is "time" or "t" or "times" ? null : Key(timeHeader));
        var timeUnit = said ?? "ms";
        var timeScale = MsPer(timeUnit);
        string? rateUnit = rate >= 0 ? UnitIn(headers[rate]) : null;
        var warnings = new List<string>();
        var t = new List<double>();
        var k = new List<double>();
        var r = rate >= 0 ? new List<double>() : null;
        for (var i = headerIndex + 1; i < lines.Count; i++)
        {
            var cells = MeterImport.Split(lines[i], delimiter);
            if (Num(cells, time) is not { } tv || Num(cells, kv) is not { } kvv)
            {
                if (warnings.Count < 5) warnings.Add($"Line {i + 1} skipped: no number in the time or kV column.");
                continue;
            }
            t.Add(tv * timeScale);
            k.Add(kvv);
            r?.Add(Num(cells, rate) ?? 0);
        }

        if (t.Count < 10) throw new FormatException("The file has fewer than 10 samples: export the waveform, not the summary.");
        // a file in seconds without a unit in its header: a whole record under 10 "ms" means seconds
        if (said is null && t[^1] - t[0] < 10)
        {
            for (var i = 0; i < t.Count; i++) t[i] *= 1000;
            timeUnit = "s";
        }
        return new KvWaveform(t, k, r, rateUnit, warnings, timeUnit, said is null);
    }

    private static (int Time, int Kv, int Rate) Columns(string line)
    {
        var cells = MeterImport.Split(line, MeterImport.DetectDelimiter(line)).Select(c => Key(c)).ToList();
        int Find(string[] names) => cells.FindIndex(c => names.Contains(c) || names.Any(n => n.Length > 2 && c.StartsWith(n, StringComparison.Ordinal)));
        var raw = MeterImport.Split(line, MeterImport.DetectDelimiter(line));
        return (Find(TimeHeaders), Find(KvHeaders), raw.ToList().FindIndex(IsRateHeader));
    }

    /// <summary>The header without its bracketed unit, letters and digits only.</summary>
    private static string Key(string header)
    {
        var open = header.IndexOfAny(['(', '[']);
        var name = open > 0 ? header[..open] : header;
        return new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }

    private static string? UnitIn(string header)
    {
        var open = header.IndexOfAny(['(', '[']);
        var close = header.IndexOfAny([')', ']'], Math.Max(open, 0));
        return open >= 0 && close > open ? header[(open + 1)..close].Trim().ToLowerInvariant() : null;
    }

    private static double? Num(IReadOnlyList<string> cells, int index) =>
        index >= 0 && index < cells.Count && double.TryParse(cells[index].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>Measures <paramref name="wave"/> (see the class summary).</summary>
    public static WaveformMeasures Measure(KvWaveform wave)
    {
        ArgumentNullException.ThrowIfNull(wave);
        var t = wave.TimeMs;
        var kv = wave.Kv;
        // the levels the exposure is timed at come from a robust top (one arc or one noisy sample must not move them)
        var top = RobustTop(kv);
        if (!(top > 0)) return new WaveformMeasures(0, null, null, null, null, "no exposure", null, null, []);
        var (on, off) = Crossings(t, kv, 0.75 * top);
        string basis;
        double? exposure;
        if (wave.DoseRate is { } rate && RobustTop(rate) is var rateTop && rateTop > 0)
        {
            var (ron, roff) = Crossings(t, rate, 0.5 * rateTop);
            exposure = ron is { } a && roff is { } b ? b - a : null;
            basis = "50 % of the peak dose rate";
        }
        else
        {
            exposure = on is { } a && off is { } b ? b - a : null;
            basis = "75 % of the peak kV (no dose rate in the file)";
        }

        if (on is not { } start || off is not { } end || end <= start)
            return new WaveformMeasures(top, null, null, null, exposure, basis, null, null, []);
        double trim = 0.1 * (end - start), p0 = start + trim, p1 = end - trim;
        var plateau = Enumerable.Range(0, t.Count).Where(i => t[i] >= p0 && t[i] <= p1).ToList();
        if (plateau.Count < 3) return new WaveformMeasures(top, null, null, null, exposure, basis, p0, p1, []);

        var events = new List<WaveformEvent>();
        var spikes = new HashSet<int>();
        var plateauMean = plateau.Average(i => kv[i]);
        foreach (var i in plateau)
        {
            var neighbours = Enumerable.Range(i - 3, 7).Where(j => j != i && j >= 0 && j < kv.Count).Select(j => kv[j]).OrderBy(v => v).ToList();
            var median = neighbours[neighbours.Count / 2];
            if (kv[i] > median * (1 + SpikePercent / 100)) spikes.Add(i);
            else if (kv[i] < 0.5 * plateauMean) spikes.Add(i);
        }
        // one event per run of neighbouring samples, at its most extreme sample
        foreach (var run in Runs(spikes.OrderBy(i => i).ToList()))
        {
            var high = run.Where(i => kv[i] >= plateauMean).ToList();
            var at = high.Count > 0 ? high.MaxBy(i => kv[i]) : run.MinBy(i => kv[i]);
            events.Add(new WaveformEvent(t[at], kv[at], kv[at] >= plateauMean));
        }

        var clean = plateau.Where(i => !spikes.Contains(i)).Select(i => kv[i]).ToList();
        if (clean.Count < 3) clean = plateau.Select(i => kv[i]).ToList();
        double mean = clean.Average(), max = clean.Max(), min = clean.Min();
        var ripple = (max - min) / max * 100;
        // the rise only when the record shows it starting: a file that begins above 10 % has no rise to measure
        double? rise = RisingCrossing(t, kv, 0.1 * mean) is { } t10 && RisingCrossing(t, kv, 0.9 * mean) is { } t90 && t90 >= t10 ? t90 - t10 : null;
        return new WaveformMeasures(max, mean, ripple, rise, exposure, basis, p0, p1, events);
    }

    /// <summary>
    /// A peak no single sample can move: the median of the highest tenth of the samples above 10 % of the 99th percentile (the exposure's
    /// samples, however long the record is around them).
    /// </summary>
    public static double RobustTop(IReadOnlyList<double> y)
    {
        if (y.Count == 0) return 0;
        var sorted = y.Where(double.IsFinite).OrderBy(v => v).ToList();
        if (sorted.Count == 0) return 0;
        var p99 = sorted[(int)Math.Floor(0.99 * (sorted.Count - 1))];
        if (!(p99 > 0)) return 0;
        var on = sorted.Where(v => v >= 0.1 * p99).ToList();
        var decile = on.Skip((int)Math.Floor(0.9 * on.Count)).ToList();
        return decile[decile.Count / 2];
    }

    /// <summary>The first time <paramref name="y"/> rises through <paramref name="level"/> from below it, interpolated; null when it never does.</summary>
    internal static double? RisingCrossing(IReadOnlyList<double> t, IReadOnlyList<double> y, double level)
    {
        for (var i = 1; i < y.Count; i++)
            if (y[i - 1] < level && y[i] >= level) return Lerp(t[i - 1], t[i], y[i - 1], y[i], level);
        return null;
    }

    /// <summary>The first rising and the last falling crossing of <paramref name="level"/>, interpolated between samples.</summary>
    internal static (double? On, double? Off) Crossings(IReadOnlyList<double> t, IReadOnlyList<double> y, double level)
    {
        double? on = null, off = null;
        for (var i = 1; i < y.Count; i++)
        {
            if (on is null && y[i - 1] < level && y[i] >= level) on = Lerp(t[i - 1], t[i], y[i - 1], y[i], level);
            if (y[i - 1] >= level && y[i] < level) off = Lerp(t[i - 1], t[i], y[i - 1], y[i], level);
        }
        if (on is null && y.Count > 0 && y[0] >= level) on = t[0];
        if (on is not null && (off is null || off < on) && y[^1] >= level) off = t[^1];
        return (on, off);
    }

    private static double Lerp(double t0, double t1, double y0, double y1, double level) =>
        Math.Abs(y1 - y0) < 1e-12 ? t1 : t0 + (level - y0) / (y1 - y0) * (t1 - t0);

    private static IEnumerable<List<int>> Runs(List<int> sorted)
    {
        var run = new List<int>();
        foreach (var i in sorted)
        {
            if (run.Count > 0 && i != run[^1] + 1)
            {
                yield return run;
                run = new List<int>();
            }
            run.Add(i);
        }
        if (run.Count > 0) yield return run;
    }

    /// <summary>The summary written with an attached waveform ("81.2 kV mean · ripple 3.1 % · rise 1.4 ms · exposure 100.2 ms (50 % of …)").</summary>
    public static string Summary(WaveformMeasures m) =>
        $"kV waveform: mean {m.MeanText}, peak {m.PeakText}, ripple {m.RippleText}, rise {m.RiseText}, exposure {m.ExposureText} " +
        $"(at {m.ExposureBasis}). {m.EventsText}.";
}
