using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FellowOakDicom;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads the exam values for *Fill from DICOM…* (dose report editor) from one DICOM file or a folder of them (subfolders
/// included): technique and CTDIvol through <see cref="DicomTagMap"/>, study date and description, patient sex, age, size and
/// weight, body part and CTDI phantom. From a folder it takes the series with the most images holding CTDIvol (else the most
/// images), so a CT localizer does not win over the axial series; CTDIvol is the mean over that series. A dose structured
/// report (RDSR, read by <see cref="RdsrReader"/>) gives the CT dose: the highest CTDIvol of its scans, the DLP total (as the
/// scan length DLP ÷ CTDIvol, so the worksheet's DLP is the total), phantom, kVp, region and KAP, and its per-acquisition
/// breakdown for the notes. Image values win over the report's where both have one.
/// </summary>
public static class DoseHeaderReader
{
    /// <summary>At most this many files are read from a folder.</summary>
    public const int MaxFiles = 5000;

    /// <summary>The values, or null with <paramref name="problem"/> set when no DICOM file could be read.</summary>
    public static DoseDicomValues? Read(string path, out string? problem, CancellationToken ct = default)
    {
        problem = null;
        IEnumerable<string> files;
        if (Directory.Exists(path))
            files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), "DICOMDIR", StringComparison.OrdinalIgnoreCase))
                .Take(MaxFiles);
        else if (File.Exists(path)) files = new[] { path };
        else
        {
            problem = "The file or folder wasn't found.";
            return null;
        }

        DicomSetup.EnsureInitialised();
        var datasets = new List<DicomDataset>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (Open(file) is { } ds) datasets.Add(ds);
        }
        if (datasets.Count == 0)
        {
            problem = "No DICOM file could be read there.";
            return null;
        }
        return FromDatasets(datasets);
    }

    /// <summary>The values from data sets already read (one exam); exposed for tests.</summary>
    internal static DoseDicomValues FromDatasets(IReadOnlyList<DicomDataset> datasets)
    {
        var images = datasets.Where(d => !RdsrReader.IsDoseReport(d)).ToList();
        var reportSet = datasets.FirstOrDefault(RdsrReader.IsDoseReport);
        var fromReport = reportSet is null ? null : FromReport(reportSet);
        if (images.Count == 0) return fromReport!;

        var series = images
            .GroupBy(d => DicomFileReader.Text(d, DicomTag.SeriesInstanceUID) ?? string.Empty)
            .OrderByDescending(g => g.Count(d => DicomTagMap.Read(d, "CTDIvol") is not null))
            .ThenByDescending(g => g.Count())
            .First()
            .ToList();
        var first = series[0];
        var ctdi = series.Select(d => DicomTagMap.Read(d, "CTDIvol")).OfType<double>().ToList();
        var fromImages = Common(first) with
        {
            Kvp = DicomTagMap.Read(first, "kVp"),
            Mas = DicomTagMap.Read(first, "mAs"),
            Ctdivol = ctdi.Count > 0 ? ctdi.Average() : null,
            Kap = DicomTagMap.Read(first, "KAP"),
            ScanLengthCm = ScanLengthCm(series),
            BodyPart = DicomFileReader.Text(first, DicomTag.BodyPartExamined),
            PhantomCm = PhantomCm(first),
        };
        if (fromReport is null) return fromImages;
        return fromImages with
        {
            Kvp = fromImages.Kvp ?? fromReport.Kvp,
            Ctdivol = fromImages.Ctdivol ?? fromReport.Ctdivol,
            Kap = fromImages.Kap ?? fromReport.Kap,
            ScanLengthCm = fromImages.ScanLengthCm ?? fromReport.ScanLengthCm,
            BodyPart = fromImages.BodyPart ?? fromReport.BodyPart,
            PhantomCm = fromImages.PhantomCm ?? fromReport.PhantomCm,
            IsDoseReport = true,
            DlpTotalMgyCm = fromReport.DlpTotalMgyCm,
            DoseReportNotes = fromReport.DoseReportNotes,
            AirKermaMgy = fromReport.AirKermaMgy,
            SkinDoseEvents = fromReport.SkinDoseEvents,
        };
    }

    /// <summary>
    /// A dose report's values: CTDIvol is the highest of its scans (localizers left out), the scan length the DLP total ÷ that
    /// CTDIvol, phantom and kVp those of the same scan, the region that of the main scan, KAP the projection total.
    /// </summary>
    private static DoseDicomValues FromReport(DicomDataset ds)
    {
        var common = Common(ds) with { IsDoseReport = true };
        if (RdsrReader.Read(ds) is not { } report) return common;
        var peak = report.Peak;
        var ctdi = report.PeakCtdivolMgy;
        var dlp = report.TotalDlpMgyCm;
        return common with
        {
            // An SR's own modality is SR: a CT report is CT, a projection report with a reference air kerma is fluoroscopy (RF).
            Modality = report.IsCt ? "CT" : report.AirKermaTotalMgy is not null || report.IrradiationEvents.Count > 0 ? "RF" : common.Modality,
            Ctdivol = ctdi,
            DlpTotalMgyCm = dlp,
            ScanLengthCm = ctdi is > 0 && dlp is { } d ? d / ctdi.Value : null,
            Kvp = peak?.Kvp ?? report.Main?.Kvp,
            PhantomCm = peak?.PhantomCm,
            BodyPart = report.Main?.TargetRegion,
            Kap = report.KapTotalGyCm2,
            AirKermaMgy = report.AirKermaTotalMgy ?? (report.IrradiationEvents.Count > 0 ? report.IrradiationEvents.Sum(e => e.KarMgy) : null),
            SkinDoseEvents = report.IrradiationEvents,
            DoseReportNotes = DoseDicomFill.DoseReportNotesText(report),
        };
    }

    private static DoseDicomValues Common(DicomDataset ds) => new()
    {
        Modality = DicomFileReader.Text(ds, DicomTag.Modality),
        StudyDate = DicomFileReader.Date(ds, DicomTag.StudyDate),
        StudyDescription = DicomFileReader.Text(ds, DicomTag.StudyDescription),
        PatientName = DicomFileReader.Text(ds, DicomTag.PatientName),
        PatientId = DicomFileReader.Text(ds, DicomTag.PatientID),
        PatientBirthDate = DicomFileReader.Date(ds, DicomTag.PatientBirthDate),
        PatientSex = DicomFileReader.Text(ds, DicomTag.PatientSex),
        PatientAge = DicomFileReader.Text(ds, DicomTag.PatientAge),
        PatientSizeM = DicomTagMap.Number(ds, DicomTag.PatientSize),
        PatientWeightKg = DicomTagMap.Number(ds, DicomTag.PatientWeight),
    };

    /// <summary>First to last slice position along z plus one slice thickness, in cm; null for fewer than two positioned slices.</summary>
    private static double? ScanLengthCm(IReadOnlyList<DicomDataset> series)
    {
        var z = series.Select(d => DicomFileReader.Doubles(d, DicomTag.ImagePositionPatient))
            .Where(p => p is { Length: 3 }).Select(p => p![2]).Distinct().ToList();
        if (z.Count < 2) return null;
        var thickness = DicomTagMap.Number(series[0], DicomTag.SliceThickness) ?? 0;
        return (z.Max() - z.Min() + thickness) / 10.0;
    }

    /// <summary>16 for the IEC head phantom (113690), 32 for the IEC body phantom (113691); null otherwise.</summary>
    private static int? PhantomCm(DicomDataset ds)
    {
        if (!ds.TryGetSequence(DicomTag.CTDIPhantomTypeCodeSequence, out var seq) || seq.Items.Count == 0) return null;
        return DicomFileReader.Text(seq.Items[0], DicomTag.CodeValue) switch
        {
            "113690" => 16,
            "113691" => 32,
            _ => null,
        };
    }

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
