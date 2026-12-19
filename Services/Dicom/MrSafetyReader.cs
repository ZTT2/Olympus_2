using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Reads the scanner's SAR, dB/dt, operating mode and B1+rms (the standard attribute (0018,1320), else a tag the practice names) from the headers of MR series (B5.19).
/// Classic images: SAR (0018,1316) and dB/dt (0018,1318). Enhanced MR: the Specific Absorption Rate Sequence (0018,9239; definition
/// IEC whole body, partial body, head), the Gradient Output (0018,9182) of type dB/dt, and the Operating Mode Sequence (0018,9176; RF
/// and gradient). The first image of each series that carries any of them is kept. No patient name or ID is read.
/// </summary>
public static class MrSafetyReader
{
    public const int MaxFiles = 20000;

    // (0018,9239) Specific Absorption Rate Sequence and its items, (0018,9176) Operating Mode Sequence and its items.
    /// <summary>The standard B1rms attribute (0018,1320), in µT.</summary>
    public static readonly DicomTag B1rmsTag = new(0x0018, 0x1320);

    private static readonly DicomTag SarSequence = new(0x0018, 0x9239);
    private static readonly DicomTag SarDefinition = new(0x0018, 0x9179);
    private static readonly DicomTag SarValue = new(0x0018, 0x9181);
    private static readonly DicomTag GradientOutputType = new(0x0018, 0x9180);
    private static readonly DicomTag GradientOutput = new(0x0018, 0x9182);
    private static readonly DicomTag OperatingModeSequence = new(0x0018, 0x9176);
    private static readonly DicomTag OperatingModeType = new(0x0018, 0x9177);
    private static readonly DicomTag OperatingModeValue = new(0x0018, 0x9178);

    /// <summary>The B1+rms tags the practice named (Settings), as "gggg,eeee;gggg,eeee"; none when blank or unreadable.</summary>
    public static IReadOnlyList<DicomTag> B1Tags(string? setting)
    {
        var tags = new List<DicomTag>();
        foreach (var part in (setting ?? string.Empty).Split(new[] { ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var halves = part.Split(',');
            if (halves.Length == 2 && ushort.TryParse(halves[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
                ushort.TryParse(halves[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var e))
                tags.Add(new DicomTag(g, e));
        }

        return tags;
    }

    public static bool IsMr(DicomDataset ds) => DicomFileReader.Text(ds, DicomTag.Modality) == "MR";

    /// <summary>The series record of one image header; null when it is not MR or the header carries none of the numbers.</summary>
    public static MrSeriesSource? FromDataset(DicomDataset ds, IReadOnlyList<DicomTag> b1Tags)
    {
        if (!IsMr(ds)) return null;
        var sar = DicomTagMap.Number(ds, DicomTag.SAR);
        double? head = null;
        foreach (var item in Items(ds, SarSequence))
        {
            var value = DicomTagMap.Number(item, SarValue);
            var definition = (DicomFileReader.Text(item, SarDefinition) ?? string.Empty).ToUpperInvariant();
            if (value is null) continue;
            if (definition.Contains("WHOLE")) sar ??= value;
            else if (definition.Contains("HEAD")) head ??= value;
        }

        var dbdt = DicomTagMap.Number(ds, DicomTag.dBdt);
        string? dbdtMode = null, rfMode = null;
        foreach (var item in Items(ds, OperatingModeSequence))
        {
            var type = (DicomFileReader.Text(item, OperatingModeType) ?? string.Empty).ToUpperInvariant();
            var mode = MrProtocolLibrary.NormaliseMode(DicomFileReader.Text(item, OperatingModeValue));
            if (type.Contains("RF")) rfMode ??= mode;
            else if (type.Contains("GRADIENT")) dbdtMode ??= mode;
        }

        foreach (var item in AllItemsWith(ds, GradientOutput))
            if (dbdt is null && (DicomFileReader.Text(item, GradientOutputType) ?? string.Empty).ToUpperInvariant().Contains("DB_DT"))
                dbdt = DicomTagMap.Number(item, GradientOutput);

        // the standard B1rms (0018,1320), µT, first; a private tag the practice named only when the standard one is absent
        double? b1 = DicomTagMap.Number(ds, B1rmsTag) is { } std and > 0 ? std : null;
        if (b1 is null)
            foreach (var tag in b1Tags)
            if (DicomTagMap.Number(ds, tag) is { } v and > 0) { b1 = v; break; }

        if (sar is null && head is null && dbdt is null && rfMode is null && b1 is null) return null;
        var protocol = DicomFileReader.Text(ds, DicomTag.ProtocolName).NullIfBlank() ?? DicomFileReader.Text(ds, DicomTag.SeriesDescription).NullIfBlank();
        var series = DicomFileReader.Text(ds, DicomTag.SeriesInstanceUID);
        return new MrSeriesSource(new MrSeriesRecord
        {
            StudyDate = DicomFileReader.Date(ds, DicomTag.StudyDate), SeriesKeyHash = DoseMonitoringStudies.Hash("mr#" + series) ?? string.Empty, Protocol = protocol,
            FieldStrengthT = DicomTagMap.Number(ds, DicomTag.MagneticFieldStrength), WholeBodySarWkg = sar, HeadSarWkg = head, B1rmsUt = b1, OperatingMode = rfMode,
            DbdtTPerS = dbdt, DbdtMode = dbdtMode
        }, DicomFileReader.Text(ds, DicomTag.DeviceSerialNumber), DicomFileReader.Text(ds, DicomTag.StationName));
    }

    /// <summary>The first image of every MR series in a folder (subfolders included) or the file named, and how many series had none of the numbers.</summary>
    public static List<MrSeriesSource> ReadAll(string path, string? b1TagSetting, out int withoutNumbers, CancellationToken ct = default)
    {
        withoutNumbers = 0;
        IEnumerable<string> files = Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Where(f => !string.Equals(Path.GetFileName(f), "DICOMDIR", StringComparison.OrdinalIgnoreCase)).Take(MaxFiles)
            : File.Exists(path) ? new[] { path } : Array.Empty<string>();
        DicomSetup.EnsureInitialised();
        var b1 = B1Tags(b1TagSetting);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var withNumbers = new HashSet<string>(StringComparer.Ordinal);
        var sources = new List<MrSeriesSource>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            DicomDataset ds;
            try
            {
                ds = DicomFile.Open(file, FileReadOption.SkipLargeTags).Dataset;
            }
            catch (Exception e) when (e is DicomException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or FormatException)
            {
                continue;
            }

            if (!IsMr(ds)) continue;
            var series = DicomFileReader.Text(ds, DicomTag.SeriesInstanceUID) ?? string.Empty;
            if (withNumbers.Contains(series)) continue;
            seen.Add(series);
            if (FromDataset(ds, b1) is { } source)
            {
                withNumbers.Add(series);
                sources.Add(source);
            }
        }

        withoutNumbers = seen.Count - withNumbers.Count;
        return sources;
    }

    private static IEnumerable<DicomDataset> Items(DicomDataset ds, DicomTag sequence)
    {
        foreach (var d in AllDatasets(ds, 0))
            if (d.TryGetSequence(sequence, out var seq))
                foreach (var item in seq.Items) yield return item;
    }

    private static IEnumerable<DicomDataset> AllItemsWith(DicomDataset ds, DicomTag tag) => AllDatasets(ds, 0).Where(d => d.Contains(tag));

    /// <summary>The data set and every data set nested in its sequences (functional groups of an enhanced image), to a depth of four.</summary>
    private static IEnumerable<DicomDataset> AllDatasets(DicomDataset ds, int depth)
    {
        yield return ds;
        if (depth >= 4) yield break;
        foreach (var item in ds.OfType<DicomSequence>())
            foreach (var child in item.Items)
                foreach (var nested in AllDatasets(child, depth + 1))
                    yield return nested;
    }
}
