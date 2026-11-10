using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Services;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Services;

public class ThemeServiceTests
{
    private static readonly string[] BuiltIn = ["Dark", "Light", "Aurora Dark", "Aurora Light", "Nord Dark", "Nord Light", "Synthwave Dark", "Synthwave Light"];

    /// <summary>Theme is app-wide; put it back after each test.</summary>
    private sealed class RestoreTheme : IDisposable
    {
        private readonly string _theme = UiScaleService.Settings.Theme;
        public void Dispose() => ThemeService.Apply(_theme);
    }

    private static (Window Window, Border Probe) Probe()
    {
        var probe = new Border();
        var window = new Window { Width = 400, Height = 300, Content = probe };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, probe);
    }

    private static object? Find(Control probe, string key)
    {
        Assert.True(probe.TryFindResource(key, probe.ActualThemeVariant, out var value), $"{key} not found");
        return value;
    }

    private static Color BrushColour(Control probe, string key) => ((ISolidColorBrush)Find(probe, key)!).Color;

    [AvaloniaFact]
    public void Floorplan_palette_follows_theme_tokens_and_Changed_fires_when_the_variant_stays()
    {
        using var _ = new RestoreTheme();
        ThemeService.Apply("Dark");
        var (window, probe) = Probe();
        var changes = 0;
        void Count() => changes++;
        ThemeService.Changed += Count;
        try
        {
            var dark = Olympus_2.Controls.FloorplanPalette.FromTheme(probe);
            Assert.Equal(BrushColour(probe, "SurfaceInsetColor"), ((ISolidColorBrush)dark.Background).Color);

            ThemeService.Apply("Nord Dark");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, changes);
            var nord = Olympus_2.Controls.FloorplanPalette.FromTheme(probe);
            Assert.Equal(BrushColour(probe, "SurfaceInsetColor"), ((ISolidColorBrush)nord.Background).Color);
            Assert.NotEqual(((ISolidColorBrush)dark.Background).Color, ((ISolidColorBrush)nord.Background).Color);
        }
        finally
        {
            ThemeService.Changed -= Count;
            window.Close();
        }
    }

    [Fact]
    public void Built_in_themes_are_listed_with_system_last()
    {
        Assert.Equal([.. BuiltIn, "System"], ThemeService.Options);
        Assert.All(BuiltIn, name => Assert.StartsWith("built-in ", ThemeService.Find(name)!.Source));
    }

    [Theory]
    [InlineData("nord dark", "Nord Dark")]
    [InlineData(" Nord Light ", "Nord Light")]
    [InlineData("AURORA DARK", "Aurora Dark")]
    [InlineData("synthwave light", "Synthwave Light")]
    [InlineData("Solarized", "Dark")]
    public void Theme_names_are_normalised(string input, string expected) =>
        Assert.Equal(expected, ThemeService.Normalize(input));

    [Fact]
    public void Nord_themes_keep_their_light_or_dark_base()
    {
        Assert.Equal(ThemeVariant.Dark, ThemeService.ToVariant("Nord Dark"));
        Assert.Equal(ThemeVariant.Light, ThemeService.ToVariant("Nord Light"));
        Assert.Equal(ThemeVariant.Dark, ThemeService.ToVariant("Synthwave Dark"));
        Assert.Equal(ThemeVariant.Light, ThemeService.ToVariant("Aurora Light"));
        Assert.Equal(ThemeVariant.Default, ThemeService.ToVariant("System"));
    }

    [AvaloniaFact]
    public void Every_built_in_theme_sets_every_colour_without_falling_back()
    {
        var app = Application.Current!;
        foreach (var name in BuiltIn)
        {
            var theme = ThemeService.Find(name)!;
            var variant = theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark;
            var resources = ThemeService.Build(app, theme, variant);

            // Same 96 keys as Styles/Theme.axaml's set, with the Fluent accents as Colors and the rest as brushes.
            // Nord Dark also sets the nine formula colours; the other themes still use the built-in ones.
            Assert.Equal(name == "Nord Dark" ? 105 : 96, resources.Count);
            Assert.IsType<Color>(resources["SystemAccentColor"]);
            Assert.IsAssignableFrom<ISolidColorBrush>(resources["PrimaryColor"]);
        }
    }

    /// <summary>A panel header is a strip of SurfaceRaisedColor on a card with a BorderColor line under it: the three must differ.</summary>
    [AvaloniaFact]
    public void Panel_header_its_line_and_the_card_differ_in_every_built_in_theme()
    {
        var app = Application.Current!;
        foreach (var name in BuiltIn)
        {
            var theme = ThemeService.Find(name)!;
            var resources = ThemeService.Build(app, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
            Color Of(string key) => ((ISolidColorBrush)resources[key]!).Color;

            Assert.True(Of("SurfaceRaisedColor") != Of("CardBackgroundColor"), $"{name}: header and card");
            Assert.True(Of("BorderColor") != Of("SurfaceRaisedColor"), $"{name}: line and header");
            Assert.True(Of("BorderColor") != Of("CardBackgroundColor"), $"{name}: line and card");
        }
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static double Contrast(Color a, Color b)
    {
        var (hi, lo) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (hi + 0.05) / (lo + 0.05);
    }

    [AvaloniaFact]
    public void Strip_tab_text_has_enough_contrast_in_every_theme()
    {
        var app = Application.Current!;
        foreach (var name in BuiltIn)
        {
            var theme = ThemeService.Find(name)!;
            var resources = ThemeService.Build(app, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
            Color Of(string key) => ((ISolidColorBrush)resources[key]!).Color;

            Assert.True(Contrast(Of("ForegroundColor"), Of("CardBackgroundColor")) >= 4.5, $"{name}: selected tab text");
            Assert.True(Contrast(Of("ForegroundLeadColor"), Of("SurfaceInsetColor")) >= 4.5, $"{name}: unselected tab text");
        }
    }

    [AvaloniaFact]
    public void Applying_a_nord_theme_replaces_the_palette_and_switching_back_restores_it()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        ThemeService.Apply("Nord Dark");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
        Assert.Equal(Color.Parse("#FF2E3440"), BrushColour(probe, "WindowBackgroundColor"));
        Assert.Equal(Color.Parse("#BF88C0D0"), BrushColour(probe, "PrimaryColor75"));
        Assert.Equal(Color.Parse("#FF88C0D0"), (Color)Find(probe, "SystemAccentColor")!);
        Assert.Equal(true, Find(probe, "IsDarkTheme"));

        ThemeService.Apply("Nord Light");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Light, Application.Current.RequestedThemeVariant);
        Assert.Equal(Color.Parse("#FFECEFF4"), BrushColour(probe, "WindowBackgroundColor"));
        Assert.Equal(false, Find(probe, "IsDarkTheme"));

        ThemeService.Apply("Dark");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Color.Parse("#FF0C0C0D"), BrushColour(probe, "WindowBackgroundColor"));
        window.Close();
    }

    [AvaloniaFact]
    public void Dark_theme_applies_the_accessible_error_colour()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        ThemeService.Apply("Dark");
        Dispatcher.UIThread.RunJobs();
        var value = Find(probe, "ErrorColor");
        var colour = value is ISolidColorBrush brush ? brush.Color : (Color)value!;
        Assert.Equal(Color.Parse("#FFE0686A"), colour);
        window.Close();
    }

    [AvaloniaFact]
    public void System_follows_the_os_with_the_dark_and_light_themes()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        ThemeService.Apply("System");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);

        // The headless platform has no OS theme, so check both sets the OS could pick.
        Assert.True(probe.TryFindResource("WindowBackgroundColor", ThemeVariant.Dark, out var dark));
        Assert.True(probe.TryFindResource("WindowBackgroundColor", ThemeVariant.Light, out var light));
        Assert.Equal(Color.Parse("#FF0C0C0D"), ((ISolidColorBrush)dark!).Color);
        Assert.Equal(Color.Parse("#FFF7F7F8"), ((ISolidColorBrush)light!).Color);
        window.Close();
    }

    private static string Hex(Avalonia.Media.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    [AvaloniaFact]
    public void Chart_colours_follow_the_theme_tokens()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        foreach (var name in BuiltIn)
        {
            ThemeService.Apply(name);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Hex(BrushColour(probe, "CardBackgroundColor")), ChartStyle.Background);
            Assert.Equal(Hex(BrushColour(probe, "ForegroundColor")), ChartStyle.Primary);
            Assert.Equal(Hex(BrushColour(probe, "MutedColor")), ChartStyle.Secondary);
            Assert.Equal(Hex(BrushColour(probe, "BorderColor")), ChartStyle.Grid);
            Assert.Equal(Hex(BrushColour(probe, "ChartLimitColor")), ChartStyle.Limit);
            for (var i = 0; i < 8; i++)
                Assert.Equal(Hex(BrushColour(probe, $"ChartSeries{i + 1}")), ChartStyle.PaletteColor(i));
        }

        window.Close();
    }

    [Fact]
    public void Blend_moves_between_two_colours()
    {
        Assert.Equal("#FF000000", ChartStyle.Blend("#FF000000", "#FFFFFFFF", 0));
        Assert.Equal("#FFFFFFFF", ChartStyle.Blend("#FF000000", "#FFFFFFFF", 1));
        Assert.Equal("#FF808080", ChartStyle.Blend("#FF000000", "#FFFFFFFF", 0.5));
    }

    [AvaloniaFact]
    public void Missing_alpha_variants_are_derived_and_missing_colours_fall_back()
    {
        var theme = new ThemeDefinition
        {
            Name = "Partial",
            BaseVariant = "Dark",
            Colors = new() { ["PrimaryColor"] = "#123456", ["NotAKey"] = "#000000", ["ForegroundColor"] = "nonsense" }
        };

        var resources = ThemeService.Build(Application.Current!, theme, ThemeVariant.Dark);

        Assert.Equal(Color.Parse("#FF123456"), ((ISolidColorBrush)resources["PrimaryColor"]!).Color);
        Assert.Equal(Color.Parse("#BF123456"), ((ISolidColorBrush)resources["PrimaryColor75"]!).Color);
        Assert.Equal(Color.Parse("#1A123456"), ((ISolidColorBrush)resources["PrimaryColor10"]!).Color);
        Assert.False(resources.ContainsKey("ForegroundColor")); // invalid → left to Styles/Theme.axaml
        Assert.True(resources.ContainsKey("NotAKey"));         // unknown keys are still applied
    }
}
