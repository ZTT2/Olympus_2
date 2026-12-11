using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>One month of a protocol's CT studies (DOS.04): the count and the median CTDIvol and DLP.</summary>
public sealed record DoseMonthPoint(DateTime Month, int Count, double? CtdivolMedian, double? DlpMedian)
{
    public string MonthText => Month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
}

/// <summary>A protocol's projection studies (DOS.05): the count, KAP median and 75th percentile, Ka,r median and highest, and how many reach the lowest fluoroscopy notification level.</summary>
public sealed record DoseProjectionStats(string Protocol, int Count, double? KapMedian, double? KapP75, double? KarMedian, double? KarMax, int AboveLevel)
{
    public string CountText => Count.ToString(CultureInfo.CurrentCulture);
    public string KapText => KapMedian is null ? "—" : $"{DoseMonitoringStats.Format(KapMedian)} / {DoseMonitoringStats.Format(KapP75)}";
    public string KarText => KarMedian is null ? "—" : $"{DoseMonitoringStats.Format(KarMedian)} / {DoseMonitoringStats.Format(KarMax)}";
    public string AboveText => AboveLevel.ToString(CultureInfo.CurrentCulture);
}

/// <summary>A paediatric band of the European diagnostic reference levels (DOS.15): head CT by age, chest CT by weight.</summary>
public sealed record PaediatricBand(string Exam, string Label, double From, double To, bool ByAge, double CtdivolMgy, double DlpMgyCm, int PhantomCm)
{
    public bool Contains(double value) => value >= From && value < To;
}

/// <summary>One row of the paediatric view: a band's studies, their medians against the band's DRL.</summary>
public sealed record DosePaediatricStats(PaediatricBand Band, int Count, double? CtdivolMedian, double? DlpMedian, double? SsdeMedian)
{
    public bool IsAbove => CtdivolMedian > Band.CtdivolMgy || DlpMedian > Band.DlpMgyCm;
    public string BandText => $"{Band.Exam}, {Band.Label}";
    public string CountText => Count.ToString(CultureInfo.CurrentCulture);
    public string CtdivolText => DoseMonitoringStats.Format(CtdivolMedian);
    public string DlpText => DoseMonitoringStats.Format(DlpMedian);
    public string SsdeText => DoseMonitoringStats.Format(SsdeMedian);
    public string DrlText => $"{DoseMonitoringStats.Format(Band.CtdivolMgy)} mGy · {DoseMonitoringStats.Format(Band.DlpMgyCm)} mGy·cm ({Band.PhantomCm} cm)";
    public string StateText => Count == 0 ? "No studies" : IsAbove ? "Above DRL" : "Within DRL";
    public string StateClass => Count == 0 ? "Neutral" : IsAbove ? "Fail" : "Pass";
}

/// <summary>
/// The Dose Monitoring extras (pure): a protocol's monthly trend (DOS.04), the projection (X-ray and fluoroscopy) statistics (DOS.05),
/// a dose report drafted from a study (DOS.06) and the paediatric bands (DOS.15).
/// </summary>
public static class DoseMonitoringTrends
{
    // ------------------------------------------------------------------ DOS.04 protocol trend

    /// <summary>The protocol key the table groups by (names compared ignoring case and spacing).</summary>
    public static string ProtocolKey(string? protocol) => (protocol ?? string.Empty).Norm();

    /// <summary>The protocol's studies by month (dated studies only), oldest first, with the month's median CTDIvol and DLP.</summary>
    public static IReadOnlyList<DoseMonthPoint> Monthly(IEnumerable<DoseMonitoringStudy> studies, string? protocol)
    {
        var key = ProtocolKey(protocol);
        return studies.Where(s => s.StudyDate is not null && ProtocolKey(s.Protocol) == key)
            .GroupBy(s => new DateTime(s.StudyDate!.Value.Year, s.StudyDate.Value.Month, 1))
            .OrderBy(g => g.Key)
            .Select(g => new DoseMonthPoint(g.Key, g.Count(),
                DoseMonitoringStats.Percentile(g.Select(s => s.CtdivolMgy).OfType<double>().ToList(), 50),
                DoseMonitoringStats.Percentile(g.Select(s => s.DlpMgyCm).OfType<double>().ToList(), 50)))
            .ToList();
    }

    /// <summary>
    /// "DLP median 412 → 365 mGy·cm (−11%) from the first 3 months to the last 3": the change of the median DLP (else CTDIvol); null
    /// with fewer than 4 months.
    /// </summary>
    public static string? ChangeText(IReadOnlyList<DoseMonthPoint> months)
    {
        if (months.Count < 4) return null;
        var n = Math.Min(3, months.Count / 2);
        string? Change(string name, string unit, Func<DoseMonthPoint, double?> of)
        {
            var first = DoseMonitoringStats.Percentile(months.Take(n).Select(of).OfType<double>().ToList(), 50);
            var last = DoseMonitoringStats.Percentile(months.TakeLast(n).Select(of).OfType<double>().ToList(), 50);
            if (first is not > 0 || last is null) return null;
            var percent = (last.Value - first.Value) / first.Value * 100;
            return $"{name} median {DoseMonitoringStats.Format(first)} → {DoseMonitoringStats.Format(last)} {unit} " +
                   $"({(percent >= 0 ? "+" : "−")}{Math.Abs(percent).ToString("0", CultureInfo.CurrentCulture)}%) from the first {n} months to the last {n}.";
        }

        return Change("DLP", "mGy·cm", m => m.DlpMedian) ?? Change("CTDIvol", "mGy", m => m.CtdivolMedian);
    }

    // ------------------------------------------------------------------ DOS.05 X-ray and fluoroscopy

    /// <summary>
    /// The projection studies by protocol, most first: KAP median and 75th percentile, Ka,r median and highest, and how many have a
    /// Ka,r at or above the lowest fluoroscopy notification level (in Gy, compared with Ka,r: the unit's reference point, not the skin).
    /// </summary>
    public static IReadOnlyList<DoseProjectionStats> ByProjectionProtocol(IEnumerable<DoseMonitoringStudy> studies, IReadOnlyList<double>? fluoroLevelsGy)
    {
        var lowestMgy = fluoroLevelsGy is { Count: > 0 } ? fluoroLevelsGy.Min() * 1000 : (double?)null;
        return studies
            .GroupBy(s => ProtocolKey(s.Protocol))
            .Select(g =>
            {
                var list = g.ToList();
                var name = list.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
                var kap = list.Select(s => s.KapGyCm2).OfType<double>().ToList();
                var kar = list.Select(s => s.AirKermaMgy).OfType<double>().ToList();
                return new DoseProjectionStats(name, list.Count, DoseMonitoringStats.Percentile(kap, 50), DoseMonitoringStats.Percentile(kap, 75),
                    DoseMonitoringStats.Percentile(kar, 50), kar.Count > 0 ? kar.Max() : null,
                    lowestMgy is { } l ? list.Count(s => s.AirKermaMgy >= l) : 0);
            })
            .OrderByDescending(r => r.Count).ThenBy(r => r.Protocol, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ------------------------------------------------------------------ DOS.06 a dose report from a study

    /// <summary>
    /// A new dose report drafted from a monitoring study: CT fills CTDIvol, the scan length (DLP ÷ CTDIvol), body region and phantom;
    /// a projection study fills Ka,r and KAP (fluoroscopy, from the reference air kerma). The patient is not in the study (only
    /// hashes): the physicist types the MRN.
    /// </summary>
    public static DoseReport ToReportDraft(DoseMonitoringStudy study, int siteId)
    {
        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string examType, method;
        if (study.Kind == DoseMonitoringStats.KindCt)
        {
            examType = DoseReport.Ct;
            method = DoseWorksheet.CtDlp;
            if (study.CtdivolMgy is { } ctdi) inputs["ctdi"] = N(ctdi);
            if (study.CtdivolMgy is > 0 && study.DlpMgyCm is { } dlp) inputs["length"] = N(dlp / study.CtdivolMgy.Value);
            if (DoseDicomFill.Region(study.TargetRegion) is { } region) inputs["region"] = region;
            if (study.PhantomCm is { } phantom) inputs["phantom"] = phantom.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            examType = DoseReport.Fluoroscopy;
            method = DoseWorksheet.FluoroReferenceKerma;
            if (study.AirKermaMgy is { } kar) inputs["kar"] = N(kar);
            if (study.KapGyCm2 is { } kap) inputs["kap"] = N(kap);
        }

        var notes = $"Started from a Dose Monitoring study{(study.Protocol is { } p ? $" ({p})" : string.Empty)}" +
                    $"{(study.StudyDate is { } d ? $" of {d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}" : string.Empty)}.";
        return new DoseReport
        {
            SiteId = siteId, ExamType = examType, Method = method, ExamDate = study.StudyDate?.Date ?? DateTime.Today, Inputs = inputs,
            Notes = notes, UnitIds = new List<int> { study.UnitId }
        };
    }

    /// <summary>A study is flagged when its DLP (CT) or Ka,r (projection) reaches the lowest notification level of its exam type.</summary>
    public static bool IsFlagged(DoseMonitoringStudy study, IReadOnlyList<double> ctLevels, IReadOnlyList<double> fluoroLevelsGy) =>
        study.Kind == DoseMonitoringStats.KindCt
            ? ctLevels.Count > 0 && study.DlpMgyCm >= ctLevels.Min()
            : fluoroLevelsGy.Count > 0 && study.AirKermaMgy >= fluoroLevelsGy.Min() * 1000;

    // ------------------------------------------------------------------ DOS.15 paediatric bands

    public const string PaediatricSource =
        "European diagnostic reference levels for paediatric imaging (European Commission Radiation Protection No. 185, 2018): head CT by " +
        "age (16 cm phantom), chest CT by weight (32 cm phantom). Built in; check them against your national paediatric DRLs.";

    /// <summary>Studies of patients younger than this count as paediatric.</summary>
    public const double PaediatricAgeYears = 18;

    public static IReadOnlyList<PaediatricBand> Bands { get; } = new[]
    {
        new PaediatricBand("Head", "0 to 3 months", 0, 0.25, true, 24, 300, 16),
        new PaediatricBand("Head", "3 months to 1 year", 0.25, 1, true, 28, 385, 16),
        new PaediatricBand("Head", "1 to 6 years", 1, 6, true, 40, 505, 16),
        new PaediatricBand("Head", "6 years and older", 6, PaediatricAgeYears, true, 50, 650, 16),
        new PaediatricBand("Chest", "5 to 15 kg", 5, 15, false, 1.4, 35, 32),
        new PaediatricBand("Chest", "15 to 30 kg", 15, 30, false, 1.8, 50, 32),
        new PaediatricBand("Chest", "30 to 50 kg", 30, 50, false, 2.7, 70, 32),
        new PaediatricBand("Chest", "50 to 80 kg", 50, 80, false, 3.7, 115, 32),
    };

    /// <summary>The band of a CT study of a child: head by age, chest by weight (a child's age needed for both); null otherwise.</summary>
    public static PaediatricBand? BandFor(DoseMonitoringStudy study)
    {
        if (study.Kind != DoseMonitoringStats.KindCt || study.PatientAgeYears is not { } age || age >= PaediatricAgeYears) return null;
        var exam = DoseReferenceLevels.For(study.Protocol, study.TargetRegion)?.Exam;
        return exam switch
        {
            "Head" => Bands.FirstOrDefault(b => b.ByAge && b.Contains(age)),
            "Chest" when study.PatientWeightKg is { } kg => Bands.FirstOrDefault(b => !b.ByAge && b.Contains(kg)),
            _ => null
        };
    }

    /// <summary>Each band with studies: count and medians against the band's DRL, in band order.</summary>
    public static IReadOnlyList<DosePaediatricStats> ByBand(IEnumerable<DoseMonitoringStudy> studies)
    {
        var banded = studies.Select(s => (Study: s, Band: BandFor(s))).Where(x => x.Band is not null).ToList();
        return Bands.Select(b =>
            {
                var list = banded.Where(x => x.Band == b).Select(x => x.Study).ToList();
                return new DosePaediatricStats(b, list.Count,
                    DoseMonitoringStats.Percentile(list.Select(s => s.CtdivolMgy).OfType<double>().ToList(), 50),
                    DoseMonitoringStats.Percentile(list.Select(s => s.DlpMgyCm).OfType<double>().ToList(), 50),
                    DoseMonitoringStats.Percentile(list.Select(s => s.SsdeMgy).OfType<double>().ToList(), 50));
            })
            .Where(s => s.Count > 0)
            .ToList();
    }
}
