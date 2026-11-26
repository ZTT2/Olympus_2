using System;
using System.Collections.Generic;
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
        ("TE", QaAttributes.EchoTimeMs), ("Field strength", QaAttributes.MagneticFieldStrengthT),
    };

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
        var slices = new List<QaSlice>(series.FrameCount);
        for (int i = 0; i < series.FrameCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var f = frameAt(i);
            if (f.IsColour || f.Position is not { Length: >= 3 } position || f.Orientation is not { Length: >= 6 } orientation
                || f.RowSpacingMm is not { } rowSpacing || f.ColumnSpacingMm is not { } columnSpacing)
                continue;
            slices.Add(new QaSlice(f.Values, f.Height, f.Width, rowSpacing, columnSpacing, position, orientation, i));
        }
        var attributes = new Dictionary<string, string>();
        var first = series.FrameCount > 0 ? series.FrameAt(0).Header : null;
        if (first?.Image?.Technique is { } technique)
            foreach (var (name, key) in Carried)
                if (technique.TryGetValue(name, out var value)) attributes[key] = value;
        if (first?.Image?.SliceThicknessMm is { } thickness)
            attributes[QaAttributes.SliceThicknessMm] = thickness.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (series.Description is { Length: > 0 } description) attributes[QaAttributes.SeriesDescription] = description;
        return new QaSeries(series.Modality, first?.Image is null ? string.Empty : series.Modality == "CT" ? "HU" : string.Empty, slices, attributes);
    }
}
