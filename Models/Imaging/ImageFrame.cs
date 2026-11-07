using System;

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

    /// <summary>True for MONOCHROME1 images (low values shown white). Values are not changed.</summary>
    public bool InvertDisplay { get; init; }

    public bool IsColour => Rgb != null;

    public bool HasSpacing => RowSpacingMm is > 0 && ColumnSpacingMm is > 0;

    public long SizeBytes => (long)Values.Length * sizeof(float) + (Rgb?.LongLength ?? 0) * sizeof(uint);

    public float ValueAt(int x, int y) => Values[y * Width + x];
}
