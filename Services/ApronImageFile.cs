using System;
using System.IO;
using System.Linq;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using Olympus.PhantomQa.Xray;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>An image of an apron as grey values (row by row) for the defect measurement, with its size.</summary>
public sealed record ApronImage(float[] Values, int Width, int Height, string Name);

/// <summary>
/// Reads an apron image for the defect measurement (B5.30): a PNG, JPEG or BMP (as luminance) or a DICOM file (frame 1, the stored pixel
/// values; MONOCHROME1 is inverted so the picture looks as a viewer shows it; the polarity of a defect is worked out from the image by the analyzer, not from this). Draws the annotated copy that is attached to the check.
/// Windows-only parts: none; SkiaSharp and fo-dicom run everywhere.
/// </summary>
public static class ApronImageFile
{
    public const long MaxBytes = 60L * 1024 * 1024;
    public const int MaxPixels = 40_000_000;

    public static ApronImage Read(string name, byte[] data)
    {
        if (data.LongLength > MaxBytes) throw new InvalidDataException("The image is over 60 MB.");
        try
        {
            return IsDicom(name, data) ? ReadDicom(name, data) : ReadPicture(name, data);
        }
        catch (Exception e) when (e is not (InvalidDataException or OutOfMemoryException))
        {
            // fo-dicom and SkiaSharp each have their own failures; the caller shows one kind.
            throw new InvalidDataException("That file could not be read as an image: " + e.Message, e);
        }
    }

    private static bool IsDicom(string name, byte[] data) =>
        (data.Length > 132 && data[128] == 'D' && data[129] == 'I' && data[130] == 'C' && data[131] == 'M')
        || name.EndsWith(".dcm", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".dicom", StringComparison.OrdinalIgnoreCase);

    private static ApronImage ReadPicture(string name, byte[] data)
    {
        using var bitmap = TryDecode(data) ?? throw new InvalidDataException("The file is not a picture Olympus can read (PNG, JPEG, BMP or DICOM).");
        if ((long)bitmap.Width * bitmap.Height > MaxPixels) throw new InvalidDataException("The image is too large to measure.");
        using var rgba = bitmap.ColorType == SKColorType.Rgba8888 ? bitmap.Copy() : bitmap.Copy(SKColorType.Rgba8888);
        var pixels = rgba.GetPixelSpan();
        var values = new float[rgba.Width * rgba.Height];
        for (var i = 0; i < values.Length; i++)
            values[i] = 0.2126f * pixels[i * 4] + 0.7152f * pixels[i * 4 + 1] + 0.0722f * pixels[i * 4 + 2];
        return new ApronImage(values, rgba.Width, rgba.Height, name);
    }

    private static SKBitmap? TryDecode(byte[] data)
    {
        try
        {
            return SKBitmap.Decode(data);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static ApronImage ReadDicom(string name, byte[] data)
    {
        using var stream = new MemoryStream(data);
        var file = DicomFile.Open(stream);
        var dataset = file.Dataset;
        if (dataset.InternalTransferSyntax.IsEncapsulated) dataset = dataset.Clone(DicomTransferSyntax.ExplicitVRLittleEndian);
        var pixelData = DicomPixelData.Create(dataset);
        if (pixelData.SamplesPerPixel != 1) throw new InvalidDataException("A colour DICOM image can't be measured; use the grey-scale image.");
        if ((long)pixelData.Width * pixelData.Height > MaxPixels) throw new InvalidDataException("The image is too large to measure.");
        var bytes = pixelData.GetFrame(0).Data;
        var count = pixelData.Width * pixelData.Height;
        var values = new float[count];
        var signed = pixelData.PixelRepresentation == PixelRepresentation.Signed;
        var bits = pixelData.BitsAllocated;
        if (bits is not (8 or 16)) throw new InvalidDataException("Only 8 and 16 bit DICOM images can be measured.");
        for (var i = 0; i < count; i++)
            values[i] = bits == 8 ? bytes[i] : signed ? BitConverter.ToInt16(bytes, i * 2) : BitConverter.ToUInt16(bytes, i * 2);
        if (string.Equals(pixelData.PhotometricInterpretation.Value, "MONOCHROME1", StringComparison.OrdinalIgnoreCase))
        {
            var max = values.Max();
            for (var i = 0; i < count; i++) values[i] = max - values[i];
        }

        return new ApronImage(values, pixelData.Width, pixelData.Height, name);
    }

    /// <summary>The grey image as 8-bit BGRA for display, windowed to the 1st and 99th percentile.</summary>
    public static byte[] PreviewBgra(ApronImage image)
    {
        var sample = image.Values.Length > 200_000 ? image.Values.Where((_, i) => i % (image.Values.Length / 100_000 + 1) == 0).ToArray() : (float[])image.Values.Clone();
        Array.Sort(sample);
        float lo = sample[(int)(0.01 * (sample.Length - 1))], hi = sample[(int)(0.99 * (sample.Length - 1))];
        if (hi <= lo) hi = lo + 1;
        var output = new byte[image.Values.Length * 4];
        for (var i = 0; i < image.Values.Length; i++)
        {
            var g = (byte)Math.Clamp((image.Values[i] - lo) / (hi - lo) * 255, 0, 255);
            output[i * 4] = output[i * 4 + 1] = output[i * 4 + 2] = g;
            output[i * 4 + 3] = 255;
        }

        return output;
    }

    /// <summary>The image with the apron rectangle, tagged regions, scale marker and each kept defect outlined (PNG), for the check's attachment.</summary>
    public static byte[] Annotated(ApronImage image, ApronRect apron, ApronScaleMarker marker, System.Collections.Generic.IReadOnlyList<ApronTaggedRegion> regions,
        System.Collections.Generic.IEnumerable<ApronDefect> defects, double cmPerPixel)
    {
        using var surface = SKSurface.Create(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        var canvas = surface.Canvas;
        var bgra = PreviewBgra(image);
        using (var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)))
        {
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bitmap.GetPixels(), bgra.Length);
            canvas.DrawBitmap(bitmap, 0, 0);
        }

        var stroke = Math.Max(1.5f, image.Width / 500f);
        using var apronPaint = new SKPaint { Color = SKColors.DeepSkyBlue, Style = SKPaintStyle.Stroke, StrokeWidth = stroke };
        using var regionPaint = new SKPaint { Color = SKColors.Orange, Style = SKPaintStyle.Stroke, StrokeWidth = stroke };
        using var defectPaint = new SKPaint { Color = SKColors.Red, Style = SKPaintStyle.Stroke, StrokeWidth = stroke };
        using var markerPaint = new SKPaint { Color = SKColors.LimeGreen, Style = SKPaintStyle.Stroke, StrokeWidth = stroke };
        canvas.DrawRect(apron.X0, apron.Y0, apron.Width, apron.Height, apronPaint);
        foreach (var r in regions) canvas.DrawRect(r.Rect.X0, r.Rect.Y0, r.Rect.Width, r.Rect.Height, regionPaint);
        canvas.DrawLine((float)marker.X1, (float)marker.Y1, (float)marker.X2, (float)marker.Y2, markerPaint);
        foreach (var d in defects)
        {
            var half = Math.Max(4f, (float)(Math.Sqrt(d.PixelCount) / 2 + 3));
            canvas.DrawRect((float)d.CentroidX - half, (float)d.CentroidY - half, half * 2, half * 2, defectPaint);
        }

        using var snapshot = surface.Snapshot();
        using var encoded = snapshot.Encode(SKEncodedImageFormat.Png, 90);
        return encoded.ToArray();
    }
}
