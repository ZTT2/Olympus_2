using Avalonia.Media;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

public class ThicknessParserTests
{
    [Theory]
    [InlineData("1.5", 1.5, false)]
    [InlineData("1.5 mm", 1.5, false)]
    [InlineData("2mm", 2, false)]
    [InlineData("15 cm", 150, false)]
    [InlineData("1/16 in", 1.5875, false)]
    [InlineData("1/32\"", 0.79375, false)]
    [InlineData("1 1/2\"", 38.1, false)]
    [InlineData("6 inch", 152.4, false)]
    [InlineData("6 in concrete", 152.4, false)]
    [InlineData("0.8 mm Pb", 0.8, true)]
    [InlineData("2mmPb", 2, true)]
    [InlineData("1/16 in Pb", 1.5875, true)]
    [InlineData("1 mm lead", 1, true)]
    [InlineData("0,5 mm", 0.5, false)]
    public void Reads_common_thickness_notations(string text, double mm, bool lead)
    {
        Assert.True(ThicknessParser.TryParse(text, out var value, out var isLead));
        Assert.Equal(mm, value, 6);
        Assert.Equal(lead, isLead);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("thick")]
    [InlineData("1 5")]
    public void Rejects_text_that_is_not_a_thickness(string? text) =>
        Assert.False(ThicknessParser.TryParse(text, out _, out _));

    [Fact]
    public void Additional_is_required_minus_existing()
    {
        var a = ThicknessParser.AdditionalNeeded("0.5 mm", 0.74, 0.74, "Lead")!.Value;
        Assert.Equal(0.24, a.Millimetres, 6);
        Assert.True(a.InLead);
    }

    [Fact]
    public void Additional_never_goes_below_zero() =>
        Assert.Equal(0, ThicknessParser.AdditionalNeeded("1/16 in", 0.45, 0.45, "Lead")!.Value.Millimetres);

    [Fact]
    public void Blank_existing_means_the_full_requirement()
    {
        var a = ThicknessParser.AdditionalNeeded(null, 55.2, 0.74, "Concrete")!.Value;
        Assert.Equal(55.2, a.Millimetres, 6);
        Assert.False(a.InLead);
    }

    [Fact]
    public void Lead_lining_on_another_material_is_compared_as_lead_equivalent()
    {
        var a = ThicknessParser.AdditionalNeeded("0.5 mm Pb", 68.05, 0.23, "Gypsum Wallboard")!.Value;
        Assert.True(a.InLead);
        Assert.Equal(0, a.Millimetres);

        var b = ThicknessParser.AdditionalNeeded("0.1 mm Pb", 68.05, 0.23, "Gypsum Wallboard")!.Value;
        Assert.Equal(0.13, b.Millimetres, 6);
    }

    [Fact]
    public void Unknowns_give_null()
    {
        Assert.Null(ThicknessParser.AdditionalNeeded("1 mm", null, null, "Lead"));          // no requirement
        Assert.Null(ThicknessParser.AdditionalNeeded("abc", 1, 1, "Lead"));               // unreadable existing
        Assert.Null(ThicknessParser.AdditionalNeeded("1 mm Pb", 50, null, "Concrete"));   // no lead equivalent
    }
}

public class ColorParserTests
{
    [Theory]
    [InlineData("#E5484D", 255, 0xE5, 0x48, 0x4D)]
    [InlineData("E5484D", 255, 0xE5, 0x48, 0x4D)]
    [InlineData("#f00", 255, 255, 0, 0)]
    [InlineData("#80FF0000", 0x80, 255, 0, 0)]
    [InlineData("rgb(229, 72, 77)", 255, 229, 72, 77)]
    [InlineData("rgb(229 72 77)", 255, 229, 72, 77)]
    [InlineData("229,72,77", 255, 229, 72, 77)]
    [InlineData("rgba(255,0,0,0.5)", 128, 255, 0, 0)]
    [InlineData("rgb(100%, 50%, 0%)", 255, 255, 128, 0)]
    [InlineData("hsl(210, 70%, 50%)", 255, 38, 127, 217)]
    [InlineData("hsl(0, 0%, 100%)", 255, 255, 255, 255)]
    [InlineData("hsla(120 100% 25% / 50%)", 128, 0, 128, 0)]
    [InlineData("red", 255, 255, 0, 0)]
    [InlineData("SteelBlue", 255, 70, 130, 180)]
    public void Parses_hex_rgb_hsl_and_named_colours(string text, byte a, byte r, byte g, byte b)
    {
        Assert.True(ColorParser.TryParse(text, out var c), text);
        Assert.Equal(Color.FromArgb(a, r, g, b), c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a colour")]
    [InlineData("#12345")]
    public void Rejects_invalid_text(string? text) => Assert.False(ColorParser.TryParse(text, out _));

    [Fact]
    public void Formats_hex_rgb_and_hsl()
    {
        var c = Color.FromRgb(0x26, 0x7F, 0xD9);
        Assert.Equal("#267FD9", ColorParser.ToHex(c));
        Assert.Equal("#80267FD9", ColorParser.ToHex(Color.FromArgb(0x80, 0x26, 0x7F, 0xD9)));
        Assert.Equal("rgb(38, 127, 217)", ColorParser.ToRgb(c));
        Assert.Equal("hsl(210, 70%, 50%)", ColorParser.ToHsl(c));
    }

    [Fact]
    public void Hex_round_trips_through_every_format()
    {
        foreach (var hex in new[] { "#E5484D", "#30A46C", "#3E63DD", "#FFFFFF", "#111113" })
        {
            Assert.True(ColorParser.TryParse(hex, out var c));
            Assert.Equal(hex, ColorParser.ToHex(c));
            Assert.True(ColorParser.TryParse(ColorParser.ToRgb(c), out var viaRgb));
            Assert.Equal(c, viaRgb);
            Assert.True(ColorParser.TryParse(ColorParser.ToHsl(c), out var viaHsl));
            Assert.InRange(Math.Abs(viaHsl.R - c.R), 0, 2); // hsl is rounded to whole degrees/percent
            Assert.InRange(Math.Abs(viaHsl.G - c.G), 0, 2);
            Assert.InRange(Math.Abs(viaHsl.B - c.B), 0, 2);
        }
    }
}
