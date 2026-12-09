using System;
using System.Collections.Generic;
using System.IO;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>One calibrated 2D region of an ultrasound image: its pixel bounds (inclusive) and pixel size in mm.</summary>
public sealed record UltrasoundRegion(int X0, int Y0, int X1, int Y1, double DxMm, double DyMm);

/// <summary>
/// The calibrated 2D tissue region of an ultrasound image (Sequence of Ultrasound Regions, 0018,6011): the largest region with a 2D
/// spatial format whose physical units are centimetres. Ultrasound images carry no Pixel Spacing; their scale is here. The viewer's
/// reader does not keep it, so the phantom analysis reads it itself. Read once per file and kept.
/// </summary>
public static class UltrasoundRegions
{
    private const ushort TwoDimensional = 1, Centimetres = 3;

    private static readonly Dictionary<(string Path, long Length, DateTime Written), UltrasoundRegion?> Cache = new();
    private static readonly object Gate = new();

    /// <summary>The region of the file <paramref name="header"/> reads, or null (none, not in cm, unreadable).</summary>
    public static UltrasoundRegion? Of(DicomHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (string.IsNullOrEmpty(header.FilePath)) return null;
        var info = new FileInfo(header.FilePath);
        if (!info.Exists) return null;
        var key = (header.FilePath, info.Length, info.LastWriteTimeUtc);
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var kept)) return kept;
        }
        DicomDataset ds;
        try
        {
            ds = DicomFile.Open(header.FilePath, FileReadOption.SkipLargeTags).Dataset;
        }
        catch (Exception e) when (e is DicomFileException or IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not read the ultrasound regions of " + header.FilePath, e);
            return null;
        }
        var region = Of(ds);
        lock (Gate) Cache[key] = region;
        return region;
    }

    /// <summary>The largest 2D region in centimetres of <paramref name="ds"/>, or null.</summary>
    public static UltrasoundRegion? Of(DicomDataset ds)
    {
        ArgumentNullException.ThrowIfNull(ds);
        if (!ds.TryGetSequence(DicomTag.SequenceOfUltrasoundRegions, out var regions)) return null;
        UltrasoundRegion? best = null;
        foreach (var item in regions.Items)
        {
            if (item.GetSingleValueOrDefault<ushort>(DicomTag.RegionSpatialFormat, 0) != TwoDimensional
                || item.GetSingleValueOrDefault<ushort>(DicomTag.PhysicalUnitsXDirection, 0) != Centimetres
                || item.GetSingleValueOrDefault<ushort>(DicomTag.PhysicalUnitsYDirection, 0) != Centimetres) continue;
            double dx = item.GetSingleValueOrDefault(DicomTag.PhysicalDeltaX, 0.0), dy = item.GetSingleValueOrDefault(DicomTag.PhysicalDeltaY, 0.0);
            int x0 = (int)item.GetSingleValueOrDefault<uint>(DicomTag.RegionLocationMinX0, 0), y0 = (int)item.GetSingleValueOrDefault<uint>(DicomTag.RegionLocationMinY0, 0);
            int x1 = (int)item.GetSingleValueOrDefault<uint>(DicomTag.RegionLocationMaxX1, 0), y1 = (int)item.GetSingleValueOrDefault<uint>(DicomTag.RegionLocationMaxY1, 0);
            if (!(Math.Abs(dx) > 0) || !(Math.Abs(dy) > 0) || x1 <= x0 || y1 <= y0) continue;
            var region = new UltrasoundRegion(x0, y0, x1, y1, Math.Abs(dx) * 10, Math.Abs(dy) * 10);
            if (best is null || Area(region) > Area(best)) best = region;
        }
        return best;
    }

    private static long Area(UltrasoundRegion r) => (long)(r.X1 - r.X0 + 1) * (r.Y1 - r.Y0 + 1);
}
