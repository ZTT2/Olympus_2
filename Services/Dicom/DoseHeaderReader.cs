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
/// report (RDSR) is recognised and gives its study and patient values only: reading its dose totals is not done yet.
/// </summary>
public static class DoseHeaderReader
{
    /// <summary>At most this many files are read from a folder.</summary>
    public const int MaxFiles = 5000;

    private const string RdsrSopClass = "1.2.840.10008.5.1.4.1.1.88.67";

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
        var images = datasets.Where(d => !IsRdsr(d)).ToList();
        var report = datasets.FirstOrDefault(IsRdsr);
        if (images.Count == 0)
            return Common(report!) with { IsDoseReport = true };

        var series = images
            .GroupBy(d => DicomFileReader.Text(d, DicomTag.SeriesInstanceUID) ?? string.Empty)
            .OrderByDescending(g => g.Count(d => DicomTagMap.Read(d, "CTDIvol") is not null))
            .ThenByDescending(g => g.Count())
            .First()
            .ToList();
        var first = series[0];
        var ctdi = series.Select(d => DicomTagMap.Read(d, "CTDIvol")).OfType<double>().ToList();
        return Common(first) with
        {
            Kvp = DicomTagMap.Read(first, "kVp"),
            Mas = DicomTagMap.Read(first, "mAs"),
            Ctdivol = ctdi.Count > 0 ? ctdi.Average() : null,
            Kap = DicomTagMap.Read(first, "KAP"),
            ScanLengthCm = ScanLengthCm(series),
            BodyPart = DicomFileReader.Text(first, DicomTag.BodyPartExamined),
            PhantomCm = PhantomCm(first),
            IsDoseReport = report is not null,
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

    private static bool IsRdsr(DicomDataset ds) => DicomFileReader.Text(ds, DicomTag.SOPClassUID) == RdsrSopClass;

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
