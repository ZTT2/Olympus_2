using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Olympus.PhantomQa;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// A viewer series as the input of a phantom analysis (<see cref="QaSeries"/>): every greyscale frame in modality units with its
/// geometry and viewer index, and the header values the analyzers read. Off the UI thread: it decodes every frame.
/// </summary>
public static class PhantomQaSeries
{
    /// <summary>The technique names (<see cref="DicomFileReader"/>) the analyzers read, by their <see cref="QaAttributes"/> key.</summary>
    private static readonly (string Technique, string Key)[] Carried =
    {
        ("Slice thickness", QaAttributes.SliceThicknessMm), ("Kernel", QaAttributes.Kernel), ("Gantry tilt", QaAttributes.GantryTiltDeg),
        ("TE", QaAttributes.EchoTimeMs), ("Field strength", QaAttributes.MagneticFieldStrengthT), ("kVp", QaAttributes.Kvp),
        ("Exposure (mAs)", QaAttributes.ExposureMas),
    };

    /// <summary>
    /// The projection modalities (radiography, mammography, fluoroscopy, intraoral and panoramic dental): an image without Image Position
    /// and Orientation (Patient) still has a geometry, its pixel grid from (0, 0, 0) (<see cref="Geometry"/>).
    /// </summary>
    public static readonly IReadOnlySet<string> ProjectionModalities = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DX", "CR", "MG", "RF", "XA", "IO", "PX" };

    /// <summary>
    /// Builds the analysis input of <paramref name="series"/>. <paramref name="frameAt"/> gives a viewer index's decoded frame (the
    /// viewer's cache; by default the file is read). Colour frames and frames without position or spacing are left out.
    /// </summary>
    public static QaSeries From(ImportedSeries series, Func<int, ImageFrame>? frameAt = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(series);
        frameAt ??= i =>
        {
            var (header, frame) = series.FrameAt(i);
            return DicomPixelLoader.Load(header, frame);
        };
        var read = new List<(QaSlice Slice, double? Echo)>(series.FrameCount);
        for (int i = 0; i < series.FrameCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var f = frameAt(i);
            if (f.IsColour || Geometry(series, i) is not { } g) continue;
            read.Add((new QaSlice(f.Values, f.Height, f.Width, g.RowSpacingMm, g.ColumnSpacingMm, g.Position, g.Orientation, i), g.EchoTimeMs));
        }
        // a multi-echo series (the ACR T2 series, TE 20 and 80) holds every position once per echo: keep the last echo, as the
        // ACR guidance measures the T2 series on its second echo
        double? echo = read.Select(r => r.Echo).Where(e => e is not null).Distinct().Count() > 1 ? read.Max(r => r.Echo) : read.Select(r => r.Echo).FirstOrDefault(e => e is not null);
        var slices = read.Where(r => r.Echo is null || r.Echo == echo || read.All(x => x.Echo is null)).Select(r => r.Slice).ToList();
        var attributes = new Dictionary<string, string>();
        var first = series.FrameCount > 0 ? series.FrameAt(0).Header : null;
        if (first?.Image?.Technique is { } technique)
            foreach (var (name, key) in Carried)
                if (technique.TryGetValue(name, out var value)) attributes[key] = value;
        if (first?.Image?.SliceThicknessMm is { } thickness)
            attributes[QaAttributes.SliceThicknessMm] = thickness.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (first is { IsSimulated: true, FilePath: { Length: > 0 } path } && SimulationFingerprintReader.QuantumNoise(path) is { } quantumNoise)
            attributes[QaAttributes.QuantumNoise] = quantumNoise ? "true" : "false";
        if (series.Description is { Length: > 0 } description) attributes[QaAttributes.SeriesDescription] = description;
        if (!attributes.ContainsKey(QaAttributes.EchoTimeMs) && echo is { } te)
            attributes[QaAttributes.EchoTimeMs] = te.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new QaSeries(series.Modality, first?.Image is null ? string.Empty : series.Modality == "CT" ? "HU" : string.Empty, slices, attributes);
    }

    /// <summary>
    /// The geometry of viewer index <paramref name="index"/>: the file's own position, orientation and spacing, or, for an enhanced
    /// multi-frame object, that frame's functional groups (<see cref="EnhancedGeometry"/>). A projection image (<see cref="ProjectionModalities"/>)
    /// with a pixel spacing (or imager pixel spacing) but no position takes its pixel grid from (0, 0, 0). Null when the frame has none.
    /// </summary>
    public static FrameGeometry? Geometry(ImportedSeries series, int index)
    {
        ArgumentNullException.ThrowIfNull(series);
        var (header, frame) = series.FrameAt(index);
        // a file-level geometry describes a single-frame image; an enhanced object (one frame or many) keeps it per frame
        if (header.FrameCount <= 1 && header.Image is { Position: { Length: >= 3 } p, Orientation: { Length: >= 6 } o, RowSpacingMm: { } rs, ColumnSpacingMm: { } cs })
            return new FrameGeometry(p, o, rs, cs, null);
        // a classic multi-frame object has no functional groups: fall back to its file-level geometry
        return EnhancedGeometry.Of(header, frame)
            ?? (header.Image is { Position: { Length: >= 3 } fp, Orientation: { Length: >= 6 } fo, RowSpacingMm: { } frs, ColumnSpacingMm: { } fcs }
                ? new FrameGeometry(fp, fo, frs, fcs, null) : null)
            ?? (ProjectionModalities.Contains(series.Modality) && header.Image is { RowSpacingMm: > 0 and var prs, ColumnSpacingMm: > 0 and var pcs }
                ? new FrameGeometry([0, 0, 0], [1, 0, 0, 0, 1, 0], prs, pcs, null) : null);
    }

    /// <summary>True when <paramref name="series"/> is a single sagittal image or a few (a localizer): rows along y and columns along z.</summary>
    public static bool IsSagittalLocalizer(ImportedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.FrameCount is < 1 or > 3) return false;
        // any of its images (a three-plane localizer holds an axial and a coronal one too): row direction ≈ ±y, column direction ≈ ±z
        return Enumerable.Range(0, series.FrameCount).Any(i => Geometry(series, i) is { Orientation: var o } && Math.Abs(o[1]) > 0.9 && Math.Abs(o[5]) > 0.9);
    }
}
