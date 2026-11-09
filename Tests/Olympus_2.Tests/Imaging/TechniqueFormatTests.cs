using System;
using System.Globalization;
using Olympus_2.Services.Dicom;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class TechniqueFormatTests
{
    [Theory]
    [InlineData("kVp", "120.0", "120 kV")]
    [InlineData("mA", "250", "250 mA")]
    [InlineData("Exposure (mAs)", "200", "200 mAs")]
    [InlineData("Slice thickness", "5.00", "5 mm")]
    [InlineData("Flip angle", "90", "90°")]
    [InlineData("Field strength", "1.5", "1.5 T")]
    [InlineData("Kernel", "Hr40", "Hr40")]
    [InlineData("kVp", "abc", "abc")]
    [InlineData("Pitch", "0.9375", "0.9375")]
    [InlineData("Pitch", "0.0004", "0.0004")]
    public void Value(string name, string raw, string expected)
        => WithCulture(CultureInfo.InvariantCulture, () =>
            Assert.Equal(expected, TechniqueFormat.Value(name, raw)));

    [Theory]
    [InlineData("kVp", "120", "120 kV")]
    [InlineData("Slice thickness", "5", "Slice 5 mm")]
    [InlineData("Flip angle", "90", "Flip 90°")]
    [InlineData("TR", "500", "TR 500 ms")]
    [InlineData("CTDIvol", "12.3", "CTDIvol 12.3 mGy")]
    [InlineData("Pitch", "0.8", "Pitch 0.8")]
    [InlineData("Sequence", "SE", "SE")]
    public void Corner(string name, string raw, string expected)
        => WithCulture(CultureInfo.InvariantCulture, () =>
            Assert.Equal(expected, TechniqueFormat.Corner(name, raw)));

    [Fact]
    public void A_comma_decimal_culture_shows_a_comma()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("120,5 kV", TechniqueFormat.Value("kVp", "120.5"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Corner_order_starts_with_kvp_and_has_every_technique_entry()
    {
        Assert.Equal("kVp", TechniqueFormat.CornerOrder[0]);
        Assert.Equal(
            new[] { "kVp", "mA", "Exposure (mAs)", "Sequence", "TR", "TE", "TI", "Flip angle", "Kernel", "Slice thickness", "CTDIvol", "Pitch", "FOV", "Field strength", "Coil" },
            TechniqueFormat.CornerOrder);
    }

    private static void WithCulture(CultureInfo culture, Action body)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
