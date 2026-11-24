using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>WCAG 2.1 contrast of the theme's text, status and control-edge colours on the surfaces they sit on.</summary>
public class ThemeContrastTests
{
    private const double Text = 4.5;      // normal text (WCAG 1.4.3 AA)
    private const double NonText = 3.0;   // control edges and focus rings (WCAG 1.4.11)

    private static readonly string[] TextColours = ["ForegroundColor", "ForegroundLeadColor", "MutedColor"];
    private static readonly string[] Surfaces = ["CardBackgroundColor", "SurfaceRaisedColor", "SidebarBackgroundColor", "WindowBackgroundColor"];
    private static readonly string[] Statuses = ["Success", "Warning", "Error", "Info"];

    /// <summary>A colour with alpha seen over an opaque background.</summary>
    private static Color Over(Color top, Color under)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("Aurora Dark")]
    [InlineData("Aurora Light")]
    [InlineData("Neutral Dark")]
    [InlineData("Neutral Light")]
    [InlineData("Nord Dark")]
    [InlineData("Nord Light")]
    [InlineData("Reading Room Dark")]
    [InlineData("Synthwave Dark")]
    [InlineData("Synthwave Light")]
    public void Text_status_and_control_edges_meet_wcag_contrast(string name)
    {
        var theme = ThemeService.Find(name)!;
        var resources = ThemeService.Build(Application.Current!, theme, theme.IsLight ? ThemeVariant.Light : ThemeVariant.Dark);
        Color Of(string key) => ((ISolidColorBrush)resources[key]!).Color;

        var failures = new List<string>();
        void Check(string foreground, string background, double minimum)
        {
            var under = Of(background);
            var ratio = ThemeServiceTests.Contrast(Over(Of(foreground), under), under);
            if (ratio < minimum) failures.Add($"{foreground} on {background}: {ratio:F2} < {minimum}");
        }

        foreach (var text in TextColours)
        foreach (var surface in Surfaces)
            Check(text, surface, Text);

        Check("PrimaryForegroundColor", "PrimaryColor", Text);
        foreach (var status in Statuses)
        {
            Check($"{status}ForegroundColor", "CardBackgroundColor", Text);
            Check($"{status}ForegroundColor", $"{status}BackgroundColor", Text);
        }

        Check("AccentColor", "CardBackgroundColor", Text);
        Check("ForegroundColor", "AccentColor20", Text);
        // Destructive buttons and menu items: error-coloured text on the card and on their hover fill
        Check("DestructiveColor", "CardBackgroundColor", Text);
        Check("DestructiveColor", "ErrorBackgroundColor", Text);

        foreach (var edge in new[] { "InputBorderColor", "FocusRingColor" })
        {
            Check(edge, "CardBackgroundColor", NonText);
            Check(edge, "WindowBackgroundColor", NonText);
        }

        Assert.True(failures.Count == 0, $"{name}: " + string.Join("; ", failures));
    }
}
