using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// A colour lookup table: 256 opaque entries, one per grey-scale index (0–255), packed as 0xAARRGGBB.
/// Pure data with no UI types, so it can be tested without Avalonia.
/// </summary>
public sealed record ColourLut
{
    /// <summary>The number of entries every colour LUT has.</summary>
    public const int Size = 256;

    /// <summary>Copies <paramref name="argb"/>. Throws <see cref="ArgumentException"/> unless it has exactly 256 entries.</summary>
    public ColourLut(string name, uint[] argb)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(argb);
        if (argb.Length != Size)
            throw new ArgumentException($"A colour LUT needs exactly {Size} entries, not {argb.Length}.", nameof(argb));
        Name = name;
        Argb = (uint[])argb.Clone();
    }

    public string Name { get; }

    /// <summary>The entries, index = grey-scale value. Do not modify.</summary>
    public uint[] Argb { get; }
}

/// <summary>
/// The built-in colour LUTs, in display order. Every formula is an integer formula over the index i (0–255),
/// with each channel clamped to 0–255. Hot Iron, PET, Hot Metal Blue and PET 20 Step are the DICOM standard
/// palettes, supplied at runtime through <see cref="StandardPalettes"/>; the formula Hot Iron is only the fallback.
/// </summary>
public static class ColourLuts
{
    private static readonly string[] StandardNames = { "Hot Iron", "PET", "Hot Metal Blue", "PET 20 Step" };

    private static readonly ColourLut GreyLut = Build("Grey", GreyRgb);
    private static readonly ColourLut InvertedGreyLut = Build("Inverted Grey", InvertedGreyRgb);
    private static readonly ColourLut HotIronFormulaLut = Build("Hot Iron", HotIronRgb);
    private static readonly ColourLut RainbowLut = Build("Rainbow", RainbowRgb);
    private static readonly ColourLut JetLut = Build("Jet", JetRgb);
    private static readonly ColourLut CoolLut = Build("Cool", CoolRgb);
    private static readonly ColourLut BoneLut = Build("Bone", BoneRgb);

    private static readonly object AllGate = new();
    private static IReadOnlyList<ColourLut>? allCache;
    private static bool warnedStandardFailure;

    /// <summary>
    /// Supplies the DICOM standard palettes in the order Hot Iron, PET, Hot Metal Blue, PET 20 Step.
    /// Set by the Avalonia-side loader at assembly load.
    /// </summary>
    internal static Func<IReadOnlyList<ColourLut>>? StandardPalettes { get; set; }

    /// <summary>
    /// Every built-in LUT, Grey first. The list is cached only once the standard palettes have loaded;
    /// if they fail, this access returns the formula fallback and the next access tries again.
    /// </summary>
    public static IReadOnlyList<ColourLut> All
    {
        get
        {
            lock (AllGate)
            {
                if (allCache is not null) return allCache;
                var standard = TryLoadStandardPalettes();
                var list = BuildList(standard);
                if (standard is not null) allCache = list;
                return list;
            }
        }
    }

    /// <summary>Forgets the cached list so the next access tries the standard palettes again. For tests.</summary>
    internal static void ResetAllCache()
    {
        lock (AllGate)
        {
            allCache = null;
            warnedStandardFailure = false;
        }
    }

    /// <summary>The default LUT.</summary>
    public static ColourLut Grey => GreyLut;

    /// <summary>The LUT with this name, matched case-insensitively. Null or an unknown name gives <see cref="Grey"/>.</summary>
    public static ColourLut ByName(string? name)
    {
        if (name is not null)
            foreach (var lut in All)
                if (string.Equals(lut.Name, name, StringComparison.OrdinalIgnoreCase)) return lut;
        return GreyLut;
    }

    private static IReadOnlyList<ColourLut> BuildList(IReadOnlyList<ColourLut>? standard)
    {
        var list = new List<ColourLut> { GreyLut, InvertedGreyLut };
        if (standard is null)
            list.Add(HotIronFormulaLut);
        else
            list.AddRange(standard);
        list.Add(RainbowLut);
        list.Add(JetLut);
        list.Add(CoolLut);
        list.Add(BoneLut);
        return list.AsReadOnly();
    }

    /// <summary>
    /// The standard palettes, or null when no provider is set, it throws, or it does not return exactly
    /// the four expected names in order.
    /// </summary>
    private static IReadOnlyList<ColourLut>? TryLoadStandardPalettes()
    {
        try
        {
            var provider = StandardPalettes;
            if (provider is null) return null;
            var palettes = provider();
            if (palettes is null || palettes.Count != StandardNames.Length) return WarnOnce("it returned the wrong number of palettes", null);
            for (var i = 0; i < StandardNames.Length; i++)
                if (palettes[i] is null || palettes[i].Name != StandardNames[i])
                    return WarnOnce($"palette {i + 1} is not \"{StandardNames[i]}\"", null);
            return palettes;
        }
        catch (Exception e)
        {
            return WarnOnce("the provider failed", e);
        }
    }

    /// <summary>Logs one warning, the first time the standard palettes fail to load (A04-30); the fallback list is used and the load is retried on each access.</summary>
    private static IReadOnlyList<ColourLut>? WarnOnce(string reason, Exception? error)
    {
        if (warnedStandardFailure) return null;
        warnedStandardFailure = true;
        Services.LogService.Warn($"The standard colour palettes could not be loaded ({reason}); the built-in Hot Iron formula is used instead.", error);
        return null;
    }

    private static ColourLut Build(string name, Func<int, (int R, int G, int B)> formula)
    {
        var entries = new uint[ColourLut.Size];
        for (var i = 0; i < entries.Length; i++)
        {
            var (r, g, b) = formula(i);
            entries[i] = 0xFF000000u | (Pack(r) << 16) | (Pack(g) << 8) | Pack(b);
        }
        return new ColourLut(name, entries);
    }

    private static uint Pack(int channel) => (uint)Math.Clamp(channel, 0, 255);

    /// <summary>Grey: r = g = b = i.</summary>
    private static (int R, int G, int B) GreyRgb(int i) => (i, i, i);

    /// <summary>Inverted Grey: r = g = b = 255 - i.</summary>
    private static (int R, int G, int B) InvertedGreyRgb(int i) => (255 - i, 255 - i, 255 - i);

    /// <summary>
    /// Hot Iron formula (black to red to yellow to white), used only when the DICOM standard palettes cannot be loaded:
    /// r = min(255, 3i) rises over the first third, g = clamp(3i - 255) over the middle third,
    /// b = clamp(3i - 510) over the last third.
    /// </summary>
    private static (int R, int G, int B) HotIronRgb(int i) =>
        (Math.Min(255, 3 * i), Math.Clamp(3 * i - 255, 0, 255), Math.Clamp(3 * i - 510, 0, 255));

    /// <summary>
    /// Rainbow: four segments of 64 indices each, with t = (i mod 64) * 255 / 63 (integer division) ramping 0 to 255.
    /// Blue (0,0,255) to cyan (0,255,255) to green (0,255,0) to yellow (255,255,0) to red (255,0,0).
    /// </summary>
    private static (int R, int G, int B) RainbowRgb(int i)
    {
        var t = (i % 64) * 255 / 63;
        return (i / 64) switch
        {
            0 => (0, t, 255),
            1 => (0, 255, 255 - t),
            2 => (t, 255, 0),
            _ => (255, 255 - t, 0),
        };
    }

    /// <summary>
    /// Jet, the MATLAB/matplotlib shape with x = i/255, scaled to 0–255:
    /// r = clamp(383 - |4i - 765|), g = clamp(383 - |4i - 510|), b = clamp(383 - |4i - 255|).
    /// (The exact constant is 382.5; 383 is used to keep integer arithmetic.)
    /// </summary>
    private static (int R, int G, int B) JetRgb(int i) =>
        (
            Math.Clamp(383 - Math.Abs(4 * i - 765), 0, 255),
            Math.Clamp(383 - Math.Abs(4 * i - 510), 0, 255),
            Math.Clamp(383 - Math.Abs(4 * i - 255), 0, 255)
        );

    /// <summary>Cool: r = i, g = 255 - i, b = 255 (cyan to magenta).</summary>
    private static (int R, int G, int B) CoolRgb(int i) => (i, 255 - i, 255);

    /// <summary>
    /// Bone, a simple piecewise-linear shape in the spirit of the matplotlib bone map (not its exact table):
    /// r = (7i + max(0, 3i - 510)) / 8, g = (7i + max(0, 2i - 255)) / 8, b = i (integer division).
    /// Each channel reaches 255 at i = 255; the extra terms lift the highlights.
    /// </summary>
    private static (int R, int G, int B) BoneRgb(int i) =>
        (
            (7 * i + Math.Max(0, 3 * i - 510)) / 8,
            (7 * i + Math.Max(0, 2 * i - 255)) / 8,
            i
        );
}
