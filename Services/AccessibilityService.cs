using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Services;

/// <summary>Settings › Accessibility (SET.07), kept per computer in <c>display-settings.json</c>.</summary>
public sealed class AccessibilityOptions
{
    /// <summary>No fades or slides (control transitions off) and the Dashboard's chart carousel starts paused.</summary>
    public bool ReduceMotion { get; set; }

    /// <summary>A 4 px keyboard focus ring instead of 2 px.</summary>
    public bool ThickFocusRing { get; set; }

    /// <summary>The icon beside a status pill's word (on as designed; off shows the word alone).</summary>
    public bool StatusIcons { get; set; } = true;

    /// <summary>Taller buttons, inputs, check boxes and rows, for touch or a less steady hand.</summary>
    public bool LargeTargets { get; set; }

    public AccessibilityOptions Copy() => (AccessibilityOptions)MemberwiseClone();

    public bool SameAs(AccessibilityOptions other) =>
        ReduceMotion == other.ReduceMotion && ThickFocusRing == other.ThickFocusRing && StatusIcons == other.StatusIcons
        && LargeTargets == other.LargeTargets;
}

/// <summary>
/// Applies Settings › Accessibility (SET.07): size tokens in a resource overlay (focus ring, the status pill icon switch, larger
/// targets; added after the Density overlay so it wins) and, while an option is on, its style file in the app's styles
/// (<c>Styles/ReduceMotion.axaml</c>, <c>Styles/LargeTargets.axaml</c>). The style files use plain type selectors: a selector under a
/// window class keeps an activator on the window for every control it matches, and those held every closed view alive.
/// Field mode (SET.18) asks for larger targets too: <see cref="FieldModeLargeTargets"/>.
/// </summary>
public static class AccessibilityService
{
    public const string ReduceMotionStyles = "avares://Olympus.Look/Styles/ReduceMotion.axaml";
    public const string LargeTargetsStyles = "avares://Olympus.Look/Styles/LargeTargets.axaml";

    private static readonly Dictionary<string, Avalonia.Markup.Xaml.Styling.StyleInclude> Added = new(System.StringComparer.Ordinal);

    /// <summary>Larger targets in place of the Density's own sizes: least height of inputs, toolbar controls and rows.</summary>
    internal static readonly IReadOnlyDictionary<string, object> LargeTokens = new Dictionary<string, object>
    {
        ["InputMinHeight"] = 52d,
        ["ToolbarControlHeight"] = 48d,
        ["RowHeight"] = 60d,
        ["RowHeightTall"] = 72d
    };

    private static ResourceDictionary? _overlay;

    /// <summary>The options in force.</summary>
    public static AccessibilityOptions Current { get; private set; } = new();

    /// <summary>Field mode is on: larger targets whatever the Accessibility choice (SET.18).</summary>
    public static bool FieldModeLargeTargets { get; private set; }

    /// <summary>Larger targets are in force (Accessibility or field mode).</summary>
    public static bool LargeTargets => Current.LargeTargets || FieldModeLargeTargets;

    /// <summary>Switches the running app to <paramref name="options"/> (does not save them). Call on the UI thread.</summary>
    public static void Apply(AccessibilityOptions? options)
    {
        Current = (options ?? new AccessibilityOptions()).Copy();
        Refresh();
    }

    /// <summary>Field mode turns larger targets on or off (SET.18).</summary>
    public static void SetFieldMode(bool on)
    {
        FieldModeLargeTargets = on;
        Refresh();
    }

    /// <summary>The overlay's tokens for the options in force (tests).</summary>
    internal static Dictionary<string, object> TokensFor(AccessibilityOptions options, bool largeTargets)
    {
        var tokens = new Dictionary<string, object>();
        if (options.ThickFocusRing)
        {
            tokens["FocusRingThickness"] = new Thickness(4);
            tokens["FocusRingMargin"] = new Thickness(-6);
        }
        if (!options.StatusIcons) tokens["StatusPillIconsVisible"] = false;
        if (largeTargets)
            foreach (var (key, value) in LargeTokens) tokens[key] = value;
        return tokens;
    }

    /// <summary>The style files for the options in force (tests).</summary>
    internal static List<string> StylesFor(AccessibilityOptions options, bool largeTargets)
    {
        var styles = new List<string>();
        if (options.ReduceMotion) styles.Add(ReduceMotionStyles);
        if (largeTargets) styles.Add(LargeTargetsStyles);
        return styles;
    }

    /// <summary>Puts the overlay back on top (after the Density changed its own) and the style files of the options in force in place.</summary>
    public static void Refresh()
    {
        if (Application.Current is not { } app) return;
        var wanted = StylesFor(Current, LargeTargets);
        foreach (var source in new List<string>(Added.Keys))
            if (!wanted.Contains(source))
            {
                app.Styles.Remove(Added[source]);
                Added.Remove(source);
            }
        foreach (var source in wanted)
            if (!Added.ContainsKey(source))
            {
                var include = new Avalonia.Markup.Xaml.Styling.StyleInclude(new System.Uri("avares://Olympus_2/")) { Source = new System.Uri(source) };
                app.Styles.Add(include);
                Added[source] = include;
            }
        var merged = app.Resources.MergedDictionaries;
        if (_overlay is not null) merged.Remove(_overlay);
        _overlay = null;
        var tokens = TokensFor(Current, LargeTargets);
        if (tokens.Count == 0) return;
        _overlay = new ResourceDictionary();
        foreach (var (key, value) in tokens) _overlay[key] = value;
        merged.Add(_overlay);
    }
}
