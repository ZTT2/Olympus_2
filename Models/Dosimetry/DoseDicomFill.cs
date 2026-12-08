using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// What a DICOM header (or a series of them) says about an exam, for *Fill from DICOM…* in the dose report editor. Read by
/// <c>Services/Dicom/DoseHeaderReader</c>; patient values are held in memory only, like every DICOM header.
/// </summary>
public sealed record DoseDicomValues
{
    public string? Modality { get; init; }
    public DateTime? StudyDate { get; init; }
    public string? StudyDescription { get; init; }
    public string? PatientName { get; init; }
    public string? PatientId { get; init; }
    public DateTime? PatientBirthDate { get; init; }

    /// <summary>Patient's Sex (0010,0040): M, F or O.</summary>
    public string? PatientSex { get; init; }

    /// <summary>Patient's Age (0010,1010) as written, e.g. "034Y".</summary>
    public string? PatientAge { get; init; }

    /// <summary>Patient's Size (0010,1020) in m.</summary>
    public double? PatientSizeM { get; init; }

    /// <summary>Patient's Weight (0010,1030) in kg.</summary>
    public double? PatientWeightKg { get; init; }

    public double? Kvp { get; init; }
    public double? Mas { get; init; }

    /// <summary>CTDIvol in mGy: the mean over the series' images that have it.</summary>
    public double? Ctdivol { get; init; }

    /// <summary>Kerma-area product in Gy·cm².</summary>
    public double? Kap { get; init; }

    /// <summary>The imaged length in cm: first to last slice position plus one slice thickness (series of two or more slices).</summary>
    public double? ScanLengthCm { get; init; }

    /// <summary>Body Part Examined (0018,0015) as written.</summary>
    public string? BodyPart { get; init; }

    /// <summary>The CTDI phantom diameter in cm (16 head, 32 body) from the CTDI Phantom Type Code Sequence.</summary>
    public int? PhantomCm { get; init; }

    /// <summary>True when the file read was a radiation dose structured report (RDSR); its dose totals are not read yet.</summary>
    public bool IsDoseReport { get; init; }
}

/// <summary>
/// Which dose report editor values a DICOM header fills (pure). Only empty values are filled; a value already there is kept
/// and named as kept when the header says something else.
/// </summary>
public static class DoseDicomFill
{
    /// <summary>"Filled: CTDIvol, kVp, exam date." plus what was kept; "Nothing to fill…" when nothing changed.</summary>
    public static string Summary(IReadOnlyList<string> filled, IReadOnlyList<string> kept, bool isDoseReport)
    {
        var parts = new List<string> { filled.Count > 0 ? $"Filled: {string.Join(", ", filled)}." : "Nothing to fill from this DICOM." };
        if (kept.Count > 0) parts.Add($"Kept your values: {string.Join(", ", kept)}.");
        if (isDoseReport) parts.Add("Dose totals in a dose report (RDSR) aren't read yet.");
        return string.Join(" ", parts);
    }

    /// <summary>The exam type a modality suggests: CT → CT; CR, DX, MG → Radiography; RF, XA → Fluoroscopy; else null.</summary>
    public static string? ExamTypeFor(string? modality) => modality?.Trim().ToUpperInvariant() switch
    {
        "CT" => DoseReport.Ct,
        "CR" or "DX" or "MG" or "RG" => DoseReport.Radiography,
        "RF" or "XA" => DoseReport.Fluoroscopy,
        _ => null
    };

    /// <summary>
    /// The exam type to switch to: the modality's, when it differs and no worksheet value is typed yet; null to keep the current
    /// one. A fetal dose report is never switched (its CT method takes CTDIvol too).
    /// </summary>
    public static string? ExamTypeToSet(string currentExamType, bool worksheetEmpty, DoseDicomValues values)
    {
        var suggested = ExamTypeFor(values.Modality);
        if (suggested is null || suggested == currentExamType || currentExamType == DoseReport.Fetal || !worksheetEmpty) return null;
        return suggested;
    }

    /// <summary>
    /// The worksheet values the header gives for the fields shown (<paramref name="fields"/>), by field key, and their names. A
    /// field that already has a value is not in the result; it is named in <paramref name="kept"/> when the header differs.
    /// </summary>
    public static Dictionary<string, string> WorksheetValues(IEnumerable<DoseField> fields, IReadOnlyDictionary<string, string?> current,
        DoseDicomValues values, List<string> filled, List<string> kept)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            var (text, name) = field.Key switch
            {
                "kvp" => (Number(values.Kvp), "kVp"),
                "mas" => (Number(values.Mas), "mAs"),
                "ctdi" => (Number(values.Ctdivol), "CTDIvol"),
                "kap" => (Number(values.Kap), "KAP"),
                "length" => (Number(values.ScanLengthCm), "scan length (from the slice positions)"),
                "region" => (Region(values.BodyPart), "body region"),
                "phantom" => (values.PhantomCm?.ToString(CultureInfo.CurrentCulture), "CTDI phantom"),
                _ => (null, field.Label),
            };
            if (text is null) continue;
            var now = current.TryGetValue(field.Key, out var v) ? v?.Trim() : null;
            if (string.IsNullOrEmpty(now))
            {
                result[field.Key] = text;
                filled.Add(name);
            }
            else if (!SameNumberOrText(now, text)) kept.Add(name);
        }
        return result;
    }

    /// <summary>The worksheet's body region (Head, Neck, Chest, Abdomen, Pelvis) for a Body Part Examined value; null for others.</summary>
    public static string? Region(string? bodyPart)
    {
        var b = bodyPart?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(b)) return null;
        if (b.Contains("HEAD") || b.Contains("BRAIN") || b.Contains("SKULL")) return "Head";
        if (b.Contains("NECK")) return "Neck";
        if (b.Contains("CHEST") || b.Contains("THORAX") || b.Contains("LUNG")) return "Chest";
        if (b.Contains("ABDOMEN") || b.Contains("ABD")) return "Abdomen";
        if (b.Contains("PELVIS")) return "Pelvis";
        return null;
    }

    /// <summary>"Exam: …" and "Patient: sex F · age 034Y · height 1.65 m · weight 70 kg" lines for the notes; empty when the header has neither.</summary>
    public static string NotesText(DoseDicomValues values)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(values.StudyDescription)) lines.Add("Exam: " + values.StudyDescription.Trim());
        var patient = new List<string>();
        if (!string.IsNullOrWhiteSpace(values.PatientSex)) patient.Add("sex " + values.PatientSex.Trim());
        if (!string.IsNullOrWhiteSpace(values.PatientAge)) patient.Add("age " + values.PatientAge.Trim());
        if (values.PatientSizeM is { } m and > 0) patient.Add($"height {Number(m)} m");
        if (values.PatientWeightKg is { } kg and > 0) patient.Add($"weight {Number(kg)} kg");
        if (patient.Count > 0) lines.Add("Patient: " + string.Join(" · ", patient));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>A DICOM person name ("DOE^JANE") as "DOE, JANE".</summary>
    public static string? PersonName(string? dicomName)
    {
        if (string.IsNullOrWhiteSpace(dicomName)) return null;
        var parts = dicomName.Split('^').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        return parts.Count switch
        {
            0 => null,
            1 => parts[0],
            _ => parts[0] + ", " + string.Join(" ", parts.Skip(1)),
        };
    }

    /// <summary>A value as the worksheet shows it: up to three decimals, the current culture.</summary>
    public static string? Number(double? value) =>
        value is { } v && double.IsFinite(v) ? Math.Round(v, 3).ToString("0.###", CultureInfo.CurrentCulture) : null;

    private static bool SameNumberOrText(string a, string b)
    {
        if (DoseWorksheet.TryNumber(a, out var x) && DoseWorksheet.TryNumber(b, out var y)) return Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y));
        return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
