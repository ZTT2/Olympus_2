using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Window/level: the grey-scale mapping of modality values, using the DICOM linear function
/// (PS3.3 C.11.2.1.2.1). Width is at least 1.
/// </summary>
public readonly record struct WindowLevel
{
    public WindowLevel(double centre, double width)
    {
        Centre = centre;
        Width = Math.Max(1, width);
    }

    public double Centre { get; }
    public double Width { get; }

    /// <summary>The grey level 0–255 for a modality value.</summary>
    public byte Map(float value)
    {
        var c = Centre - 0.5;
        var halfRange = (Width - 1) / 2;
        // A width of 1 has no half range, so these two returns already cover every value and the divide below never sees Width - 1 = 0.
        if (value <= c - halfRange) return 0;
        if (value > c + halfRange) return 255;
        var y = ((value - c) / (Width - 1) + 0.5) * 255;
        return (byte)Math.Clamp(Math.Round(y), 0, 255);
    }

    /// <summary>The window in the header if there is one, otherwise the 1st–99th percentile of the values.</summary>
    public static WindowLevel Default(ImageFrame frame)
    {
        if (frame.HeaderWindowCentre is { } c && frame.HeaderWindowWidth is { } w && w > 0) return new WindowLevel(c, w);
        var (low, high) = Percentiles(frame.Values, 0.01, 0.99);
        return new WindowLevel((low + high) / 2, high - low);
    }

    /// <summary>Nearest-rank percentiles; large frames are sampled so this stays fast.</summary>
    internal static (double Low, double High) Percentiles(float[] values, double low, double high)
    {
        if (values.Length == 0) return (0, 1);
        var step = Math.Max(1, values.Length / 65536);
        var sample = new List<float>(values.Length / step + 1);
        for (var i = 0; i < values.Length; i += step) sample.Add(values[i]);
        sample.Sort();
        var n = sample.Count;
        return (sample[(int)Math.Round(low * (n - 1))], sample[(int)Math.Round(high * (n - 1))]);
    }

    public override string ToString() => $"W {Width:0} L {Centre:0}";
}

/// <summary>A named window/level preset: built in, or a custom window/level preset of the signed-in account (<paramref name="IsCustom"/>).</summary>
public sealed record WindowPreset(string Name, WindowLevel Value, bool IsCustom = false)
{
    /// <summary>"W 400 · L 40": width and level, with decimals only when needed.</summary>
    public string ValueText =>
        $"W {Value.Width.ToString("0.##", CultureInfo.InvariantCulture)} · L {Value.Centre.ToString("0.##", CultureInfo.InvariantCulture)}";
}

public static class WindowPresets
{
    private static readonly IReadOnlyList<WindowPreset> Ct = new[]
    {
        new WindowPreset("Soft tissue", new WindowLevel(40, 400)),
        new WindowPreset("Lung", new WindowLevel(-600, 1500)),
        new WindowPreset("Bone", new WindowLevel(400, 2000)),
        new WindowPreset("Brain", new WindowLevel(40, 80)),
        new WindowPreset("ACR phantom", new WindowLevel(0, 400)),
        new WindowPreset("ACR low contrast", new WindowLevel(100, 100)),
    };

    /// <summary>Presets for a DICOM modality code; CT only for now (other modalities use the default window).</summary>
    public static IReadOnlyList<WindowPreset> For(string modality) =>
        string.Equals(modality, "CT", StringComparison.OrdinalIgnoreCase) ? Ct : Array.Empty<WindowPreset>();
}
