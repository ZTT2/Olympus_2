using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Olympus_2.Services;

/// <summary>
///     Widths for a list's fixed columns from what they hold (the Site Workspace lists, SWS-08: one width per column for the
///     whole list, no shared size scope): the text in the app's font at the type-ramp size the cell draws it at, plus the chrome
///     of a status pill or an outline button, read from the theme tokens. Returns 0 when no application is running (view-model
///     tests), so the caller keeps its design width.
/// </summary>
public static class ListColumnFit
{
    /// <summary>The width of <paramref name="text" /> at the font size resource <paramref name="sizeKey" />.</summary>
    public static double Text(string? text, string sizeKey = "FontSizeBody", FontWeight weight = FontWeight.SemiBold)
    {
        if (string.IsNullOrEmpty(text) || Application.Current is null) return 0;
        try
        {
            using var layout = new TextLayout(text, new Typeface(FontFamily.Default, FontStyle.Normal, weight), Number(sizeKey, 14), null);
            return Math.Ceiling(layout.WidthIncludingTrailingWhitespace);
        }
        catch (InvalidOperationException)
        {
            return 0; // no font manager (a test without the headless platform)
        }
    }

    /// <summary>A status pill (controls:StatusBadge): its text, its icon and the pill's padding.</summary>
    public static double Badge(string? text)
    {
        var words = Text(text, "FontSizeSmall", FontWeight.Medium);
        if (words == 0) return 0;
        var padding = Resource<Thickness>("BadgePadding");
        return words + Number("BadgeIconSize", 12) + Number("SpaceXs", 4) + padding.Left + padding.Right;
    }

    /// <summary>A row of outline buttons side by side (ShadUI's button padding is SpaceLg each side, plus its 1 px edge).</summary>
    public static double Buttons(IEnumerable<string> labels)
    {
        var list = labels.ToList();
        if (list.Count == 0) return 0;
        var widths = list.Select(l => Text(l, "FontSizeBody", FontWeight.Medium)).ToList();
        if (widths.Any(w => w == 0)) return 0;
        return widths.Sum(w => w + 2 * Number("SpaceLg", 16) + 2) + (list.Count - 1) * Number("SpaceXs", 4);
    }

    /// <summary>A number token; <paramref name="fallback" /> when it is missing.</summary>
    public static double Number(string key, double fallback) => Resource(key) is double d ? d : fallback;

    private static T Resource<T>(string key) where T : struct => Resource(key) is T value ? value : default;

    private static object? Resource(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value : null;
}
