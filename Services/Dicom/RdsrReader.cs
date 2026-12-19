using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads a radiation dose structured report (RDSR: X-Ray Radiation Dose SR, SOP 1.2.840.10008.5.1.4.1.1.88.67, or an SR titled
/// DCM 113701) with fo-dicom by walking its Content Sequence by concept codes. CT (TID 10011): CT Dose Length Product Total
/// (113813) and each CT Acquisition (113819, TID 10013): Acquisition Protocol (125203), Target Region (123014), CT Acquisition
/// Type (113820; 113805 is a localizer), Mean CTDIvol (113830), DLP (113838), CTDIw Phantom Type (113835), KVP (113733) and
/// Size Specific Dose Estimation (113930). Projection X-ray (TID 10001): Dose Area Product Total (113722) and Dose (RP) Total
/// (113725); per irradiation event (113706, TID 10003) the positioner angles (112011, 112012), Dose (RP) (113738), DAP (122130) and
/// the source distances (113737, 113750) for the skin dose map (DOS.03). Patient's Age and Weight are read for the paediatric bands
/// (DOS.15). Values are converted to mGy, mGy·cm and Gy·cm² from their measurement units. The patient name and ID are not read.
/// </summary>
public static class RdsrReader
{
    public const string RdsrSopClass = "1.2.840.10008.5.1.4.1.1.88.67";

    /// <summary>At most this many files are read from a folder.</summary>
    public const int MaxFiles = 20000;

    private const string ReportTitle = "113701";
    private const string CtAccumulated = "113811";
    private const string DlpTotal = "113813";
    private const string CtAcquisition = "113819";
    private const string AcquisitionProtocol = "125203";
    private const string TargetRegion = "123014";
    private const string AcquisitionType = "113820";
    private const string ConstantAngle = "113805";
    private const string MeanCtdivol = "113830";
    private const string Dlp = "113838";
    private const string PhantomType = "113835";
    private const string Kvp = "113733";
    private const string Ssde = "113930";
    private const string DapTotal = "113722";
    private const string DoseRpTotal = "113725";
    private const string DeviceObserverSerial = "121012";
    private const string IrradiationEvent = "113706";
    private const string PrimaryAngle = "112011";
    private const string SecondaryAngle = "112012";
    private const string EventDoseRp = "113738";
    private const string EventDap = "122130";
    private const string SourceToIrp = "113737";
    private const string SourceToIsocentre = "113750";

    /// <summary>True for a dose report: the RDSR SOP class, or an SR whose document title is DCM 113701.</summary>
    public static bool IsDoseReport(DicomDataset ds) =>
        DicomFileReader.Text(ds, DicomTag.SOPClassUID) == RdsrSopClass || ConceptCode(ds) == ReportTitle;

    /// <summary>The report read from a data set; null when it is not a dose report.</summary>
    public static RdsrStudy? Read(DicomDataset ds)
    {
        if (!IsDoseReport(ds)) return null;
        var state = new WalkState();
        Walk(ds, state, null, null);

        return new RdsrStudy
        {
            StudyInstanceUid = DicomFileReader.Text(ds, DicomTag.StudyInstanceUID),
            StudyDate = DicomFileReader.Date(ds, DicomTag.StudyDate),
            StudyDescription = DicomFileReader.Text(ds, DicomTag.StudyDescription),
            AccessionNumber = DicomFileReader.Text(ds, DicomTag.AccessionNumber),
            DeviceSerial = DicomFileReader.Text(ds, DicomTag.DeviceSerialNumber).NullIfBlank() ?? state.ObserverSerial,
            StationName = DicomFileReader.Text(ds, DicomTag.StationName),
            Manufacturer = DicomFileReader.Text(ds, DicomTag.Manufacturer),
            Model = DicomFileReader.Text(ds, DicomTag.ManufacturerModelName),
            DlpTotalMgyCm = state.DlpTotal,
            KapTotalGyCm2 = state.DapTotal,
            AirKermaTotalMgy = state.RpTotal,
            Acquisitions = state.Acquisitions.Select(a => a.Build()).ToList(),
            PatientAgeYears = RdsrStudy.AgeYears(DicomFileReader.Text(ds, DicomTag.PatientAge)),
            PatientWeightKg = double.TryParse(DicomFileReader.Text(ds, DicomTag.PatientWeight), NumberStyles.Float, CultureInfo.InvariantCulture, out var kg)
                              && double.IsFinite(kg) && kg > 0 ? kg : null,
            IrradiationEvents = state.Events.Select(e => e.Build()).OfType<SkinDoseEvent>().ToList(),
        };
    }

    /// <summary>The report in a file; null when the file is not DICOM or not a dose report.</summary>
    public static RdsrStudy? ReadFile(string path)
    {
        DicomSetup.EnsureInitialised();
        return Open(path) is { } ds ? Read(ds) : null;
    }

    /// <summary>
    /// The dose reports in a folder (subfolders included, DICOMDIR left out), or the one file named; <paramref name="otherFiles"/>
    /// counts the files that are not a dose report (not DICOM, or images).
    /// </summary>
    public static List<RdsrStudy> ReadAll(string path, out int otherFiles, CancellationToken ct = default)
    {
        otherFiles = 0;
        IEnumerable<string> files = Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), "DICOMDIR", StringComparison.OrdinalIgnoreCase))
                .Take(MaxFiles)
            : File.Exists(path) ? new[] { path } : Array.Empty<string>();
        DicomSetup.EnsureInitialised();
        var reports = new List<RdsrStudy>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (Open(file) is { } ds && Read(ds) is { } report) reports.Add(report);
            else otherFiles++;
        }
        return reports;
    }

    private sealed class WalkState
    {
        public double? DlpTotal;
        public double? DapTotal;
        public double? RpTotal;
        public string? ObserverSerial;
        public readonly List<AcquisitionBuilder> Acquisitions = new();
        public readonly List<EventBuilder> Events = new();
    }

    // One projection irradiation event (TID 10003) for the skin dose map (DOS.03); kept only when it has its primary angle and Ka,r.
    private sealed class EventBuilder
    {
        public double? Primary, Secondary, Kar, Kap, ToIrp, ToIso;

        public SkinDoseEvent? Build() => Kar is { } kar && Primary is { } p ? new SkinDoseEvent(p, Secondary ?? 0, kar, Kap, ToIrp, ToIso) : null;
    }

    private sealed class AcquisitionBuilder
    {
        public string? Protocol;
        public string? Region;
        public bool Localizer;
        public double? Ctdivol;
        public double? Dlp;
        public int? Phantom;
        public double? Kvp;
        public double? Ssde;
        public double? WedCm;
        public double? EffectiveCm;

        public RdsrAcquisition Build() => new()
        {
            Protocol = Protocol, TargetRegion = Region, IsLocalizer = Localizer, CtdivolMgy = Ctdivol, DlpMgyCm = Dlp,
            PhantomCm = Phantom, Kvp = Kvp, SsdeMgy = Ssde, WaterEquivalentDiameterMm = WedCm * 10, EffectiveDiameterMm = EffectiveCm * 10
        };
    }

    // Every content item below a container, depth first. Values inside a CT Acquisition go to it; the first value of each wins
    // (a second X-ray source's kVp does not replace the first).
    private static void Walk(DicomDataset container, WalkState state, AcquisitionBuilder? acquisition, EventBuilder? irradiation)
    {
        if (!container.TryGetSequence(DicomTag.ContentSequence, out var items)) return;
        foreach (var item in items.Items)
        {
            var code = ConceptCode(item);
            if (code == CtAcquisition)
            {
                var a = new AcquisitionBuilder();
                state.Acquisitions.Add(a);
                Walk(item, state, a, null);
                continue;
            }

            if (code == IrradiationEvent)
            {
                var e = new EventBuilder();
                state.Events.Add(e);
                Walk(item, state, null, e);
                continue;
            }

            // B4.03: the patient size the scanner wrote with its SSDE (TID 10013's Size Specific Dose Estimation content), read by the
            // concept's meaning so it does not hang on one code version: a Water Equivalent Diameter, else a Derived Effective Diameter
            if (acquisition is not null && ConceptMeaning(item) is { } meaning)
            {
                if (meaning.Contains("water equivalent diameter", StringComparison.OrdinalIgnoreCase) && !meaning.Contains("method", StringComparison.OrdinalIgnoreCase))
                    acquisition.WedCm ??= Number(item, UnitScale.Length);
                else if (meaning.Contains("effective diameter", StringComparison.OrdinalIgnoreCase))
                    acquisition.EffectiveCm ??= Number(item, UnitScale.Length);
            }

            switch (code)
            {
                case DlpTotal when acquisition is null:
                    state.DlpTotal ??= Number(item, UnitScale.DoseLength);
                    break;
                case DapTotal when acquisition is null:
                    state.DapTotal ??= Number(item, UnitScale.Kap);
                    break;
                case DoseRpTotal when acquisition is null:
                    state.RpTotal ??= Number(item, UnitScale.Dose);
                    break;
                case DeviceObserverSerial:
                    state.ObserverSerial ??= DicomFileReader.Text(item, DicomTag.TextValue).NullIfBlank();
                    break;
                case AcquisitionProtocol when acquisition is not null:
                    acquisition.Protocol ??= DicomFileReader.Text(item, DicomTag.TextValue).NullIfBlank();
                    break;
                case TargetRegion when acquisition is not null:
                    acquisition.Region ??= ValueMeaning(item);
                    break;
                case AcquisitionType when acquisition is not null:
                    acquisition.Localizer = ValueCode(item) == ConstantAngle;
                    break;
                case MeanCtdivol when acquisition is not null:
                    acquisition.Ctdivol ??= Number(item, UnitScale.Dose);
                    break;
                case Dlp when acquisition is not null:
                    acquisition.Dlp ??= Number(item, UnitScale.DoseLength);
                    break;
                case PhantomType when acquisition is not null:
                    acquisition.Phantom ??= ValueCode(item) switch { "113690" => 16, "113691" => 32, _ => null };
                    break;
                case Kvp when acquisition is not null:
                    acquisition.Kvp ??= Number(item, UnitScale.None);
                    break;
                case Ssde when acquisition is not null:
                    acquisition.Ssde ??= Number(item, UnitScale.Dose);
                    break;
                case PrimaryAngle when irradiation is not null:
                    irradiation.Primary ??= Number(item, UnitScale.None);
                    break;
                case SecondaryAngle when irradiation is not null:
                    irradiation.Secondary ??= Number(item, UnitScale.None);
                    break;
                case EventDoseRp when irradiation is not null:
                    irradiation.Kar ??= Number(item, UnitScale.Dose);
                    break;
                case EventDap when irradiation is not null:
                    irradiation.Kap ??= Number(item, UnitScale.Kap);
                    break;
                case SourceToIrp when irradiation is not null:
                    irradiation.ToIrp ??= Number(item, UnitScale.Length);
                    break;
                case SourceToIsocentre when irradiation is not null:
                    irradiation.ToIso ??= Number(item, UnitScale.Length);
                    break;
            }

            // Containers (CT Accumulated Dose Data, CT Dose, CT Acquisition Parameters, X-Ray Source Parameters…) are walked into.
            if (code == CtAccumulated || item.Contains(DicomTag.ContentSequence)) Walk(item, state, acquisition, irradiation);
        }
    }

    private enum UnitScale
    {
        None,
        Dose,
        DoseLength,
        Kap,
        Length
    }

    /// <summary>The numeric value of a NUM item converted from its UCUM unit (mGy, mGy·cm, Gy·cm²); null when missing or unreadable.</summary>
    private static double? Number(DicomDataset item, UnitScale scale)
    {
        if (!item.TryGetSequence(DicomTag.MeasuredValueSequence, out var mv) || mv.Items.Count == 0) return null;
        var value = mv.Items[0];
        if (!double.TryParse(DicomFileReader.Text(value, DicomTag.NumericValue), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            || !double.IsFinite(v)) return null;
        var unit = value.TryGetSequence(DicomTag.MeasurementUnitsCodeSequence, out var u) && u.Items.Count > 0
            ? DicomFileReader.Text(u.Items[0], DicomTag.CodeValue)
            : null;
        return scale switch
        {
            UnitScale.Dose => unit switch { "Gy" => v * 1000, "cGy" => v * 10, "uGy" => v / 1000, _ => v },
            UnitScale.DoseLength => unit switch { "Gy.cm" => v * 1000, "mGy.mm" => v / 10, _ => v },
            UnitScale.Length => unit switch { "mm" => v / 10, "m" => v * 100, _ => v },
            UnitScale.Kap => unit switch
            {
                "Gy.m2" => v * 10000, "dGy.cm2" => v / 10, "cGy.cm2" => v / 100, "mGy.cm2" => v / 1000, "uGy.m2" => v / 100, _ => v
            },
            _ => v
        };
    }

    private static string? ConceptCode(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptNameCodeSequence, out var seq) && seq.Items.Count > 0
            ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeValue)
            : null;

    private static string? ConceptMeaning(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptNameCodeSequence, out var seq) && seq.Items.Count > 0
            ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeMeaning).NullIfBlank()
            : null;

    private static string? ValueCode(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptCodeSequence, out var seq) && seq.Items.Count > 0
            ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeValue)
            : null;

    private static string? ValueMeaning(DicomDataset item) =>
        item.TryGetSequence(DicomTag.ConceptCodeSequence, out var seq) && seq.Items.Count > 0
            ? DicomFileReader.Text(seq.Items[0], DicomTag.CodeMeaning).NullIfBlank()
            : null;

    private static DicomDataset? Open(string file)
    {
        try
        {
            return DicomFile.Open(file, FileReadOption.SkipLargeTags).Dataset;
        }
        catch (Exception e) when (e is DicomException or IOException or UnauthorizedAccessException or EndOfStreamException
                                      or InvalidOperationException or ArgumentException or FormatException)
        {
            return null;   // not DICOM, or unreadable: the other files still count
        }
    }
}
