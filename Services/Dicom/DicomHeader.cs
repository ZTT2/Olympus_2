using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Models.Imaging;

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

    /// <summary>The Modality LUT Sequence's table, used instead of the rescale; null when absent.</summary>
    public GreyscaleLut? ModalityLut { get; init; }

    /// <summary>The first item of the VOI LUT Sequence; null when absent.</summary>
    public GreyscaleLut? VoiLut { get; init; }

    /// <summary>VOI LUT Function (0028,1056); Linear when absent or not known.</summary>
    public VoiLutFunction VoiFunction { get; init; }

    /// <summary>Every Window Center / Width pair with its explanation; <see cref="WindowCentre"/> / <see cref="WindowWidth"/> are the first.</summary>
    public IReadOnlyList<HeaderWindow> Windows { get; init; } = Array.Empty<HeaderWindow>();

    /// <summary>Presentation LUT Shape (2050,0020): "IDENTITY", "INVERSE", or null when absent.</summary>
    public string? PresentationLutShape { get; init; }

    /// <summary>
    /// The per-frame rescale and window of an enhanced multi-frame object (Pixel Value Transformation and Frame VOI LUT
    /// functional groups, per frame else shared), one entry per frame; null for other files.
    /// </summary>
    public IReadOnlyList<FramePixelValues>? Frames { get; init; }

    /// <summary>The rescale slope (0 read as 1) and intercept of <paramref name="frame"/>: its own, else the file's.</summary>
    public (double Slope, double Intercept) RescaleOf(int frame)
    {
        var own = Frames is { } f && frame >= 0 && frame < f.Count ? f[frame] : null;
        var slope = own?.RescaleSlope ?? RescaleSlope;
        return (slope == 0 ? 1 : slope, own?.RescaleIntercept ?? RescaleIntercept);
    }

    /// <summary>The rescale type of <paramref name="frame"/>: its own, else the file's.</summary>
    public string? RescaleTypeOf(int frame) =>
        (Frames is { } f && frame >= 0 && frame < f.Count ? f[frame].RescaleType : null) ?? RescaleType;

    /// <summary>The windows of <paramref name="frame"/>: its own, else the file's.</summary>
    public IReadOnlyList<HeaderWindow> WindowsOf(int frame) =>
        Frames is { } f && frame >= 0 && frame < f.Count && f[frame].Windows.Count > 0 ? f[frame].Windows : Windows;

    /// <summary>The VOI LUT Function of <paramref name="frame"/>: its own, else the file's.</summary>
    public VoiLutFunction VoiFunctionOf(int frame) =>
        (Frames is { } f && frame >= 0 && frame < f.Count ? f[frame].VoiFunction : null) ?? VoiFunction;
}

/// <summary>One frame's rescale and windows from the functional groups of an enhanced multi-frame object; null where the frame says nothing.</summary>
public sealed record FramePixelValues(double? RescaleSlope, double? RescaleIntercept, string? RescaleType,
    IReadOnlyList<HeaderWindow> Windows, VoiLutFunction? VoiFunction);
