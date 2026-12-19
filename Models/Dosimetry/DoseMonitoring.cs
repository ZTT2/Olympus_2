using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// One imported study of dose monitoring (glossary: dose monitoring study): a unit's exam read from its RDSR, with no patient name or ID
/// (the Study Instance UID and accession number are kept only as SHA-256 hashes). Table <c>DoseMonitoringStudies</c>.
/// </summary>
public sealed record DoseMonitoringStudy
{
    public int? Id { get; init; }
    public int UnitId { get; init; }
    public DateTime? StudyDate { get; init; }

    /// <summary>SHA-256 of the Study Instance UID (lower-case hex): the duplicate check.</summary>
    public string StudyUidHash { get; init; } = string.Empty;

    /// <summary>SHA-256 of the accession number (lower-case hex); null when the report had none. Stays on this installation (not synced).</summary>
    public string? AccessionHash { get; init; }

    /// <summary>CT, or Projection for a projection X-ray dose report.</summary>
    public string Kind { get; init; } = DoseMonitoringStats.KindCt;

    public string? Protocol { get; init; }
    public string? TargetRegion { get; init; }
    public double? CtdivolMgy { get; init; }
    public double? DlpMgyCm { get; init; }
    public double? SsdeMgy { get; init; }
    public int? PhantomCm { get; init; }
    public double? KapGyCm2 { get; init; }
    public double? AirKermaMgy { get; init; }
    public int AcquisitionCount { get; init; }
    public DateTime? ImportedDate { get; init; }
    public string? ImportedBy { get; init; }

    /// <summary>The patient's age in years at the study (from the report's header), for the paediatric size bands (DOS.15).</summary>
    public double? PatientAgeYears { get; init; }

    /// <summary>The patient's weight in kg (from the report's header), for the paediatric size bands (DOS.15).</summary>
    public double? PatientWeightKg { get; init; }

    /// <summary>The operator or performing physician from the report (B5.22), when it had one. A clinician's name: stays on this installation (not synced) and is shown pseudonymised unless the user turns names on.</summary>
    public string? OperatorName { get; init; }

    /// <summary>The exam's longest CT scan in cm (B5.20): the RDSR's Scanning Length, else its DLP ÷ CTDIvol (<see cref="ScanLengthDerived"/>). Null for projection studies and old studies.</summary>
    public double? ScanLengthCm { get; init; }

    /// <summary>The scan length was worked out as DLP ÷ CTDIvol because the report gave none (B5.20).</summary>
    public bool ScanLengthDerived { get; init; }
}

/// <summary>A diagnostic reference level of one adult CT exam: the 75th percentile CTDIvol and DLP of a national survey.</summary>
public sealed record DoseReferenceLevel(string Exam, double CtdivolMgy, double DlpMgyCm, int PhantomCm);

/// <summary>
/// The built-in diagnostic reference levels (DRLs) for common adult CT exams. The practice sets notification levels
/// (<see cref="DoseNotificationLevels"/>) per exam type only, so the per-protocol comparison uses this small table.
/// </summary>
public static class DoseReferenceLevels
{
    /// <summary>The source line shown under the table and written to the CSV.</summary>
    public const string Source =
        "DRLs: US national diagnostic reference levels for adult CT (75th percentiles of the ACR Dose Index Registry; Kanal et al., " +
        "Radiology 2017;284:120–133): head 16 cm phantom, chest and abdomen-pelvis 32 cm. Built in; check them against the current publication.";

    public static readonly DoseReferenceLevel Head = new("Head", 57, 1011, 16);
    public static readonly DoseReferenceLevel Chest = new("Chest", 12, 443, 32);
    public static readonly DoseReferenceLevel AbdomenPelvis = new("Abdomen-pelvis", 16, 781, 32);

    public static IReadOnlyList<DoseReferenceLevel> All { get; } = new[] { Head, Chest, AbdomenPelvis };

    /// <summary>
    /// The DRL a protocol is compared with, from words in its name and region: head (head, brain, skull), chest (chest, thorax,
    /// lung) or abdomen-pelvis (abdomen, pelvis). Null when none or more than one of them is named (a chest-abdomen-pelvis exam).
    /// </summary>
    public static DoseReferenceLevel? For(string? protocol, string? region)
    {
        var text = $"{protocol} {region}".ToUpperInvariant();
        bool Any(params string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));
        var head = Any("HEAD", "BRAIN", "SKULL");
        var chest = Any("CHEST", "THORAX", "LUNG");
        var abdomen = Any("ABD", "PELVIS");
        return (head, chest, abdomen) switch
        {
            (true, false, false) => Head,
            (false, true, false) => Chest,
            (false, false, true) => AbdomenPelvis,
            _ => null
        };
    }
}

/// <summary>How a protocol's median stands against its DRL.</summary>
public enum DrlState
{
    NoDrl,
    Within,
    Above
}

/// <summary>One row of the Dose Monitoring table: a protocol's studies summarised and compared with its DRL.</summary>
public sealed record DoseProtocolStats(string Protocol, string? Region, int Count, double? CtdivolMedian, double? CtdivolP75,
    double? DlpMedian, double? DlpP75, double? SsdeMedian, DoseReferenceLevel? Drl, int AboveNotificationLevel)
{
    public bool CtdivolAboveDrl => Drl is { } d && CtdivolMedian > d.CtdivolMgy;
    public bool DlpAboveDrl => Drl is { } d && DlpMedian > d.DlpMgyCm;

    public DrlState State => Drl is null || (CtdivolMedian is null && DlpMedian is null) ? DrlState.NoDrl
        : CtdivolAboveDrl || DlpAboveDrl ? DrlState.Above : DrlState.Within;

    public string StateText => State switch
    {
        DrlState.Above => CtdivolAboveDrl && DlpAboveDrl ? "Above DRL (CTDIvol, DLP)" : CtdivolAboveDrl ? "Above DRL (CTDIvol)" : "Above DRL (DLP)",
        DrlState.Within => "Within DRL",
        _ => "No DRL"
    };

    /// <summary>The status badge class: Fail above, Pass within, Neutral without a DRL.</summary>
    public string StateClass => State switch { DrlState.Above => "Fail", DrlState.Within => "Pass", _ => "Neutral" };

    public string CountText => Count.ToString(CultureInfo.CurrentCulture);
    public string RegionText => Region ?? "—";
    public string CtdivolText => Pair(CtdivolMedian, CtdivolP75);
    public string DlpText => Pair(DlpMedian, DlpP75);
    public string SsdeText => DoseMonitoringStats.Format(SsdeMedian);
    public string DrlText => Drl is { } d ? $"{d.Exam}: {DoseMonitoringStats.Format(d.CtdivolMgy)} mGy · {DoseMonitoringStats.Format(d.DlpMgyCm)} mGy·cm" : "—";
    public string AboveNotificationText => AboveNotificationLevel.ToString(CultureInfo.CurrentCulture);

    private static string Pair(double? median, double? p75) =>
        median is null ? "—" : $"{DoseMonitoringStats.Format(median)} / {DoseMonitoringStats.Format(p75)}";
}

/// <summary>The Dose Monitoring statistics (pure): per protocol count, median and 75th percentile, compared with the DRLs.</summary>
public static class DoseMonitoringStats
{
    public const string KindCt = "CT";
    public const string KindProjection = "Projection";

    /// <summary>
    /// The protocols of <paramref name="studies"/> (names compared ignoring case and spacing), most studies first: count, median and
    /// 75th percentile CTDIvol and DLP, median SSDE, the DRL (<see cref="DoseReferenceLevels.For"/>) and how many studies reach the
    /// lowest CT notification level (DLP).
    /// </summary>
    public static IReadOnlyList<DoseProtocolStats> ByProtocol(IEnumerable<DoseMonitoringStudy> studies, IReadOnlyList<double>? ctLevels)
    {
        var lowest = ctLevels is { Count: > 0 } ? ctLevels.Min() : (double?)null;
        return studies
            .GroupBy(s => (s.Protocol ?? string.Empty).Norm())
            .Select(g =>
            {
                var list = g.ToList();
                var name = list.Select(s => s.Protocol.NullIfBlank()).FirstOrDefault(p => p is not null) ?? "(no protocol)";
                var region = list.Select(s => s.TargetRegion.NullIfBlank()).OfType<string>()
                    .GroupBy(r => r, StringComparer.OrdinalIgnoreCase).OrderByDescending(r => r.Count()).Select(r => r.Key).FirstOrDefault();
                var ctdi = list.Select(s => s.CtdivolMgy).OfType<double>().ToList();
                var dlp = list.Select(s => s.DlpMgyCm).OfType<double>().ToList();
                var ssde = list.Select(s => s.SsdeMgy).OfType<double>().ToList();
                var above = lowest is { } l ? list.Count(s => s.DlpMgyCm >= l) : 0;
                return new DoseProtocolStats(name, region, list.Count, Percentile(ctdi, 50), Percentile(ctdi, 75), Percentile(dlp, 50),
                    Percentile(dlp, 75), Percentile(ssde, 50), DoseReferenceLevels.For(name, region), above);
            })
            .OrderByDescending(r => r.Count).ThenBy(r => r.Protocol, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The <paramref name="percent"/>th percentile with linear interpolation between ranks (Excel PERCENTILE.INC); null for no values.</summary>
    public static double? Percentile(IReadOnlyCollection<double> values, double percent)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(v => v).ToArray();
        var rank = percent / 100.0 * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }

    /// <summary>A dose value with three significant figures (as the worksheet shows results), or "—".</summary>
    public static string Format(double? value) => value is { } v ? DoseWorksheet.F(v) : "—";

    public static readonly IReadOnlyList<string> CsvHeaders = new[]
    {
        "Protocol", "Region", "Studies", "CTDIvol median (mGy)", "CTDIvol 75th percentile (mGy)", "DLP median (mGy·cm)",
        "DLP 75th percentile (mGy·cm)", "SSDE median (mGy)", "DRL exam", "DRL CTDIvol (mGy)", "DRL DLP (mGy·cm)", "Compared with DRL",
        "At or above a CT notification level"
    };

    /// <summary>The CSV rows of the table (invariant numbers), then a blank row and the DRL source line.</summary>
    public static IEnumerable<IEnumerable<string?>> CsvRows(IEnumerable<DoseProtocolStats> rows)
    {
        static string? N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var r in rows)
            yield return new[]
            {
                r.Protocol, r.Region, r.Count.ToString(CultureInfo.InvariantCulture), N(r.CtdivolMedian), N(r.CtdivolP75), N(r.DlpMedian),
                N(r.DlpP75), N(r.SsdeMedian), r.Drl?.Exam, N(r.Drl?.CtdivolMgy), N(r.Drl?.DlpMgyCm), r.StateText,
                r.AboveNotificationLevel.ToString(CultureInfo.InvariantCulture)
            };
        yield return Array.Empty<string?>();
        yield return new[] { DoseReferenceLevels.Source };
    }
}
