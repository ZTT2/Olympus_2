using System;
using System.Collections.Generic;
using System.IO;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>One frame's geometry: Image Position (Patient), Image Orientation (Patient), row and column spacing (mm) and the echo time (ms).</summary>
public sealed record FrameGeometry(double[] Position, double[] Orientation, double RowSpacingMm, double ColumnSpacingMm, double? EchoTimeMs);

/// <summary>
/// Per-frame geometry of an enhanced multi-frame object (enhanced MR and CT): its Per-frame and Shared Functional Groups (Plane
/// Position, Plane Orientation, Pixel Measures, MR Echo). The viewer's reader keeps only the file-level values, so a phantom analysis
/// reads these itself. Read once per file and kept (the file's frames are read together).
/// </summary>
public static class EnhancedGeometry
{
    // keyed by path, size and write time, so a file replaced at the same path is read again
    private static readonly Dictionary<(string Path, long Length, DateTime Written), IReadOnlyList<FrameGeometry?>> Cache = new();
    private static readonly object Gate = new();

    /// <summary>The geometry of <paramref name="frame"/> of the file <paramref name="header"/> reads (an enhanced object of one frame too), or null (not enhanced, or a field missing).</summary>
    public static FrameGeometry? Of(DicomHeader header, int frame)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (string.IsNullOrEmpty(header.FilePath)) return null;
        var info = new FileInfo(header.FilePath);
        if (!info.Exists) return null;
        var key = (header.FilePath, info.Length, info.LastWriteTimeUtc);
        IReadOnlyList<FrameGeometry?>? frames;
        lock (Gate)
        {
            if (!Cache.TryGetValue(key, out frames))
            {
                frames = Read(header.FilePath);
                if (frames is not null) Cache[key] = frames; // a failed read is tried again next time
            }
        }
        return frames is not null && frame >= 0 && frame < frames.Count ? frames[frame] : null;
    }

    private static IReadOnlyList<FrameGeometry?>? Read(string path)
    {
        DicomDataset ds;
        try
        {
            ds = DicomFile.Open(path, FileReadOption.SkipLargeTags).Dataset;
        }
        catch (Exception e) when (e is DicomFileException or IOException or UnauthorizedAccessException)
        {
            LogService.Warn("Could not read the frame geometry of " + path, e);
            return null;
        }
        DicomDataset? shared = ds.TryGetSequence(DicomTag.SharedFunctionalGroupsSequence, out var s) && s.Items.Count > 0 ? s.Items[0] : null;
        if (!ds.TryGetSequence(DicomTag.PerFrameFunctionalGroupsSequence, out var perFrame)) return [];
        var result = new List<FrameGeometry?>(perFrame.Items.Count);
        foreach (var item in perFrame.Items)
        {
            var position = Values(item, shared, DicomTag.PlanePositionSequence, DicomTag.ImagePositionPatient);
            var orientation = Values(item, shared, DicomTag.PlaneOrientationSequence, DicomTag.ImageOrientationPatient);
            var spacing = Values(item, shared, DicomTag.PixelMeasuresSequence, DicomTag.PixelSpacing);
            var echo = Values(item, shared, DicomTag.MREchoSequence, DicomTag.EffectiveEchoTime);
            result.Add(position is { Length: >= 3 } && orientation is { Length: >= 6 } && spacing is { Length: >= 2 }
                ? new FrameGeometry(position, orientation, spacing[0], spacing[1], echo is { Length: > 0 } ? echo[0] : null)
                : null);
        }
        return result;
    }

    /// <summary>The values of <paramref name="tag"/> inside the functional group <paramref name="group"/> of the frame, else of the shared groups.</summary>
    private static double[]? Values(DicomDataset frame, DicomDataset? shared, DicomTag group, DicomTag tag)
    {
        foreach (var source in new[] { frame, shared })
            if (source is not null && source.TryGetSequence(group, out var seq) && seq.Items.Count > 0
                && seq.Items[0].TryGetValues<double>(tag, out var values) && values.Length > 0)
                return values;
        return null;
    }
}
