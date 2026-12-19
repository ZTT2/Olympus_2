using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>A meter's waveform export read into samples: time (ms), tube voltage (kV) and, when the export has it, the dose rate (its own unit).</summary>
public sealed record KvWaveform(IReadOnlyList<double> TimeMs, IReadOnlyList<double> Kv, IReadOnlyList<double>? DoseRate, string? DoseRateUnit,
    IReadOnlyList<string> Warnings)
{
    public int Count => TimeMs.Count;
    public bool HasDoseRate => DoseRate is not null;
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
/// optionally a dose-rate column, found by header; the time in ms or s) and measures the curve:
/// <list type="bullet">
/// <item>Exposure time: between the first and last crossing of 50 % of the peak dose rate (the convention of non-invasive meters and of
/// IEC 60601-2-54's irradiation time); without a dose rate, of 75 % of the peak kV (kV waveforms rise and fall faster than the
/// output does), and the basis is said.</item>
/// <item>Plateau: the samples between the 75 % kV crossings, less the first and last 10 % of that span (the rise and the tail).</item>
/// <item>Ripple: (kV<sub>max</sub> − kV<sub>min</sub>) ÷ kV<sub>max</sub> × 100 over the plateau, the percentage ripple of IEC 60788
/// (rm-36-17); spikes are left out first so that one arc does not read as ripple.</item>
/// <item>Rise time: from 10 % to 90 % of the plateau's mean kV on the leading edge, interpolated between samples (IEEE Std 181-2011's
/// transition duration).</item>
/// <item>Spikes and dropouts: on the plateau, a sample more than <see cref="SpikePercent"/> % above the median of its 7 neighbours, or
/// below half the plateau's mean (a dropout).</item>
/// </list>
/// </summary>
public static class KvWaveforms
{
    public const double SpikePercent = 10;

    private static readonly string[] TimeHeaders = ["time", "t", "times", "timems", "times(s)", "ms", "s"];
    private static readonly string[] KvHeaders = ["kv", "kvp", "voltage", "tubevoltage", "u"];
    private static readonly string[] RateHeaders = ["doserate", "rate", "airkermarate", "kermarate", "dose", "output", "exposurerate"];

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
        double timeScale = UnitIn(timeHeader) is "s" or "sec" ? 1000 : UnitIn(timeHeader) is "us" or "µs" ? 0.001 : 1;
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
        // a file in seconds without a unit in its header: a whole exposure under 10 "ms" means seconds
        if (timeScale == 1 && UnitIn(timeHeader) is null && t[^1] - t[0] < 10) { for (var i = 0; i < t.Count; i++) t[i] *= 1000; }
        return new KvWaveform(t, k, r, rateUnit, warnings);
    }

    private static (int Time, int Kv, int Rate) Columns(string line)
    {
        var cells = MeterImport.Split(line, MeterImport.DetectDelimiter(line)).Select(c => Key(c)).ToList();
        int Find(string[] names) => cells.FindIndex(c => names.Contains(c) || names.Any(n => n.Length > 2 && c.StartsWith(n, StringComparison.Ordinal)));
        return (Find(TimeHeaders), Find(KvHeaders), Find(RateHeaders));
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
        var peak = kv.Max();
        if (!(peak > 0)) return new WaveformMeasures(0, null, null, null, null, "no exposure", null, null, []);
        var (on, off) = Crossings(t, kv, 0.75 * peak);
        string basis;
        double? exposure;
        if (wave.DoseRate is { } rate && rate.Max() > 0)
        {
            var (ron, roff) = Crossings(t, rate, 0.5 * rate.Max());
            exposure = ron is { } a && roff is { } b ? b - a : null;
            basis = "50 % of the peak dose rate";
        }
        else
        {
            exposure = on is { } a && off is { } b ? b - a : null;
            basis = "75 % of the peak kV (no dose rate in the file)";
        }

        if (on is not { } start || off is not { } end || end <= start)
            return new WaveformMeasures(peak, null, null, null, exposure, basis, null, null, []);
        double trim = 0.1 * (end - start), p0 = start + trim, p1 = end - trim;
        var plateau = Enumerable.Range(0, t.Count).Where(i => t[i] >= p0 && t[i] <= p1).ToList();
        if (plateau.Count < 3) return new WaveformMeasures(peak, null, null, null, exposure, basis, p0, p1, []);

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
        double? rise = Crossings(t, kv, 0.9 * mean).On is { } t90 && Crossings(t, kv, 0.1 * mean).On is { } t10 && t90 >= t10 ? t90 - t10 : null;
        return new WaveformMeasures(peak, mean, ripple, rise, exposure, basis, p0, p1, events);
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
