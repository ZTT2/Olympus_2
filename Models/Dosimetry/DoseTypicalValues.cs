using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>The editable settings of the typical values and local DRLs view (B5.15).</summary>
/// <param name="MinimumExams">The exams a scanner (or site) needs of a protocol and size band before its typical value counts.</param>
/// <param name="MinimumEntities">The scanners (or sites) with a typical value a local DRL needs; fewer give typical values only.</param>
/// <param name="WeightEdgesKg">The edges of the size bands by patient weight, ascending (30, 50, 90: under 30 · 30–50 · 50–90 · 90 and over).</param>
public sealed record TypicalValueSettings(int MinimumExams, int MinimumEntities, IReadOnlyList<double> WeightEdgesKg)
{
    public const string MinimumExamsKey = "Dose.Typical.MinimumExams", MinimumEntitiesKey = "Dose.Typical.MinimumEntities", EdgesKey = "Dose.Typical.WeightEdgesKg";
    // From memory, verify against ICRP 135 and your national guidance: a typical value wants a few tens of exams of one protocol and size group
    // (about 20, and 30 for CT) on a scanner, and a local DRL wants the typical values of about 10 rooms. Below these the view says "typical values".
    // Both are editable. The view is CT only, so the CT number is the default.
    public const int DefaultMinimumExams = 30, DefaultMinimumEntities = 10;

    /// <summary>The weight, kg, of the standard-size adult whose size band the national DRL is shown beside.</summary>
    public const double StandardAdultWeightKg = 70;
    public const string DefaultEdges = "30, 50, 90";

    public static TypicalValueSettings Default => new(DefaultMinimumExams, DefaultMinimumEntities, ParseEdges(DefaultEdges));

    public static IReadOnlyList<double> ParseEdges(string? text) =>
        (text ?? string.Empty).Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : (double?)null).OfType<double>().Distinct().Order().ToList();

    public string EdgeText => string.Join(", ", WeightEdgesKg.Select(e => e.ToString("0.#", CultureInfo.InvariantCulture)));

    public static TypicalValueSettings Read()
    {
        var edges = ParseEdges(Data.AppSettings.Get(EdgesKey));
        return new TypicalValueSettings((int)Math.Max(1, DoseSettingValues.Number(MinimumExamsKey, DefaultMinimumExams)),
            (int)Math.Max(1, DoseSettingValues.Number(MinimumEntitiesKey, DefaultMinimumEntities)), edges.Count > 0 ? edges : ParseEdges(DefaultEdges));
    }

    public static void Save(int? minimumExams, int? minimumEntities, string? edges)
    {
        DoseSettingValues.Save(MinimumExamsKey, minimumExams is >= 1 ? (double)minimumExams : null);
        DoseSettingValues.Save(MinimumEntitiesKey, minimumEntities is >= 1 ? (double)minimumEntities : null);
        DoseSettingValues.Save(EdgesKey, ParseEdges(edges) is { Count: > 0 } e ? string.Join(", ", e.Select(v => v.ToString("0.#", CultureInfo.InvariantCulture))) : null);
    }
}

/// <summary>What a typical values row can honestly be called.</summary>
public enum TypicalLabel
{
    /// <summary>No scanner has enough exams.</summary>
    TooFewExams,

    /// <summary>Some scanners have enough exams, too few for a local DRL: typical values, not DRLs.</summary>
    TypicalValue,

    /// <summary>Enough scanners: the 75th percentile of their typical values is a local DRL.</summary>
    LocalDrl,

    /// <summary>A scanner's own row (one scanner is a typical value of that scanner).</summary>
    ScannerValue
}

/// <summary>One row of the typical values table: a protocol and size band for all the scanners in scope, or for one scanner (<see cref="IsSummary"/> false).</summary>
public sealed record TypicalValueRow(string Protocol, string Band, string Entity, bool IsSummary, int Entities, int QualifyingEntities, int Exams,
    double? CtdivolTypical, double? DlpTypical, double? CtdivolLocalDrl, double? DlpLocalDrl, double? CtdivolAchievable, double? DlpAchievable,
    DoseReferenceLevel? National, TypicalLabel Label)
{
    public string ProtocolText => IsSummary ? Protocol : string.Empty;
    public string BandText => IsSummary ? Band : string.Empty;
    public string ScannersText => IsSummary ? $"{QualifyingEntities} of {Entities}" : "—";
    public string ExamsText => Exams.ToString(CultureInfo.CurrentCulture);
    public string TypicalText => Pair(CtdivolTypical, DlpTypical);
    public string LocalDrlText => Label == TypicalLabel.LocalDrl ? Pair(CtdivolLocalDrl, DlpLocalDrl) : "—";
    public string AchievableText => IsSummary && QualifyingEntities > 0 ? Pair(CtdivolAchievable, DlpAchievable) : "—";
    public string NationalText => National is { } n && IsSummary ? $"{n.Exam}: {DoseMonitoringStats.Format(n.CtdivolMgy)} · {DoseMonitoringStats.Format(n.DlpMgyCm)}" : "—";

    public string LabelText => Label switch
    {
        TypicalLabel.LocalDrl => "Local DRL (ICRP 135)",
        TypicalLabel.TypicalValue => "Typical values only (too few scanners for a DRL)",
        TypicalLabel.ScannerValue => "Typical value",
        _ => "Too few exams"
    };

    public string LabelClass => Label switch { TypicalLabel.LocalDrl => "Pass", TypicalLabel.TypicalValue => "Warning", _ => "Neutral" };

    private static string Pair(double? ctdi, double? dlp) => ctdi is null && dlp is null ? "—" : $"{DoseMonitoringStats.Format(ctdi)} · {DoseMonitoringStats.Format(dlp)}";
}

/// <summary>
/// Typical values and local diagnostic reference levels (B5.15, pure), as ICRP Publication 135 (2017) defines them. A typical value of a
/// protocol is the median CTDIvol and DLP of one scanner's exams of it (the same patient size group), here of at least the minimum number
/// of exams. A local DRL is the 75th percentile of the typical values of several scanners (or sites) of a health system or region and
/// needs at least the minimum number of them; with fewer the numbers are shown as typical values, never as DRLs. The achievable dose is the
/// median of the scanners' typical values (the ICRP 135 definition; the ACR Dose Index Registry takes the median of all exams). Patients are
/// grouped in size bands by weight (editable edges; the exams without a weight form their own band). The national DRL is the built-in one
/// (<see cref="DoseReferenceLevels"/>) where the protocol names a head, chest or abdomen-pelvis exam.
/// </summary>
public static class DoseTypicalValues
{
    public const string Source = "Typical values and local DRLs as in ICRP Publication 135 (2017): a typical value is the median of one scanner's exams of a protocol and size group, a local DRL is the 75th percentile " +
                                 "of the typical values of several scanners or sites, the achievable dose is the median of those values. The numbers of exams and scanners needed are editable. " +
                                 "Below the numbers of exams and scanners set, the values are typical values, not DRLs. " +
                                 "The national DRL is shown only beside the standard-size adult band, and is compared only for the same size group.";

    public const string Unknown = "Weight unknown";

    /// <summary>"under 30 kg", "30–50 kg", "90 kg and over" or <see cref="Unknown"/> for the weight.</summary>
    public static string BandOf(double? weightKg, IReadOnlyList<double> edges)
    {
        if (weightKg is not > 0 || edges.Count == 0) return Unknown;
        static string K(double v) => v.ToString("0.#", CultureInfo.CurrentCulture);
        if (weightKg < edges[0]) return $"Under {K(edges[0])} kg";
        for (var i = 1; i < edges.Count; i++)
            if (weightKg < edges[i]) return $"{K(edges[i - 1])}–{K(edges[i])} kg";
        return $"{K(edges[^1])} kg and over";
    }

    /// <summary>
    /// The rows for the CT <paramref name="studies"/>: per protocol and size band one summary row over the scanners (<paramref name="entityOf"/> names the
    /// scanner or site of a study; a study with no name is left out), and with <paramref name="withEntities"/> a row for each scanner below it.
    /// </summary>
    public static IReadOnlyList<TypicalValueRow> Compute(IEnumerable<DoseMonitoringStudy> studies, Func<DoseMonitoringStudy, string?> entityOf,
        TypicalValueSettings settings, bool withEntities)
    {
        var rows = new List<TypicalValueRow>();
        var groups = studies.Where(s => s.Kind == DoseMonitoringStats.KindCt && entityOf(s) is not null)
            .GroupBy(s => ((s.Protocol ?? string.Empty).Norm(), BandOf(s.PatientWeightKg, settings.WeightEdgesKg)));
        foreach (var group in groups.OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Item1, StringComparer.Ordinal).ThenBy(g => g.Key.Item2, StringComparer.Ordinal))
        {
            var list = group.ToList();
            var name = list.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
            var region = list.Select(s => s.TargetRegion.NullIfBlank()).OfType<string>().GroupBy(r => r, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(r => r.Count()).Select(r => r.Key).FirstOrDefault();
            var perEntity = list.GroupBy(s => entityOf(s)!, StringComparer.CurrentCultureIgnoreCase).Select(g =>
            {
                var items = g.ToList();
                return (Entity: g.Key, Count: items.Count, Ctdi: Median(items.Select(s => s.CtdivolMgy)), Dlp: Median(items.Select(s => s.DlpMgyCm)),
                    Enough: items.Count >= settings.MinimumExams);
            }).OrderBy(e => e.Entity, StringComparer.CurrentCultureIgnoreCase).ToList();
            var qualifying = perEntity.Where(e => e.Enough && (e.Ctdi is not null || e.Dlp is not null)).ToList();
            // The national DRL is for the standard-size adult: not beside a paediatric band, an unknown weight or a much heavier group.
            var national = group.Key.Item2 == BandOf(TypicalValueSettings.StandardAdultWeightKg, settings.WeightEdgesKg) ? DoseReferenceLevels.For(name, region) : null;
            var label = qualifying.Count == 0 ? TypicalLabel.TooFewExams : qualifying.Count >= settings.MinimumEntities ? TypicalLabel.LocalDrl : TypicalLabel.TypicalValue;
            double? Of(Func<(string Entity, int Count, double? Ctdi, double? Dlp, bool Enough), double?> pick, double percent) =>
                DoseMonitoringStats.Percentile(qualifying.Select(pick).OfType<double>().ToList(), percent);
            rows.Add(new TypicalValueRow(name, group.Key.Item2, $"All ({perEntity.Count})", true, perEntity.Count, qualifying.Count, list.Count,
                Of(e => e.Ctdi, 50), Of(e => e.Dlp, 50), Of(e => e.Ctdi, 75), Of(e => e.Dlp, 75), Of(e => e.Ctdi, 50), Of(e => e.Dlp, 50), national, label));
            if (!withEntities) continue;
            foreach (var e in perEntity)
                rows.Add(new TypicalValueRow(name, group.Key.Item2, e.Entity, false, 1, e.Enough ? 1 : 0, e.Count, e.Enough ? e.Ctdi : null, e.Enough ? e.Dlp : null,
                    null, null, null, null, null, e.Enough ? TypicalLabel.ScannerValue : TypicalLabel.TooFewExams));
        }

        return rows;
    }

    private static double? Median(IEnumerable<double?> values) => DoseMonitoringStats.Percentile(values.OfType<double>().ToList(), 50);

    public static readonly IReadOnlyList<string> CsvHeaders =
    [
        "Protocol", "Size band", "Scanner or site", "Exams", "Scanners with enough exams", "Scanners", "Typical CTDIvol (mGy)", "Typical DLP (mGy·cm)",
        "Local DRL CTDIvol (mGy)", "Local DRL DLP (mGy·cm)", "Achievable CTDIvol (mGy)", "Achievable DLP (mGy·cm)", "National DRL CTDIvol (mGy)", "National DRL DLP (mGy·cm)", "Label"
    ];

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<TypicalValueRow> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return [r.Protocol, r.Band, r.Entity, r.Exams.ToString(CultureInfo.InvariantCulture), r.QualifyingEntities.ToString(CultureInfo.InvariantCulture), r.Entities.ToString(CultureInfo.InvariantCulture),
                N(r.CtdivolTypical), N(r.DlpTypical), r.Label == TypicalLabel.LocalDrl ? N(r.CtdivolLocalDrl) : null, r.Label == TypicalLabel.LocalDrl ? N(r.DlpLocalDrl) : null,
                r.IsSummary && r.QualifyingEntities > 0 ? N(r.CtdivolAchievable) : null, r.IsSummary && r.QualifyingEntities > 0 ? N(r.DlpAchievable) : null,
                r.IsSummary ? N(r.National?.CtdivolMgy) : null, r.IsSummary ? N(r.National?.DlpMgyCm) : null, r.LabelText];
        yield return Array.Empty<string?>();
        yield return [Source];
    }
}
