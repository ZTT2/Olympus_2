using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>Colour coding (item 9): the shades, their WCAG AA contrast in every colour family, the scopes and the level classes.</summary>
public class ColourCodingTests
{
    private const double Text = 4.5;
    private const double NonText = 3.0;

    public static TheoryData<string, bool> Families()
    {
        var data = new TheoryData<string, bool>();
        foreach (var family in new[] { "Olympus", "Aurora", "Neutral", "Nord", "Synthwave" })
        {
            data.Add(family, true);
            data.Add(family, false);
        }

        data.Add("Reading Room", false);
        return data;
    }

    [Fact]
    public void Hsl_matches_the_design_pages_rounding()
    {
        // hsl(173, 75 %, 31 %) and hsl(173, 70 %, 93 %): the Work section's strong and tint in light mode on the design page.
        Recalc(173, 75, 31);
        Recalc(173, 70, 93);
        Assert.Equal(Colors.White, ColourCodingService.Hsl(0, 0, 100));
        Assert.Equal(Color.FromRgb(255, 0, 0), ColourCodingService.Hsl(360, 100, 50));
    }

    private static Color Recalc(double h, double s, double l)
    {
        // The design page's formula, written out again, so a change to Hsl is caught.
        s /= 100; l /= 100;
        var a = s * Math.Min(l, 1 - l);
        double K(int n) => (n + h / 30) % 12;
        double F(int n) => l - a * Math.Max(-1, Math.Min(K(n) - 3, Math.Min(9 - K(n), 1)));
        byte To(double x) => (byte)Math.Round(x * 255, MidpointRounding.AwayFromZero);
        var expected = Color.FromRgb(To(F(0)), To(F(8)), To(F(4)));
        Assert.Equal(expected, ColourCodingService.Hsl(h, s * 100, l * 100));
        return expected;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Families))]
    public void Every_hue_meets_wcag_aa_on_the_familys_surfaces(string family, bool light)
    {
        var palette = ThemeService.Palette(family, light);
        Color Surface(string key) { var c = palette(key); return Color.FromRgb(c.R, c.G, c.B); }
        var card = Surface("CardBackgroundColor");
        var sidebar = Surface("SidebarBackgroundColor");
        var failures = new List<string>();
        void Check(string what, Color fg, Color bg, double min)
        {
            var r = ColourCodingService.Ratio(fg, bg);
            if (r < min) failures.Add($"{what}: {r:F2} < {min}");
        }

        foreach (var translucent in new[] { false, true })
        foreach (var (key, s) in ColourCodingService.AllShades(family, light, translucent))
        {
            Check(key + " ink on tint", s.Ink, s.Tint, Text);
            Check(key + " ink on card", s.Ink, card, Text);
            Check(key + " strong on card", s.Strong, card, NonText);
            Check(key + " strong on sidebar", s.Strong, sidebar, NonText);
            if (key.StartsWith("Section")) Check(key + " label on sidebar", s.Label, sidebar, Text);
            if (key.StartsWith("Modality")) continue;
            Check(key + " header text on deep", s.HeaderForeground, s.Deep, Text);
            Check(key + " header text on deep2", s.HeaderForeground, s.Deep2, Text);
        }

        // Status-rich surfaces (Balanced, Bold): solid pills and filled tiles use the family's own status tokens.
        foreach (var (fill, text) in new[] { ("ResultPassColor", "ResultPassForegroundColor"), ("ResultWarningColor", "ResultWarningForegroundColor"),
                     ("ResultFailColor", "ResultFailForegroundColor"), ("ResultPendingColor", "ResultPendingForegroundColor"),
                     ("InfoForegroundColor", "CardBackgroundColor") })
            Check($"{text} on {fill}", Surface(text), Surface(fill), Text);
        foreach (var status in new[] { "Success", "Warning", "Error", "Info" })
            Check($"{status} tile text", Surface(status + "ForegroundColor"), Surface(status + "BackgroundColor"), Text);

        Assert.True(failures.Count == 0, $"{family} {(light ? "light" : "dark")}: " + string.Join("; ", failures));
    }

    [Fact]
    public void Pages_of_one_section_are_told_apart_and_every_route_has_a_hue()
    {
        foreach (var section in ColourCodingService.Pages.GroupBy(p => p.Section))
        {
            var offsets = section.Select(p => p.Offset).Order().ToList();
            Assert.Equal(offsets.Count, offsets.Distinct().Count());
        }

        var em = ColourCodingService.FindPage("EquipmentManager")!;
        var qc = ColourCodingService.FindPage("QualityControl")!;
        Assert.True(Math.Abs(em.Offset - qc.Offset) >= 12, "Equipment Manager and QC need clearly different shades");
        // Every page route but the sign-in screens and the shell: a page left out gets no header colours, icon chip or
        // sidebar highlight (Messages had dark text on the dark header bar).
        foreach (var page in Enum.GetValues<ApplicationPageNames>()
                     .Where(p => p is not ApplicationPageNames.Login and not ApplicationPageNames.Home and not ApplicationPageNames.UnlockDatabase))
            Assert.True(ColourCodingService.FindPage(page.ToString()) is not null, $"{page} has no page hue in ColourCodingService.Pages");
    }

    [Theory]
    [InlineData("CT", "CT")]
    [InlineData("MRI", "MR")]
    [InlineData("Mammography (Room)", "MG")]
    [InlineData("Mammography", "MG")]
    [InlineData("X-Ray (Portable)", "DX")]
    [InlineData("Fluoroscopy (C-Arm)", "RF")]
    [InlineData("Nuclear Medicine (PET)", "NM")]
    [InlineData("Ultrasound", "US")]
    [InlineData("Dental (CBCT)", "DEN")]
    [InlineData("Bone Densitometry (DEXA)", "BMD")]
    [InlineData("mr", "MR")]
    public void Modalities_map_to_their_tag(string modality, string code) =>
        Assert.Equal(code, ColourCodingService.FindModality(modality)!.Code);

    [Fact]
    public void Unknown_modality_and_level_fall_back()
    {
        Assert.Null(ColourCodingService.FindModality("Laser"));
        Assert.Null(ColourCodingService.FindModality(""));
        Assert.Equal(ColourCodingLevel.Balanced, ColourCodingService.Parse(null));
        Assert.Equal(ColourCodingLevel.Balanced, ColourCodingService.Parse("Loud"));
        Assert.Equal(ColourCodingLevel.Bold, ColourCodingService.Parse(" bold "));
        Assert.Empty(ColourCodingService.ClassesFor(ColourCodingLevel.Off));
        Assert.Contains("ccRich", ColourCodingService.ClassesFor(ColourCodingLevel.Balanced));
    }

    [AvaloniaFact]
    public void Every_motif_parses()
    {
        foreach (var name in ColourCodingService.Motifs.Keys)
            Assert.True(ColourCodingService.Motif(name).Bounds.Width > 50, name);
    }

    [AvaloniaFact]
    public void The_level_puts_its_classes_on_windows_and_a_page_scope_follows_the_theme()
    {
        var before = ColourCodingService.Level;
        var border = new Border();
        Olympus_2.Controls.ColourCoding.SetPage(border, "EquipmentManager");
        var window = new Window { Content = border };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            ColourCodingService.Apply(ColourCodingLevel.Bold);
            Assert.Contains("ccBold", window.Classes);
            ColourCodingService.Apply(ColourCodingLevel.Off);
            Assert.DoesNotContain("ccOn", window.Classes);

            ThemeService.Apply("Light", "Olympus");
            Dispatcher.UIThread.RunJobs();
            Assert.True(border.TryFindResource("PageHueInkColor", window.ActualThemeVariant, out var lightInk));
            ThemeService.Apply("Dark", "Olympus");
            Dispatcher.UIThread.RunJobs();
            Assert.True(border.TryFindResource("PageHueInkColor", window.ActualThemeVariant, out var darkInk));
            Assert.NotEqual(((ISolidColorBrush)lightInk!).Color, ((ISolidColorBrush)darkInk!).Color);

            // A new family bends the hues in place: the scope already in the tree shows them.
            ThemeService.Apply("Dark", "Neutral");
            Dispatcher.UIThread.RunJobs();
            Assert.True(border.TryFindResource("PageHueInkColor", window.ActualThemeVariant, out var neutralInk));
            Assert.NotEqual(((ISolidColorBrush)darkInk!).Color, ((ISolidColorBrush)neutralInk!).Color);
        }
        finally
        {
            window.Close();
            ColourCodingService.Apply(before);
            ThemeService.Apply("Dark", "Olympus");
        }
    }

    /// <summary>Runs a test at a colour coding level, and puts the level back when disposed.</summary>
    internal static IDisposable At(ColourCodingLevel level)
    {
        var before = ColourCodingService.Level;
        ColourCodingService.Apply(level);
        return new Restore(() => ColourCodingService.Apply(before));
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    [AvaloniaTheory]
    [InlineData("Ok", "ResultPassColor", "ResultPassForegroundColor")]
    [InlineData("Warn", "ResultWarningColor", "ResultWarningForegroundColor")]
    [InlineData("Bad", "ResultFailColor", "ResultFailForegroundColor")]
    [InlineData("Info", "InfoForegroundColor", "CardBackgroundColor")]
    public void Balanced_draws_status_pills_solid_and_Off_keeps_them_soft(string tone, string fill, string text)
    {
        var label = new TextBlock { Text = "Word" };
        var pill = new Border { Classes = { "Pill", tone }, Child = label };
        var window = new Window { Content = pill };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Color Token(string key)
        {
            Assert.True(pill.TryFindResource(key, pill.ActualThemeVariant, out var v));
            return ((ISolidColorBrush)v!).Color;
        }

        try
        {
            using (At(ColourCodingLevel.Balanced))
            {
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(Token(fill), ((ISolidColorBrush)pill.Background!).Color);
                Assert.Equal(Token(text), ((ISolidColorBrush)label.Foreground!).Color);
            }

            using (At(ColourCodingLevel.Off))
            {
                Dispatcher.UIThread.RunJobs();
                Assert.NotEqual(Token(fill), ((ISolidColorBrush)pill.Background!).Color);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_neutral_pill_stays_soft_at_balanced()
    {
        var label = new TextBlock { Text = "Word" };
        var pill = new Border { Classes = { "Pill", "Neutral" }, Child = label };
        var window = new Window { Content = pill };
        window.Show();
        try
        {
            using (At(ColourCodingLevel.Balanced))
            {
                Dispatcher.UIThread.RunJobs();
                Assert.True(pill.TryFindResource("SurfaceRaisedColor", pill.ActualThemeVariant, out var soft));
                Assert.Equal(((ISolidColorBrush)soft!).Color, ((ISolidColorBrush)pill.Background!).Color);
            }
        }
        finally
        {
            window.Close();
        }
    }
    [AvaloniaFact]
    public void Modality_tag_shows_the_code_in_its_hue_and_hides_for_an_unknown_modality()
    {
        var tag = new Olympus_2.Controls.ModalityTag { Modality = "Mammography (Room)" };
        var window = new Window { Content = tag };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            using var balanced = At(ColourCodingLevel.Balanced);
            Dispatcher.UIThread.RunJobs();
            Assert.True(tag.IsVisible);
            Assert.Equal("MG", ((TextBlock)tag.Child!).Text);
            Assert.True(tag.TryFindResource("ModalityHueColor", tag.ActualThemeVariant, out var edge));
            Assert.Equal(((ISolidColorBrush)edge!).Color, ((ISolidColorBrush)tag.BorderBrush!).Color);
            tag.Modality = "Laser";
            Assert.False(tag.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
