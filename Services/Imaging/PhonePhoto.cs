using System;
using System.Globalization;
using System.IO;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus_2.Services.Dicom;
using SkiaSharp;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A photo taken with the phone companion (glossary: phone photo), turned into a one-image DICOM series so it is saved
/// like any image series: a VL Photographic Image (modality XC, "external camera"), 8-bit RGB, at most
/// <see cref="MaxSide"/> pixels on its long side, its EXIF orientation applied. No patient data is written; the
/// anonymiser runs over it anyway when it is saved (<see cref="SeriesSaver"/>).
/// </summary>
public static class PhonePhoto
{
    public const int MaxSide = 2048;

    /// <summary>The scan setting the photo is saved under (its group on the unit's Images tab).</summary>
    public const string ScanSetting = "Phone photo";

    public const string Modality = "XC";

    /// <summary>
    /// Decodes <paramref name="image"/> (JPEG, PNG or anything Skia reads) and writes it as a DICOM file in
    /// <paramref name="folder"/>; returns the file's path, or null when the bytes are not a picture.
    /// </summary>
    public static string? WriteDicom(byte[] image, string folder, DateTime taken)
    {
        using var bitmap = Decode(image);
        if (bitmap is null) return null;

        DicomSetup.EnsureInitialised();
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian);
        var date = taken.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var time = taken.ToString("HHmmss", CultureInfo.InvariantCulture);
        ds.AddOrUpdate(DicomTag.SOPClassUID, DicomUID.VLPhotographicImageStorage);
        ds.AddOrUpdate(DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.StudyInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.SeriesInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID);
        ds.AddOrUpdate(DicomTag.Modality, Modality);
        ds.AddOrUpdate(DicomTag.ImageType, "ORIGINAL", "PRIMARY");
        ds.AddOrUpdate(DicomTag.BurnedInAnnotation, "NO");
        ds.AddOrUpdate(DicomTag.StudyDate, date);
        ds.AddOrUpdate(DicomTag.SeriesDate, date);
        ds.AddOrUpdate(DicomTag.ContentDate, date);
        ds.AddOrUpdate(DicomTag.StudyTime, time);
        ds.AddOrUpdate(DicomTag.ContentTime, time);
        ds.AddOrUpdate(DicomTag.SeriesDescription, ScanSetting);
        ds.AddOrUpdate(DicomTag.SeriesNumber, "1");
        ds.AddOrUpdate(DicomTag.InstanceNumber, "1");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)bitmap.Height);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)bitmap.Width);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)3);
        ds.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        var pd = DicomPixelData.Create(ds, true);
        pd.AddFrame(new MemoryByteBuffer(Rgb(bitmap)));

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "photo.dcm");
        new DicomFile(ds).Save(path);
        return path;
    }

    /// <summary>The picture, upright and scaled to fit <see cref="MaxSide"/>, or null when it does not decode. Transparent parts become <paramref name="ground"/>, white when it is not given.</summary>
    internal static SKBitmap? Decode(byte[] image, SKColor? ground = null)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        if (codec is null) return null;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var raw = new SKBitmap(info);
        var result = codec.GetPixels(info, raw.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) return null;

        var turned = codec.EncodedOrigin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        var (w, h) = turned ? (raw.Height, raw.Width) : (raw.Width, raw.Height);
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(w, h));
        var (outW, outH) = (Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)));
        var upright = new SKBitmap(new SKImageInfo(outW, outH, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(upright);
        canvas.Clear(ground ?? SKColors.White);
        canvas.Scale((float)scale);
        switch (codec.EncodedOrigin)
        {
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(w, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                break;
        }
        using var image2 = SKImage.FromBitmap(raw);
        canvas.DrawImage(image2, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Flush();
        return upright;
    }

    private static byte[] Rgb(SKBitmap bitmap)
    {
        var pixels = bitmap.Pixels;
        var rgb = new byte[pixels.Length * 3];
        for (var i = 0; i < pixels.Length; i++)
        {
            rgb[i * 3] = pixels[i].Red;
            rgb[i * 3 + 1] = pixels[i].Green;
            rgb[i * 3 + 2] = pixels[i].Blue;
        }
        return rgb;
    }
}
