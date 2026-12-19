using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>The editable settings of the lung screening dose check (B5.16); each is saved in <c>AppSettings</c>.</summary>
public sealed record LungScreeningSettings(IReadOnlyList<string> Keywords, double LimitMgy, double StandardDiameterCm)
{
    public const string KeywordsKey = "Dose.LungScreening.Keywords", LimitKey = "Dose.LungScreening.LimitMgy", DiameterKey = "Dose.LungScreening.StandardDiameterCm";

    /// <summary>Words that mark a protocol or region as lung cancer screening (matched anywhere in the name, ignoring case).</summary>
    public const string DefaultKeywords = "LCS, LDCT, LUNG SCREEN, LUNG CANCER SCREEN, LOW DOSE CHEST, LOW-DOSE CHEST, LOW DOSE LUNG";

    /// <summary>The ACR Lung Cancer Screening CT requirement for a standard-size patient, CTDIvol in mGy (verify against the current ACR CT accreditation requirements).</summary>
    public const double DefaultLimitMgy = 3.0;

    /// <summary>
    /// The water-equivalent diameter (Dw) taken as the standard-size patient, cm: the ACR lung screening requirement is stated for a standard-size
    /// patient of about this chest Dw (a 170 cm, 70 kg adult's effective diameter is larger, about 30 cm). From memory: verify against the
    /// current ACR requirements; the size is editable.
    /// </summary>
    public const double DefaultStandardDiameterCm = 25;

    public static LungScreeningSettings Default => new(Split(DefaultKeywords), DefaultLimitMgy, DefaultStandardDiameterCm);

    public static IReadOnlyList<string> Split(string? text) =>
        (text ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    public string KeywordText => string.Join(", ", Keywords);

    public static LungScreeningSettings Read()
    {
        var words = Split(Data.AppSettings.Get(KeywordsKey));
        return new LungScreeningSettings(words.Count > 0 ? words : Split(DefaultKeywords),
            DoseSettingValues.Number(LimitKey, DefaultLimitMgy) is > 0 and var l ? l : DefaultLimitMgy,
            DoseSettingValues.Number(DiameterKey, DefaultStandardDiameterCm) is >= DoseSsde.MinDiameterCm and <= DoseSsde.MaxDiameterCm and var d ? d : DefaultStandardDiameterCm);
    }

    public static void Save(string? keywords, double? limit, double? diameter)
    {
        DoseSettingValues.Save(KeywordsKey, keywords);
        DoseSettingValues.Save(LimitKey, limit is > 0 ? limit : null);
        DoseSettingValues.Save(DiameterKey, diameter is >= DoseSsde.MinDiameterCm and <= DoseSsde.MaxDiameterCm ? diameter : null);
    }
}

/// <summary>How one lung screening exam stands against the CTDIvol requirement.</summary>
public enum LungScreeningStatus
{
    /// <summary>No CTDIvol: not checked.</summary>
    NoDose,
    Within,
    Above,
    /// <summary>Within the standard-size limit, but the patient's size is unknown, so it was not scaled.</summary>
    WithinSizeUnknown,
    AboveSizeUnknown
}

/// <summary>One lung screening exam with the limit it was held to.</summary>
public sealed record LungScreeningExam(DoseMonitoringStudy Study, double? DiameterCm, double? LimitMgy, LungScreeningStatus Status)
{
    public bool IsAbove => Status is LungScreeningStatus.Above or LungScreeningStatus.AboveSizeUnknown;
    public bool Checked => Status != LungScreeningStatus.NoDose;
    public bool SizeKnown => DiameterCm is not null;

    public string DateText => Study.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public string CtdivolText => DoseMonitoringStats.Format(Study.CtdivolMgy);
    public string SizeText => DiameterCm is { } d ? d.ToString("0.#", CultureInfo.CurrentCulture) : "Unknown";
    public string LimitText => LimitMgy is { } l ? l.ToString("0.##", CultureInfo.CurrentCulture) : "—";

    public string StatusText => Status switch
    {
        LungScreeningStatus.Within => "Within the limit",
        LungScreeningStatus.Above => "Above the limit",
        LungScreeningStatus.WithinSizeUnknown => "Within (size unknown)",
        LungScreeningStatus.AboveSizeUnknown => "Above (size unknown)",
        _ => "No CTDIvol"
    };

    public string StatusClass => IsAbove ? "Fail" : Checked ? "Pass" : "Neutral";
}

/// <summary>A scanner's (or unit's) lung screening exams rolled up.</summary>
public sealed record LungScreeningRow(string Scanner, int Exams, int Checked, int SizeKnown, int Above, double? CtdivolMedian, double? CtdivolP95)
{
    public double? CompliantPercent => Checked == 0 ? null : 100.0 * (Checked - Above) / Checked;
    public double? CoveragePercent => Exams == 0 ? null : 100.0 * SizeKnown / Exams;

    public string ExamsText => Exams.ToString(CultureInfo.CurrentCulture);
    public string CompliantText => CompliantPercent is { } p ? $"{p.ToString("0", CultureInfo.CurrentCulture)} % ({Checked - Above} of {Checked})" : "—";
    public string CoverageText => CoveragePercent is { } p ? $"{p.ToString("0", CultureInfo.CurrentCulture)} % ({SizeKnown} of {Exams})" : "—";
    public string CtdivolText => CtdivolMedian is null ? "—" : $"{DoseMonitoringStats.Format(CtdivolMedian)} / {DoseMonitoringStats.Format(CtdivolP95)}";
    public string AboveText => Above.ToString(CultureInfo.CurrentCulture);

    /// <summary>Fail when any exam is above its limit, Pass when all checked ones are within, Neutral without a checked exam.</summary>
    public string StateClass => Above > 0 ? "Fail" : Checked > 0 ? "Pass" : "Neutral";
}

/// <summary>
/// The lung screening dose check (B5.16, pure). A protocol is a lung cancer screening protocol when its name or region holds one of the
/// editable keywords. The ACR requirement for lung cancer screening CT is a CTDIvol of 3.0 mGy or less for a standard-size patient (the
/// value is editable: verify it against the current ACR requirements, it is not a limit for every patient). Because a smaller patient
/// receives a higher size-specific dose from the same CTDIvol, the limit is scaled to the patient's size with the SSDE conversion of
/// AAPM Report 204 (<see cref="DoseSsde"/>): limit(d) = limit × f(standard) ÷ f(d), where d is the effective diameter implied by the
/// scanner's own SSDE ÷ CTDIvol. An exam whose report has no SSDE is held to the unscaled limit and counted as "size unknown": the roll-up
/// shows how many exams had a size.
/// </summary>
public static class LungScreeningDose
{
    public const string Note = "ACR lung cancer screening CT: CTDIvol of 3.0 mGy or less for a standard-size patient (editable; verify against the current ACR requirements). " +
                               "The standard size is a water-equivalent diameter (Dw, 25 cm by default; editable). The limit is scaled to the patient's size with the AAPM Report 204 / 220 SSDE conversion from the scanner's SSDE ÷ CTDIvol; an exam without an SSDE is held to the unscaled limit. " +
                               "A check of the dose index of the protocol, not a judgement of one patient's exam.";

    public static bool IsScreening(DoseMonitoringStudy study, IReadOnlyList<string> keywords)
    {
        if (study.Kind != DoseMonitoringStats.KindCt) return false;
        var text = $"{study.Protocol} {study.TargetRegion}";
        return keywords.Any(k => k.Length > 0 && text.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public static LungScreeningExam Evaluate(DoseMonitoringStudy study, LungScreeningSettings settings)
    {
        if (study.CtdivolMgy is not > 0) return new LungScreeningExam(study, null, null, LungScreeningStatus.NoDose);
        var diameter = DoseSsde.DiameterFrom(study.SsdeMgy, study.CtdivolMgy, study.PhantomCm);
        var phantom = study.PhantomCm == 16 ? 16 : 32;
        var limit = diameter is { } d ? DoseSsde.ScaledLimit(settings.LimitMgy, settings.StandardDiameterCm, d, phantom) : settings.LimitMgy;
        var above = study.CtdivolMgy > limit;
        var status = diameter is null ? (above ? LungScreeningStatus.AboveSizeUnknown : LungScreeningStatus.WithinSizeUnknown)
            : above ? LungScreeningStatus.Above : LungScreeningStatus.Within;
        return new LungScreeningExam(study, diameter, limit, status);
    }

    /// <summary>The screening exams among <paramref name="studies"/>, evaluated, newest first.</summary>
    public static IReadOnlyList<LungScreeningExam> Exams(IEnumerable<DoseMonitoringStudy> studies, LungScreeningSettings settings) =>
        studies.Where(s => IsScreening(s, settings.Keywords)).Select(s => Evaluate(s, settings)).OrderByDescending(e => e.Study.StudyDate).ToList();

    /// <summary>One row per scanner (<paramref name="scannerOf"/> names a study's), most exams first, with the totals row first when there is more than one scanner.</summary>
    public static IReadOnlyList<LungScreeningRow> ByScanner(IReadOnlyList<LungScreeningExam> exams, Func<DoseMonitoringStudy, string> scannerOf)
    {
        static LungScreeningRow Roll(string name, IReadOnlyList<LungScreeningExam> list)
        {
            var ctdi = list.Select(e => e.Study.CtdivolMgy).OfType<double>().Where(v => v > 0).ToList();
            return new LungScreeningRow(name, list.Count, list.Count(e => e.Checked), list.Count(e => e.Checked && e.SizeKnown), list.Count(e => e.IsAbove),
                DoseMonitoringStats.Percentile(ctdi, 50), DoseMonitoringStats.Percentile(ctdi, 95));
        }

        var rows = exams.GroupBy(e => scannerOf(e.Study)).Select(g => Roll(g.Key, g.ToList())).OrderByDescending(r => r.Exams)
            .ThenBy(r => r.Scanner, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (rows.Count > 1) rows.Insert(0, Roll("All scanners", exams));
        return rows;
    }

    public static readonly IReadOnlyList<string> CsvHeaders =
        ["Scanner", "Exams", "Checked (with a CTDIvol)", "With a size", "Above the limit", "Compliant (%)", "CTDIvol median (mGy)", "CTDIvol 95th percentile (mGy)"];

    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<LungScreeningRow> rows, LungScreeningSettings settings)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return [r.Scanner, r.Exams.ToString(CultureInfo.InvariantCulture), r.Checked.ToString(CultureInfo.InvariantCulture), r.SizeKnown.ToString(CultureInfo.InvariantCulture),
                r.Above.ToString(CultureInfo.InvariantCulture), N(r.CompliantPercent is { } p ? Math.Round(p, 1) : null), N(r.CtdivolMedian), N(r.CtdivolP95)];
        yield return Array.Empty<string?>();
        yield return [$"Limit {settings.LimitMgy.ToString("0.##", CultureInfo.InvariantCulture)} mGy CTDIvol for a standard-size patient (water-equivalent diameter {settings.StandardDiameterCm.ToString("0.#", CultureInfo.InvariantCulture)} cm), scaled by size."];
        yield return [Note];
        yield return [DoseSsde.Source];
    }
}
