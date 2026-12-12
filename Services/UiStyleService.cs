using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Olympus_2.Services.UiStyles;

namespace Olympus_2.Services;

/// <summary>
///     Applies the Style (Settings › Appearance › Style): how surfaces, buttons and inputs are drawn. A style is a
///     <see cref="StyleRecipe" />; this service turns it and the palette in use into the material tokens
///     (<see cref="Material" />) that Styles/Controls.axaml paints with, and adds the recipe's own style sheet, if it
///     has one. Mode and Colours still decide every colour: see <see cref="ThemeService" />.
/// </summary>
public static class UiStyleService
{
    public const string ModernName = "Modern";

    /// <summary>The style Olympus starts with and Reset restores (D-NEW-DS): Crystal.</summary>
    public const string DefaultName = "Crystal";

    private static readonly List<StyleRecipe> Recipes = [new Modern(), new Glass(), new DeepGlass(), new Crystal(), new Skeuomorphic(), new HighContrast(), new Flat(), new Classic(), new Soft(), new Bold()];
    // Modern until App start-up applies the saved style (DisplaySettings.Style, Crystal by default): the materials built
    // before that, and in tests that set no style, are the plain ones every other style is held against.
    private static StyleRecipe _current = Recipes[0];

    private static StyleRecipe Default => Find(DefaultName) ?? Recipes[0];
    private static ResourceDictionary? _base;
    private static StyleInclude? _sheet;

    /// <summary>The styles in the order the picker shows them; Modern first.</summary>
    public static IReadOnlyList<StyleRecipe> All => Recipes;

    public static IReadOnlyList<string> Options => Recipes.Select(r => r.Name).ToList();

    public static StyleRecipe Current => _current;

    public static StyleRecipe? Find(string? name) =>
        Recipes.FirstOrDefault(r => string.Equals(r.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Unknown or missing styles fall back to the default style (Crystal).</summary>
    public static string Normalize(string? style) => Find(style)?.Name ?? DefaultName;

    /// <summary>
    ///     True when translucent surfaces are drawn solid: the "Reduce transparency" setting, or a remote-desktop
    ///     session (where translucency costs the most and shows the least). Only the translucent styles (StyleRecipe.Translucent) look at it.
    /// </summary>
    public static bool TransparencyReduced => UiScaleService.Settings.ReduceTransparency || IsRemoteSession;

    private static readonly Lazy<bool> RemoteSession = new(() =>
    {
        try
        {
            return OperatingSystem.IsWindows() && GetSystemMetrics(0x1000 /* SM_REMOTESESSION */) != 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    });

    /// <summary>Windows: Olympus was started in a Remote Desktop session (read once). False on other systems.</summary>
    internal static bool IsRemoteSession => RemoteSession.Value;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    /// <summary>Builds the current style again: after a setting it reads (Reduce transparency) has changed.</summary>
    public static void Refresh()
    {
        if (Application.Current is not { } app) return;
        Install(app);
        ThemeService.Reapply();
        Changed?.Invoke();
    }

    /// <summary>Raised on the UI thread after <see cref="Apply" /> has swapped in a style's materials.</summary>
    public static event Action? Changed;

    /// <summary>
    ///     Puts the materials of the current style, built from the colours in Styles/Theme.axaml, into the app's
    ///     resources. Called once from App.Initialize, so the materials exist before any view loads, in tests too.
    /// </summary>
    public static void Install(Application app)
    {
        var merged = app.Resources.MergedDictionaries;
        var index = _base is null ? -1 : merged.IndexOf(_base);
        _base = BuildBase(app);
        if (index >= 0) merged[index] = _base;
        else merged.Add(_base);
    }

    /// <summary>Switches the running app to a style (does not save it). Call on the UI thread.</summary>
    public static void Apply(string? style)
    {
        var recipe = Find(style) ?? Default;
        if (Application.Current is not { } app)
        {
            _current = recipe;
            return;
        }

        var changed = !ReferenceEquals(recipe, _current);
        if (!changed && _base is not null) return;
        _current = recipe;
        SwapSheet(app, recipe);
        Install(app);
        // The colour overlay carries the materials for the theme in use: rebuild it with this style's recipe.
        ThemeService.Reapply();
        if (changed) Changed?.Invoke();
    }

    /// <summary>True for the dictionary <see cref="Install" /> added: it holds materials, not theme colours.</summary>
    internal static bool IsMaterialDictionary(object provider) => ReferenceEquals(provider, _base);

    /// <summary>The current style's materials for one variant as resources, from a palette (colour token → colour).</summary>
    internal static void AddMaterials(IResourceDictionary target, Func<string, Color> palette, bool light) =>
        AddMaterials(target, _current, palette, light);

    internal static void AddMaterials(IResourceDictionary target, StyleRecipe recipe, Func<string, Color> palette, bool light)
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
        if (recipe is not Modern) Legibility.Guard(materials, Raw(Recipes[0], palette, light), palette);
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

    private static ResourceDictionary BuildBase(Application app)
    {
        var dictionary = new ResourceDictionary();
        foreach (var (variant, light) in new[] { (ThemeVariant.Dark, false), (ThemeVariant.Light, true) })
        {
            var set = new ResourceDictionary();
            AddMaterials(set, key => BaseColour(app, key, variant), light);
            dictionary.ThemeDictionaries[variant] = set;
        }

        return dictionary;
    }

    /// <summary>A colour token of Styles/Theme.axaml for a variant (transparent if it has none: a missing token must not stop the app).</summary>
    private static Color BaseColour(Application app, string key, ThemeVariant variant)
    {
        foreach (var provider in app.Resources.MergedDictionaries)
        {
            if (IsMaterialDictionary(provider) || ThemeService.IsOverlay(provider)) continue;
            var dictionary = provider as IResourceDictionary ?? (provider as ResourceInclude)?.Loaded as IResourceDictionary;
            if (dictionary is null
                || !dictionary.ThemeDictionaries.TryGetValue(variant, out var set)
                || set is not IResourceDictionary keys
                || !keys.TryGetResource(key, variant, out var value)) continue;
            if (value is ISolidColorBrush brush) return brush.Color;
            if (value is Color colour) return colour;
        }

        LogService.Warn($"Style '{_current.Name}': colour token '{key}' not found; using transparent.");
        return Colors.Transparent;
    }

    private static void SwapSheet(Application app, StyleRecipe recipe)
    {
        if (_sheet is not null) app.Styles.Remove(_sheet);
        _sheet = null;
        if (recipe.Sheet is not { } uri) return;
        _sheet = new StyleInclude(new Uri("avares://Olympus_2/")) { Source = new Uri(uri) };
        app.Styles.Add(_sheet);
    }
}
