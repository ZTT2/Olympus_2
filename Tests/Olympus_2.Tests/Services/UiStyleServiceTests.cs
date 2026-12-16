using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.UiStyles;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>
///     The Style (Settings › Appearance › Style): every style is complete, changes materials only, moves nothing and
///     keeps text and control edges readable in every colour family.
/// </summary>
public class UiStyleServiceTests
{
    private const double Text = 4.5;      // normal text (WCAG 1.4.3 AA)
    private const double NonText = 3.0;   // control edges (WCAG 1.4.11)

    public static TheoryData<string> Styles() => new(UiStyleService.Options);

    public static TheoryData<string> StylesOf(int part, int parts) => new(TestParts.Of(UiStyleService.Options, part, parts));

    /// <summary>Style and theme are app-wide; put them back after each test.</summary>
    private sealed class Restore : IDisposable
    {
        private readonly string _mode = UiScaleService.Settings.Theme;
        private readonly string _colours = UiScaleService.Settings.Colours;

        public void Dispose()
        {
            UiStyleService.Apply(UiStyleService.ModernName);
            ThemeService.Apply(_mode, _colours);
        }
    }

    private static (Window Window, Border Probe) Probe()
    {
        var probe = new Border();
        var window = TestWindows.Show(probe, 400, 300);
        return (window, probe);
    }

    [Theory]
    [InlineData(null, "Crystal")]
    [InlineData("", "Crystal")]
    [InlineData(" modern ", "Modern")]
    [InlineData("No such style", "Crystal")]
    public void Unknown_styles_fall_back_to_the_default_style(string? input, string expected) =>
        Assert.Equal(expected, UiStyleService.Normalize(input));

    [Fact]
    public void Modern_is_first_and_names_are_unique()
    {
        Assert.Equal("Modern", UiStyleService.Options[0]);
        Assert.Equal(UiStyleService.Options.Count, UiStyleService.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(UiStyleService.All, r => Assert.False(string.IsNullOrWhiteSpace(r.Description)));
    }

    /// <summary>G4: no style silently falls back: every material is set, for dark and for light.</summary>
    [Theory]
    [MemberData(nameof(Styles))]
    public void Every_style_sets_every_material_for_both_variants(string style)
    {
        var recipe = UiStyleService.Find(style)!;
        foreach (var light in new[] { false, true })
        {
            var materials = recipe.Materials(light);
            Assert.Empty(Material.Brushes.Except(materials.Brushes.Keys));
            Assert.Empty(Material.Shadows.Except(materials.Shadows.Keys));
            Assert.Empty(materials.Brushes.Keys.Except(Material.Brushes));
            Assert.Empty(materials.Shadows.Keys.Except(Material.Shadows.Append(Material.PanelShadow)));
            Assert.Empty(materials.Radii.Keys.Except(Material.Radii));
        }
    }

    /// <summary>Modern is the look from before styles: each material is the colour token Controls.axaml used, in every theme.</summary>
    [AvaloniaTheory]
    [InlineData("Dark", "Olympus")]
    [InlineData("Light", "Olympus")]
    [InlineData("Dark", "Nord")]
    [InlineData("Light", "Synthwave")]
    public void Modern_materials_are_the_colour_tokens(string mode, string colours)
    {
        using var _ = new Restore();
        UiStyleService.Apply("Modern");
        ThemeService.Apply(mode, colours);
        var (window, probe) = Probe();

        var expected = new Dictionary<string, string>
        {
            [Material.WindowBackdrop] = "WindowBackgroundColor", [Material.PanelSurface] = "CardBackgroundColor",
            [Material.PanelEdge] = "BorderColor", [Material.HeaderSurface] = "SurfaceRaisedColor",
            [Material.InsetSurface] = "SurfaceInsetColor", [Material.InsetEdge] = "BorderColor",
            [Material.GroupRow] = "SurfaceInsetColor", [Material.Divider] = "BorderColor",
            [Material.RowHover] = "SurfaceRaisedColor", [Material.RowSelected] = "AccentColor20",
            [Material.CardHover] = "SurfaceRaisedColor",
            [Material.MenuSurface] = "CardBackgroundColor", [Material.MenuHover] = "SurfaceRaisedColor",
            [Material.DialogSurface] = "DialogBackgroundColor", [Material.SidebarSurface] = "SidebarBackgroundColor",
            [Material.SidebarCurrent] = "AccentColor10", [Material.ButtonFace] = "SelectionColor",
            [Material.ButtonEdge] = "InputBorderColor", [Material.PrimaryFace] = "PrimaryColor",
            [Material.InputWell] = "SelectionColor", [Material.InputEdge] = "InputBorderColor"
        };
        Assert.Equal(Material.Brushes.Order(), expected.Keys.Order());
        foreach (var (material, token) in expected)
            Assert.True(Colour(probe, token) == Colour(probe, material), $"{mode} {colours}: {material} is not {token}");
        foreach (var shadow in Material.Shadows)
        {
            Assert.True(probe.TryFindResource(shadow, probe.ActualThemeVariant, out var value), shadow);
            Assert.Equal(default(BoxShadows), Assert.IsType<BoxShadows>(value));
        }

        window.Close();
    }

    /// <summary>A style sets materials only: no colour token, size, spacing or type token changes with it.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void A_style_changes_materials_only(string style)
    {
        using var _ = new Restore();
        UiStyleService.Apply("Modern");
        ThemeService.Apply("Dark", "Olympus");
        var (window, probe) = Probe();
        var theme = Application.Current!.Resources.MergedDictionaries
            .Select(p => p as IResourceDictionary ?? (p as ResourceInclude)?.Loaded as IResourceDictionary)
            .OfType<IResourceDictionary>()
            .Single(d => d.ContainsKey("InputMinHeight"));
        var materials = Material.Brushes.Concat(Material.Shadows).Concat(Material.Radii).Append(Material.PanelShadow).ToHashSet();
        var keys = theme.Keys.OfType<string>()
            .Concat(((IResourceDictionary)theme.ThemeDictionaries[ThemeVariant.Dark]).Keys.OfType<string>())
            .Where(k => !materials.Contains(k)).Distinct().ToList();
        Assert.True(keys.Count > 200, "expected the tokens of Styles/Theme.axaml");

        Dictionary<string, string> Snapshot() => keys.ToDictionary(k => k, k =>
            probe.TryFindResource(k, probe.ActualThemeVariant, out var v)
                ? v is ISolidColorBrush b ? b.Color.ToString() : v?.ToString() ?? "null"
                : "missing");

        var before = Snapshot();
        UiStyleService.Apply(style);
        Dispatcher.UIThread.RunJobs();
        var after = Snapshot();
        Assert.Empty(before.Where(p => after[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} → {after[p.Key]}"));
        window.Close();
    }

    [AvaloniaTheory]
    [MemberData(nameof(StylesOf), 1, 5)]
    public void Switching_style_raises_one_theme_change_and_follows_the_colours_part_1_of_5(string style) => SwitchTo(style);

    [AvaloniaTheory]
    [MemberData(nameof(StylesOf), 2, 5)]
    public void Switching_style_raises_one_theme_change_and_follows_the_colours_part_2_of_5(string style) => SwitchTo(style);

    [AvaloniaTheory]
    [MemberData(nameof(StylesOf), 3, 5)]
    public void Switching_style_raises_one_theme_change_and_follows_the_colours_part_3_of_5(string style) => SwitchTo(style);

    [AvaloniaTheory]
    [MemberData(nameof(StylesOf), 4, 5)]
    public void Switching_style_raises_one_theme_change_and_follows_the_colours_part_4_of_5(string style) => SwitchTo(style);

    [AvaloniaTheory]
    [MemberData(nameof(StylesOf), 5, 5)]
    public void Switching_style_raises_one_theme_change_and_follows_the_colours_part_5_of_5(string style) => SwitchTo(style);

    private static void SwitchTo(string style)
    {
        using var _ = new Restore();
        UiStyleService.Apply("Modern");
        ThemeService.Apply("Dark", "Olympus");
        var (window, probe) = Probe();
        var raised = 0;
        void Count() => raised++;
        ThemeService.Changed += Count;
        try
        {
            UiStyleService.Apply(style);
            // One rebuild of the theme for a new style; none when the style is already the one in use.
            Assert.Equal(style == "Modern" ? 0 : 1, raised);
            Assert.Equal(style, UiStyleService.Current.Name);

            // The materials are made from the colours in use: another colour family gives other materials.
            var olympus = Brush(probe, Material.PanelSurface);
            ThemeService.Apply("Dark", "Nord");
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(olympus, Brush(probe, Material.PanelSurface));
        }
        finally
        {
            ThemeService.Changed -= Count;
            window.Close();
        }
    }

    /// <summary>
    ///     G3: text, status colours and a field's boundary keep their WCAG contrast in every style and colour family,
    ///     against the worst case of each surface: every colour of its fill, seen through to every colour behind it.
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void Text_and_edges_meet_wcag_contrast_in_every_colour_family(string style)
    {
        var recipe = UiStyleService.Find(style)!;
        var failures = new List<string>();
        foreach (var name in ThemeService.Themes.Select(t => t.Name).Order())
        {
            var theme = ThemeService.Find(name)!;
            var built = ThemeService.Build(Application.Current!, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
            Color Token(string key) => built[key] is ISolidColorBrush b ? b.Color : (Color)built[key]!;
            var m = UiStyleService.Resolve(recipe, Token, theme.IsLight);

            // Worked out here, apart from the guard's own helpers: each colour of a fill over each colour behind it.
            static Color Flatten(Color top, Color under)
            {
                var a = top.A / 255.0;
                return Color.FromRgb((byte)Math.Round(top.R * a + under.R * (1 - a)), (byte)Math.Round(top.G * a + under.G * (1 - a)), (byte)Math.Round(top.B * a + under.B * (1 - a)));
            }

            List<Color> Seen(string key, IEnumerable<Color> under) =>
                under.SelectMany(u => m.Brushes[key].Stops.Select(stop => Flatten(stop.Colour, u))).Distinct().ToList();
            var window = Seen(Material.WindowBackdrop, [Token("WindowBackgroundColor")]);
            var panel = Seen(Material.PanelSurface, window);
            var sidebar = Seen(Material.SidebarSurface, window);

            void Check(string what, string token, IEnumerable<Color> backgrounds, double minimum)
            {
                var worst = backgrounds.Min(under => ThemeServiceTests.Contrast(Flatten(Token(token), under), under));
                if (worst < minimum) failures.Add($"{name}: {token} on {what} {worst:F2} < {minimum}");
            }

            foreach (var text in new[] { "ForegroundColor", "ForegroundLeadColor", "MutedColor" })
            {
                Check("the window", text, window, Text);
                Check("a panel", text, panel, Text);
                Check("a panel header", text, Seen(Material.HeaderSurface, panel), Text);
                Check("the sidebar", text, sidebar, Text);
                Check("a dialog", text, Seen(Material.DialogSurface, panel.Concat(window)), Text);
                Check("a menu", text, Seen(Material.MenuSurface, panel), Text);
                Check("a card under the pointer", text, Seen(Material.CardHover, window), Text);
            }

            foreach (var key in new[] { Material.InsetSurface, Material.GroupRow, Material.RowHover, Material.RowSelected, Material.MenuHover, Material.ButtonFace, Material.InputWell })
                Check(key, "ForegroundColor", Seen(key, panel), Text);
            Check("the current sidebar page", "ForegroundColor", Seen(Material.SidebarCurrent, sidebar), Text);
            Check("the primary button", "PrimaryForegroundColor", Seen(Material.PrimaryFace, panel), Text);
            foreach (var token in new[] { "SuccessForegroundColor", "WarningForegroundColor", "ErrorForegroundColor", "InfoForegroundColor", "AccentColor" })
                Check("a panel", token, panel, Text);
            Check("a panel", "FocusRingColor", panel, NonText);

            // A field's boundary: its edge against the panel, or a hard line inside it against the panel and its own fill.
            foreach (var under in panel)
            {
                var edge = Seen(Material.InputEdge, [under]).Min(line => ThemeServiceTests.Contrast(line, under));
                var wells = Seen(Material.InputWell, [under]);
                var inner = m.Shadows[Material.InputShadow].Where(s => s.IsInset && s.Blur == 0)
                    .Select(s => wells.Min(w => Math.Min(ThemeServiceTests.Contrast(Flatten(s.Color, w), w), ThemeServiceTests.Contrast(Flatten(s.Color, w), under))))
                    .DefaultIfEmpty(0).Max();
                if (Math.Max(edge, inner) < NonText) failures.Add($"{name}: a field's boundary on a panel {Math.Max(edge, inner):F2} < {NonText}");
            }
        }

        Assert.True(failures.Count == 0, $"{style}: " + string.Join("; ", failures.Distinct()));
    }

    /// <summary>The guard gives way only where it must: in the Olympus colours every style keeps its own panel, not Modern's.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void In_the_olympus_colours_a_style_keeps_its_own_look(string style)
    {
        if (style is "Modern") return;
        var recipe = UiStyleService.Find(style)!;
        foreach (var light in new[] { false, true })
        {
            var palette = ThemeService.Palette("Olympus", light);
            var own = UiStyleService.Resolve(recipe, palette, light);
            var modern = UiStyleService.Resolve(UiStyleService.Find("Modern")!, palette, light);
            var same = Material.Brushes.Count(k => own.Brushes[k].Stops.Select(s => s.Colour).SequenceEqual(modern.Brushes[k].Stops.Select(s => s.Colour)));
            var shadows = Material.Shadows.Append(Material.PanelShadow).Count(k => own.Shadows.TryGetValue(k, out var s) && s.Count > 0);
            Assert.True(same <= Material.Brushes.Count - 4 || shadows >= 2, $"{style} ({(light ? "light" : "dark")}): only {Material.Brushes.Count - same} brushes differ from Modern");
        }
    }

    [Fact]
    public void The_glass_styles_are_the_translucent_ones() =>
        Assert.Equal(["Glass", "Deep Glass", "Crystal"], UiStyleService.All.Where(r => r.Translucent).Select(r => r.Name));

    /// <summary>Reduce transparency: every translucent style draws its window, panels, sidebar and dialogs solid, in both variants.</summary>
    [AvaloniaTheory]
    [InlineData("Glass")]
    [InlineData("Deep Glass")]
    [InlineData("Crystal")]
    public void Reduce_transparency_makes_a_translucent_style_solid(string style)
    {
        var before = UiScaleService.Settings.ReduceTransparency;
        UiScaleService.Settings.ReduceTransparency = true;
        try
        {
            foreach (var light in new[] { false, true })
            {
                var materials = UiStyleService.Resolve(UiStyleService.Find(style)!, ThemeService.Palette("Olympus", light), light);
                foreach (var key in new[] { Material.WindowBackdrop, Material.PanelSurface, Material.SidebarSurface, Material.DialogSurface })
                    Assert.All(materials.Brushes[key].Stops, s => Assert.Equal(255, s.Colour.A));
            }
        }
        finally
        {
            UiScaleService.Settings.ReduceTransparency = before;
        }
    }

    /// <summary>Crystal's backdrop is a radial glow, and it stays one after the legibility guard and as a brush.</summary>
    [AvaloniaFact]
    public void Crystal_backdrop_is_a_radial_glow()
    {
        if (UiStyleService.TransparencyReduced) return; // a Remote Desktop session draws it solid
        foreach (var light in new[] { false, true })
        {
            var backdrop = UiStyleService.Resolve(UiStyleService.Find("Crystal")!, ThemeService.Palette("Olympus", light), light)
                .Brushes[Material.WindowBackdrop];
            Assert.NotNull(backdrop.Glow);
            Assert.IsAssignableFrom<IRadialGradientBrush>(backdrop.ToBrush());
        }
    }

    /// <summary>
    ///     G2: a style never moves anything. Every control of every page has the same place and size in each style as in Modern.
    /// </summary>
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_1_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_2_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_3_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_4_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_5_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_6_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_7_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_8_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_9_of_10() => CompareWithModern();
    [AvaloniaFact] public void No_style_moves_a_control_on_any_page_part_10_of_10() => CompareWithModern();

    /// <summary>The pages of one part, in Modern and then in every other style.</summary>
    private static void CompareWithModern([CallerMemberName] string test = "")
    {
        if (UiStyleService.Options.Count < 2) return;
        using var _ = new Restore();
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        DemoDataService.Add(new DateTime(2026, 11, 6));
        ThemeService.Apply("Dark", "Olympus");
        var failures = new List<string>();
        // The report designer draws its block pictures off the UI thread and keeps them in a shared cache: drawn in the
        // background, the first Report Templates page shows grey stand-ins and later ones the cached pictures (more sheets,
        // more controls), whatever the style. Drawn on the calling thread, every pass shows the same, finished sheets.
        var synchronous = BlockPictureCache.Synchronous;
        BlockPictureCache.Synchronous = true;
        try
        {
            // Every page in Modern first, then each style over every page: a style is applied once, not once per page
            // (applying one takes about 75 ms, and there are 24 pages).
            var pages = TestParts.Of(RedesignScreenshotTests.Pages(), test);
            UiStyleService.Apply("Modern");
            var modern = new List<List<string>>();
            foreach (var (_, page) in pages)
            {
                // Once to load the unit and site photos (decoded in the background): every style then shows the same, cached photos.
                Layout(page());
                for (var wait = 0; wait < 250 && PhotoLoader.InFlight > 0; wait++) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(20); }
                modern.Add(Layout(page()));
            }

            foreach (var style in UiStyleService.Options.Skip(1))
            {
                UiStyleService.Apply(style);
                for (var i = 0; i < pages.Count; i++)
                {
                    var (name, page) = pages[i];
                    var styled = Layout(page());
                    if (styled.Count != modern[i].Count)
                    {
                        failures.Add($"{style} · {name}: {styled.Count} controls, Modern has {modern[i].Count}");
                        continue;
                    }

                    var moved = modern[i].Zip(styled).Where(p => p.First != p.Second).Take(3).Select(p => $"{p.First} → {p.Second}").ToList();
                    if (moved.Count > 0) failures.Add($"{style} · {name}: {string.Join(" | ", moved)}");
                }
            }
        }
        finally
        {
            BlockPictureCache.Synchronous = synchronous;
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

        static List<string> Layout(Control content)
        {
            var window = new Window { Width = 1920, Height = 1080, Content = content };
            window.Show();
            HeadlessSettle.Window(window, () => PinClock(window));
            PinClock(window);
            Dispatcher.UIThread.RunJobs();
            var layout = window.GetVisualDescendants().OfType<Control>()
                .Select(c =>
                {
                    var at = c.TranslatePoint(default, window) ?? default;
                    return FormattableString.Invariant($"{c.GetType().Name} {at.X:F1},{at.Y:F1} {c.Bounds.Width:F1}x{c.Bounds.Height:F1}");
                })
                .ToList();
            window.Close();
            return layout;
        }

        // The Dashboard's "Last updated <date and time>" hint and the header's clock are the wall clock: a minute turning between the Modern pass and a
        // style's pass (9:09 to 9:10) changes the text's width by a few pixels, which is not a style moving anything.
        static void PinClock(Window window)
        {
            foreach (var dashboard in window.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<Olympus_2.ViewModels.DashboardViewModel>().Distinct())
                dashboard.LastUpdated = "Last updated 1/1/2026 12:00 AM";
            foreach (var home in window.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<Olympus_2.ViewModels.HomeViewModel>().Distinct())
                (home.Clock.DateText, home.Clock.TimeText) = ("Thu Jan 1", "12:00 AM");
        }
    }

    /// <summary>
    ///     The materials reach the controls ShadUI draws: a style's own values are on the rendered button, text box, card
    ///     and dialog, not only in the resources (a style that loses to ShadUI's template would pass every other test).
    /// </summary>
    [AvaloniaFact]
    public void Materials_reach_the_controls_shadui_draws()
    {
        using var _ = new Restore();
        ThemeService.Apply("Dark", "Olympus");
        UiStyleService.Apply("High Contrast");
        var outline = new Button { Classes = { "Outline" }, Content = "Outline" };
        var icon = new Button { Classes = { "Outline", "Icon" }, Content = "i" };
        var box = new TextBox { Text = "text" };
        var card = new ShadUI.Card { Content = "card" };
        var manager = new ShadUI.DialogManager();
        var host = new ShadUI.DialogHost { Manager = manager };
        var window = new Window
        {
            Width = 900, Height = 600,
            Content = new Grid { Children = { new StackPanel { Children = { outline, icon, box, card } }, host } }
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            string Material_(string key) => Brush(outline, key);
            static string Of(IBrush? brush) => brush switch
            {
                ISolidColorBrush solid => solid.Color.ToString(),
                IGradientBrush gradient => string.Join(",", gradient.GradientStops.Select(s => s.Color)),
                _ => "null"
            };
            T Part<T>(Control owner, string name) where T : Control =>
                owner.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

            Assert.Equal(Material_(Material.ButtonFace), Of(Part<Border>(outline, "BaseBackground").Background));
            Assert.Equal(Material_(Material.ButtonEdge), Of(outline.BorderBrush));
            Assert.NotEqual(default, Part<Border>(outline, "BaseBackground").BoxShadow);
            // "Outline Icon" stays ShadUI's icon button: its face is not the outline button's material.
            Assert.NotEqual(Material_(Material.ButtonFace), Of(Part<Border>(icon, "BaseBackground").Background));
            Assert.Equal(Material_(Material.InputWell), Of(Part<Border>(box, "Border").Background));
            Assert.NotEqual(default, Part<Border>(box, "Border").BoxShadow);
            Assert.Equal(Material_(Material.PanelSurface), Of(card.Background));
            Assert.Equal(Material_(Material.PanelEdge), Of(card.BorderBrush));

            manager.CreateDialog("Title", "Message").WithPrimaryButton("OK", () => { }).Show();
            Dispatcher.UIThread.RunJobs();
            var dialog = Part<Border>(host, "DialogContent");
            Assert.Equal(Material_(Material.DialogSurface), Of(dialog.Background));
            Assert.Equal(Material_(Material.PanelEdge), Of(dialog.BorderBrush));
        }
        finally
        {
            window.Close();
        }
    }

    private static Color Colour(Control probe, string key) => Assert.IsAssignableFrom<ISolidColorBrush>(Find(probe, key)).Color;

    private static string Brush(Control probe, string key) => Find(probe, key) switch
    {
        ISolidColorBrush solid => solid.Color.ToString(),
        IGradientBrush gradient => string.Join(",", gradient.GradientStops.Select(s => s.Color)),
        var other => other?.ToString() ?? "null"
    };

    private static object? Find(Control probe, string key)
    {
        Assert.True(probe.TryFindResource(key, probe.ActualThemeVariant, out var value), $"{key} not found");
        return value;
    }
}
