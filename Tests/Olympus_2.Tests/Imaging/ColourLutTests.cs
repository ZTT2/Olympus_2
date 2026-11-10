using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>Colour LUTs: 256 opaque entries each, unique names, and the formula values at the ends and quarter points.
/// The expected values are worked out by hand from the formulas in each comment, not by calling the code under test.</summary>
public class ColourLutTests
{
    /// <summary>Packs an opaque 0xAARRGGBB value from a decimal RGB triple.</summary>
    private static uint Rgb(int r, int g, int b) => 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;

    [Fact]
    public void Every_colour_lut_has_256_opaque_entries()
    {
        foreach (var lut in ColourLuts.All)
        {
            Assert.Equal(256, lut.Argb.Length);
            Assert.DoesNotContain(lut.Argb, entry => (entry >> 24) != 0xFFu);
        }
    }

    [Fact]
    public void Colour_lut_names_are_unique()
    {
        var names = ColourLuts.All.Select(lut => lut.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [AvaloniaFact]
    public void The_built_in_colour_luts_are_in_the_documented_order_with_grey_first()
    {
        Assert.Equal(
            new[] { "Grey", "Inverted Grey", "Hot Iron", "PET", "Hot Metal Blue", "PET 20 Step", "Rainbow", "Jet", "Cool", "Bone" },
            ColourLuts.All.Select(lut => lut.Name).ToArray());
        Assert.Same(ColourLuts.All[0], ColourLuts.Grey);
    }

    [Fact]
    public void By_name_finds_each_colour_lut_by_its_name_in_any_case()
    {
        foreach (var lut in ColourLuts.All)
        {
            Assert.Same(lut, ColourLuts.ByName(lut.Name));
            Assert.Same(lut, ColourLuts.ByName(lut.Name.ToUpperInvariant()));
        }
    }

    [Fact]
    public void An_unknown_or_missing_name_gives_grey()
    {
        Assert.Same(ColourLuts.Grey, ColourLuts.ByName(null));
        Assert.Same(ColourLuts.Grey, ColourLuts.ByName("Not a palette"));
    }

    [Fact]
    public void A_colour_lut_must_have_exactly_256_entries()
    {
        Assert.Throws<ArgumentException>(() => new ColourLut("Short", new uint[255]));
        Assert.Throws<ArgumentException>(() => new ColourLut("Long", new uint[257]));
    }

    [Fact]
    public void Grey_is_the_identity_ramp()
    {
        for (var i = 0; i < 256; i++)
            Assert.Equal(Rgb(i, i, i), ColourLuts.Grey.Argb[i]);
    }

    // Inverted Grey: r = g = b = 255 - i.
    [Fact]
    public void Inverted_grey_end_points_and_quarter_points()
    {
        var lut = ColourLuts.ByName("Inverted Grey").Argb;
        Assert.Equal(Rgb(255, 255, 255), lut[0]);   // i=0: 255
        Assert.Equal(Rgb(191, 191, 191), lut[64]);  // i=64: 191
        Assert.Equal(Rgb(127, 127, 127), lut[128]); // i=128: 127
        Assert.Equal(Rgb(63, 63, 63), lut[192]);    // i=192: 63
        Assert.Equal(Rgb(0, 0, 0), lut[255]);       // i=255: 0
    }

    // Hot Iron is the DICOM standard palette (PS3.6 Annex B, Table B.1.1.2-2), loaded from Assets/Luts/HotIron.lut.
    [AvaloniaFact]
    public void Hot_iron_is_the_dicom_standard_palette()
    {
        var lut = ColourLuts.ByName("Hot Iron").Argb;
        Assert.Equal(Rgb(0, 0, 0), lut[0]);         // first entry: black
        Assert.Equal(Rgb(2, 0, 0), lut[1]);         // second entry from the standard table
        Assert.Equal(Rgb(255, 255, 255), lut[255]); // last entry: white
    }

    // PET is the DICOM standard palette (PS3.6 Annex B, B.1.2.2), loaded from Assets/Luts/Pet.lut.
    [AvaloniaFact]
    public void Pet_is_the_dicom_standard_palette()
    {
        var lut = ColourLuts.ByName("PET").Argb;
        Assert.Equal(Rgb(0, 0, 0), lut[0]);         // first entry: black
        Assert.Equal(Rgb(0, 2, 1), lut[1]);         // second entry from the standard table
        Assert.Equal(Rgb(255, 255, 255), lut[255]); // last entry: white
    }

    [AvaloniaFact]
    public void The_standard_palettes_are_in_All_with_256_opaque_entries()
    {
        foreach (var name in new[] { "Hot Iron", "PET", "Hot Metal Blue", "PET 20 Step" })
        {
            var lut = ColourLuts.All.Single(candidate => candidate.Name == name);
            Assert.Equal(256, lut.Argb.Length);
            Assert.DoesNotContain(lut.Argb, entry => (entry >> 24) != 0xFFu);
        }
    }

    [AvaloniaFact]
    public void The_standard_palettes_are_still_in_All_after_an_earlier_fallback_access()
    {
        var saved = ColourLuts.StandardPalettes;
        try
        {
            ColourLuts.ResetAllCache();
            ColourLuts.StandardPalettes = () => throw new InvalidOperationException("forced failure");
            var fallback = ColourLuts.All;
            Assert.Contains(fallback, lut => lut.Name == "Hot Iron");
            Assert.DoesNotContain(fallback, lut => lut.Name == "PET");
        }
        finally
        {
            ColourLuts.StandardPalettes = saved;
        }

        var all = ColourLuts.All;
        Assert.Contains(all, lut => lut.Name == "PET");
        Assert.Equal(10, all.Count);
    }

    // Rainbow: segment = i / 64, t = (i mod 64) * 255 / 63.
    // Segments: 0 (0,t,255), 1 (0,255,255-t), 2 (t,255,0), 3 (255,255-t,0).
    [Fact]
    public void Rainbow_end_points_and_quarter_points()
    {
        var lut = ColourLuts.ByName("Rainbow").Argb;
        Assert.Equal(Rgb(0, 0, 255), lut[0]);     // i=0: segment 0, t=0 -> blue
        Assert.Equal(Rgb(0, 255, 255), lut[64]);  // i=64: segment 1, t=0 -> cyan
        Assert.Equal(Rgb(0, 255, 0), lut[128]);   // i=128: segment 2, t=0 -> green
        Assert.Equal(Rgb(255, 255, 0), lut[192]); // i=192: segment 3, t=0 -> yellow
        Assert.Equal(Rgb(255, 0, 0), lut[255]);   // i=255: segment 3, t=63*255/63=255 -> red
    }

    // Jet: r = clamp(383 - |4i - 765|), g = clamp(383 - |4i - 510|), b = clamp(383 - |4i - 255|).
    [Fact]
    public void Jet_end_points_and_quarter_points()
    {
        var lut = ColourLuts.ByName("Jet").Argb;
        Assert.Equal(Rgb(0, 0, 128), lut[0]);     // i=0: r=383-765<0->0, g=383-510<0->0, b=383-255=128
        Assert.Equal(Rgb(0, 129, 255), lut[64]);  // i=64: r=383-509<0->0, g=383-254=129, b=383-1=382->255
        Assert.Equal(Rgb(130, 255, 126), lut[128]); // i=128: r=383-253=130, g=383-2=381->255, b=383-257=126
        Assert.Equal(Rgb(255, 125, 0), lut[192]); // i=192: r=383-3=380->255, g=383-258=125, b=383-513<0->0
        Assert.Equal(Rgb(128, 0, 0), lut[255]);   // i=255: r=383-255=128, g=383-510<0->0, b=383-765<0->0
    }

    // Cool: r = i, g = 255 - i, b = 255.
    [Fact]
    public void Cool_end_points_and_quarter_points()
    {
        var lut = ColourLuts.ByName("Cool").Argb;
        Assert.Equal(Rgb(0, 255, 255), lut[0]);     // i=0
        Assert.Equal(Rgb(64, 191, 255), lut[64]);   // i=64
        Assert.Equal(Rgb(128, 127, 255), lut[128]); // i=128
        Assert.Equal(Rgb(192, 63, 255), lut[192]);  // i=192
        Assert.Equal(Rgb(255, 0, 255), lut[255]);   // i=255
    }

    // Bone: r = (7i + max(0, 3i - 510)) / 8, g = (7i + max(0, 2i - 255)) / 8, b = i (integer division).
    [Fact]
    public void Bone_end_points_and_quarter_points()
    {
        var lut = ColourLuts.ByName("Bone").Argb;
        Assert.Equal(Rgb(0, 0, 0), lut[0]);         // i=0: all terms 0
        Assert.Equal(Rgb(56, 56, 64), lut[64]);     // i=64: r=448/8=56, g=448/8=56, b=64
        Assert.Equal(Rgb(112, 112, 128), lut[128]); // i=128: r=896/8=112, g=897/8=112, b=128
        Assert.Equal(Rgb(176, 184, 192), lut[192]); // i=192: r=1410/8=176, g=1473/8=184, b=192
        Assert.Equal(Rgb(255, 255, 255), lut[255]); // i=255: r=2040/8=255, g=2040/8=255, b=255
    }
}
