using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Models;

namespace Olympus_2.Services.Dicom;

/// <summary>The header of one file, or the reason it was skipped. Exactly one is set.</summary>
public sealed record DicomReadResult(DicomHeader? Header, string? SkipReason);

/// <summary>One row of the header tab: tag "(gggg,eeee)", dictionary name, VR and value as text.</summary>
public sealed record DicomTagRow(string Tag, string Name, string Vr, string Value)
{
    /// <summary>Nesting depth: 0 for a top-level element, 1 inside a sequence item, and so on.</summary>
    public int Depth { get; init; }

    /// <summary>The heading the tag is listed under in the tag list.</summary>
    public string Group { get; init; } = "Other";

    /// <summary>True when the value is binary data shown by its size.</summary>
    public bool IsBinary { get; init; }

    /// <summary>True for a sequence, whose items follow as deeper rows.</summary>
    public bool IsSequence { get; init; }

    /// <summary>True when the dictionary has no name for the tag ("Private tag" or "Unknown tag"), so the view shows it as a hint.</summary>
    public bool IsUnnamed { get; init; }
}

/// <summary>
/// Reads DICOM headers without pixel data. Never throws for a bad file: the file is skipped with a reason
/// the user can read.
/// </summary>
public static class DicomFileReader
{
    public const string NotDicom = "Not a DICOM file";
    public const string Truncated = "File is truncated or unreadable";
    public const string DicomDirIndex = "DICOMDIR index (its folder is scanned instead)";

    private const string RdsrSopClass = "1.2.840.10008.5.1.4.1.1.88.67";
    private static readonly HashSet<string> GeneralSrSopClasses = new()
    {
        "1.2.840.10008.5.1.4.1.1.88.22", "1.2.840.10008.5.1.4.1.1.88.33",
    };

    public static DicomReadResult Read(string path) => Read(path, decode: false, out _);

    /// <summary>
    /// Reads the header and, with <paramref name="decode"/>, also decodes the image when that costs little:
    /// one frame, uncompressed, read by the fast reader (<paramref name="frame"/> is null otherwise).
    /// </summary>
    internal static DicomReadResult Read(string path, bool decode, out ImageFrame? frame)
    {
        frame = null;
        if (string.Equals(Path.GetFileName(path), "DICOMDIR", StringComparison.OrdinalIgnoreCase))
            return new DicomReadResult(null, DicomDirIndex);

        // Ordinary image files are read by the fast reader; it declines anything it is not sure of.
        if (UseFastReader && FastHeaderReader.TryRead(path, decode, out frame) is { } fast) return new DicomReadResult(fast, null);
        frame = null;
        return ReadWithFoDicom(path);
    }

    /// <summary>Off in tests that compare the two readers.</summary>
    internal static bool UseFastReader { get; set; } = true;

    /// <summary>The header read by fo-dicom: every file it can parse, and the reference for the fast reader.</summary>
    internal static DicomReadResult ReadWithFoDicom(string path)
    {
        if (string.Equals(Path.GetFileName(path), "DICOMDIR", StringComparison.OrdinalIgnoreCase))
            return new DicomReadResult(null, DicomDirIndex);

        DicomSetup.EnsureInitialised();
        DicomFile file;
        try
        {
            // Large values stay in the file (read when asked for), which also tells us where the pixel data is.
            file = DicomFile.Open(path, FileReadOption.ReadLargeOnDemand, LargeValueBytes);
        }
        catch (DicomFileException e) when (IsNotDicom(e))
        {
            return new DicomReadResult(null, NotDicom);
        }
        catch (DicomException)
        {
            return new DicomReadResult(null, Truncated);
        }
        catch (EndOfStreamException)
        {
            return new DicomReadResult(null, Truncated);
        }
        catch (IOException e)
        {
            return new DicomReadResult(null, "Could not open: " + e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            return new DicomReadResult(null, "Could not open: " + e.Message);
        }
        catch (Exception e)
        {
            // fo-dicom can throw other exception types on arbitrary bytes; a bad file must never stop an import.
            LogService.Warn($"Could not read {Path.GetFileName(path)} as DICOM.", e);
            return new DicomReadResult(null, "Could not read: " + e.Message);
        }

        try
        {
            return new DicomReadResult(BuildHeader(path, file), null);
        }
        catch (Exception e)
        {
            LogService.Warn($"Could not read the header of {Path.GetFileName(path)}.", e);
            return new DicomReadResult(null, Truncated);
        }
    }

    private static bool IsNotDicom(DicomFileException e) =>
        e.Message.Contains("preamble", StringComparison.OrdinalIgnoreCase)
        || e.Message.Contains("not a valid DICOM", StringComparison.OrdinalIgnoreCase)
        || e.Message.Contains("DICM", StringComparison.Ordinal);

    private static DicomHeader BuildHeader(string path, DicomFile file)
    {
        var ds = file.Dataset;
        var syntax = file.FileMetaInfo.TransferSyntax ?? ds.InternalTransferSyntax;
        var pixels = ds.GetDicomItem<DicomElement>(DicomTag.PixelData)?.Buffer as FellowOakDicom.IO.Buffer.FileByteBuffer;
        return BuildHeader(path, ds, Text(file.FileMetaInfo, DicomTag.MediaStorageSOPClassUID), syntax, ds.Contains(DicomTag.PixelData),
            pixels?.Position ?? -1, pixels?.Size ?? -1);
    }

    /// <summary>
    /// The header from a data set, however it was read (fo-dicom, or <see cref="FastHeaderReader"/>).
    /// <paramref name="pixelOffset"/> and <paramref name="pixelLength"/> say where uncompressed pixel data is
    /// in the file; negative when that is not known. <paramref name="simulationCreatorSeen"/> and <paramref name="reconstruction"/> are
    /// set by the fast reader, which never puts private elements in the data set: it met the simulation private creator, and the
    /// reconstruction it found in a private block (<see cref="PrivateReconstruction"/>). A data set read by fo-dicom has its private
    /// elements, so both are found in it.
    /// </summary>
    internal static DicomHeader BuildHeader(string path, DicomDataset ds, string? metaSopClass, DicomTransferSyntax syntax, bool hasPixelData,
        long pixelOffset, long pixelLength, bool simulationCreatorSeen = false, string? reconstruction = null)
    {
        var sop = Text(ds, DicomTag.SOPClassUID) ?? metaSopClass ?? string.Empty;
        var hasImage = hasPixelData || ds.Contains(DicomTag.Rows);
        var kind = IsRdsr(ds, sop) ? "Rdsr" : hasImage ? "Image" : "Other";

        return new DicomHeader
        {
            Kind = kind,
            FilePath = path,
            SopClassUid = sop,
            TransferSyntaxUid = syntax.UID.UID,
            IsLossy = syntax.IsLossy,
            TransferSyntaxName = syntax.UID.Name,
            StudyUid = Text(ds, DicomTag.StudyInstanceUID) ?? string.Empty,
            SeriesUid = Text(ds, DicomTag.SeriesInstanceUID) ?? string.Empty,
            SopUid = Text(ds, DicomTag.SOPInstanceUID) ?? string.Empty,
            Modality = Text(ds, DicomTag.Modality) ?? string.Empty,
            Manufacturer = Text(ds, DicomTag.Manufacturer),
            Model = Text(ds, DicomTag.ManufacturerModelName),
            StationName = Text(ds, DicomTag.StationName),
            DeviceSerial = Text(ds, DicomTag.DeviceSerialNumber),
            SeriesDescription = Text(ds, DicomTag.SeriesDescription),
            BurnedInAnnotation = Text(ds, DicomTag.BurnedInAnnotation),
            ImageType = Text(ds, DicomTag.ImageType),
            IsSimulated = simulationCreatorSeen || SimulationMarkers.IsSimulated(ds),
            StudyDescription = Text(ds, DicomTag.StudyDescription),
            StudyDate = Date(ds, DicomTag.StudyDate),
            SeriesNumber = Int(ds, DicomTag.SeriesNumber),
            InstanceNumber = Int(ds, DicomTag.InstanceNumber),
            PatientName = Text(ds, DicomTag.PatientName),
            PatientId = Text(ds, DicomTag.PatientID),
            FrameCount = hasImage ? Math.Max(1, Int(ds, DicomTag.NumberOfFrames) ?? 1) : 0,
            Kvp = DicomTagMap.Read(ds, "kVp"),
            Mas = DicomTagMap.Read(ds, "mAs"),
            ExposureTimeMs = DicomTagMap.Read(ds, "Exposure time"),
            Ctdivol = DicomTagMap.Read(ds, "CTDIvol"),
            Kap = DicomTagMap.Read(ds, "KAP"),
            OrganDose = DicomTagMap.Read(ds, "Organ dose"),
            EntranceDose = DicomTagMap.Read(ds, "Entrance dose"),
            CompressionForce = DicomTagMap.Number(ds, DicomTag.CompressionForce),
            BodyPartThickness = DicomTagMap.Number(ds, DicomTag.BodyPartThickness),
            Radionuclide = Radionuclide(ds),
            AdministeredActivity = DicomTagMap.Read(ds, "Administered activity"),
            Image = hasImage ? ImageInfo(ds, reconstruction ?? PrivateReconstruction.Of(ds)) : null,
            NativePixels = hasImage ? NativePixelsOf(ds, syntax, pixelOffset, pixelLength) : null,
        };
    }

    private static bool IsRdsr(DicomDataset ds, string sop)
    {
        if (sop == RdsrSopClass) return true;
        if (!GeneralSrSopClasses.Contains(sop)) return false;
        return ds.TryGetSequence(DicomTag.ConceptNameCodeSequence, out var seq) && seq.Items.Count > 0
               && Text(seq.Items[0], DicomTag.CodeValue) == "113701";
    }

    /// <summary>Values this long or longer are left in the file while a header is read (pixel data, mostly).</summary>
    private const int LargeValueBytes = 1024;

    /// <summary>
    /// Where the pixel data is, for files whose pixels can be read without a codec: little-endian, not
    /// encapsulated and left in the file by the read above. Null otherwise (the fo-dicom decoder is used).
    /// </summary>
    private static NativePixels? NativePixelsOf(DicomDataset ds, DicomTransferSyntax syntax, long offset, long length)
    {
        if (offset < 0 || length < 0) return null;
        if (syntax.IsEncapsulated || syntax.IsDeflate || syntax.Endian != FellowOakDicom.IO.Endian.Little) return null;
        var bitsStored = Int(ds, DicomTag.BitsStored) ?? 16;
        return new NativePixels(offset, length,
            BitsAllocated: Int(ds, DicomTag.BitsAllocated) ?? 0,
            HighBit: Int(ds, DicomTag.HighBit) ?? bitsStored - 1,
            SamplesPerPixel: Int(ds, DicomTag.SamplesPerPixel) ?? 1);
    }

    private static DicomImageInfo ImageInfo(DicomDataset ds, string? reconstruction)
    {
        var spacing = Doubles(ds, DicomTag.PixelSpacing) ?? Doubles(ds, DicomTag.ImagerPixelSpacing);
        var signedPixels = (Int(ds, DicomTag.PixelRepresentation) ?? 0) == 1;
        return new DicomImageInfo(
            Rows: Int(ds, DicomTag.Rows) ?? 0,
            Columns: Int(ds, DicomTag.Columns) ?? 0,
            RowSpacingMm: spacing is { Length: >= 2 } ? spacing[0] : null,
            ColumnSpacingMm: spacing is { Length: >= 2 } ? spacing[1] : null,
            Position: Doubles(ds, DicomTag.ImagePositionPatient) is { Length: 3 } p ? p : null,
            Orientation: Doubles(ds, DicomTag.ImageOrientationPatient) is { Length: 6 } o ? o : null,
            SliceThicknessMm: DicomTagMap.Number(ds, DicomTag.SliceThickness),
            SliceLocation: DicomTagMap.Number(ds, DicomTag.SliceLocation),
            Photometric: Text(ds, DicomTag.PhotometricInterpretation) ?? "MONOCHROME2",
            BitsStored: Int(ds, DicomTag.BitsStored) ?? 16,
            Signed: signedPixels,
            RescaleSlope: DicomTagMap.Number(ds, DicomTag.RescaleSlope) ?? 1,
            RescaleIntercept: DicomTagMap.Number(ds, DicomTag.RescaleIntercept) ?? 0,
            RescaleType: Text(ds, DicomTag.RescaleType),
            WindowCentre: DicomTagMap.Number(ds, DicomTag.WindowCenter),
            WindowWidth: DicomTagMap.Number(ds, DicomTag.WindowWidth),
            BurnedInAnnotation: Text(ds, DicomTag.BurnedInAnnotation),
            Technique: Technique(ds, reconstruction))
        {
            PatientOrientation = Text(ds, DicomTag.PatientOrientation),
            ModalityLut = SequenceLut(ds, DicomTag.ModalityLUTSequence, signedPixels),
            // A VOI LUT's input is the modality value, signed when the pixels or the rescale can make it negative.
            VoiLut = SequenceLut(ds, DicomTag.VOILUTSequence,
                signedPixels || (DicomTagMap.Number(ds, DicomTag.RescaleIntercept) ?? 0) < 0),
            VoiFunction = VoiFunction(ds) ?? VoiLutFunction.Linear,
            Windows = Windows(ds),
            PresentationLutShape = Text(ds, DicomTag.PresentationLUTShape)?.ToUpperInvariant(),
            Frames = FramePixelValues(ds),
        };
    }

    // ------------------------------------------------------------------ lookup tables and per-frame values

    /// <summary>The first item's table of the LUT sequence <paramref name="sequence"/>, or null (absent or unreadable, which is logged).</summary>
    private static GreyscaleLut? SequenceLut(DicomDataset ds, DicomTag sequence, bool signedInput)
    {
        if (!ds.TryGetSequence(sequence, out var seq) || seq.Items.Count == 0) return null;
        var item = seq.Items[0];
        try
        {
            if (!item.Contains(DicomTag.LUTDescriptor) || !item.Contains(DicomTag.LUTData)) return null;
            var descriptorItem = item.GetDicomItem<DicomElement>(DicomTag.LUTDescriptor);
            int[] descriptor = descriptorItem.ValueRepresentation == DicomVR.SS
                ? item.GetValues<short>(DicomTag.LUTDescriptor).Select(v => (int)(ushort)v).ToArray()
                : item.GetValues<ushort>(DicomTag.LUTDescriptor).Select(v => (int)v).ToArray();
            var data = item.GetValues<ushort>(DicomTag.LUTData);
            // An SS descriptor says outright that the first mapped value is signed.
            var lut = GreyscaleLut.FromDescriptor(descriptor, data, signedInput || descriptorItem.ValueRepresentation == DicomVR.SS,
                Text(item, DicomTag.LUTExplanation));
            if (lut is null) LogService.Warn($"Ignored a {sequence.DictionaryEntry.Name} whose descriptor does not fit its data.");
            return lut;
        }
        catch (Exception e) when (e is DicomDataException or InvalidCastException or FormatException or ArgumentException)
        {
            LogService.Warn($"Could not read the {sequence.DictionaryEntry.Name}.", e);
            return null;
        }
    }

    /// <summary>VOI LUT Function (0028,1056) of <paramref name="ds"/>; null when absent, Linear when not known.</summary>
    private static VoiLutFunction? VoiFunction(DicomDataset ds) => Text(ds, DicomTag.VOILUTFunction)?.ToUpperInvariant() switch
    {
        null => null,
        "SIGMOID" => VoiLutFunction.Sigmoid,
        "LINEAR_EXACT" => VoiLutFunction.LinearExact,
        _ => VoiLutFunction.Linear,
    };

    /// <summary>Every Window Center / Width pair of <paramref name="ds"/> (as many as both have), with its explanation.</summary>
    private static IReadOnlyList<HeaderWindow> Windows(DicomDataset ds)
    {
        var centres = Doubles(ds, DicomTag.WindowCenter);
        var widths = Doubles(ds, DicomTag.WindowWidth);
        if (centres is null || widths is null) return Array.Empty<HeaderWindow>();
        var explanations = Text(ds, DicomTag.WindowCenterWidthExplanation)?.Split('\\');
        var n = Math.Min(centres.Length, widths.Length);
        var list = new HeaderWindow[n];
        for (var i = 0; i < n; i++)
            list[i] = new HeaderWindow(centres[i], widths[i], explanations is not null && i < explanations.Length ? explanations[i].Trim() : null);
        return list;
    }

    /// <summary>
    /// The rescale and windows of every frame of an enhanced multi-frame object, from its Pixel Value Transformation and
    /// Frame VOI LUT functional groups (the frame's own, else the shared ones); null when it has none.
    /// </summary>
    private static IReadOnlyList<FramePixelValues>? FramePixelValues(DicomDataset ds)
    {
        if (!ds.TryGetSequence(DicomTag.PerFrameFunctionalGroupsSequence, out var perFrame) || perFrame.Items.Count == 0) return null;
        var shared = ds.TryGetSequence(DicomTag.SharedFunctionalGroupsSequence, out var s) && s.Items.Count > 0 ? s.Items[0] : null;
        var list = new List<FramePixelValues>(perFrame.Items.Count);
        var any = false;
        foreach (var frame in perFrame.Items)
        {
            var transform = Group(frame, shared, DicomTag.PixelValueTransformationSequence);
            var voi = Group(frame, shared, DicomTag.FrameVOILUTSequence);
            var values = new FramePixelValues(
                transform is null ? null : DicomTagMap.Number(transform, DicomTag.RescaleSlope),
                transform is null ? null : DicomTagMap.Number(transform, DicomTag.RescaleIntercept),
                transform is null ? null : Text(transform, DicomTag.RescaleType),
                voi is null ? Array.Empty<HeaderWindow>() : Windows(voi),
                voi is null ? null : VoiFunction(voi));
            any |= transform is not null || voi is not null;
            list.Add(values);
        }
        return any ? list : null;
    }

    /// <summary>The item of the functional group <paramref name="group"/> in <paramref name="frame"/>, else in <paramref name="shared"/>.</summary>
    private static DicomDataset? Group(DicomDataset frame, DicomDataset? shared, DicomTag group)
    {
        foreach (var source in new[] { frame, shared })
            if (source is not null && source.TryGetSequence(group, out var seq) && seq.Items.Count > 0) return seq.Items[0];
        return null;
    }

    /// <summary>
    /// Technique values shown in the viewer and kept by <see cref="DicomAnonymiser"/>. <see cref="Technique"/> adds one more,
    /// <see cref="PrivateReconstruction.TechniqueName"/>, from a private block.
    /// </summary>
    internal static readonly (string Name, DicomTag Tag)[] TechniqueTags =
    {
        ("kVp", DicomTag.KVP),
        ("mA", DicomTag.XRayTubeCurrent),
        ("Exposure (mAs)", DicomTag.Exposure),
        ("CTDIvol", DicomTag.CTDIvol),
        ("Kernel", DicomTag.ConvolutionKernel),
        ("Slice thickness", DicomTag.SliceThickness),
        ("Gantry tilt", DicomTag.GantryDetectorTilt),
        ("Pitch", DicomTag.SpiralPitchFactor),
        ("FOV", DicomTag.ReconstructionDiameter),
        ("TR", DicomTag.RepetitionTime),
        ("TE", DicomTag.EchoTime),
        ("TI", DicomTag.InversionTime),
        ("Flip angle", DicomTag.FlipAngle),
        ("Sequence", DicomTag.SequenceName),
        ("Coil", DicomTag.ReceiveCoilName),
        ("Field strength", DicomTag.MagneticFieldStrength),
        ("SID", DicomTag.DistanceSourceToDetector),
        ("SOD", DicomTag.DistanceSourceToPatient),
        ("Presentation intent", DicomTag.PresentationIntentType),
        ("Shutter", DicomTag.ShutterShape),
        (Models.Imaging.ExposureIndexReading.EiName, DicomTag.ExposureIndex),
        (Models.Imaging.ExposureIndexReading.TargetName, DicomTag.TargetExposureIndex),
        (Models.Imaging.ExposureIndexReading.DiName, DicomTag.DeviationIndex),
        (PresentationIntentName, DicomTag.PresentationIntentType),
        (PixelIntensityRelationshipName, DicomTag.PixelIntensityRelationship),
    };

    /// <summary>The technique names of the two header values the raw image check reads (<c>RawImageCheck</c>).</summary>
    public const string PresentationIntentName = "Presentation intent", PixelIntensityRelationshipName = "Pixel intensity relationship";

    /// <summary>The technique values of <paramref name="ds"/>, plus the private-block reconstruction ("SAFIRE2 3") when there is one.</summary>
    private static IReadOnlyDictionary<string, string> Technique(DicomDataset ds, string? reconstruction)
    {
        var d = new Dictionary<string, string>();
        foreach (var (name, tag) in TechniqueTags)
            if (Text(ds, tag) is { Length: > 0 } v) d[name] = v;
        if (reconstruction is { Length: > 0 }) d[PrivateReconstruction.TechniqueName] = reconstruction;
        return d;
    }

    private static string? Radionuclide(DicomDataset ds)
    {
        if (!ds.TryGetSequence(DicomTag.RadiopharmaceuticalInformationSequence, out var seq) || seq.Items.Count == 0) return null;
        var item = seq.Items[0];
        if (item.TryGetSequence(DicomTag.RadionuclideCodeSequence, out var code) && code.Items.Count > 0)
            return Text(code.Items[0], DicomTag.CodeMeaning);
        return Text(item, DicomTag.Radiopharmaceutical);
    }

    /// <summary>Every element of the file (pixel data shown by size), with sequence items nested by depth.</summary>
    public static IReadOnlyList<DicomTagRow> ReadTags(string path)
    {
        DicomSetup.EnsureInitialised();
        var file = DicomFile.Open(path, FileReadOption.SkipLargeTags);
        var rows = new List<DicomTagRow>();
        AddRows(rows, file.FileMetaInfo, 0, null);
        AddRows(rows, file.Dataset, 0, null);
        return rows;
    }

    /// <summary>Adds one row per element. A nested element takes the group of its top-level sequence.</summary>
    private static void AddRows(List<DicomTagRow> rows, DicomDataset ds, int depth, string? group)
    {
        foreach (var item in ds)
        {
            var tag = item.Tag;
            var tagText = $"({tag.Group:X4},{tag.Element:X4})";
            // fo-dicom gives a tag with no dictionary entry its "Unknown" entry, never null.
            var entryName = tag.DictionaryEntry?.Name;
            var unnamed = string.IsNullOrEmpty(entryName) || entryName == "Unknown";
            var name = unnamed ? (tag.Group % 2 == 1 ? "Private tag" : "Unknown tag") : entryName!;
            var vr = item.ValueRepresentation.Code;
            var rowGroup = group ?? GroupOf(tag);
            if (item is DicomSequence seq)
            {
                rows.Add(new DicomTagRow(tagText, name, vr, seq.Items.Count.Plural("item"))
                {
                    Depth = depth,
                    Group = rowGroup,
                    IsSequence = true,
                    IsUnnamed = unnamed,
                });
                foreach (var child in seq.Items) AddRows(rows, child, depth + 1, rowGroup);
                continue;
            }
            var value = ValueText(ds, item, out var isBinary);
            rows.Add(new DicomTagRow(tagText, name, vr, value)
            {
                Depth = depth,
                Group = rowGroup,
                IsBinary = isBinary,
                IsUnnamed = unnamed,
            });
        }
    }

    /// <summary>The heading a top-level element is listed under in the tag list.</summary>
    private static string GroupOf(DicomTag tag)
    {
        if (tag.Group % 2 == 1) return "Private";
        return tag.Group switch
        {
            0x0002 => "File information",
            0x0008 => "Identification",
            0x0010 => "Patient",
            0x0018 => "Acquisition",
            0x0020 => "Position",
            0x0028 => "Image",
            0x7FE0 => "Pixel data",
            _ => "Other",
        };
    }

    /// <summary>The value as text. <paramref name="isBinary"/> is true when it is shown by its size only.</summary>
    private static string ValueText(DicomDataset ds, DicomItem item, out bool isBinary)
    {
        isBinary = false;
        if (item is DicomFragmentSequence fragments)
        {
            isBinary = true;
            return BinaryText(fragments.Fragments.Sum(f => (long)f.Size));
        }
        if (item is not DicomElement element) return string.Empty;
        var vr = element.ValueRepresentation;
        if (vr == DicomVR.OB || vr == DicomVR.OW || vr == DicomVR.OF || vr == DicomVR.OD || vr == DicomVR.OL || vr == DicomVR.UN || vr == DicomVR.OV)
        {
            isBinary = true;
            return BinaryText(element.Buffer.Size);
        }
        try
        {
            if (vr.IsString) return ds.GetString(element.Tag);
            var count = element.Count;
            var parts = new string[count];
            for (var i = 0; i < count; i++) parts[i] = System.Convert.ToString(element.Get<object>(i), CultureInfo.InvariantCulture) ?? string.Empty;
            return string.Join("\\", parts);
        }
        catch (Exception e) when (e is DicomDataException or InvalidCastException or FormatException or ArgumentException)
        {
            isBinary = true;
            return BinaryText(element.Buffer.Size);
        }
    }

    private static string BinaryText(long bytes) => "Binary, " + bytes.ToString("N0", CultureInfo.CurrentCulture) + " bytes";

    // ------------------------------------------------------------------ value helpers

    internal static string? Text(DicomDataset ds, DicomTag tag)
    {
        if (!ds.Contains(tag)) return null;
        try
        {
            var s = ds.GetString(tag)?.Trim();
            return string.IsNullOrEmpty(s) ? null : s;
        }
        catch (DicomDataException)
        {
            return null;
        }
    }

    internal static int? Int(DicomDataset ds, DicomTag tag) =>
        DicomTagMap.Number(ds, tag) is { } v ? (int)Math.Round(v) : null;

    internal static double[]? Doubles(DicomDataset ds, DicomTag tag)
    {
        if (Text(ds, tag) is not { } text) return null;
        var parts = text.Split('\\');
        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }

    internal static DateTime? Date(DicomDataset ds, DicomTag tag) =>
        Text(ds, tag) is { } s && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
