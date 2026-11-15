using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Olympus_2.Controls;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The Simulation tokens (steps 6.0a, 6.0a2): the A − B map's diverging colours in both theme dictionaries and in every
/// colour-only theme, the SIMULATED chip's Info pair, and the Notebook's reading font.
/// </summary>
public class ThemeSimulationTokenTests
{
    private const double NonText = 3.0;   // a graphic that must be seen against its surface (WCAG 1.4.11)
    private const double Text = 4.5;      // normal text (WCAG 1.4.3 AA)

    private static readonly string[] Diverging = [ColourBar.LowKey, ColourBar.MidKey, ColourBar.HighKey];
    private static readonly string[] Surfaces = ["CardBackgroundColor", "SurfaceInsetColor", "WindowBackgroundColor"];

    public static TheoryData<string> Themes => new()
    {
        "Dark", "Light", "Aurora Dark", "Aurora Light", "Neutral Dark", "Neutral Light", "Nord Dark", "Nord Light",
        "Synthwave Dark", "Synthwave Light",
    };

    private static Color Of(IReadOnlyDictionary<object, object?> resources, string key) => resources[key] switch
    {
        Color c => c,
        ISolidColorBrush b => b.Color,
        var other => throw new InvalidOperationException($"{key} is {other?.GetType().Name ?? "missing"}")
    };

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Both_theme_dictionaries_hold_the_diverging_colours_as_colours(string variant)
    {
        var app = Application.Current!;
        var theme = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        foreach (var key in Diverging)
        {
            Assert.True(app.TryGetResource(key, theme, out var value), $"{key} not found for {variant}");
            Assert.IsType<Color>(value);
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public void Every_theme_sets_the_diverging_colours_and_their_ends_stand_out_from_the_surfaces(string name)
    {
        var theme = ThemeService.Find(name)!;
        foreach (var key in Diverging) Assert.True(theme.Colors.ContainsKey(key), $"{name} does not set {key}");
        var resources = ThemeService.Build(Application.Current!, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
        var map = resources.ToDictionary(p => p.Key, p => p.Value);
        foreach (var key in Diverging) Assert.IsType<Color>(map[key]);

        var failures = new List<string>();
        foreach (var end in new[] { ColourBar.LowKey, ColourBar.HighKey })
        foreach (var surface in Surfaces)
        {
            var ratio = ThemeServiceTests.Contrast(Of(map, end), Of(map, surface));
            if (ratio < NonText) failures.Add($"{end} on {surface}: {ratio:F2} < {NonText}");
        }
        Assert.True(failures.Count == 0, $"{name}: " + string.Join("; ", failures));
        Assert.NotEqual(Of(map, ColourBar.LowKey), Of(map, ColourBar.HighKey));
        Assert.NotEqual(Of(map, ColourBar.MidKey), Of(map, ColourBar.LowKey));
        Assert.NotEqual(Of(map, ColourBar.MidKey), Of(map, ColourBar.HighKey));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public void The_SIMULATED_chip_reads_on_its_info_fill_and_on_the_card(string name)
    {
        var theme = ThemeService.Find(name)!;
        var resources = ThemeService.Build(Application.Current!, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
        var map = resources.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(ThemeServiceTests.Contrast(Of(map, "InfoForegroundColor"), Of(map, "InfoBackgroundColor")) >= Text);
        Assert.True(ThemeServiceTests.Contrast(Of(map, "InfoForegroundColor"), Of(map, "CardBackgroundColor")) >= Text);
    }

    [AvaloniaFact]
    public void The_reading_font_token_resolves_to_a_bundled_family()
    {
        Assert.True(Application.Current!.TryGetResource("FontFamilyReading", null, out var value));
        var family = Assert.IsType<FontFamily>(value);
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(family), out var glyphs));
        Assert.Equal("IBM Plex Sans", glyphs!.FamilyName);
    }
}
