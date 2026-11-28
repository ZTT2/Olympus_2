using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
namespace Olympus_2.Services.Dicom;

/// <summary>
/// The values Olympus reads from one DICOM file's header (no pixel data). Shared by the DICOM import plan
/// (dose and technique values) and the DICOM Viewer (<see cref="Image"/>). Patient fields are only ever held
/// in memory; they are never stored.
/// </summary>
public sealed record DicomHeader
{
    /// <summary>"Image", "Rdsr" or "Other".</summary>
    public string Kind { get; init; } = "Other";
    public string FilePath { get; init; } = string.Empty;
    public string SopClassUid { get; init; } = string.Empty;
    public string TransferSyntaxUid { get; init; } = string.Empty;

    /// <summary>True when the file's transfer syntax is lossy.</summary>
    public bool IsLossy { get; init; }

    /// <summary>The transfer syntax's name, e.g. "JPEG Baseline".</summary>
    public string? TransferSyntaxName { get; init; }
    public string StudyUid { get; init; } = string.Empty;
    public string SeriesUid { get; init; } = string.Empty;
    public string SopUid { get; init; } = string.Empty;
    public string Modality { get; init; } = string.Empty;
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? StationName { get; init; }
    public string? DeviceSerial { get; init; }
    public string? SeriesDescription { get; init; }

    /// <summary>Burned In Annotation (0028,0301): "YES", "NO" or null when absent.</summary>
    public string? BurnedInAnnotation { get; init; }

    /// <summary>Image Type (0008,0008) values joined with a backslash, e.g. "ORIGINAL\PRIMARY\AXIAL".</summary>
    public string? ImageType { get; init; }
    public string? StudyDescription { get; init; }

    /// <summary>True when any simulation marker is present (<see cref="SimulationMarkers"/>); the file is only flagged, never changed.</summary>
    public bool IsSimulated { get; init; }
    public DateTime? StudyDate { get; init; }
    public int? SeriesNumber { get; init; }
    public int? InstanceNumber { get; init; }
    public string? PatientName { get; init; }
    public string? PatientId { get; init; }
    public int FrameCount { get; init; }

    public double? Kvp { get; init; }
    public double? Mas { get; init; }
    public double? ExposureTimeMs { get; init; }
    public double? Ctdivol { get; init; }
    /// <summary>Reserved for the dose report (RDSR) import: image headers never carry it, so it is always null today.</summary>
    public double? Dlp { get; init; }
    public double? Kap { get; init; }
    /// <summary>Reserved for the dose report (RDSR) import: image headers never carry it, so it is always null today.</summary>
    public double? Kar { get; init; }
    public double? OrganDose { get; init; }
    public double? EntranceDose { get; init; }
    public double? CompressionForce { get; init; }
    public double? BodyPartThickness { get; init; }
    public string? Radionuclide { get; init; }
    public double? AdministeredActivity { get; init; }

    /// <summary>Geometry and display values; null for files without an image.</summary>
    public DicomImageInfo? Image { get; init; }

    /// <summary>
    /// Where the uncompressed pixel data sits in the file, when the scan could tell (little-endian, not
    /// encapsulated). Lets <see cref="NativePixelReader"/> read a frame without parsing the file again.
    /// </summary>
    public NativePixels? NativePixels { get; init; }
}

/// <summary>The position and layout of uncompressed pixel data inside a DICOM file.</summary>
public sealed record NativePixels(long Offset, long Length, int BitsAllocated, int HighBit, int SamplesPerPixel);

/// <summary>Geometry, pixel format and technique of an image.</summary>
public sealed record DicomImageInfo(
    int Rows,
    int Columns,
    double? RowSpacingMm,
    double? ColumnSpacingMm,
    double[]? Position,
    double[]? Orientation,
    double? SliceThicknessMm,
    double? SliceLocation,
    string Photometric,
    int BitsStored,
    bool Signed,
    double RescaleSlope,
    double RescaleIntercept,
    string? RescaleType,
    double? WindowCentre,
    double? WindowWidth,
    string? BurnedInAnnotation,
    IReadOnlyDictionary<string, string> Technique)
{
    /// <summary>Patient Orientation (0020,0020), e.g. "L\F"; null when absent.</summary>
    public string? PatientOrientation { get; init; }
}
