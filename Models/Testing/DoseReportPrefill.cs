using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Models.Testing;

/// <summary>One value of a dose report that can fill a reading: its key, what it is, the number and unit.</summary>
public sealed record DoseReportValue(string Key, string Label, double Value, string Unit);

/// <summary>A reading box a dose report value could go into: where it is, its words for matching, and what is typed there now.</summary>
public sealed record PrefillTarget(string Key, string Label, string Words, string? Typed);

/// <summary>
/// Prefill from a dose report (TST.13): the values a CT dose structured report or a mammography RDSR holds (read by the Dosimetry
/// <see cref="Dosimetry"/> parser, <c>RdsrReader</c>), the reading each one most likely goes into (matched by the input's id and label),
/// and the difference with what was already typed. Pure.
/// </summary>
public static class DoseReportPrefill
{
    public const string Ctdivol = "ctdivol", Dlp = "dlp", Kvp = "kvp", Ssde = "ssde", Phantom = "phantom", AirKerma = "airkerma", Kap = "kap";

    /// <summary>Words that make a reading the console's (displayed) value rather than a measured one.</summary>
    private static readonly string[] DisplayedWords = ["display", "console", "indicated", "scanner", "reported", "dicom", "rdsr", "nominal", "set"];

    private static readonly Dictionary<string, string[]> KeyWords = new()
    {
        [Ctdivol] = ["ctdivol", "ctdi"], [Dlp] = ["dlp"], [Kvp] = ["kvp", "kv"], [Ssde] = ["ssde"], [Phantom] = ["phantom"],
        [AirKerma] = ["airkerma", "kerma", "esak", "ak"], [Kap] = ["kap", "dap"],
    };

    /// <summary>The values of the report's main scan (CT) or its totals (projection), with units.</summary>
    public static IReadOnlyList<DoseReportValue> Values(RdsrStudy study)
    {
        var values = new List<DoseReportValue>();
        var main = study.Main;
        void Add(string key, string label, double? value, string unit) { if (value is { } v && double.IsFinite(v)) values.Add(new(key, label, v, unit)); }
        Add(Ctdivol, "CTDIvol (main scan)", main?.CtdivolMgy ?? study.PeakCtdivolMgy, "mGy");
        Add(Dlp, "DLP (whole study)", study.TotalDlpMgyCm, "mGy·cm");
        Add(Kvp, "kVp (main scan)", main?.Kvp, "kV");
        Add(Ssde, "SSDE (main scan)", main?.SsdeMgy, "mGy");
        Add(Phantom, "CTDI phantom", main?.PhantomCm, "cm");
        Add(AirKerma, "Air kerma (total)", study.AirKermaTotalMgy, "mGy");
        Add(Kap, "Kerma-area product (total)", study.KapTotalGyCm2, "Gy·cm²");
        return values;
    }

    /// <summary>
    /// The target that best fits <paramref name="value"/>: its words name the value, and a displayed (console) reading wins over a measured
    /// one; null when nothing names it.
    /// </summary>
    public static PrefillTarget? BestTarget(DoseReportValue value, IEnumerable<PrefillTarget> targets) =>
        targets.Select(t => (Target: t, Score: Score(value.Key, t.Words)))
            .Where(s => s.Score > 0)
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Target.Typed is null ? 0 : 1)
            .Select(s => s.Target)
            .FirstOrDefault();

    private static int Score(string key, string words)
    {
        var w = Normalise(words);
        if (!KeyWords[key].Any(k => Contains(w, k))) return 0;
        // "kv" inside "kvp" counts once; a measured value ("measured CTDIvol") is a weaker fit than a displayed one.
        var score = 10;
        if (DisplayedWords.Any(d => w.Contains(d, StringComparison.Ordinal))) score += 5;
        if (w.Contains("measured", StringComparison.Ordinal)) score -= 4;
        return score;
    }

    private static bool Contains(string words, string key) =>
        words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(word => word == key || (key.Length > 2 && word.StartsWith(key, StringComparison.Ordinal)));

    private static string Normalise(string text) =>
        new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());

    /// <summary>"Typed 12.1, report 12.4 (+2.5 %)", "Empty, report 12.4", or "Same as typed".</summary>
    public static string Diff(string? typed, double report, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var reportText = report.ToString("0.###", culture);
        if (string.IsNullOrWhiteSpace(typed)) return $"Empty, report {reportText}";
        if (!TestFormat.TryParse(typed, out var value)) return $"Typed \"{typed}\", report {reportText}";
        if (Math.Abs(value - report) < 1e-9) return "Same as typed";
        var change = Math.Abs(value) > 1e-12 ? $" ({(report - value) / Math.Abs(value):+0.0%;-0.0%})" : string.Empty;
        return $"Typed {value.ToString("0.###", culture)}, report {reportText}{change}";
    }
}
