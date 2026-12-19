using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// One CT Acquisition (TID 10013) of a radiation dose structured report: the scanner's protocol name, the target region, the
/// CT dose values and the X-ray source's kVp. Read by <c>Services/Dicom/RdsrReader</c>.
/// </summary>
public sealed record RdsrAcquisition
{
    /// <summary>Acquisition Protocol (DCM 125203) as the scanner wrote it.</summary>
    public string? Protocol { get; init; }

    /// <summary>Target Region (DCM 123014): the code meaning ("Chest", "Abdomen and Pelvis").</summary>
    public string? TargetRegion { get; init; }

    /// <summary>A localizer (CT Acquisition Type 113805 Constant Angle Acquisition): left out of the exam's CTDIvol and main protocol.</summary>
    public bool IsLocalizer { get; init; }

    /// <summary>Mean CTDIvol (DCM 113830) in mGy.</summary>
    public double? CtdivolMgy { get; init; }

    /// <summary>DLP (DCM 113838) in mGy·cm.</summary>
    public double? DlpMgyCm { get; init; }

    /// <summary>The CTDIvol phantom diameter in cm (113690 IEC Head 16, 113691 IEC Body 32); null when not given or another phantom.</summary>
    public int? PhantomCm { get; init; }

    /// <summary>KVP (DCM 113733) of the first X-ray source.</summary>
    public double? Kvp { get; init; }

    /// <summary>Size Specific Dose Estimation (DCM 113930) in mGy, when the scanner wrote it.</summary>
    public double? SsdeMgy { get; init; }

    /// <summary>Scanning Length (DCM 113825) in cm, when the scanner wrote it (B5.20).</summary>
    public double? ScanLengthCm { get; init; }
}

/// <summary>
/// What a radiation dose structured report (RDSR, X-Ray Radiation Dose SR) says about one study: its identity, the device, the
/// CT accumulated DLP and acquisitions (TID 10011), or the projection X-ray totals (TID 10001: KAP and reference point air
/// kerma). Patient name and ID are never read; the dose monitoring table keeps only hashes of the Study Instance UID and accession number.
/// </summary>
public sealed record RdsrStudy
{
    public string? StudyInstanceUid { get; init; }
    public DateTime? StudyDate { get; init; }
    public string? StudyDescription { get; init; }
    public string? AccessionNumber { get; init; }

    /// <summary>Device Serial Number (0018,1000), else the Device Observer Serial Number (DCM 121012) of the report.</summary>
    public string? DeviceSerial { get; init; }

    public string? StationName { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }

    /// <summary>CT Dose Length Product Total (DCM 113813) in mGy·cm.</summary>
    public double? DlpTotalMgyCm { get; init; }

    /// <summary>Dose Area Product Total (DCM 113722) in Gy·cm² (projection X-ray).</summary>
    public double? KapTotalGyCm2 { get; init; }

    /// <summary>Dose (RP) Total (DCM 113725), the reference point air kerma, in mGy (projection X-ray).</summary>
    public double? AirKermaTotalMgy { get; init; }

    public IReadOnlyList<RdsrAcquisition> Acquisitions { get; init; } = Array.Empty<RdsrAcquisition>();

    /// <summary>
    /// Who did the exam (B5.22): Operators' Name (0008,1070), else Performing Physician's Name (0008,1050), as "Last, First"; null
    /// when the report has neither (common). A clinician's name, not a patient's: shown pseudonymised unless the user turns names on.
    /// </summary>
    public string? OperatorName { get; init; }

    /// <summary>The mammography irradiation events (B5.17: target/filter, compression thickness, kVp, header dose); empty for other reports.</summary>
    public IReadOnlyList<MammoEvent> MammoEvents { get; init; } = Array.Empty<MammoEvent>();

    /// <summary>The patient's age in years from Patient's Age (0010,1010: "007Y", "018M", "006W", "010D"); for the paediatric size bands (DOS.15).</summary>
    public double? PatientAgeYears { get; init; }

    /// <summary>Patient's Weight (0010,1030) in kg, when the report has it (DOS.15).</summary>
    public double? PatientWeightKg { get; init; }

    /// <summary>The projection X-ray irradiation events (TID 10003) with the values the skin dose map needs (DOS.03); empty for CT.</summary>
    public IReadOnlyList<SkinDoseEvent> IrradiationEvents { get; init; } = Array.Empty<SkinDoseEvent>();

    /// <summary>"007Y" → 7, "018M" → 1.5, "006W" → 0.115, "010D" → 0.027; null when blank or not a DICOM age string.</summary>
    public static double? AgeYears(string? dicomAge)
    {
        var text = dicomAge?.Trim().ToUpperInvariant();
        if (text is not { Length: >= 2 } || !int.TryParse(text[..^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n))
            return null;
        return text[^1] switch { 'Y' => n, 'M' => n / 12.0, 'W' => n * 7 / 365.25, 'D' => n / 365.25, _ => null };
    }

    /// <summary>A CT dose report: it has CT acquisitions or a CT DLP total.</summary>
    public bool IsCt => Acquisitions.Count > 0 || DlpTotalMgyCm is not null;

    /// <summary>True when the report gave any dose value this app reads.</summary>
    public bool HasDoseValues => TotalDlpMgyCm is not null || PeakCtdivolMgy is not null || KapTotalGyCm2 is not null || AirKermaTotalMgy is not null;

    /// <summary>The CT acquisitions that are not localizers.</summary>
    public IEnumerable<RdsrAcquisition> Scans => Acquisitions.Where(a => !a.IsLocalizer);

    /// <summary>The DLP total, else the sum of the acquisitions' DLP; null when neither is given.</summary>
    public double? TotalDlpMgyCm => DlpTotalMgyCm
                                    ?? (Acquisitions.Any(a => a.DlpMgyCm is not null) ? Acquisitions.Sum(a => a.DlpMgyCm ?? 0) : null);

    /// <summary>The scan (not a localizer) with the highest DLP, else the highest CTDIvol: the exam's main acquisition.</summary>
    public RdsrAcquisition? Main => Scans.OrderByDescending(a => a.DlpMgyCm ?? -1).ThenByDescending(a => a.CtdivolMgy ?? -1).FirstOrDefault()
                                    ?? Acquisitions.FirstOrDefault();

    /// <summary>The scan with the highest CTDIvol (the exam's CTDIvol, compared with a DRL); null when no scan has one.</summary>
    public RdsrAcquisition? Peak => Scans.Where(a => a.CtdivolMgy is not null).OrderByDescending(a => a.CtdivolMgy).FirstOrDefault();

    public double? PeakCtdivolMgy => Peak?.CtdivolMgy;

    /// <summary>The highest SSDE of the scans; null when the scanner wrote none.</summary>
    public double? PeakSsdeMgy => Scans.Select(a => a.SsdeMgy).OfType<double>().Cast<double?>().DefaultIfEmpty(null).Max();

    /// <summary>
    /// The exam's scan length in cm (B5.20): the longest Scanning Length (DCM 113825) of the scans, else DLP ÷ CTDIvol of the main acquisition
    /// (DLP = CTDIvol × length). Null when neither is possible.
    /// </summary>
    public double? ScanLengthCm => Scans.Select(a => a.ScanLengthCm).OfType<double>().Where(v => v > 0).Cast<double?>().Max()
                                   ?? (Main is { DlpMgyCm: > 0 and var dlp, CtdivolMgy: > 0 and var ctdi } ? dlp / ctdi : null);

    /// <summary>True when <see cref="ScanLengthCm"/> is DLP ÷ CTDIvol, not a length the scanner wrote.</summary>
    public bool ScanLengthDerived => !Scans.Any(a => a.ScanLengthCm is > 0);

    /// <summary>The protocol the study is counted under: the main acquisition's protocol, else the study description.</summary>
    public string? Protocol => (Main?.Protocol).NullIfBlank() ?? StudyDescription.NullIfBlank();
}
