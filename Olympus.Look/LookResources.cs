using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Olympus_2.Services;
using Olympus_2.Services.UiStyles;

namespace Olympus.Look;

/// <summary>
///     The shared look for an app with no settings of its own (the browser client): the default Style's materials, and the hue scopes of
///     pages and sections, both made from the app's Styles/Theme.axaml. The desktop app has UiStyleService and ColourCodingService for
///     this, which also follow the account's Style, colour family and colour coding level.
/// </summary>
public static class LookResources
{
    /// <summary>The classes a window carries for the default colour coding level, Balanced (Styles/ColourCoding.axaml).</summary>
    public static readonly string[] BalancedClasses = ["ccOn", "ccRich", "ccBalanced"];

    private static readonly StyleRecipe Style = new Crystal();

    /// <summary>Adds the Style's materials to the app's resources. Call once, after the app's own resources are loaded.</summary>
    public static void Install(Application app) =>
        app.Resources.MergedDictionaries.Add(StyleResources.Build(Style, (key, variant) => Colour(app, key, variant)));

    /// <summary>A scope with the <c>PageHue*</c> keys of a page, or null for an unknown one; merge it into a control's resources.</summary>
    public static ResourceDictionary? PageScope(Application app, string? route)
    {
        if (PageHues.FindPage(route) is not { } page) return null;
        var scope = Scope(app, PageHues.HueOf(page), "Page");
        PageHues.FillHeader(scope, page);
        return scope;
    }

    /// <summary>A scope with the <c>SectionHue*</c> keys of a sidebar section, or null for an unknown one.</summary>
    public static ResourceDictionary? SectionScope(Application app, string? key) =>
        PageHues.FindSection(key) is { } section ? Scope(app, section.Hue, "Section") : null;

    private static ResourceDictionary Scope(Application app, Hue hue, string kind)
    {
        var scope = new ResourceDictionary();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            PageHues.Fill(scope, variant, PageHues.Shades(hue, variant == ThemeVariant.Light, null, key =>
            {
                var c = Colour(app, key, variant);
                return Color.FromRgb(c.R, c.G, c.B);
            }, Style.Translucent), kind);
        return scope;
    }

    private static Color Colour(Application app, string key, ThemeVariant variant) =>
        app.TryGetResource(key, variant, out var value)
            ? value switch { Color c => c, ISolidColorBrush b => b.Color, _ => Colors.Transparent }
            : Colors.Transparent;
}
