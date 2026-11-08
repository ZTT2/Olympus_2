using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Builds synthetic DICOM datasets with known content, for unit tests and (later) demonstration data and
/// phantom analysis checks. Every dataset carries the same fake patient (TEST^PHANTOM, SYN-0001,
/// Synthetic Hospital) so anonymisation can be tested. Never real patient data.
/// </summary>
public static class SyntheticDicom
{
    public const string PatientName = "TEST^PHANTOM";
    public const string PatientId = "SYN-0001";
    public const string Institution = "Synthetic Hospital";

    private const string CtImageStorage = "1.2.840.10008.5.1.4.1.1.2";
    private const string MrImageStorage = "1.2.840.10008.5.1.4.1.1.4";
    private const string UsMultiframeStorage = "1.2.840.10008.5.1.4.1.1.3.1";
    private const string SecondaryCapture = "1.2.840.10008.5.1.4.1.1.7";
    private const string UsImageStorage = "1.2.840.10008.5.1.4.1.1.6.1";

    /// <summary>
    /// One axial CT slice, <paramref name="size"/>² pixels, centred on the isocentre. <paramref name="hu"/>
    /// gives HU at (x, y) in mm; the default is a 100 HU disc (radius 10 mm) in water (0 HU) inside air.
    /// </summary>
    public static DicomDataset CtSlice(int size = 64, double spacing = 0.5, double z = 0, double kvp = 120, double mas = 250,
        double ctdivol = 12.3, Func<double, double, double>? hu = null, double slope = 1, double intercept = -1024,
        string? seriesUid = null, int instance = 1, DicomTransferSyntax? transferSyntax = null, string? studyUid = null,
        string seriesDescription = "Synthetic CT")
    {
        hu ??= DefaultPhantom(size * spacing / 2);
        var ds = Base(CtImageStorage, "CT", seriesUid, studyUid, transferSyntax);
        var half = size * spacing / 2;
        ds.AddOrUpdate(DicomTag.SeriesDescription, seriesDescription);
        ds.AddOrUpdate(DicomTag.InstanceNumber, instance.ToString(CultureInfo.InvariantCulture));
        ds.AddOrUpdate(DicomTag.KVP, Num(kvp));
        ds.AddOrUpdate(DicomTag.Exposure, Num(Math.Round(mas)));
        ds.AddOrUpdate(DicomTag.XRayTubeCurrent, "200");
        ds.AddOrUpdate(DicomTag.CTDIvol, Num(ctdivol));
        ds.AddOrUpdate(DicomTag.ConvolutionKernel, "STANDARD");
        ds.AddOrUpdate(DicomTag.SliceThickness, "5");
        ds.AddOrUpdate(DicomTag.PixelSpacing, Num(spacing), Num(spacing));
        // Image Position (Patient) is the centre of the first pixel.
        ds.AddOrUpdate(DicomTag.ImagePositionPatient, Num(-half + spacing / 2), Num(-half + spacing / 2), Num(z));
        ds.AddOrUpdate(DicomTag.ImageOrientationPatient, "1", "0", "0", "0", "1", "0");
        ds.AddOrUpdate(DicomTag.SliceLocation, Num(z));
        ds.AddOrUpdate(DicomTag.RescaleSlope, Num(slope));
        ds.AddOrUpdate(DicomTag.RescaleIntercept, Num(intercept));
        ds.AddOrUpdate(DicomTag.RescaleType, "HU");
        ds.AddOrUpdate(DicomTag.WindowCenter, "40");
        ds.AddOrUpdate(DicomTag.WindowWidth, "400");

        var pixels = new ushort[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var xm = -half + (x + 0.5) * spacing;
            var ym = -half + (y + 0.5) * spacing;
            var stored = (hu(xm, ym) - intercept) / slope;
            pixels[y * size + x] = (ushort)Math.Clamp(Math.Round(stored), 0, ushort.MaxValue);
        }
        SetGrey16(ds, size, size, pixels, signed: false, frames: 1);
        return ds;
    }

    /// <summary>
    /// Writes a CT series of <paramref name="slices"/> slices, <paramref name="sliceSpacing"/> mm apart from z = 0,
    /// with random file names (so the slice order isn't the name order). Returns the file paths.
    /// </summary>
    public static IReadOnlyList<string> WriteCtSeries(string folder, int slices, double sliceSpacing = 5, int size = 64,
        double spacing = 0.5, Func<double, double, double>? hu = null, string? seriesUid = null, string seriesDescription = "Synthetic CT",
        DateTime? studyDate = null)
    {
        Directory.CreateDirectory(folder);
        seriesUid ??= DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var studyUid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var paths = new List<string>();
        for (var i = 0; i < slices; i++)
        {
            var ds = CtSlice(size: size, spacing: spacing, z: i * sliceSpacing, hu: hu, seriesUid: seriesUid, instance: i + 1,
                studyUid: studyUid, seriesDescription: seriesDescription);
            if (studyDate is { } date) SetDates(ds, date);
            var path = Path.Combine(folder, Guid.NewGuid().ToString("N")[..12] + ".dcm");
            new DicomFile(ds).Save(path);
            paths.Add(path);
        }
        return paths;
    }

    /// <summary>
    /// Writes an MR series of <paramref name="slices"/> axial slices (250 mm field of view): a disc of signal with a grid of
    /// low-signal holes, brighter for T1 than T2 (<paramref name="weighting"/>). Built from <see cref="MonoSlice"/>.
    /// </summary>
    public static IReadOnlyList<string> WriteMrSeries(string folder, int slices, int size = 256, string weighting = "T1",
        double sliceSpacing = 5, DateTime? studyDate = null, string seriesDescription = "Synthetic MR")
    {
        Directory.CreateDirectory(folder);
        var seriesUid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var studyUid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var spacing = 250.0 / size;
        var t1 = string.Equals(weighting, "T1", StringComparison.OrdinalIgnoreCase);
        var signal = t1 ? 900 : 500;
        var pixels = new int[size * size];
        var radius = size * 0.4;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x + 0.5 - size / 2.0;
            var dy = y + 0.5 - size / 2.0;
            var inside = dx * dx + dy * dy <= radius * radius;
            var hole = x % 16 < 3 && y % 16 < 3;
            pixels[y * size + x] = !inside ? 0 : hole ? 50 : signal;
        }
        var paths = new List<string>();
        for (var i = 0; i < slices; i++)
        {
            var ds = MonoSlice(pixels: pixels, rows: size, cols: size);
            ds.AddOrUpdate(DicomTag.SeriesInstanceUID, seriesUid);
            ds.AddOrUpdate(DicomTag.StudyInstanceUID, studyUid);
            ds.AddOrUpdate(DicomTag.InstanceNumber, (i + 1).ToString(CultureInfo.InvariantCulture));
            ds.AddOrUpdate(DicomTag.SeriesDescription, seriesDescription);
            ds.AddOrUpdate(DicomTag.PixelSpacing, Num(spacing), Num(spacing));
            ds.AddOrUpdate(DicomTag.SliceThickness, Num(sliceSpacing));
            ds.AddOrUpdate(DicomTag.ImagePositionPatient, Num(-125 + spacing / 2), Num(-125 + spacing / 2), Num(i * sliceSpacing));
            ds.AddOrUpdate(DicomTag.SliceLocation, Num(i * sliceSpacing));
            ds.AddOrUpdate(DicomTag.RepetitionTime, t1 ? "500" : "2000");
            ds.AddOrUpdate(DicomTag.EchoTime, t1 ? "20" : "80");
            ds.AddOrUpdate(DicomTag.MagneticFieldStrength, "1.5");
            if (studyDate is { } date) SetDates(ds, date);
            var path = Path.Combine(folder, Guid.NewGuid().ToString("N")[..12] + ".dcm");
            new DicomFile(ds).Save(path);
            paths.Add(path);
        }
        return paths;
    }

    /// <summary>
    /// The default CT phantom with chosen values: a disc of <paramref name="discHu"/> (radius 10 mm) in a water body of
    /// <paramref name="waterHu"/> filling 80 % of the field of view, air outside.
    /// </summary>
    public static Func<double, double, double> Disc(double halfFov, double discHu = 100, double waterHu = 0)
    {
        var body = Math.Max(1, halfFov * 0.8);
        return (x, y) =>
        {
            var r = Math.Sqrt(x * x + y * y);
            if (r <= 10) return discHu;
            return r <= body ? waterHu : -1000;
        };
    }

    /// <summary>
    /// <paramref name="phantom"/> with a CT ring artifact: a ring of <paramref name="amplitudeHu"/> centred on the
    /// isocentre at <paramref name="radiusMm"/>, <paramref name="widthMm"/> wide (a detector channel out of calibration).
    /// </summary>
    public static Func<double, double, double> RingArtifact(Func<double, double, double> phantom, double radiusMm = 20,
        double widthMm = 1.5, double amplitudeHu = -60) =>
        (x, y) =>
        {
            var r = Math.Sqrt(x * x + y * y);
            return phantom(x, y) + (Math.Abs(r - radiusMm) <= widthMm / 2 ? amplitudeHu : 0);
        };

    /// <summary>Study, series and acquisition dates (dates are kept by the anonymiser).</summary>
    private static void SetDates(DicomDataset ds, DateTime date)
    {
        var text = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        ds.AddOrUpdate(DicomTag.StudyDate, text);
        ds.AddOrUpdate(DicomTag.SeriesDate, text);
        ds.AddOrUpdate(DicomTag.AcquisitionDate, text);
    }

    /// <summary>A small greyscale slice with the given stored pixel values (row-major).</summary>
    public static DicomDataset MonoSlice(string photometric = "MONOCHROME2", bool signed = false, int[]? pixels = null,
        int rows = 4, int cols = 4, bool withSpacing = true, string modality = "MR", int bitsStored = 16,
        double slope = 1, double intercept = 0)
    {
        pixels ??= Enumerable.Range(0, rows * cols).ToArray();
        var ds = Base(modality == "CT" ? CtImageStorage : MrImageStorage, modality, null, null, null);
        if (withSpacing) ds.AddOrUpdate(DicomTag.PixelSpacing, "1", "1");
        ds.AddOrUpdate(DicomTag.ImagePositionPatient, "0", "0", "0");
        ds.AddOrUpdate(DicomTag.ImageOrientationPatient, "1", "0", "0", "0", "1", "0");
        if (slope != 1 || intercept != 0)
        {
            ds.AddOrUpdate(DicomTag.RescaleSlope, Num(slope));
            ds.AddOrUpdate(DicomTag.RescaleIntercept, Num(intercept));
        }
        var words = pixels.Select(p => unchecked((ushort)(short)p)).ToArray();
        SetGrey16(ds, rows, cols, words, signed, frames: 1, photometric: photometric, bitsStored: bitsStored);
        return ds;
    }

    /// <summary>A small RGB secondary capture; pixel i has colour (i, 2i, 3i) mod 256.</summary>
    public static DicomDataset RgbSlice(int rows = 4, int cols = 4)
    {
        var ds = Base(SecondaryCapture, "OT", null, null, null);
        ds.AddOrUpdate(DicomTag.Rows, (ushort)rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)cols);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)3);
        ds.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        var bytes = new byte[rows * cols * 3];
        for (var i = 0; i < rows * cols; i++)
        {
            bytes[i * 3] = (byte)(i % 256);
            bytes[i * 3 + 1] = (byte)(2 * i % 256);
            bytes[i * 3 + 2] = (byte)(3 * i % 256);
        }
        var pd = DicomPixelData.Create(ds, true);
        pd.AddFrame(new MemoryByteBuffer(bytes));
        return ds;
    }

    /// <summary>A multi-frame greyscale object; every pixel of frame f has the value f × 10.</summary>
    public static DicomDataset MultiFrame(int frames, string modality = "US", int rows = 4, int cols = 4)
    {
        var ds = Base(UsMultiframeStorage, modality, null, null, null);
        ds.AddOrUpdate(DicomTag.NumberOfFrames, frames.ToString(CultureInfo.InvariantCulture));
        var all = new ushort[rows * cols * frames];
        for (var f = 0; f < frames; f++)
        for (var i = 0; i < rows * cols; i++)
            all[f * rows * cols + i] = (ushort)(f * 10);
        SetGrey16(ds, rows, cols, all, signed: false, frames: frames);
        return ds;
    }

    /// <summary>
    /// A 32 × 32 8-bit ultrasound image (every pixel 100). <paramref name="burnedIn"/> sets Burned In Annotation
    /// (omitted when null); <paramref name="withRegions"/> adds a Sequence of Ultrasound Regions covering x, y = 8…23.
    /// </summary>
    public static DicomDataset UltrasoundSlice(string? burnedIn, bool withRegions)
    {
        const int size = 32;
        var ds = Base(UsImageStorage, "US", null, null, null);
        if (burnedIn is not null) ds.AddOrUpdate(DicomTag.BurnedInAnnotation, burnedIn);
        if (withRegions)
        {
            var region = new DicomDataset
            {
                new DicomUnsignedLong(DicomTag.RegionLocationMinX0, 8u),
                new DicomUnsignedLong(DicomTag.RegionLocationMinY0, 8u),
                new DicomUnsignedLong(DicomTag.RegionLocationMaxX1, 23u),
                new DicomUnsignedLong(DicomTag.RegionLocationMaxY1, 23u),
            };
            ds.AddOrUpdate(new DicomSequence(DicomTag.SequenceOfUltrasoundRegions, region));
        }
        ds.AddOrUpdate(DicomTag.Rows, (ushort)size);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)size);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        var pd = DicomPixelData.Create(ds, true);
        pd.AddFrame(new MemoryByteBuffer(Enumerable.Repeat((byte)100, size * size).ToArray()));
        return ds;
    }

    /// <summary>
    /// A CT slice that declares JPEG 2000 compression but holds bytes no codec can decode.
    /// </summary>
    public static DicomDataset UndecodableSlice()
    {
        var ds = Base(CtImageStorage, "CT", null, null, DicomTransferSyntax.JPEG2000Lossless);
        ds.AddOrUpdate(DicomTag.Rows, (ushort)4);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)4);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)16);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)15);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "MONOCHROME2");
        var pd = DicomPixelData.Create(ds, true);
        pd.AddFrame(new MemoryByteBuffer(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }));
        return ds;
    }

    // ------------------------------------------------------------------ helpers

    private static Func<double, double, double> DefaultPhantom(double halfFov) => Disc(halfFov);

    private static DicomDataset Base(string sopClass, string modality, string? seriesUid, string? studyUid, DicomTransferSyntax? syntax)
    {
        DicomSetup.EnsureInitialised();
        var ds = new DicomDataset(syntax ?? DicomTransferSyntax.ExplicitVRLittleEndian);
        ds.AddOrUpdate(DicomTag.SOPClassUID, sopClass);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.StudyInstanceUID, studyUid ?? DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.SeriesInstanceUID, seriesUid ?? DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.Modality, modality);
        ds.AddOrUpdate(DicomTag.PatientName, PatientName);
        ds.AddOrUpdate(DicomTag.PatientID, PatientId);
        ds.AddOrUpdate(DicomTag.InstitutionName, Institution);
        ds.AddOrUpdate(DicomTag.StudyDate, "20261107");
        ds.AddOrUpdate(DicomTag.StudyDescription, "Synthetic study");
        ds.AddOrUpdate(DicomTag.SeriesNumber, "1");
        ds.AddOrUpdate(DicomTag.Manufacturer, "Olympus Synthetic");
        ds.AddOrUpdate(DicomTag.ManufacturerModelName, "Synth-1");
        ds.AddOrUpdate(DicomTag.DeviceSerialNumber, "SYN-DEVICE");
        return ds;
    }

    private static void SetGrey16(DicomDataset ds, int rows, int cols, ushort[] values, bool signed, int frames,
        string photometric = "MONOCHROME2", int bitsStored = 16)
    {
        ds.AddOrUpdate(DicomTag.Rows, (ushort)rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)cols);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)16);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)bitsStored);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)(bitsStored - 1));
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)(signed ? 1 : 0));
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)1);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, photometric);
        var pd = DicomPixelData.Create(ds, true);
        var frameLength = rows * cols;
        for (var f = 0; f < frames; f++)
        {
            var bytes = new byte[frameLength * 2];
            Buffer.BlockCopy(values, f * frameLength * 2, bytes, 0, bytes.Length);
            pd.AddFrame(new MemoryByteBuffer(bytes));
        }
    }

    private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
