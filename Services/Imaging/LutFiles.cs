using System;
using System.Globalization;
using System.IO;
using Avalonia.Platform;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Imaging;

/// <summary>
/// Loads the DICOM standard color palettes (PS3.6 Annex B, "Well-known Color Palettes") from the <c>Assets/Luts</c>
/// text files packaged as Avalonia resources. Each file has 256 lines of <c>r g b</c> (decimal 0-255). The standard's
/// tables are already 8-bit (Number of bits = 8 in each descriptor), so no scaling was applied.
/// </summary>
public static class LutFiles
{
    public const int EntryCount = 256;

    /// <summary>Opens the packaged file <c>Assets/Luts/{name}.lut</c> as a stream (also used to hash the bytes).</summary>
    public static Stream Open(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['/', '\\', ':']) >= 0)
            throw new ArgumentException($"Invalid palette name '{name}'.", nameof(name));
        var uri = new Uri($"avares://Olympus_2/Assets/Luts/{name}.lut");
        try
        {
            return AssetLoader.Open(uri);
        }
        catch (FileNotFoundException ex)
        {
            throw new InvalidOperationException($"Palette file '{name}.lut' is not packaged.", ex);
        }
    }

    /// <summary>The 256 opaque ARGB entries (0xFFRRGGBB) of the named palette.</summary>
    public static uint[] Load(string name)
    {
        using var stream = Open(name);
        using var reader = new StreamReader(stream);
        return Parse(name, reader.ReadToEnd());
    }

    /// <summary>Runs at assembly load, so <see cref="ColourLuts.All"/> can load the standard palettes from the packaged files.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Register()
    {
        ColourLuts.StandardPalettes = () => new[]
        {
            new ColourLut("Hot Iron", Load("HotIron")),
            new ColourLut("PET", Load("Pet")),
            new ColourLut("Hot Metal Blue", Load("HotMetalBlue")),
            new ColourLut("PET 20 Step", Load("Pet20Step")),
        };
    }

    internal static uint[] Parse(string name, string text)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != EntryCount)
            throw new FormatException($"Palette '{name}' has {lines.Length} rows; expected {EntryCount}.");

        var result = new uint[EntryCount];
        for (var i = 0; i < EntryCount; i++)
        {
            var parts = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3)
                throw new FormatException($"Palette '{name}' row {i + 1} must be 'r g b' but is '{lines[i]}'.");
            var rgb = new uint[3];
            for (var c = 0; c < 3; c++)
            {
                if (!byte.TryParse(parts[c], NumberStyles.None, CultureInfo.InvariantCulture, out var channel))
                    throw new FormatException($"Palette '{name}' row {i + 1}: '{parts[c]}' is not a value from 0 to 255.");
                rgb[c] = channel;
            }
            result[i] = 0xFF000000 | (rgb[0] << 16) | (rgb[1] << 8) | rgb[2];
        }
        return result;
    }
}
