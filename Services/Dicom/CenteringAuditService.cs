using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>What the centering audit made of a received series.</summary>
public enum CenteringOutcome
{
    /// <summary>Measured and stored.</summary>
    Added,

    /// <summary>No unit is switched on for the audit (the usual case): nothing was read.</summary>
    NotEnabled,

    /// <summary>Not a CT body series of an audited unit (another modality, a localizer, too few images, no matching unit).</summary>
    Skipped,

    /// <summary>The patient could not be measured (no patient found, cut off, reconstructed off the isocentre).</summary>
    NotMeasurable,

    /// <summary>Already stored.</summary>
    Duplicate
}

/// <summary>The numbers one series gave; nothing else is kept from the images.</summary>
public sealed record CenteringReading(string SeriesUid, DateTime? Date, string? Protocol, string? DeviceSerial, string? StationName, double? TableHeightMm, double? Kvp,
    CenteringMeasure Measure, int SlicesUsed);

/// <summary>
/// The patient centering audit (B5.21) on the DICOM listener: when a series has arrived (<see cref="DicomListener.SeriesSettled"/>) and its
/// unit is switched on for the audit, a few slices from the middle of the series are measured (<see cref="PatientCentering"/>) and only the
/// numbers are stored (<see cref="CenteringAudit"/>): no pixels, no patient name or ID. Off by default for every unit. The images stay where the
/// listener put them for the viewer to import; this reads them and changes nothing.
/// </summary>
public static class CenteringAuditService
{
    /// <summary>A series needs at least this many images (a localizer or a single image is not a scan).</summary>
    public const int MinimumImages = 5;

    /// <summary>At most this many slices are measured (spread over the middle 60 % of the series).</summary>
    public const int SlicesMeasured = 5;

    /// <summary>The reconstruction centre may differ from the image centre by this much before the series is not measured, mm.</summary>
    public const double CentreToleranceMm = 5;

    /// <summary>Starts auditing what the shared listener receives; call once at start-up.</summary>
    public static void Install() => DicomListener.Shared.SeriesSettled += settled => _ = Task.Run(() => OnSettled(settled));

    private static void OnSettled(DicomSeriesSettled settled)
    {
        try
        {
            if (GlobalConfig.currentUser is null) return;
            var enabled = CenteringAudit.EnabledUnits();
            if (enabled.Count == 0) return;
            var units = EquipmentManager.GetUnits().Where(u => u.id is { } id && enabled.Contains(id)).ToList();
            Process(settled.SeriesFolder, units, CenteringAudit.Add);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or DicomException)
        {
            LogService.Warn("The patient centering audit could not read a received series.", e);
        }
    }

    /// <summary>Measures the series in <paramref name="folder"/> for one of <paramref name="enabledUnits"/> and hands the numbers to <paramref name="store"/> (true when new).</summary>
    public static CenteringOutcome Process(string folder, IReadOnlyList<Units> enabledUnits, Func<CenteringSeries, bool> store)
    {
        if (enabledUnits.Count == 0) return CenteringOutcome.NotEnabled;
        var reading = Read(folder, out var skipped);
        if (reading is null) return skipped ? CenteringOutcome.Skipped : CenteringOutcome.NotMeasurable;
        var unit = SeriesUnitCheck.BestMatch(reading.DeviceSerial, reading.StationName, enabledUnits);
        if (unit?.id is not { } unitId) return CenteringOutcome.Skipped;
        var added = store(new CenteringSeries
        {
            UnitId = unitId, SeriesDate = reading.Date, SeriesKeyHash = DoseMonitoringStudies.Hash(reading.SeriesUid) ?? string.Empty, Protocol = reading.Protocol,
            VerticalMm = reading.Measure.VerticalMm, LateralMm = reading.Measure.LateralMm, ApMm = reading.Measure.ApMm, TableHeightMm = reading.TableHeightMm, Kvp = reading.Kvp
        });
        return added ? CenteringOutcome.Added : CenteringOutcome.Duplicate;
    }

    /// <summary>The numbers of the CT series in <paramref name="folder"/>; null with <paramref name="skipped"/> true when it is not a series to audit, false when it could not be measured.</summary>
    public static CenteringReading? Read(string folder, out bool skipped)
    {
        skipped = true;
        if (!Directory.Exists(folder)) return null;
        DicomSetup.EnsureInitialised();
        var headers = new List<DicomHeader>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.dcm").Take(3000))
            if (DicomFileReader.Read(file).Header is { Image: not null } h) headers.Add(h);
        if (headers.Count < MinimumImages || headers.Any(h => !string.Equals(h.Modality, "CT", StringComparison.OrdinalIgnoreCase))) return null;
        if (headers.Any(h => h.ImageType?.Contains("LOCALIZER", StringComparison.OrdinalIgnoreCase) == true)) return null;

        var ordered = headers.OrderBy(h => h.InstanceNumber ?? 0).ThenBy(h => h.FilePath, StringComparer.Ordinal).ToList();
        var from = (int)(ordered.Count * 0.2);
        var span = Math.Max(1, (int)(ordered.Count * 0.6));
        var picks = Enumerable.Range(0, Math.Min(SlicesMeasured, span)).Select(i => ordered[from + (int)((i + 0.5) * span / Math.Min(SlicesMeasured, span))]).Distinct().ToList();
        skipped = false;
        var measures = new List<CenteringMeasure>();
        foreach (var header in picks)
        {
            var frame = DicomPixelLoader.Load(header, 0);
            if (frame.IsColour || frame.RowSpacingMm is not > 0 || frame.ColumnSpacingMm is not > 0 || Math.Abs(frame.RowSpacingMm.Value - frame.ColumnSpacingMm.Value) > 0.01) continue;
            if (OffCentreReconstruction(header, frame)) return null;
            if (PatientCentering.Measure(frame.Values, frame.Height, frame.Width, frame.RowSpacingMm.Value) is { } m) measures.Add(m);
        }

        if (PatientCentering.Median(measures) is not { } measure) return null;
        var first = picks[0];
        var ds = DicomFile.Open(first.FilePath, FileReadOption.SkipLargeTags).Dataset;
        return new CenteringReading(first.SeriesUid, first.StudyDate, DicomFileReader.Text(ds, DicomTag.ProtocolName).NullIfBlank() ?? first.SeriesDescription.NullIfBlank(),
            first.DeviceSerial, first.StationName, Number(ds, DicomTag.TableHeight), first.Kvp, measure, measures.Count);
    }

    /// <summary>True when the image says it was reconstructed about a point that is not the centre of the image (the audit assumes it was).</summary>
    private static bool OffCentreReconstruction(DicomHeader header, ImageFrame frame)
    {
        if (header.Image is not { Position: { Length: >= 3 } pos, Orientation: { Length: >= 6 } o }) return false;
        var ds = DicomFile.Open(header.FilePath, FileReadOption.SkipLargeTags).Dataset;
        if (!ds.TryGetValues<double>(DicomTag.ReconstructionTargetCenterPatient, out var target) || target is not { Length: >= 2 }) return false;
        double sp = frame.ColumnSpacingMm!.Value, halfC = (frame.Width - 1) / 2.0 * sp, halfR = (frame.Height - 1) / 2.0 * sp;
        var cx = pos[0] + o[0] * halfC + o[3] * halfR;
        var cy = pos[1] + o[1] * halfC + o[4] * halfR;
        return Math.Abs(cx - target[0]) > CentreToleranceMm || Math.Abs(cy - target[1]) > CentreToleranceMm;
    }

    private static double? Number(DicomDataset ds, DicomTag tag) => DicomFileReader.Doubles(ds, tag) is { Length: > 0 } v && double.IsFinite(v[0]) ? v[0] : null;
}
