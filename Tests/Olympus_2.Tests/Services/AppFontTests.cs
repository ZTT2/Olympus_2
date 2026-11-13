using Avalonia.Headless.XUnit;
using Avalonia.Media;

namespace Olympus_2.Tests.Services;

/// <summary>The bundled UI font: IBM Plex Sans is the default family in all three weights, with Inter behind it.</summary>
public class AppFontTests
{
    [AvaloniaFact]
    public void DefaultFamily_IsBundledIbmPlexSans()
    {
        Assert.Equal("IBM Plex Sans", FontManager.Current.DefaultFontFamily.Name);
    }

    [AvaloniaTheory]
    [InlineData(FontWeight.Normal)]
    [InlineData(FontWeight.Medium)]
    [InlineData(FontWeight.SemiBold)]
    public void DefaultFamily_ResolvesToIbmPlexSans(FontWeight weight)
    {
        var typeface = new Typeface(FontManager.Current.DefaultFontFamily, FontStyle.Normal, weight);

        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
        // Regular has no typographic family (its family name is already "IBM Plex Sans"); Medium and SemiBold do.
        var family = string.IsNullOrEmpty(glyphTypeface.TypographicFamilyName) ? glyphTypeface.FamilyName : glyphTypeface.TypographicFamilyName;
        Assert.Equal("IBM Plex Sans", family);
        // The bundled face of that weight, not a lighter face with simulated bold.
        Assert.Equal(weight, glyphTypeface.Weight);
    }

    [AvaloniaFact]
    public void FallbackFamily_IsBundledInter()
    {
        var typeface = new Typeface(new FontFamily(AppFonts.FallbackFamilyName));

        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface));
        Assert.Equal("Inter", glyphTypeface.FamilyName);
    }
}
