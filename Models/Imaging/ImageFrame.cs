using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// One decoded image frame. <see cref="Values"/> are in modality units (HU on CT), row-major. Colour frames
/// keep their colours in <see cref="Rgb"/> and their luminance in <see cref="Values"/>, so measurements
/// always work on numbers.
/// </summary>
public sealed class ImageFrame
{
    public ImageFrame(int width, int height, float[] values)
    {
        if (values.Length != width * height)
            throw new ArgumentException($"Expected {width * height} values, got {values.Length}.", nameof(values));
        Width = width;
        Height = height;
        Values = values;
    }

    public int Width { get; }
    public int Height { get; }
    public float[] Values { get; }

    /// <summary>0xRRGGBB per pixel for colour images; null for greyscale.</summary>
    public uint[]? Rgb { get; init; }

    /// <summary>Distance between rows (vertical pixel size) in mm; null when the file doesn't say.</summary>
    public double? RowSpacingMm { get; init; }

    /// <summary>Distance between columns (horizontal pixel size) in mm; null when the file doesn't say.</summary>
    public double? ColumnSpacingMm { get; init; }

    /// <summary>Image Position (Patient) of the top-left pixel centre, mm.</summary>
    public double[]? Position { get; init; }

    /// <summary>Image Orientation (Patient): row direction cosines then column direction cosines.</summary>
    public double[]? Orientation { get; init; }

    /// <summary>"HU" on CT, otherwise empty.</summary>
    public string Units { get; init; } = string.Empty;

    public double? HeaderWindowCentre { get; init; }
    public double? HeaderWindowWidth { get; init; }

    /// <summary>Every window of the header (the first is <see cref="HeaderWindowCentre"/> / <see cref="HeaderWindowWidth"/>); offered as presets.</summary>
    public IReadOnlyList<HeaderWindow> HeaderWindows { get; init; } = Array.Empty<HeaderWindow>();

    /// <summary>The header's VOI LUT Function, applied to its windows.</summary>
    public VoiLutFunction HeaderVoiFunction { get; init; }

    /// <summary>The header's VOI LUT (the first item of the VOI LUT Sequence); used when the header has no window.</summary>
    public GreyscaleLut? HeaderVoiLut { get; init; }

    /// <summary>
    /// True when low values are shown white: MONOCHROME1, or Presentation LUT Shape INVERSE (which, when present, decides
    /// alone). Values are not changed.
    /// </summary>
    public bool InvertDisplay { get; init; }

    public bool IsColour => Rgb != null;

    /// <summary>True when every value is a whole number in [−32768, 32767], so a lookup table can map it.</summary>
    public bool IsIntegerValued => _isIntegerValued ??= ComputeIsIntegerValued();

    private bool? _isIntegerValued;

    private bool ComputeIsIntegerValued()
    {
        foreach (var v in Values)
            if (v != MathF.Floor(v) || v < short.MinValue || v > short.MaxValue) return false;
        return true;
    }

    public bool HasSpacing => RowSpacingMm is > 0 && ColumnSpacingMm is > 0;

    public long SizeBytes => (long)Values.Length * sizeof(float) + (Rgb?.LongLength ?? 0) * sizeof(uint);

    public float ValueAt(int x, int y) => Values[y * Width + x];

    /// <summary>A copy no larger than <paramref name="maxSize"/> on its longest side (nearest pixel), for thumbnails.</summary>
    public ImageFrame Downsample(int maxSize)
    {
        var scale = Math.Max(Width, Height) / (double)maxSize;
        if (scale <= 1) return this;
        var w = Math.Max(1, (int)(Width / scale)); var h = Math.Max(1, (int)(Height / scale));
        var values = new float[w * h];
        var rgb = Rgb is null ? null : new uint[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var src = Math.Min(Height - 1, (int)(y * scale)) * Width + Math.Min(Width - 1, (int)(x * scale));
            values[y * w + x] = Values[src];
            if (rgb is not null) rgb[y * w + x] = Rgb![src];
        }
        return new ImageFrame(w, h, values)
        {
            Rgb = rgb, Units = Units, InvertDisplay = InvertDisplay,
            HeaderWindowCentre = HeaderWindowCentre, HeaderWindowWidth = HeaderWindowWidth,
            HeaderWindows = HeaderWindows, HeaderVoiFunction = HeaderVoiFunction, HeaderVoiLut = HeaderVoiLut,
        };
    }
}
