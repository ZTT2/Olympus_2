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
/// targets; added after the Density overlay so it wins) and window classes for the styles in <c>Styles/Accessibility.axaml</c>.
/// Field mode (SET.18) asks for larger targets too: <see cref="FieldModeLargeTargets"/>.
/// </summary>
public static class AccessibilityService
{
    public const string ReduceMotionClass = "a11yReduceMotion";
    public const string LargeTargetsClass = "a11yLargeTargets";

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

    /// <summary>The window classes for the options in force (tests).</summary>
    internal static List<string> ClassesFor(AccessibilityOptions options, bool largeTargets)
    {
        var classes = new List<string>();
        if (options.ReduceMotion) classes.Add(ReduceMotionClass);
        if (largeTargets) classes.Add(LargeTargetsClass);
        return classes;
    }

    /// <summary>Puts the overlay back on top (after the Density changed its own) and the window classes in place.</summary>
    public static void Refresh()
    {
        WindowClasses.Set("a11y", ClassesFor(Current, LargeTargets));
        if (Application.Current is not { } app) return;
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
