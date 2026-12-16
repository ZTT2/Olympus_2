using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;

namespace Olympus_2.Services.UiStyles;

/// <summary>A style's materials for one palette, with every colour worked out.</summary>
public sealed class ResolvedMaterials
{
    public Dictionary<string, Fill> Brushes { get; } = new();
    public Dictionary<string, IReadOnlyList<BoxShadow>> Shadows { get; } = new();
    public Dictionary<string, double> Radii { get; } = new();
}

/// <summary>
///     Keeps a style readable in every palette. A recipe is written once for all colour families, and some families
///     have little room between their text and their surfaces; where a recipe's surface would take text, a status
///     colour or a field's boundary below the WCAG contrast that Modern gives it, the surface is moved back toward
///     Modern's own colour, only as far as needed. A style may change how things look, never whether they can be read.
/// </summary>
public static class Legibility
{
    public const double Text = 4.5;       // WCAG 1.4.3 AA, normal text
    public const double NonText = 3.0;    // WCAG 1.4.11, control boundaries and focus rings

    private static readonly string[] TextTokens = ["ForegroundColor", "ForegroundLeadColor", "MutedColor"];
    private static readonly string[] OnPanelTokens =
        ["SuccessForegroundColor", "WarningForegroundColor", "ErrorForegroundColor", "InfoForegroundColor", "AccentColor"];

    /// <summary>Surfaces that carry only body text (rows, wells, button faces).</summary>
    internal static readonly string[] BodyTextSurfaces =
    [
        Material.InsetSurface, Material.GroupRow, Material.RowHover, Material.RowSelected, Material.MenuHover,
        Material.ButtonFace, Material.InputWell
    ];

    private static readonly double[] Steps = [0, 0.25, 0.5, 0.75, 1];

    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte Channel(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(Channel(a.A, b.A), Channel(a.R, b.R), Channel(a.G, b.G), Channel(a.B, b.B));
    }

    /// <summary>A colour with alpha as it is seen over an opaque one.</summary>
    public static Color Over(Color top, Color under)
    {
        var a = top.A / 255.0;
        byte Blend(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Blend(top.R, under.R), Blend(top.G, under.G), Blend(top.B, under.B));
    }

    /// <summary>WCAG relative luminance (alpha ignored).</summary>
    public static double Luminance(Color c)
    {
        static double Linear(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    /// <summary>WCAG contrast ratio of two opaque colours.</summary>
    public static double Contrast(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The window as text meets it: the backdrop over the plain window colour.</summary>
    public static List<Color> Window(ResolvedMaterials m, Func<string, Color> palette) =>
        m.Brushes[Material.WindowBackdrop].Over([palette("WindowBackgroundColor")]).ToList();

    /// <summary>A panel as text meets it: its surface over each colour of the window.</summary>
    public static List<Color> Panel(ResolvedMaterials m, Func<string, Color> palette) =>
        m.Brushes[Material.PanelSurface].Over(Window(m, palette)).ToList();

    /// <summary>
    ///     How well a field's boundary shows on a panel: its edge against the panel, or a hard line drawn inside it
    ///     (an underline, an inner edge) against both the panel and the field's own fill. The best of them counts.
    /// </summary>
    public static double FieldBoundary(ResolvedMaterials m, Color panel)
    {
        var well = m.Brushes[Material.InputWell].Over([panel]).ToList();
        var edge = m.Brushes[Material.InputEdge].Over([panel]).Min(line => Contrast(line, panel));
        var inner = m.Shadows[Material.InputShadow].Where(s => s.IsInset && s.Blur == 0)
            .Select(s => well.Min(w => Math.Min(Contrast(Over(s.Color, w), w), Contrast(Over(s.Color, w), panel))))
            .DefaultIfEmpty(0).Max();
        return Math.Max(edge, inner);
    }

    /// <summary>Moves surfaces back toward <paramref name="modern" /> where the palette leaves text or a boundary too little contrast.</summary>
    public static void Guard(ResolvedMaterials m, ResolvedMaterials modern, Func<string, Color> palette)
    {
        var texts = TextTokens.Select(palette).ToArray();
        var body = new[] { palette("ForegroundColor") };

        Settle(Material.WindowBackdrop, [palette("WindowBackgroundColor")], texts, Text);
        var window = Window(m, palette);
        Settle(Material.PanelSurface, window, texts.Concat(OnPanelTokens.Select(palette)).ToArray(), Text);
        Settle(Material.PanelSurface, window, [palette("FocusRingColor")], NonText);

        // A field's boundary, before anything that sits on a panel is settled: first the field's own fill and edge go
        // back toward Modern's; then, if the panel is what leaves the boundary no room, the panel.
        foreach (var key in new[] { Material.InputWell, Material.InputEdge, Material.PanelSurface })
        {
            if (Panel(m, palette).All(under => FieldBoundary(m, under) >= NonText)) break;
            var start = m.Brushes[key];
            foreach (var t in Steps)
            {
                m.Brushes[key] = Toward(start, modern.Brushes[key], t);
                if (Panel(m, palette).All(under => FieldBoundary(m, under) >= NonText)) break;
            }
        }

        var panel = Panel(m, palette);
        Settle(Material.HeaderSurface, panel, texts, Text);
        Settle(Material.SidebarSurface, window, texts, Text);
        Settle(Material.SidebarCurrent, m.Brushes[Material.SidebarSurface].Over(window).ToList(), body, Text);
        Settle(Material.DialogSurface, panel.Concat(window).ToList(), texts, Text);
        Settle(Material.MenuSurface, panel, texts, Text);
        Settle(Material.CardHover, window, texts, Text);
        foreach (var key in BodyTextSurfaces) Settle(key, panel, body, Text);
        Settle(Material.PrimaryFace, panel, [palette("PrimaryForegroundColor")], Text);

        void Settle(string key, IReadOnlyCollection<Color> under, Color[] foregrounds, double minimum)
        {
            var start = m.Brushes[key];
            foreach (var t in Steps)
            {
                var fill = Toward(start, modern.Brushes[key], t);
                m.Brushes[key] = fill;
                if (fill.Over(under).All(surface => foregrounds.All(f => Contrast(Over(f, surface), surface) >= minimum))) return;
            }
        }
    }

    /// <summary>A fill moved toward a reference: every stop blended to the reference's colour at the same place.</summary>
    private static Fill Toward(Fill fill, Fill reference, double t)
    {
        if (t <= 0) return fill;
        Color At(double offset) => reference.Stops.OrderBy(s => Math.Abs(s.Offset - offset)).First().Colour;
        return fill with { Stops = fill.Stops.Select(s => (s.Offset, Lerp(s.Colour, At(s.Offset), t))).ToList() };
    }
}
