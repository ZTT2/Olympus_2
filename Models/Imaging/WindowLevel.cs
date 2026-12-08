using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Window/level: the grey-scale mapping of modality values (the VOI transform, PS3.3 C.11.2). A window of
/// <see cref="Centre"/> and <see cref="Width"/> through its <see cref="Function"/> (DICOM linear by default), or the
/// file's VOI LUT (<see cref="Lut"/>), whose centre and width are its input range so a drag starts from there.
/// Width is at least 1 (above 0 for LINEAR_EXACT).
/// </summary>
public readonly record struct WindowLevel
{
    public WindowLevel(double centre, double width, VoiLutFunction function = VoiLutFunction.Linear)
    {
        Centre = centre;
        Width = function == VoiLutFunction.LinearExact ? Math.Max(1e-6, width) : Math.Max(1, width);
        Function = function;
    }

    public double Centre { get; }
    public double Width { get; }
    public VoiLutFunction Function { get; }

    /// <summary>The file's VOI LUT, used instead of the window; null for a window.</summary>
    public GreyscaleLut? Lut { get; private init; }

    /// <summary>The window of the file's VOI LUT: <paramref name="lut"/> maps, centre and width span its input range.</summary>
    public static WindowLevel FromLut(GreyscaleLut lut)
    {
        ArgumentNullException.ThrowIfNull(lut);
        return new WindowLevel((lut.FirstMapped + lut.LastMapped + 1) / 2.0, lut.LastMapped - lut.FirstMapped + 1) { Lut = lut };
    }

    /// <summary>A window of <paramref name="centre"/> and <paramref name="width"/> with this one's function (a drag or a typed value; a VOI LUT becomes a window).</summary>
    public WindowLevel With(double centre, double width) => new(centre, width, Function);

    /// <summary>The grey level 0–255 for a modality value.</summary>
    public byte Map(float value)
    {
        if (Lut is { } lut) return lut.MapToByte(value);
        switch (Function)
        {
            case VoiLutFunction.LinearExact:
            {
                var low = Centre - Width / 2;
                if (value <= low) return 0;
                if (value > Centre + Width / 2) return 255;
                return (byte)Math.Clamp(Math.Round((value - low) / Width * 255), 0, 255);
            }
            case VoiLutFunction.Sigmoid:
                return (byte)Math.Clamp(Math.Round(255 / (1 + Math.Exp(-4 * (value - Centre) / Width))), 0, 255);
            default:
            {
                var c = Centre - 0.5;
                var halfRange = (Width - 1) / 2;
                // A width of 1 has no half range, so these two returns already cover every value and the divide below never sees Width - 1 = 0.
                if (value <= c - halfRange) return 0;
                if (value > c + halfRange) return 255;
                var y = ((value - c) / (Width - 1) + 0.5) * 255;
                return (byte)Math.Clamp(Math.Round(y), 0, 255);
            }
        }
    }

    /// <summary>
    /// The window in the header if there is one (with the file's VOI LUT Function), else the file's VOI LUT, otherwise
    /// the 1st–99th percentile of the values.
    /// </summary>
    public static WindowLevel Default(ImageFrame frame)
    {
        if (frame.HeaderWindowCentre is { } c && frame.HeaderWindowWidth is { } w && w > 0) return new WindowLevel(c, w, frame.HeaderVoiFunction);
        if (frame.HeaderVoiLut is { } lut) return FromLut(lut);
        var (low, high) = Percentiles(frame.Values, 0.01, 0.99);
        return new WindowLevel((low + high) / 2, high - low);
    }

    /// <summary>
    /// The windows the file offers, as presets: each header window (named by its explanation, else "Header window n")
    /// and the VOI LUT (named by its explanation, else "Header VOI LUT"). Empty when the file has none.
    /// </summary>
    public static IReadOnlyList<WindowPreset> HeaderPresets(ImageFrame? frame)
    {
        if (frame is null) return Array.Empty<WindowPreset>();
        var list = new List<WindowPreset>();
        var windows = frame.HeaderWindows;
        for (var i = 0; i < windows.Count; i++)
        {
            var hw = windows[i];
            if (hw.Width <= 0) continue;
            var name = string.IsNullOrWhiteSpace(hw.Explanation) ? $"Header window {i + 1}" : hw.Explanation.Trim();
            list.Add(new WindowPreset(name, new WindowLevel(hw.Centre, hw.Width, frame.HeaderVoiFunction)));
        }
        if (frame.HeaderVoiLut is { } lut)
            list.Add(new WindowPreset(string.IsNullOrWhiteSpace(lut.Explanation) ? "Header VOI LUT" : lut.Explanation.Trim(), FromLut(lut)));
        return list;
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

    public override string ToString() => Lut is null ? $"W {Width:0} L {Centre:0}" : "VOI LUT";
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
