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
    public static ImageFrame Load(DicomHeader header, int frameIndex)
    {
        DicomSetup.EnsureInitialised();
        var info = header.Image ?? throw new DicomPixelException("The file has no image.");
        DicomFile file;
        try
        {
            file = DicomFile.Open(header.FilePath, FileReadOption.ReadAll);
        }
        catch (Exception e) when (e is DicomException or System.IO.IOException or UnauthorizedAccessException)
        {
            throw new DicomPixelException("Could not read the file: " + e.Message, e);
        }

        var syntax = file.Dataset.InternalTransferSyntax;
        var dataset = file.Dataset;
        if (syntax.IsEncapsulated)
        {
            try
            {
                dataset = new DicomTranscoder(syntax, DicomTransferSyntax.ExplicitVRLittleEndian).Transcode(file).Dataset;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or TypeInitializationException)
            {
                LogService.Warn($"[Olympus] DICOM codec not available for {syntax.UID.Name}.", e);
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
            if (frameIndex < 0 || frameIndex >= pd.NumberOfFrames) throw new DicomPixelException($"Frame {frameIndex + 1} does not exist.");
            pixels = PixelDataFactory.Create(pd, frameIndex);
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
        else
        {
            var slope = info.RescaleSlope == 0 ? 1 : info.RescaleSlope;
            var intercept = info.RescaleIntercept;
            for (var i = 0; i < values.Length; i++)
                values[i] = (float)(pixels.GetPixel(i % w, i / w) * slope + intercept);
        }

        var isCt = string.Equals(header.Modality, "CT", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(info.RescaleType, "HU", StringComparison.OrdinalIgnoreCase);
        return new ImageFrame(w, h, values)
        {
            Rgb = rgb,
            RowSpacingMm = info.RowSpacingMm,
            ColumnSpacingMm = info.ColumnSpacingMm,
            Position = info.Position,
            Orientation = info.Orientation,
            Units = isCt && rgb == null ? "HU" : string.Empty,
            HeaderWindowCentre = info.WindowCentre,
            HeaderWindowWidth = info.WindowWidth,
            InvertDisplay = rgb == null && string.Equals(info.Photometric, "MONOCHROME1", StringComparison.OrdinalIgnoreCase),
        };
    }
}
