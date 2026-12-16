using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Olympus_2.Services.UiStyles;

/// <summary>Turns a <see cref="StyleRecipe" /> and a palette (colour token to colour) into the material resources that Styles/Controls.axaml paints with.</summary>
public static class StyleResources
{
    private static readonly StyleRecipe Plain = new Modern();

    /// <summary>
    ///     True when see-through surfaces are drawn solid. The desktop app puts its "Reduce transparency" setting and its check for a
    ///     remote session here; only the translucent styles (<see cref="StyleRecipe.Translucent" />) ask.
    /// </summary>
    public static Func<bool> TransparencyReduced { get; set; } = () => false;

    /// <summary>The materials of <paramref name="recipe" /> for the Dark and the Light set of a colour dictionary (Styles/Theme.axaml).</summary>
    public static ResourceDictionary Build(StyleRecipe recipe, Func<string, ThemeVariant, Color> colour)
    {
        var dictionary = new ResourceDictionary();
        foreach (var (variant, light) in new[] { (ThemeVariant.Dark, false), (ThemeVariant.Light, true) })
        {
            var set = new ResourceDictionary();
            AddMaterials(set, recipe, key => colour(key, variant), light);
            dictionary.ThemeDictionaries[variant] = set;
        }

        return dictionary;
    }

    /// <summary>A style's materials for one variant as resources, from a palette.</summary>
    public static void AddMaterials(IResourceDictionary target, StyleRecipe recipe, Func<string, Color> palette, bool light)
    {
        var materials = Resolve(recipe, palette, light);
        foreach (var (key, fill) in materials.Brushes) target[key] = fill.ToBrush();
        foreach (var (key, shadows) in materials.Shadows) target[key] = Shade.Build(shadows);
        foreach (var (key, radius) in materials.Radii) target[key] = new CornerRadius(radius);
        // Styles/Theme.axaml's PanelCornerRadius is 16: a style that sets none keeps it.
        var top = Math.Max(0, (materials.Radii.TryGetValue(Material.PanelRadius, out var panel) ? panel : 16) - 1);
        target[Material.PanelHeaderRadius] = new CornerRadius(top, top, 0, 0);
    }

    /// <summary>
    ///     A style's materials for one palette, as they are used: the recipe's colours worked out, then kept readable
    ///     (<see cref="Legibility.Guard" />). Modern is what the others are held against, so it is returned as it is.
    /// </summary>
    public static ResolvedMaterials Resolve(StyleRecipe recipe, Func<string, Color> palette, bool light)
    {
        var materials = Raw(recipe, palette, light);
        if (recipe is not Modern) Legibility.Guard(materials, Raw(Plain, palette, light), palette);
        return materials;
    }

    /// <summary>
    ///     True when <see cref="Legibility.Guard" /> had to move some of the style's surfaces back toward Modern for this palette
    ///     (Settings › Appearance says "Toned down in Synthwave" on the style's card, SET-05).
    /// </summary>
    public static bool IsTonedDown(StyleRecipe recipe, Func<string, Color> palette, bool light)
    {
        if (recipe is Modern) return false;
        var raw = Raw(recipe, palette, light);
        var used = Resolve(recipe, palette, light);
        return raw.Brushes.Any(b => used.Brushes.TryGetValue(b.Key, out var fill) && !fill.Stops.SequenceEqual(b.Value.Stops));
    }

    private static ResolvedMaterials Raw(StyleRecipe recipe, Func<string, Color> palette, bool light)
    {
        var defined = recipe.Materials(light);
        var resolved = new ResolvedMaterials();
        foreach (var (key, paint) in defined.Brushes) resolved.Brushes[key] = paint.Resolve(palette);
        foreach (var (key, shades) in defined.Shadows) resolved.Shadows[key] = shades.Select(s => s.Resolve(palette)).ToList();
        foreach (var (key, radius) in defined.Radii) resolved.Radii[key] = radius;
        return resolved;
    }
}
