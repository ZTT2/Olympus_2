using System;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.Imaging.Render;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Dicom;

/// <summary>A frame that could not be decoded. The message is shown to the user.</summary>
public sealed class DicomPixelException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Decodes one frame of a DICOM file into an <see cref="ImageFrame"/> in modality units. Compressed files are
/// transcoded to Explicit VR Little Endian first (fo-dicom.Codecs).
/// </summary>
public static class DicomPixelLoader
{
    /// <summary>Whether the native codecs loaded; replaceable so tests can simulate a machine without them.</summary>
    internal static Func<bool> CodecsAvailableProbe = () => DicomSetup.CodecsAvailable;

    /// <summary>An uncompressed one-frame copy of <paramref name="source"/> holding the decoded frame bytes.</summary>
    private static DicomDataset SingleFrame(DicomDataset source, FellowOakDicom.IO.Buffer.IByteBuffer frame)
    {
        var single = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        foreach (var item in source)
            if (item.Tag != DicomTag.PixelData) single.Add(item);
        single.AddOrUpdate(DicomTag.NumberOfFrames, "1");
        if (single.GetSingleValueOrDefault(DicomTag.SamplesPerPixel, (ushort)1) == 3)
        {
            single.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
            if (single.GetSingleValueOrDefault(DicomTag.PhotometricInterpretation, "RGB").StartsWith("YBR", StringComparison.Ordinal))
                single.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        }
        var pd = DicomPixelData.Create(single, true);
        pd.AddFrame(frame);
        return single;
    }

    /// <summary>
    /// One frame in modality units. Uncompressed greyscale files are read straight from the file
    /// (<see cref="NativePixelReader"/>); everything else goes through fo-dicom (<see cref="LoadWithFoDicom"/>).
    /// </summary>
    public static ImageFrame Load(DicomHeader header, int frameIndex)
    {
        var info = header.Image ?? throw new DicomPixelException("The file has no image.");
        return NativePixelReader.TryRead(header, info, frameIndex) is { } values
            ? Frame(header, info, frameIndex, info.Columns, info.Rows, values, null)
            : LoadWithFoDicom(header, frameIndex);
    }

    /// <summary>The frame when the fast reader can decode it, else null (nothing is thrown).</summary>
    internal static ImageFrame? TryLoadFast(DicomHeader header, int frameIndex) =>
        header.Image is { } info && NativePixelReader.TryRead(header, info, frameIndex) is { } values
            ? Frame(header, info, frameIndex, info.Columns, info.Rows, values, null)
            : null;

    /// <summary>The same, for the reader that already has the header and the open file.</summary>
    internal static ImageFrame? TryLoadFast(DicomHeader header, DicomImageInfo info, Microsoft.Win32.SafeHandles.SafeFileHandle open) =>
        NativePixelReader.TryRead(header, info, 0, open) is { } values ? Frame(header, info, 0, info.Columns, info.Rows, values, null) : null;

    /// <summary>The fo-dicom decoder: every transfer syntax and pixel format, and the reference for the fast path.</summary>
    internal static ImageFrame LoadWithFoDicom(DicomHeader header, int frameIndex)
    {
        DicomSetup.EnsureInitialised();
        _ = header.Image ?? throw new DicomPixelException("The file has no image.");
        DicomFile file;
        try
        {
            file = DicomFile.Open(header.FilePath, FileReadOption.ReadLargeOnDemand);
        }
        catch (Exception e) when (e is DicomException or System.IO.IOException or UnauthorizedAccessException)
        {
            throw new DicomPixelException("Could not read the file: " + e.Message, e);
        }
        return Decode(header, file.Dataset, frameIndex);
    }

    /// <summary>
    /// One frame of a data set held in memory (B4.06: an image the DICOM listener received for phantomless QA, never written to disk),
    /// in modality units. Its header is read from the data set itself.
    /// </summary>
    internal static ImageFrame LoadFromDataset(DicomDataset source, int frameIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        DicomSetup.EnsureInitialised();
        var header = DicomFileReader.BuildHeader(string.Empty, source, null, source.InternalTransferSyntax, source.Contains(DicomTag.PixelData), -1, -1);
        return Decode(header, source, frameIndex);
    }

    private static ImageFrame Decode(DicomHeader header, DicomDataset source, int frameIndex)
    {
        var info = header.Image ?? throw new DicomPixelException("The file has no image.");
        var syntax = source.InternalTransferSyntax;
        var dataset = source;
        var frameInData = frameIndex;
        if (syntax.IsEncapsulated)
        {
            if (!CodecsAvailableProbe())
                throw new DicomPixelException($"Codec not available for {syntax.UID.Name}");
            try
            {
                // Decode only the frame asked for, so scrolling a compressed multi-frame object stays fast.
                var bytes = new DicomTranscoder(syntax, DicomTransferSyntax.ExplicitVRLittleEndian).DecodeFrame(source, frameIndex);
                dataset = SingleFrame(source, bytes);
                frameInData = 0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException)
            {
                LogService.Warn($"DICOM codec not available for {syntax.UID.Name}.", e);
                throw new DicomPixelException($"Codec not available for {syntax.UID.Name}", e);
            }
            catch (DicomCodecException e) when (e.Message.Contains("codec", StringComparison.OrdinalIgnoreCase))
            {
                LogService.Warn($"No DICOM codec registered for {syntax.UID.Name}.", e);
                throw new DicomPixelException($"Codec not available for {syntax.UID.Name}", e);
            }
            catch (Exception e)
            {
                throw new DicomPixelException($"Could not decode {syntax.UID.Name}: {e.Message}", e);
            }
        }

        IPixelData pixels;
        try
        {
            var pd = DicomPixelData.Create(dataset);
            if (frameInData < 0 || frameInData >= pd.NumberOfFrames) throw new DicomPixelException($"Frame {frameIndex + 1} does not exist.");
            pixels = PixelDataFactory.Create(pd, frameInData);
        }
        catch (DicomPixelException) { throw; }
        catch (Exception e)
        {
            throw new DicomPixelException($"Could not decode {syntax.UID.Name}: {e.Message}", e);
        }

        var w = pixels.Width;
        var h = pixels.Height;
        var values = new float[w * h];
        uint[]? rgb = null;
        if (pixels.Components >= 3)
        {
            rgb = new uint[w * h];
            for (var i = 0; i < values.Length; i++)
            {
                var c = (uint)pixels.GetPixel(i % w, i / w) & 0xFFFFFF;
                rgb[i] = c;
                values[i] = (float)(0.299 * ((c >> 16) & 0xFF) + 0.587 * ((c >> 8) & 0xFF) + 0.114 * (c & 0xFF));
            }
        }
        else if (string.Equals(info.Photometric, "PALETTE COLOR", StringComparison.OrdinalIgnoreCase)
                 && PaletteColour.Read(dataset, info.Signed) is { } palette)
        {
            // The stored value is an index into the palette: the colours go to Rgb, their luminance to Values.
            rgb = new uint[w * h];
            for (var i = 0; i < values.Length; i++)
            {
                var c = palette.Colour(pixels.GetPixel(i % w, i / w));
                rgb[i] = c;
                values[i] = (float)(0.299 * ((c >> 16) & 0xFF) + 0.587 * ((c >> 8) & 0xFF) + 0.114 * (c & 0xFF));
            }
        }
        else if (info.ModalityLut is { } modalityLut)
        {
            for (var i = 0; i < values.Length; i++)
                values[i] = modalityLut.Lookup(pixels.GetPixel(i % w, i / w));
        }
        else
        {
            var (slope, intercept) = info.RescaleOf(frameIndex);
            for (var i = 0; i < values.Length; i++)
                values[i] = (float)(pixels.GetPixel(i % w, i / w) * slope + intercept);
        }

        return Frame(header, info, frameIndex, w, h, values, rgb);
    }

    private static ImageFrame Frame(DicomHeader header, DicomImageInfo info, int frameIndex, int w, int h, float[] values, uint[]? rgb)
    {
        var isCt = string.Equals(header.Modality, "CT", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(info.RescaleTypeOf(frameIndex), "HU", StringComparison.OrdinalIgnoreCase);
        var windows = info.WindowsOf(frameIndex);
        var firstWindow = windows.Count > 0 ? windows[0] : null;
        // Presentation LUT Shape, when present, decides the polarity alone; otherwise MONOCHROME1 is shown inverted.
        var inverse = info.PresentationLutShape switch
        {
            "INVERSE" => true,
            "IDENTITY" => false,
            _ => string.Equals(info.Photometric, "MONOCHROME1", StringComparison.OrdinalIgnoreCase),
        };
        return new ImageFrame(w, h, values)
        {
            Rgb = rgb,
            RowSpacingMm = info.RowSpacingMm,
            ColumnSpacingMm = info.ColumnSpacingMm,
            Position = info.Position,
            Orientation = info.Orientation,
            Units = isCt && rgb == null ? "HU" : string.Empty,
            HeaderWindowCentre = firstWindow?.Centre ?? info.WindowCentre,
            HeaderWindowWidth = firstWindow?.Width ?? info.WindowWidth,
            HeaderWindows = windows,
            HeaderVoiFunction = info.VoiFunctionOf(frameIndex),
            HeaderVoiLut = rgb == null ? info.VoiLut : null,
            InvertDisplay = rgb == null && inverse,
        };
    }
}
