using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>The editable criteria of the scan length check (B5.20): a percentile and a multiple of the protocol's median (either can be turned off), and the studies a protocol needs.</summary>
public sealed record ScanLengthSettings(double? Percentile, double? Multiple, int MinimumStudies)
{
    public const string PercentileKey = "Dose.ScanLength.Percentile", MultipleKey = "Dose.ScanLength.Multiple", MinimumKey = "Dose.ScanLength.MinimumStudies";
    public const double DefaultPercentile = 95, DefaultMultiple = 1.3;
    public const int DefaultMinimumStudies = 10;

    public static ScanLengthSettings Default => new(DefaultPercentile, DefaultMultiple, DefaultMinimumStudies);

    public static ScanLengthSettings Read() => new(
        DoseSettingValues.NumberOrOff(PercentileKey, DefaultPercentile) is { } p and < 100 ? p : null,
        DoseSettingValues.NumberOrOff(MultipleKey, DefaultMultiple) is { } m and > 1 ? m : null,
        (int)Math.Max(2, DoseSettingValues.Number(MinimumKey, DefaultMinimumStudies)));

    public static void Save(double? percentile, double? multiple, int? minimum)
    {
        DoseSettingValues.Save(PercentileKey, percentile is > 0 and < 100 ? percentile : null);
        DoseSettingValues.Save(MultipleKey, multiple is > 1 ? multiple : null);
        DoseSettingValues.Save(MinimumKey, minimum is >= 2 ? (double)minimum : null);
    }
}

/// <summary>One protocol's scan lengths summarised.</summary>
public sealed record ScanLengthRow(string Protocol, int Studies, int WithLength, int Derived, double? Median, double? P5, double? P95, double? Max, double? Threshold, int Flagged, bool EnoughStudies)
{
    public string StudiesText => $"{WithLength} of {Studies}";
    public string MedianText => DoseMonitoringStats.Format(Median);
    public string SpreadText => Median is null ? "—" : $"{DoseMonitoringStats.Format(P5)} to {DoseMonitoringStats.Format(P95)} (max {DoseMonitoringStats.Format(Max)})";
    public string ThresholdText => EnoughStudies ? (Threshold is { } t ? DoseMonitoringStats.Format(t) : "—") : "Too few studies";
    public string FlaggedText => EnoughStudies ? Flagged.ToString(CultureInfo.CurrentCulture) : "—";
    public string FromText => Derived == 0 ? "Report" : Derived == WithLength ? "DLP ÷ CTDIvol" : $"{WithLength - Derived} report, {Derived} DLP ÷ CTDIvol";
    public string StateClass => !EnoughStudies ? "Neutral" : Flagged > 0 ? "Warning" : "Pass";
}

/// <summary>One exam whose scan is longer than the protocol's usual.</summary>
public sealed record ScanLengthFlag(DoseMonitoringStudy Study, string Protocol, double LengthCm, bool Derived, double MedianCm, string Why)
{
    public string DateText => Study.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public string LengthText => $"{DoseMonitoringStats.Format(LengthCm)}{(Derived ? " (DLP ÷ CTDIvol)" : string.Empty)}";
    public string RatioText => MedianCm > 0 ? $"{(LengthCm / MedianCm).ToString("0.00", CultureInfo.CurrentCulture)} × the median" : "—";
}

/// <summary>
/// Scan length outliers (B5.20, pure). The scan length of an exam is the longest Scanning Length (DCM 113825) of its scans, localizers
/// left out, else DLP ÷ CTDIvol (DLP = CTDIvol × length) which for an exam with several scans of one region (phases) or one with only a total
/// DLP is only an estimate and is marked so. Per protocol the median and the 5th and 95th percentile are shown, and an exam is flagged when
/// it is longer than the editable percentile of its protocol's lengths and the editable multiple of the median (both, when both are on, so a
/// protocol with a tight spread does not flag its top 5 % for a few millimetres; protocols with fewer than the
/// minimum number of studies are not judged). A flag is a screening aid: a long scan can be the right one (a tall patient, a wider question).
/// </summary>
public static class ScanLengthOutliers
{
    public const string Note = "Scan length is the longest scan of the exam from the dose report (RDSR); where the report gives none, DLP ÷ CTDIvol is used and marked. " +
                               "An exam is flagged when it is longer than the chosen percentile of its protocol and the chosen multiple of the protocol median (when both are on). " +
                               "A flag is a screening aid for review, not a finding: a tall patient or a wider clinical question can need a longer scan.";

    /// <summary>The study's scan length and whether it was derived; null for none (a projection study, no dose values).</summary>
    public static (double LengthCm, bool Derived)? LengthOf(DoseMonitoringStudy s)
    {
        if (s.Kind != DoseMonitoringStats.KindCt) return null;
        if (s.ScanLengthCm is > 0 and var stored) return (stored, s.ScanLengthDerived);
        return s is { DlpMgyCm: > 0, CtdivolMgy: > 0 } ? (s.DlpMgyCm.Value / s.CtdivolMgy.Value, true) : null;
    }

    public static (IReadOnlyList<ScanLengthRow> Rows, IReadOnlyList<ScanLengthFlag> Flags) Analyse(IEnumerable<DoseMonitoringStudy> studies, ScanLengthSettings settings)
    {
        var rows = new List<ScanLengthRow>();
        var flags = new List<ScanLengthFlag>();
        foreach (var group in studies.Where(s => s.Kind == DoseMonitoringStats.KindCt).GroupBy(s => (s.Protocol ?? string.Empty).Norm()))
        {
            var list = group.ToList();
            var name = list.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
            var lengths = list.Select(s => (Study: s, Length: LengthOf(s))).Where(x => x.Length is not null).Select(x => (x.Study, L: x.Length!.Value.LengthCm, D: x.Length.Value.Derived)).ToList();
            var values = lengths.Select(x => x.L).ToList();
            var enough = values.Count >= settings.MinimumStudies;
            var median = DoseMonitoringStats.Percentile(values, 50);
            var cut = settings.Percentile is { } pc ? DoseMonitoringStats.Percentile(values, pc) : null;
            var multipleCut = settings.Multiple is { } m && median is { } md ? m * md : (double?)null;
            var threshold = cut is not null && multipleCut is not null ? Math.Max(cut.Value, multipleCut.Value) : cut ?? multipleCut;
            var flagged = 0;
            if (enough)
                foreach (var (study, length, derived) in lengths)
                {
                    var over = new List<string>();
                    var abovePercentile = cut is { } c && length > c;
                    var aboveMultiple = multipleCut is { } mc && length > mc;
                    if (cut is not null && multipleCut is not null ? !(abovePercentile && aboveMultiple) : !(abovePercentile || aboveMultiple)) continue;
                    if (abovePercentile) over.Add($"above the {settings.Percentile!.Value.ToString("0.#", CultureInfo.CurrentCulture)}th percentile");
                    if (aboveMultiple) over.Add($"above {settings.Multiple!.Value.ToString("0.##", CultureInfo.CurrentCulture)} × the median");
                    flagged++;
                    flags.Add(new ScanLengthFlag(study, name, length, derived, median ?? 0, string.Join(" and ", over)));
                }
            rows.Add(new ScanLengthRow(name, list.Count, values.Count, lengths.Count(x => x.D), median, DoseMonitoringStats.Percentile(values, 5),
                DoseMonitoringStats.Percentile(values, 95), values.Count == 0 ? null : values.Max(), threshold, flagged, enough));
        }

        return (rows.OrderByDescending(r => r.Studies).ThenBy(r => r.Protocol, StringComparer.CurrentCultureIgnoreCase).ToList(),
            flags.OrderByDescending(f => f.LengthCm / Math.Max(f.MedianCm, 1e-9)).ToList());
    }

    public static readonly IReadOnlyList<string> CsvHeaders =
        ["Protocol", "Studies", "With a length", "From DLP ÷ CTDIvol", "Median (cm)", "5th percentile (cm)", "95th percentile (cm)", "Longest (cm)", "Flag above (cm)", "Flagged"];

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<ScanLengthRow> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return [r.Protocol, r.Studies.ToString(CultureInfo.InvariantCulture), r.WithLength.ToString(CultureInfo.InvariantCulture), r.Derived.ToString(CultureInfo.InvariantCulture),
                N(r.Median), N(r.P5), N(r.P95), N(r.Max), r.EnoughStudies ? N(r.Threshold) : null, r.EnoughStudies ? r.Flagged.ToString(CultureInfo.InvariantCulture) : null];
        yield return Array.Empty<string?>();
        yield return [Note];
    }
}
