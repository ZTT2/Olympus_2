using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Services;

/// <summary>
///     Applies the Density (Settings › Appearance › Density): Comfortable is the layout as designed; Compact makes
///     rows lower and paddings smaller, so more fits on a small screen. It changes these size tokens and nothing else:
///     text size is the Text size setting, and how things are drawn is the Style.
/// </summary>
public static class UiDensityService
{
    public const string Comfortable = "Comfortable";
    public const string Compact = "Compact";

    /// <summary>Compact's value for each size token it changes (reference canvas px); every other token is as in Styles/Theme.axaml.</summary>
    internal static readonly IReadOnlyDictionary<string, object> CompactTokens = new Dictionary<string, object>
    {
        ["RowHeight"] = 44d,
        ["RowHeightTall"] = 60d,
        ["InputMinHeight"] = 38d,
        ["PanelGap"] = 16d,
        ["SectionSpacing"] = 16d,
        ["DetailPaneMargin"] = new Thickness(16, 0, 0, 0),
        ["PagePadding"] = new Thickness(20),
        ["PanelPadding"] = new Thickness(20),
        ["PanelHeaderPadding"] = new Thickness(14, 6),
        ["SectionPadding"] = new Thickness(14, 8),
        ["SectionBodyPadding"] = new Thickness(18),
        ["SectionHeaderPadding"] = new Thickness(20, 9),
        ["HeaderPadding"] = new Thickness(14, 8),
        ["ScreenPadding"] = new Thickness(24, 16),
        ["ScreenHeaderPadding"] = new Thickness(24, 12),
        ["ListRowPadding"] = new Thickness(20, 9),
        ["ListRowMargin"] = new Thickness(0, 3),
        ["StackGap"] = new Thickness(0, 12, 0, 0),
        ["SectionGap"] = new Thickness(0, 0, 0, 12),
        ["CardPadding"] = new Thickness(10)
    };

    private static ResourceDictionary? _overlay;

    public static IReadOnlyList<string> Options { get; } = [Comfortable, Compact];

    public static string Current { get; private set; } = Comfortable;

    /// <summary>Unknown or missing values fall back to Comfortable.</summary>
    public static string Normalize(string? density) =>
        Options.FirstOrDefault(o => string.Equals(o, density?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Comfortable;

    /// <summary>Switches the running app to a density (does not save it). Call on the UI thread.</summary>
    public static void Apply(string? density)
    {
        Current = Normalize(density);
        if (Application.Current is not { } app) return;
        var merged = app.Resources.MergedDictionaries;
        if (_overlay is not null) merged.Remove(_overlay);
        _overlay = null;
        if (Current != Compact) return;
        _overlay = new ResourceDictionary();
        foreach (var (key, value) in CompactTokens) _overlay[key] = value;
        merged.Add(_overlay);
    }
}
