using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Services;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

public class ThemeServiceTests
{
    private static readonly string[] BuiltIn = ["Dark", "Light", "Aurora Dark", "Aurora Light", "Neutral Dark", "Neutral Light", "Nord Dark", "Nord Light", "Reading Room Dark", "Synthwave Dark", "Synthwave Light"];

    /// <summary>Theme is app-wide; put it back after each test.</summary>
    private sealed class RestoreTheme : IDisposable
    {
        private readonly string _mode = UiScaleService.Settings.Theme;
        private readonly string _colours = UiScaleService.Settings.Colours;
        public void Dispose() => ThemeService.Apply(_mode, _colours);
    }

    private static (Window Window, Border Probe) Probe()
    {
        var probe = new Border();
        var window = TestWindows.Show(probe, 400, 300);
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
    public void A_locked_user_theme_file_does_not_hide_the_other_user_themes()
    {
        if (!OperatingSystem.IsWindows()) return; // an exclusive lock only blocks readers on Windows
        var folder = ThemeService.UserFolder;
        Directory.CreateDirectory(folder);
        var locked = Path.Combine(folder, "a-locked.json");
        var good = Path.Combine(folder, "b-good.json");
        File.WriteAllText(locked, "{\"name\":\"Zz Locked\"}");
        File.WriteAllText(good, "{\"name\":\"Zz Readable\"}");
        try
        {
            using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
                ThemeService.Reload();
            Assert.Contains(ThemeService.Themes, t => t.Name == "Zz Readable");
        }
        finally
        {
            File.Delete(locked);
            File.Delete(good);
            ThemeService.Reload();
        }
    }

    [Fact]
    public void Built_in_themes_are_listed_with_system_last()
    {
        Assert.Equal([.. BuiltIn, "System"], ThemeService.Options);
        Assert.All(BuiltIn, name => Assert.StartsWith("built-in ", ThemeService.Find(name)!.Source));
    }

    [Fact]
    public void Modes_and_colour_families_are_listed_with_olympus_first()
    {
        Assert.Equal(["Dark", "Light", "System"], ThemeService.Modes);
        Assert.Equal(["Olympus", "Aurora", "Neutral", "Nord", "Reading Room", "Synthwave"], ThemeService.ColourOptions);
        Assert.Equal("Olympus", ThemeService.FamilyName("Dark"));
        Assert.Equal("Olympus", ThemeService.FamilyName("light"));
        Assert.Equal("Nord", ThemeService.FamilyName("Nord Light"));
        Assert.Equal("Solarized", ThemeService.FamilyName("Solarized"));
    }

    [Theory]
    [InlineData("Nord Dark", "Dark", "Nord")]
    [InlineData("nord light", "Light", "Nord")]
    [InlineData("Synthwave Light", "Light", "Synthwave")]
    [InlineData("Dark", "Dark", "Olympus")]
    [InlineData("Light", "Light", "Olympus")]
    [InlineData("System", "System", "Olympus")]
    [InlineData("Solarized", "Dark", "Olympus")]
    [InlineData(null, "Dark", "Olympus")]
    public void Legacy_theme_names_split_into_mode_and_colours(string? legacy, string mode, string colours) =>
        Assert.Equal((mode, colours), ThemeService.Split(legacy));

    [Theory]
    [InlineData("light", "nord", "Light", "Nord")]
    [InlineData("SYSTEM", "Olympus", "System", "Olympus")]
    [InlineData(null, null, "Dark", "Olympus")]
    [InlineData("Nord Dark", "Solarized", "Dark", "Olympus")]
    public void Modes_and_colours_are_normalised(string? mode, string? colours, string expectedMode, string expectedColours)
    {
        Assert.Equal(expectedMode, ThemeService.NormalizeMode(mode));
        Assert.Equal(expectedColours, ThemeService.NormalizeColours(colours));
    }

    [AvaloniaFact]
    public void Light_mode_with_nord_colours_shows_nord_light()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        ThemeService.Apply("Light", "Nord");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
        Assert.Equal(Color.Parse("#FFECEFF4"), BrushColour(probe, "WindowBackgroundColor"));

        ThemeService.Apply("Dark", "Nord");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Dark, Application.Current.RequestedThemeVariant);
        Assert.Equal(Color.Parse("#FF2E3440"), BrushColour(probe, "WindowBackgroundColor"));
        window.Close();
    }

    [AvaloniaFact]
    public void System_mode_fills_both_variants_from_the_colour_family()
    {
        using var restore = new RestoreTheme();
        var (window, probe) = Probe();

        ThemeService.Apply("System", "Nord");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);
        Assert.True(probe.TryFindResource("WindowBackgroundColor", ThemeVariant.Dark, out var dark));
        Assert.True(probe.TryFindResource("WindowBackgroundColor", ThemeVariant.Light, out var light));
        Assert.Equal(Color.Parse("#FF2E3440"), ((ISolidColorBrush)dark!).Color);
        Assert.Equal(Color.Parse("#FFECEFF4"), ((ISolidColorBrush)light!).Color);
        window.Close();
    }

    [Fact]
    public void A_family_without_a_variant_uses_olympus_for_it()
    {
        var olympusDark = new ThemeDefinition { Name = "Dark", BaseVariant = "Dark" };
        var olympusLight = new ThemeDefinition { Name = "Light", BaseVariant = "Light" };
        var solo = new ThemeDefinition { Name = "Solarized", BaseVariant = "Dark" };
        var nordLight = new ThemeDefinition { Name = "Nord Light", BaseVariant = "Light" };
        ThemeDefinition[] themes = [olympusDark, olympusLight, solo, nordLight];

        Assert.Same(solo, ThemeService.ThemeFor(themes, "Solarized", light: false));
        Assert.Same(olympusLight, ThemeService.ThemeFor(themes, "Solarized", light: true));
        Assert.Same(nordLight, ThemeService.ThemeFor(themes, "Nord", light: true));
        Assert.Same(olympusDark, ThemeService.ThemeFor(themes, "Nord", light: false));
        Assert.Same(olympusLight, ThemeService.ThemeFor(themes, "Olympus", light: true));
    }

    /// <summary>A theme may change colour tokens only: switching Colours must never change type, spacing or radius.</summary>
    [AvaloniaFact]
    public void Switching_colours_changes_colours_only()
    {
        var app = Application.Current!;
        foreach (var name in BuiltIn)
        {
            var theme = ThemeService.Find(name)!;
            var resources = ThemeService.Build(app, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
            foreach (var (key, value) in resources)
                Assert.True(value is Color or ISolidColorBrush, $"{name}: {key} is {value?.GetType().Name ?? "null"}");
        }

        // A user theme file that names a non-colour token is not allowed to overlay it.
        var custom = new ThemeDefinition
        {
            Name = "Custom",
            BaseVariant = "Dark",
            Colors = new() { ["PrimaryColor"] = "#123456", ["FontSizeBody"] = "#FFFFFF" }
        };
        var built = ThemeService.Build(app, custom, ThemeVariant.Dark);
        Assert.True(built.ContainsKey("PrimaryColor"));
        Assert.False(built.ContainsKey("FontSizeBody"));
    }

    /// <summary>Styles/Theme.axaml: every key in the Dark set has a Light value and the other way round.</summary>
    [AvaloniaFact]
    public void Dark_and_light_theme_dictionaries_have_the_same_keys()
    {
        // Compiled XAML may load the include as a plain dictionary; Styles/Theme.axaml is the one holding the
        // shared size tokens beside its Dark and Light sets (a theme overlay holds colours only).
        var theme = Application.Current!.Resources.MergedDictionaries
            .Select(p => p as IResourceDictionary ?? (p as ResourceInclude)?.Loaded as IResourceDictionary)
            .OfType<IResourceDictionary>()
            .Single(d => d.ContainsKey("InputMinHeight"));

        static string[] Keys(IResourceDictionary dictionary, ThemeVariant variant) =>
            ((IResourceDictionary)dictionary.ThemeDictionaries[variant]).Keys.OfType<string>().Order(StringComparer.Ordinal).ToArray();

        var dark = Keys(theme, ThemeVariant.Dark);
        var light = Keys(theme, ThemeVariant.Light);
        Assert.Equal(dark, light);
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

            // Same 114 keys as Styles/Theme.axaml's set, with the Fluent accents as Colors and the rest as brushes.
            Assert.Equal(114, resources.Count);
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

    internal static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    internal static double Contrast(Color a, Color b)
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
        Assert.Equal(Color.Parse("#FF0E1416"), BrushColour(probe, "WindowBackgroundColor"));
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
        Assert.Equal(Color.Parse("#FF0E1416"), ((ISolidColorBrush)dark!).Color);
        Assert.Equal(Color.Parse("#FFF3F6F6"), ((ISolidColorBrush)light!).Color);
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
        Assert.False(resources.ContainsKey("NotAKey"));        // unknown keys are ignored
    }
}
