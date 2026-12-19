using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads the mammography irradiation events of a dose report and the exposure values of a mammography image header (B5.17). An RDSR
/// item is recognised by its concept name's code meaning ("Anode Target Material", "Compression Thickness", "Average Glandular Dose",
/// "Entrance Exposure at RP"...), since vendors differ in which private or old codes they write; the units come from the item's own
/// measurement unit. A header gives KVP, target, filter, body part thickness, compression force, mAs and the organ and entrance dose.
/// No patient name or ID is read.
/// </summary>
public static class MammoRdsr
{
    private const string EventCode = "113706";

    /// <summary>The Breast Tomosynthesis Image Storage SOP class.</summary>
    public const string TomosynthesisSop = "1.2.840.10008.5.1.4.1.1.13.1.3";

    /// <summary>The Organ Dose attribute (0040,0316) of an image header is in dGy (DICOM PS3.3 C.8.11.1 / C.8.7.3): multiply by this for mGy.</summary>
    public const double OrganDoseDgyToMgy = 100;

    /// <summary>A header organ dose above this many mGy (after conversion) is not a plausible per-view average glandular dose; see <see cref="IsAbsurdHeaderDose"/>.</summary>
    public const double AbsurdHeaderDoseMgy = 50;

    /// <summary>True when a header dose in mGy is implausible for one mammography view (zero, negative or above <see cref="AbsurdHeaderDoseMgy"/>); only a flag, the value is not rewritten.</summary>
    public static bool IsAbsurdHeaderDose(double? mgy) => mgy is { } v && (v <= 0 || v > AbsurdHeaderDoseMgy);

    /// <summary>The mammography events of a report: those with a compression thickness, a header dose or a target/filter. Empty for CT and other reports.</summary>
    public static IReadOnlyList<MammoEvent> Events(DicomDataset ds)
    {
        var events = new List<MammoEvent>();
        Collect(ds, events);
        return events.Where(e => e.ThicknessMm is not null || e.HeaderAgdMgy is not null || e.Target is not null).ToList();
    }

    private static void Collect(DicomDataset container, List<MammoEvent> events)
    {
        if (!container.TryGetSequence(DicomTag.ContentSequence, out var items)) return;
        foreach (var item in items.Items)
        {
            var meaning = Meaning(item);
            if (ConceptCode(item) == EventCode || meaning.Contains("irradiation event x-ray data", StringComparison.Ordinal))
                events.Add(Build(item));
            else Collect(item, events);
        }
    }

    private sealed class Acc
    {
        public string? Laterality, View, Target, Filter, EventType, Text;
        public double? Kvp, Thickness, Mas, Ma, TimeMs, Force, Agd, Organ, Esak, Hvl, Sid;
    }

    private static MammoEvent Build(DicomDataset eventItem)
    {
        var a = new Acc();
        Walk(eventItem, a);
        var tomo = (a.EventType is { } t && !t.Contains("stationary", StringComparison.OrdinalIgnoreCase)) ||
                   (a.Text ?? string.Empty).Contains("tomo", StringComparison.OrdinalIgnoreCase) ||
                   (a.View ?? string.Empty).Contains("tomo", StringComparison.OrdinalIgnoreCase);
        var organ = a.Organ;   // an RDSR item carries its own unit, already converted to mGy by Dose()
        return new MammoEvent
        {
            Laterality = a.Laterality, View = a.View, IsTomo = tomo, Kvp = a.Kvp, Target = a.Target, Filter = a.Filter, ThicknessMm = a.Thickness,
            Mas = a.Mas ?? (a.Ma is { } ma && a.TimeMs is { } ms ? ma * ms / 1000 : null), SidCm = a.Sid, ForceN = a.Force,
            HeaderAgdMgy = a.Agd ?? organ, EsakMgy = a.Esak, HvlMm = a.Hvl
        };
    }

    private static void Walk(DicomDataset container, Acc a)
    {
        if (!container.TryGetSequence(DicomTag.ContentSequence, out var items)) return;
        foreach (var item in items.Items)
        {
            var m = Meaning(item);
            switch (m)
            {
                case "kvp": a.Kvp ??= Number(item, 1); break;
                case "anode target material": a.Target ??= CodeMeaning(item); break;
                case "x-ray filter material" or "xray filter material" or "filter material": a.Filter ??= CodeMeaning(item); break;
                case "exposure": a.Mas ??= Number(item, 1) is { } v ? (UnitCode(item) is "uAs" or "uA.s" ? v / 1000 : v) : null; break;
                case "x-ray tube current" or "xray tube current" or "average x-ray tube current": a.Ma ??= Number(item, 1); break;
                case "exposure time": a.TimeMs ??= Number(item, 1) is { } t ? (UnitCode(item) == "s" ? t * 1000 : t) : null; break;
                case "average glandular dose" or "mean glandular dose": a.Agd ??= Number(item, Dose(item)); break;
                case "organ dose": a.Organ ??= Number(item, Dose(item)); break;
                case "entrance exposure at rp" or "entrance exposure": a.Esak ??= Number(item, Dose(item)); break;
                case "half value layer": a.Hvl ??= Number(item, UnitCode(item) == "cm" ? 10 : 1); break;
                case "compression force" or "paddle force": a.Force ??= Number(item, UnitCode(item) == "daN" ? 10 : 1); break;
                case "image view": a.View ??= CodeMeaning(item); break;
                case "laterality" or "image laterality": a.Laterality ??= Side(CodeMeaning(item)); break;
                case "irradiation event type": a.EventType ??= CodeMeaning(item); break;
                case "acquisition protocol": a.Text ??= DicomFileReader.Text(item, DicomTag.TextValue); break;
                case "distance source to detector":
                    a.Sid ??= Number(item, UnitCode(item) switch { "mm" => 0.1, "m" => 100, _ => 1 });
                    break;
                default:
                    if (m.Contains("thickness", StringComparison.Ordinal) && (m.Contains("compression") || m.Contains("breast") || m.Contains("body part")))
                        a.Thickness ??= Number(item, UnitCode(item) switch { "cm" => 10, "m" => 1000, _ => 1 });
                    break;
            }

            if (item.Contains(DicomTag.ContentSequence)) Walk(item, a);
        }
    }

    /// <summary>The scale to mGy of a dose item from its unit (Gy → 1000, cGy → 10, mGy → 1, uGy → 0.001).</summary>
    private static double Dose(DicomDataset item) => UnitCode(item) switch { "Gy" => 1000, "dGy" => 100, "cGy" => 10, "uGy" => 0.001, _ => 1 };

    private static string Meaning(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptNameCodeSequence, out var seq) && seq.Items.Count > 0
            ? (DicomFileReader.Text(seq.Items[0], DicomTag.CodeMeaning) ?? string.Empty).Trim().ToLowerInvariant()
            : string.Empty;

    private static string? ConceptCode(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptNameCodeSequence, out var seq) && seq.Items.Count > 0 ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeValue) : null;

    private static string? CodeMeaning(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptCodeSequence, out var seq) && seq.Items.Count > 0
            ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeMeaning).NullIfBlank()
            : null;

    private static string? UnitCode(DicomDataset item) =>
        item.TryGetSequence(DicomTag.MeasuredValueSequence, out var mv) && mv.Items.Count > 0 &&
        mv.Items[0].TryGetSequence(DicomTag.MeasurementUnitsCodeSequence, out var u) && u.Items.Count > 0
            ? DicomFileReader.Text(u.Items[0], DicomTag.CodeValue)
            : null;

    private static double? Number(DicomDataset item, double scale)
    {
        if (!item.TryGetSequence(DicomTag.MeasuredValueSequence, out var mv) || mv.Items.Count == 0) return null;
        return double.TryParse(DicomFileReader.Text(mv.Items[0], DicomTag.NumericValue), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? v * scale
            : null;
    }

    /// <summary>"Left" → "L", "Right" → "R", "Bilateral" or other text as it is.</summary>
    internal static string? Side(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "left" or "l" => "L", "right" or "r" => "R", _ => text.NullIfBlank()
    };

    /// <summary>True for a mammography image: modality MG, or a breast tomosynthesis image.</summary>
    public static bool IsMammographyImage(DicomDataset ds) =>
        !RdsrReader.IsDoseReport(ds) && (DicomFileReader.Text(ds, DicomTag.Modality) == "MG" || DicomFileReader.Text(ds, DicomTag.SOPClassUID) == TomosynthesisSop);

    /// <summary>The exposure an image header describes; null when it is not a mammography image.</summary>
    public static MammoEvent? FromImage(DicomDataset ds)
    {
        if (!IsMammographyImage(ds)) return null;
        var mas = DicomTagMap.Number(ds, DicomTag.Exposure) ?? (DicomTagMap.Number(ds, DicomTag.ExposureInuAs) is { } uas ? uas / 1000 : null);
        var organ = DicomTagMap.Number(ds, DicomTag.OrganDose) * OrganDoseDgyToMgy;   // (0040,0316) is in dGy
        var filters = DicomFileReader.Text(ds, DicomTag.FilterMaterial);
        return new MammoEvent
        {
            Laterality = Side(DicomFileReader.Text(ds, DicomTag.ImageLaterality).NullIfBlank() ?? DicomFileReader.Text(ds, DicomTag.Laterality)),
            View = DicomFileReader.Text(ds, DicomTag.ViewPosition).NullIfBlank(),
            IsTomo = DicomFileReader.Text(ds, DicomTag.SOPClassUID) == TomosynthesisSop,
            Kvp = DicomTagMap.Number(ds, DicomTag.KVP),
            Target = DicomFileReader.Text(ds, DicomTag.AnodeTargetMaterial).NullIfBlank(),
            Filter = filters?.Split('\\')[0].Trim().NullIfBlank(),
            ThicknessMm = DicomTagMap.Number(ds, DicomTag.BodyPartThickness),
            Mas = mas,
            SidCm = DicomTagMap.Number(ds, DicomTag.DistanceSourceToDetector) is { } mm ? mm / 10 : null,
            ForceN = DicomTagMap.Number(ds, DicomTag.CompressionForce),
            HeaderAgdMgy = organ,
            EsakMgy = DicomTagMap.Number(ds, DicomTag.EntranceDoseInmGy),
        };
    }

    /// <summary>At most this many files are read from a folder.</summary>
    public const int MaxFiles = 20000;

    /// <summary>The mammography exposures of the dose reports and images in a folder (subfolders included) or the one file named.</summary>
    public static List<MammoSource> ReadAll(string path, System.Threading.CancellationToken ct = default)
    {
        System.Collections.Generic.IEnumerable<string> files = System.IO.Directory.Exists(path)
            ? System.IO.Directory.EnumerateFiles(path, "*", System.IO.SearchOption.AllDirectories)
                .Where(f => !string.Equals(System.IO.Path.GetFileName(f), "DICOMDIR", StringComparison.OrdinalIgnoreCase)).Take(MaxFiles)
            : System.IO.File.Exists(path) ? new[] { path } : Array.Empty<string>();
        DicomSetup.EnsureInitialised();
        var sources = new List<MammoSource>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            DicomDataset? ds;
            try
            {
                ds = DicomFile.Open(file, FileReadOption.SkipLargeTags).Dataset;
            }
            catch (Exception e) when (e is DicomException or System.IO.IOException or UnauthorizedAccessException or InvalidOperationException
                                          or ArgumentException or FormatException)
            {
                continue;
            }

            sources.AddRange(FromDataset(ds));
        }

        return sources;
    }

    /// <summary>The exposures of one data set: each mammography event of a dose report, or the image's own.</summary>
    internal static IEnumerable<MammoSource> FromDataset(DicomDataset ds)
    {
        if (RdsrReader.Read(ds) is { MammoEvents.Count: > 0 } report)
        {
            var study = DoseMonitoringStudies.Hash(report.StudyInstanceUid) ?? string.Empty;
            var i = 0;
            foreach (var e in report.MammoEvents)
                yield return new MammoSource(e, study, DoseMonitoringStudies.Hash($"{report.StudyInstanceUid}#event{++i}") ?? string.Empty, report.StudyDate,
                    report.DeviceSerial, report.StationName, MammoExams.FromReport);
        }
        else if (FromImage(ds) is { } image && DicomFileReader.Text(ds, DicomTag.SOPInstanceUID) is { Length: > 0 } sop)
        {
            yield return new MammoSource(image, DoseMonitoringStudies.Hash(DicomFileReader.Text(ds, DicomTag.StudyInstanceUID)) ?? string.Empty,
                DoseMonitoringStudies.Hash("sop#" + sop) ?? string.Empty, DicomFileReader.Date(ds, DicomTag.StudyDate),
                DicomFileReader.Text(ds, DicomTag.DeviceSerialNumber), DicomFileReader.Text(ds, DicomTag.StationName), MammoExams.FromImage);
        }
    }
}
