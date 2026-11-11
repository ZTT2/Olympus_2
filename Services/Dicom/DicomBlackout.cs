using System;
using System.Collections.Generic;
using System.Linq;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.IO.Buffer;

namespace Olympus_2.Services.Dicom;

/// <summary>A rectangle of image pixels to cover, x = column, y = row.</summary>
public readonly record struct BlackoutRect(int X, int Y, int Width, int Height);

/// <summary>
/// The black-out for a series (glossary: black-out): rectangles for every frame, plus rectangles for single frames
/// keyed by the frame's index in the series (as the viewer counts them).
/// </summary>
public sealed record BlackoutPlan(IReadOnlyList<BlackoutRect> AllFrames, IReadOnlyDictionary<int, IReadOnlyList<BlackoutRect>> PerFrame)
{
    public static readonly BlackoutPlan None = new(Array.Empty<BlackoutRect>(), new Dictionary<int, IReadOnlyList<BlackoutRect>>());

    public IReadOnlyList<BlackoutRect> For(int seriesFrame) =>
        PerFrame.TryGetValue(seriesFrame, out var own) ? AllFrames.Concat(own).ToList() : AllFrames;
}

/// <summary>
/// Covers burned-in text in a saved copy before it is anonymised. Pixels under the rectangles are set to the
/// minimum stored value; compressed input is decoded to Explicit VR Little Endian first; Burned In Annotation
/// becomes NO. The source dataset is never changed.
/// </summary>
public static class DicomBlackout
{
    private const string SecondaryCapturePrefix = "1.2.840.10008.5.1.4.1.1.7";
    private static readonly HashSet<string> AnnotatedModalities = new(StringComparer.OrdinalIgnoreCase) { "US", "XA", "RF", "SC", "OT" };

    /// <summary>
    /// True when the series may carry burned-in text and must be reviewed before saving: Burned In Annotation is
    /// YES; or it is absent and the modality is US, XA, RF, SC or OT; or the modality is US (spec §6, whatever the
    /// flag says); or the object is a Secondary Capture; or Image Type contains SECONDARY or SCREEN.
    /// </summary>
    public static bool RequiresBlackout(DicomHeader h) =>
        Requires(h.BurnedInAnnotation, h.Modality, h.SopClassUid, h.ImageType);

    public static bool RequiresBlackout(DicomDataset ds) =>
        Requires(ds.GetSingleValueOrDefault<string?>(DicomTag.BurnedInAnnotation, null), ds.GetSingleValueOrDefault(DicomTag.Modality, string.Empty),
            ds.GetSingleValueOrDefault(DicomTag.SOPClassUID, string.Empty), ds.TryGetString(DicomTag.ImageType, out var t) ? t : null);

    private static bool Requires(string? burnedIn, string? modality, string? sopClass, string? imageType)
    {
        burnedIn = burnedIn?.Trim();
        if (string.Equals(burnedIn, "YES", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(modality, "US", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrEmpty(burnedIn) && modality is not null && AnnotatedModalities.Contains(modality)) return true;
        if (sopClass?.StartsWith(SecondaryCapturePrefix, StringComparison.Ordinal) == true) return true;
        var types = (imageType ?? string.Empty).Split('\\', StringSplitOptions.TrimEntries);
        return types.Any(v => v.Equals("SECONDARY", StringComparison.OrdinalIgnoreCase) || v.Equals("SCREEN", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// For ultrasound with a Sequence of Ultrasound Regions: rectangles covering everything outside the regions'
    /// bounding box (where scanners put patient text). Empty when there are no regions.
    /// </summary>
    public static IReadOnlyList<BlackoutRect> SuggestFromUltrasoundRegions(DicomDataset ds)
    {
        if (!ds.TryGetSequence(DicomTag.SequenceOfUltrasoundRegions, out var seq) || seq.Items.Count == 0) return Array.Empty<BlackoutRect>();
        int rows = ds.GetSingleValueOrDefault(DicomTag.Rows, (ushort)0), cols = ds.GetSingleValueOrDefault(DicomTag.Columns, (ushort)0);
        if (rows == 0 || cols == 0) return Array.Empty<BlackoutRect>();
        int minX = cols, minY = rows, maxX = -1, maxY = -1;
        foreach (var r in seq.Items)
        {
            minX = Math.Min(minX, (int)r.GetSingleValueOrDefault(DicomTag.RegionLocationMinX0, 0u));
            minY = Math.Min(minY, (int)r.GetSingleValueOrDefault(DicomTag.RegionLocationMinY0, 0u));
            maxX = Math.Max(maxX, (int)r.GetSingleValueOrDefault(DicomTag.RegionLocationMaxX1, (uint)(cols - 1)));
            maxY = Math.Max(maxY, (int)r.GetSingleValueOrDefault(DicomTag.RegionLocationMaxY1, (uint)(rows - 1)));
        }
        minX = Math.Clamp(minX, 0, cols); minY = Math.Clamp(minY, 0, rows);
        maxX = Math.Clamp(maxX, -1, cols - 1); maxY = Math.Clamp(maxY, -1, rows - 1);
        if (maxX < minX || maxY < minY) return Array.Empty<BlackoutRect>();
        var list = new List<BlackoutRect>
        {
            new(0, 0, cols, minY),                                  // above
            new(0, maxY + 1, cols, rows - maxY - 1),                // below
            new(0, minY, minX, maxY - minY + 1),                    // left
            new(maxX + 1, minY, cols - maxX - 1, maxY - minY + 1),  // right
        };
        return list.Where(r => r.Width > 0 && r.Height > 0).ToList();
    }

    /// <summary>
    /// A copy of <paramref name="source"/> with the plan's rectangles covered. <paramref name="firstFrameIndex"/> is
    /// the series index of this object's first frame (so per-frame rectangles of a multi-frame object line up).
    /// </summary>
    public static DicomDataset Apply(DicomDataset source, int firstFrameIndex, BlackoutPlan plan)
    {
        DicomSetup.EnsureInitialised();
        var syntax = source.InternalTransferSyntax;
        var result = syntax.IsEncapsulated
            ? new DicomTranscoder(syntax, DicomTransferSyntax.ExplicitVRLittleEndian).Transcode(source)
            : source.Clone();

        int rows = result.GetSingleValue<ushort>(DicomTag.Rows), cols = result.GetSingleValue<ushort>(DicomTag.Columns);
        int bitsAllocated = result.GetSingleValue<ushort>(DicomTag.BitsAllocated);
        int bitsStored = result.GetSingleValueOrDefault(DicomTag.BitsStored, (ushort)bitsAllocated);
        int samples = result.GetSingleValueOrDefault(DicomTag.SamplesPerPixel, (ushort)1);
        var planar = result.GetSingleValueOrDefault(DicomTag.PlanarConfiguration, (ushort)0) == 1;
        var signed = result.GetSingleValueOrDefault(DicomTag.PixelRepresentation, (ushort)0) == 1;
        var bytesPerSample = bitsAllocated / 8;
        if (bytesPerSample is not (1 or 2 or 4)) throw new DicomPixelException($"Black-out isn't supported for {bitsAllocated}-bit pixels.");
        long minimum = signed && samples == 1 ? -(1L << (bitsStored - 1)) : 0;

        // Uncompressed YBR samples are converted to RGB first, so the RGB label set below is true for every pixel
        // (decoded compressed input already holds RGB values). Black is then (0, 0, 0).
        var photometric = result.GetSingleValueOrDefault(DicomTag.PhotometricInterpretation, "RGB").Trim();
        var convertYbr = !syntax.IsEncapsulated && samples == 3 && photometric.StartsWith("YBR", StringComparison.Ordinal);
        if (convertYbr && bytesPerSample != 1)
            throw new DicomPixelException($"Black-out isn't supported for {bitsAllocated}-bit {photometric} images.");
        var planarSamples = planar && !convertYbr;   // converted samples are interleaved

        var pixels = DicomPixelData.Create(result);
        var frames = new List<byte[]>();
        for (var f = 0; f < pixels.NumberOfFrames; f++)
        {
            var data = pixels.GetFrame(f);
            if (convertYbr) data = ToRgb(data, photometric, planar, cols);
            var bytes = data.Data.ToArray();
            foreach (var rect in plan.For(firstFrameIndex + f))
            {
                int x0 = Math.Max(0, rect.X), y0 = Math.Max(0, rect.Y);
                int x1 = Math.Min(cols, rect.X + rect.Width), y1 = Math.Min(rows, rect.Y + rect.Height);
                for (var y = y0; y < y1; y++)
                for (var x = x0; x < x1; x++)
                for (var s = 0; s < samples; s++)
                {
                    var sampleIndex = planarSamples ? s * rows * cols + y * cols + x : (y * cols + x) * samples + s;
                    Write(bytes, sampleIndex * bytesPerSample, bytesPerSample, minimum);
                }
            }
            frames.Add(bytes);
        }

        if (convertYbr)
        {
            result.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
            result.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        }
        result.Remove(DicomTag.PixelData);
        var rebuilt = DicomPixelData.Create(result, true);
        foreach (var frame in frames) rebuilt.AddFrame(new MemoryByteBuffer(frame));
        if (frames.Count > 1 || result.Contains(DicomTag.NumberOfFrames))
            result.AddOrUpdate(DicomTag.NumberOfFrames, frames.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (samples == 3 && result.GetSingleValueOrDefault(DicomTag.PhotometricInterpretation, "RGB").StartsWith("YBR", StringComparison.Ordinal))
            result.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        result.AddOrUpdate(DicomTag.BurnedInAnnotation, "NO");
        return result;
    }

    /// <summary>One uncompressed 8-bit YBR frame as interleaved RGB.</summary>
    private static IByteBuffer ToRgb(IByteBuffer data, string photometric, bool planar, int cols) => photometric switch
    {
        "YBR_FULL" => PixelDataConverter.YbrFullToRgb(planar ? PixelDataConverter.PlanarToInterleaved24(data) : data),
        "YBR_FULL_422" => PixelDataConverter.YbrFull422ToRgb(data, cols),
        "YBR_PARTIAL_422" => PixelDataConverter.YbrPartial422ToRgb(data, cols),
        _ => throw new DicomPixelException($"Black-out isn't supported for uncompressed {photometric} images.")
    };

    private static void Write(byte[] bytes, int offset, int size, long value)
    {
        for (var i = 0; i < size; i++) bytes[offset + i] = (byte)(value >> (8 * i));   // little endian, sign-extended
    }
}
