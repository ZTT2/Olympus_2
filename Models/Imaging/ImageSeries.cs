using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>The kinds of image series a unit can keep (glossary: series kind).</summary>
public static class SeriesKinds
{
    /// <summary>A phantom/QA acquisition, optionally linked to a test session and its tests.</summary>
    public const string Test = "Test";

    /// <summary>An anonymised series kept as evidence of an artifact or image quality problem.</summary>
    public const string Artifact = "Artifact";

    public static bool IsKnown(string? kind) => kind is Test or Artifact;
}

/// <summary>
/// One saved, anonymised DICOM series belonging to a unit (glossary: image series). Its files live in
/// <see cref="Folder"/> under the asset folder and never change after saving.
/// </summary>
public sealed record ImageSeries
{
    public int Id { get; init; }
    public string Uid { get; init; } = Guid.NewGuid().ToString("N");
    public int UnitId { get; init; }
    public string Kind { get; init; } = SeriesKinds.Test;

    /// <summary>What was acquired, e.g. "ACR – Adult abdomen" (glossary: scan setting).</summary>
    public string ScanSetting { get; init; } = string.Empty;

    public string Modality { get; init; } = string.Empty;
    public string? SeriesDescription { get; init; }
    public DateTime? AcquisitionDate { get; init; }
    public IReadOnlyDictionary<string, string> Technique { get; init; } = new Dictionary<string, string>();
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? DeviceSerial { get; init; }
    public string? StationName { get; init; }

    /// <summary>The device's software version and part serials, as the source file named them when the series was saved (Q13); written once, read by <see cref="PartChanges"/>.</summary>
    public string? SoftwareVersion { get; init; }
    public string? DetectorSerial { get; init; }
    public string? TubeSerial { get; init; }
    public int ImageCount { get; init; }
    public long SizeBytes { get; init; }

    /// <summary>Portable path under the asset folder, e.g. "Images/3/&lt;uid&gt;".</summary>
    public string Folder { get; init; } = string.Empty;

    public bool Anonymised { get; init; }
    public bool BlackedOut { get; init; }

    /// <summary>SHA-256 of the original Series Instance UID: finds duplicates without keeping the UID.</summary>
    public string SourceUidHash { get; init; } = string.Empty;

    public bool IsBaseline { get; init; }
    public DateTime? BaselineSince { get; init; }
    public DateTime? BaselineUntil { get; init; }
    public int? TestSessionId { get; init; }
    public int? TestIssueId { get; init; }
    public int? QcRecordId { get; init; }
    public string? Description { get; init; }
    public string? Notes { get; init; }
    public string CreatedBy { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime ModifiedAt { get; init; }

    /// <summary>True when the series folder can't be found on this computer (set when read); never with <see cref="NotDownloaded"/>.</summary>
    public bool FilesMissing { get; init; }

    /// <summary>
    /// The series came from the sync service and its files are fetched when it is first opened (D201): shown as
    /// <i>Not downloaded yet</i>, not as missing (set when read).
    /// </summary>
    public bool NotDownloaded { get; init; }

    public string KindText => Kind == SeriesKinds.Artifact ? "Artifact record" : "Test series";

    public string SizeText => FormatSize(SizeBytes);

    public static string FormatSize(long bytes)
    {
        var c = CultureInfo.CurrentCulture;
        return bytes switch
        {
            >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0", c) + " GB",
            >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.0", c) + " MB",
            >= 1L << 10 => (bytes / (double)(1L << 10)).ToString("0", c) + " KB",
            _ => bytes.ToString(c) + " B",
        };
    }
}

/// <summary>
/// One file of an image series, registered with its SHA-256 and size (the Attachments shape). <paramref name="FrameCount"/>
/// is how many frames (slices) the file holds; null for series saved before it was recorded.
/// </summary>
public sealed record ImageSeriesFile(int Id, string Uid, int SeriesId, int Index, string RelativePath, string Sha256, long SizeBytes,
    int? FrameCount = null, string? PixelSha256 = null, string? SopUidHash = null);

/// <summary>
/// A saved annotation on one slice of an image series (glossary: annotation; key image when
/// <see cref="IsKeyImage"/>). Geometry is JSON so the shapes can change without a schema change.
/// </summary>
public sealed record SavedAnnotation(int Id, string Uid, int SeriesId, int SliceIndex, string Kind, string GeometryJson, string Label,
    double? WindowCentre, double? WindowWidth, bool IsKeyImage, bool ShowInReport = false,
    string? Lut = null);
