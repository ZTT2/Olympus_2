using System;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A colour family's card on Settings › Appearance: its name and a small swatch of its colours.</summary>
public partial class ColourSwatch : ObservableObject
{
    public ColourSwatch(string name, IBrush background, IBrush surface, IBrush accent, bool selected)
    {
        Name = name;
        Background = background;
        Surface = surface;
        Accent = accent;
        _isSelected = selected;
    }

    public string Name { get; }
    public IBrush Background { get; }
    public IBrush Surface { get; }
    public IBrush Accent { get; }

    /// <summary>The family in use; its card is outlined with the accent.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>Body text against a card in this family (SET-05): "AAA 13.2:1", "AA 4.8:1" or "Low 3.9:1"; null when unknown.</summary>
    public string? ContrastText { get; private init; }

    /// <summary>The contrast pill's tone: Ok at 7:1 or more, Warn at 4.5:1 (AA, little to spare), Bad below.</summary>
    public string ContrastTone { get; private init; } = "Neutral";

    public bool HasContrast => ContrastText is not null;

    /// <summary>What the family suits ("For dim rooms"); null for most.</summary>
    public string? Tag { get; private init; }

    public bool HasTag => Tag is not null;

    /// <summary>The families with a use of their own (SET-05).</summary>
    private static string? TagFor(string family) => family switch
    {
        "Reading Room" => "For dim rooms",
        _ => null
    };

    /// <summary>The swatch of <paramref name="family"/> from its theme file's colours; transparent where the theme lacks one.</summary>
    internal static ColourSwatch For(string family, ThemeDefinition? theme, bool selected, Func<string, Color>? palette = null)
    {
        var swatch = new ColourSwatch(family, Pick(theme, "WindowBackgroundColor"), Pick(theme, "SurfaceRaisedColor"),
            Pick(theme, "AccentColor", "PrimaryColor"), selected);
        if (palette is null) return swatch;
        var (text, card) = (palette("ForegroundColor"), palette("CardBackgroundColor"));
        if (text.A == 0 || card.A == 0) return new ColourSwatch(swatch) { Tag = TagFor(family) };
        var ratio = Services.UiStyles.Legibility.Contrast(text, card);
        return new ColourSwatch(swatch)
        {
            ContrastText = ContrastLabel(ratio),
            ContrastTone = ratio >= 7 ? "Ok" : ratio >= Services.UiStyles.Legibility.Text ? "Warn" : "Bad",
            Tag = TagFor(family)
        };
    }

    /// <summary>"AAA 7.1:1", "AA 4.6:1" or "Low 3.2:1" (WCAG 1.4.3 / 1.4.6 for body text).</summary>
    internal static string ContrastLabel(double ratio) =>
        (ratio >= 7 ? "AAA " : ratio >= Services.UiStyles.Legibility.Text ? "AA " : "Low ") +
        ratio.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + ":1";

    private ColourSwatch(ColourSwatch from) : this(from.Name, from.Background, from.Surface, from.Accent, from.IsSelected)
    {
    }

    private static IBrush Pick(ThemeDefinition? theme, params string[] keys)
    {
        foreach (var key in keys)
            if (theme?.Colors.TryGetValue(key, out var text) == true && Color.TryParse(text, out var colour))
                return new ImmutableSolidColorBrush(colour);
        return Brushes.Transparent;
    }
}

/// <summary>
///     One card of the Style picker in Settings › Appearance: the style's name and description, and the materials its
///     small picture is drawn with (the style's own, for the colours in use, whatever style the app is in).
/// </summary>
public partial class StyleChoice : ObservableObject
{
    private StyleChoice(string name, string description, bool selected)
    {
        Name = name;
        Description = description;
        _isSelected = selected;
    }

    public string Name { get; }
    public string Description { get; }
    public IBrush Backdrop { get; private init; } = Brushes.Transparent;
    public IBrush Sidebar { get; private init; } = Brushes.Transparent;
    public IBrush Panel { get; private init; } = Brushes.Transparent;
    public IBrush PanelEdge { get; private init; } = Brushes.Transparent;
    public IBrush Line { get; private init; } = Brushes.Transparent;
    public IBrush Current { get; private init; } = Brushes.Transparent;
    public IBrush Button { get; private init; } = Brushes.Transparent;
    public IBrush ButtonEdge { get; private init; } = Brushes.Transparent;
    public Avalonia.CornerRadius PanelRadius { get; private init; }
    public Avalonia.CornerRadius ControlRadius { get; private init; }
    public BoxShadows PanelShadow { get; private init; }
    public BoxShadows ButtonShadow { get; private init; }

    /// <summary>The style in use; its card is outlined with the accent.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>"Toned down in Synthwave" when the colours in use leave this style too little contrast (SET-05); else null.</summary>
    public string? TonedDownText { get; private init; }

    /// <summary>What the style suits ("For projectors"); null for most.</summary>
    public string? Tag { get; private init; }

    public bool HasNote => TonedDownText is not null || Tag is not null;

    /// <summary>The card's note line: the tag, then whether it is toned down.</summary>
    public string Note => string.Join(" · ", new[] { Tag, TonedDownText }.Where(s => s is not null));

    internal static StyleChoice For(Olympus_2.Services.UiStyles.StyleRecipe recipe, Func<string, Color> palette, bool light, bool selected,
        string? colours = null)
    {
        var tonedDown = colours is not null && UiStyleService.IsTonedDown(recipe, palette, light) ? $"Toned down in {colours}" : null;
        var tag = recipe.Name == "High Contrast" ? "For projectors" : null;
        var m = UiStyleService.Resolve(recipe, palette, light);
        // The picture is small: radii are drawn at about a third, so a rounder style still reads as rounder.
        Avalonia.CornerRadius Radius(string key, double modern) =>
            new(Math.Round((m.Radii.TryGetValue(key, out var r) ? r : modern) / 3));
        BoxShadows Shadow(string key) => m.Shadows.TryGetValue(key, out var s) ? Olympus_2.Services.UiStyles.Shade.Build(s) : default;
        IBrush Brush(string key) => m.Brushes[key].ToBrush();
        return new StyleChoice(recipe.Name, recipe.Description, selected)
        {
            Backdrop = Brush(Olympus_2.Services.UiStyles.Material.WindowBackdrop),
            Sidebar = Brush(Olympus_2.Services.UiStyles.Material.SidebarSurface),
            Panel = Brush(Olympus_2.Services.UiStyles.Material.PanelSurface),
            PanelEdge = Brush(Olympus_2.Services.UiStyles.Material.PanelEdge),
            Button = Brush(Olympus_2.Services.UiStyles.Material.PrimaryFace),
            ButtonEdge = Brush(Olympus_2.Services.UiStyles.Material.ButtonEdge),
            Line = new ImmutableSolidColorBrush(palette("MutedColor")),
            Current = new ImmutableSolidColorBrush(palette("AccentColor")),
            PanelRadius = Radius(Olympus_2.Services.UiStyles.Material.PanelRadius, 16),
            ControlRadius = Radius(Olympus_2.Services.UiStyles.Material.LgRadius, 10),
            PanelShadow = Shadow(Olympus_2.Services.UiStyles.Material.SurfaceShadow),
            ButtonShadow = Shadow(Olympus_2.Services.UiStyles.Material.ControlShadow),
            TonedDownText = tonedDown,
            Tag = tag
        };
    }
}
