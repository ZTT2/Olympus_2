using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>A colour theme read from a JSON file (see the Themes folder).</summary>
public sealed class ThemeDefinition
{
    /// <summary>Matched case-insensitively. "Nord Dark" and "Nord Light" form the colour family "Nord" in Settings › Appearance › Colours (see <see cref="ThemeService.FamilyName" />).</summary>
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>
    ///     "Dark" or "Light". Picks the Fluent/ShadUI variant, the matching set in Styles/Theme.axaml for any
    ///     colour the file leaves out, and dark/light artwork (IsDarkTheme, floor plans, charts).
    /// </summary>
    public string BaseVariant { get; set; } = ThemeService.Dark;

    /// <summary>Resource key → colour (#RGB, #RRGGBB, #AARRGGBB or a colour name). Keys match Styles/Theme.axaml.</summary>
    public Dictionary<string, string> Colors { get; set; } = new();

    /// <summary>
    ///     How the family bends the colour coding hues (section hues, page hues, modality tags): see
    ///     <see cref="ColourCodingService" />. Left out = the Olympus hues as designed.
    /// </summary>
    public ThemeHues? Hues { get; set; }

    /// <summary>Where the theme came from, for messages ("built-in nord-dark.json" or a file path).</summary>
    [JsonIgnore] public string Source { get; set; } = "";

    [JsonIgnore]
    public bool IsLight => string.Equals(BaseVariant, ThemeService.Light, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
///     Applies the colour theme. Themes are JSON files: the built-in ones (Themes/*.json, embedded in the app)
///     plus any in the data folder's Themes folder, which can add themes or replace a built-in one of the same
///     name. "System" follows the operating system using the Dark and Light themes.
///     Settings › Appearance picks a Mode (<see cref="Modes" />) and Colours (a colour family, see
///     <see cref="ColourOptions" />): a family is up to two themes, "Nord Dark" and "Nord Light" form "Nord", and
///     the themes named "Dark" and "Light" form "Olympus". Themes change colour tokens only, never type or layout.
/// </summary>
public static class ThemeService
{
    public const string Dark = "Dark";
    public const string Light = "Light";
    public const string System = "System";

    /// <summary>The built-in colour family (the themes named "Dark" and "Light").</summary>
    public const string Olympus = "Olympus";

    private const string ResourcePrefix = "Themes.";

    // Numeric key suffixes are opacities, e.g. PrimaryColor75 = PrimaryColor at 75 %; same values as Theme.axaml.
    private static readonly (string Suffix, byte Alpha)[] AlphaVariants =
        [("75", 0xBF), ("60", 0x99), ("50", 0x80), ("30", 0x4D), ("20", 0x33), ("10", 0x1A), ("5", 0x0D)];

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>The colour family in use (set by <see cref="Apply(string?, string?)" /> and <see cref="Apply(string)" />).</summary>
    public static string CurrentColours { get; private set; } = Olympus;

    private static Dictionary<string, ThemeDefinition> _themes = new(StringComparer.OrdinalIgnoreCase);
    private static List<string> _options = [Dark, Light, System];
    private static List<string> _colourOptions = [Olympus];
    private static IResourceProvider? _overlay;
    private static Action? _reapply;

    static ThemeService() => Reload();

    /// <summary>Where users can put their own theme files.</summary>
    public static string UserFolder => Path.Combine(GlobalConfig.appFolder, "Themes");

    /// <summary>Theme names for the picker: Dark, Light, other themes A–Z, then System.</summary>
    public static IReadOnlyList<string> Options => _options;

    /// <summary>Settings › Appearance › Mode: Dark, Light, or System (follow the operating system).</summary>
    public static IReadOnlyList<string> Modes { get; } = [Dark, Light, System];

    /// <summary>Settings › Appearance › Colours: Olympus, then the other colour families A–Z.</summary>
    public static IReadOnlyList<string> ColourOptions => _colourOptions;

    public static IReadOnlyCollection<ThemeDefinition> Themes => _themes.Values;

    public static ThemeDefinition? Find(string? name) =>
        name is not null && _themes.TryGetValue(name.Trim(), out var theme) ? theme : null;

    /// <summary>Re-reads the built-in and user theme files.</summary>
    public static void Reload()
    {
        var themes = new Dictionary<string, ThemeDefinition>(StringComparer.OrdinalIgnoreCase);

        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".json"))
                     .Order())
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null) continue;
            using var reader = new StreamReader(stream);
            Add(themes, Parse(reader.ReadToEnd(), "built-in " + resource[ResourcePrefix.Length..]));
        }

        IEnumerable<string> userFiles = [];
        try
        {
            if (Directory.Exists(UserFolder))
                userFiles = Directory.EnumerateFiles(UserFolder, "*.json").Order().ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error($"Could not read the themes in {UserFolder}", e);
        }

        // One locked or unreadable file must not hide the user's other themes.
        foreach (var file in userFiles)
        {
            try
            {
                Add(themes, Parse(File.ReadAllText(file), file));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                LogService.Error($"Could not read the theme file {file}", e);
            }
        }

        _themes = themes;
        _options = [Dark, Light,
            ..themes.Keys.Where(n => !IsReserved(n)).Order(StringComparer.OrdinalIgnoreCase), System];
        _colourOptions = [Olympus,
            ..themes.Keys.Select(FamilyName).Where(f => !f.Equals(Olympus, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    ///     The colour family a theme belongs to: its name without a trailing " Dark" or " Light"; the themes named
    ///     "Dark" and "Light" are <see cref="Olympus" />. A name without that suffix is a family of its own.
    /// </summary>
    public static string FamilyName(string name)
    {
        name = name.Trim();
        if (name.Equals(Dark, StringComparison.OrdinalIgnoreCase) || name.Equals(Light, StringComparison.OrdinalIgnoreCase))
            return Olympus;
        foreach (var suffix in new[] { " " + Dark, " " + Light })
            if (name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return name[..^suffix.Length].Trim();
        return name;
    }

    /// <summary>Unknown or missing modes fall back to Dark.</summary>
    public static string NormalizeMode(string? mode) =>
        Modes.FirstOrDefault(m => string.Equals(m, mode?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Dark;

    /// <summary>Unknown or missing colour families fall back to Olympus.</summary>
    public static string NormalizeColours(string? colours) =>
        _colourOptions.FirstOrDefault(c => string.Equals(c, colours?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Olympus;

    /// <summary>
    ///     Mode and Colours for a theme name saved before they were separate choices: "Nord Dark" → (Dark, Nord),
    ///     "Dark" → (Dark, Olympus), "System" → (System, Olympus); unknown names → (Dark, Olympus).
    /// </summary>
    public static (string Mode, string Colours) Split(string? legacyName)
    {
        var name = legacyName?.Trim();
        if (Modes.FirstOrDefault(m => m.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } mode)
            return (mode, Olympus);
        if (Find(name) is not { } theme) return (Dark, Olympus);
        return (theme.IsLight ? Light : Dark, NormalizeColours(FamilyName(theme.Name)));
    }

    /// <summary>
    ///     The theme of colour family <paramref name="colours" /> for the light or dark variant, from
    ///     <paramref name="themes" />; a family without that variant uses the Olympus theme for it.
    /// </summary>
    internal static ThemeDefinition? ThemeFor(IEnumerable<ThemeDefinition> themes, string colours, bool light)
    {
        var all = themes.ToList();
        var olympus = all.FirstOrDefault(t => t.Name.Equals(light ? Light : Dark, StringComparison.OrdinalIgnoreCase));
        if (colours.Trim().Equals(Olympus, StringComparison.OrdinalIgnoreCase)) return olympus;

        var preferred = colours.Trim() + " " + (light ? Light : Dark);
        return all.Where(t => t.IsLight == light && FamilyName(t.Name).Equals(colours.Trim(), StringComparison.OrdinalIgnoreCase))
                   .OrderBy(t => t.Name.Equals(preferred, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                   .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                   .FirstOrDefault()
               ?? olympus;
    }

    /// <summary>Unknown or missing values fall back to dark (the app's original look).</summary>
    public static string Normalize(string? theme) =>
        _options.FirstOrDefault(o => string.Equals(o, theme?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Dark;

    public static ThemeVariant ToVariant(string? theme)
    {
        var name = Normalize(theme);
        if (name == System) return ThemeVariant.Default;
        return (Find(name)?.IsLight ?? name == Light) ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    /// <summary>Raised on the UI thread after <see cref="Apply(string)" /> has swapped in a theme's colours, even when the variant stays the same (Dark to Nord Dark).</summary>
    public static event Action? Changed;

    /// <summary>Switches the running app to a theme (does not save it). Call on the UI thread.</summary>
    public static void Apply(string? theme)
    {
        var name = Normalize(theme);
        if (name == System)
        {
            Apply(System, Olympus);
            return;
        }

        var variant = ToVariant(name);
        CurrentColours = NormalizeColours(FamilyName(name));
        // By name, not by the definition found now: a later Reload must not bring back the old file's colours.
        _reapply = () => Apply(name);
        Overlay(variant, new (ThemeVariant, ThemeDefinition?)[] { (variant, Find(name)) });
    }

    /// <summary>
    ///     Switches the running app to a Mode and colour family (does not save them). Call on the UI thread.
    ///     A family without a theme for the variant shown uses the Olympus theme for it.
    /// </summary>
    public static void Apply(string? mode, string? colours)
    {
        var chosenMode = NormalizeMode(mode);
        var family = NormalizeColours(colours);
        CurrentColours = family;
        _reapply = () => Apply(chosenMode, family);
        if (chosenMode == System)
        {
            // Follow the OS: each variant gets the family's own theme for it.
            Overlay(ThemeVariant.Default, new (ThemeVariant, ThemeDefinition?)[]
            {
                (ThemeVariant.Dark, ThemeFor(_themes.Values, family, false)),
                (ThemeVariant.Light, ThemeFor(_themes.Values, family, true))
            });
            return;
        }

        var light = chosenMode == Light;
        var variant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        Overlay(variant, new (ThemeVariant, ThemeDefinition?)[] { (variant, ThemeFor(_themes.Values, family, light)) });
    }

    /// <summary>True for the dictionary holding the theme in use (its colours, and the Style's materials made from them).</summary>
    internal static bool IsOverlay(object provider) => ReferenceEquals(provider, _overlay);

    /// <summary>
    ///     Builds the theme in use again, without raising <see cref="Changed" /> twice over: called after the Style
    ///     changes, because the overlay carries the Style's materials for the theme's colours.
    /// </summary>
    internal static void Reapply()
    {
        _reapply?.Invoke();
    }

    private static void Overlay(ThemeVariant requested, IEnumerable<(ThemeVariant Variant, ThemeDefinition? Theme)> sets)
    {
        if (Application.Current is not { } app) return;
        var list = sets.ToArray();

        // Colours are filed under the theme's own variant, so if the variant is changed some other way the
        // matching set in Styles/Theme.axaml shows instead of this theme's colours in the wrong variant.
        var overlay = new ResourceDictionary();
        foreach (var (v, t) in list)
            if (t is not null)
            {
                var colours = Build(app, t, v);
                // The Style's materials (panel surface, button face, …) for this theme's colours, in the same
                // dictionary: one swap, one refresh.
                UiStyleService.AddMaterials(colours, key => Resolve(app, colours, key, v), v == ThemeVariant.Light);
                overlay.ThemeDictionaries[v] = colours;
            }

        app.RequestedThemeVariant = requested;

        // Merged dictionaries are searched last-first, so the overlay wins over Styles/Theme.axaml while any key
        // it lacks still comes from there. Swapping it in one step refreshes DynamicResource bindings once.
        var merged = app.Resources.MergedDictionaries;
        var index = _overlay is null ? -1 : merged.IndexOf(_overlay);
        if (index >= 0) merged[index] = overlay;
        else merged.Add(overlay);
        _overlay = overlay;
        Changed?.Invoke();
    }

    /// <summary>
    ///     A theme's colours as resources: brushes, or <see cref="Color" /> where Styles/Theme.axaml uses a Color
    ///     (the Fluent accent keys). Alpha variants the file omits are derived from their base colour.
    /// </summary>
    internal static ResourceDictionary Build(Application app, ThemeDefinition theme, ThemeVariant variant)
    {
        var baseColours = BaseColours(app, variant);
        var colours = new Dictionary<string, Color>();
        foreach (var (key, text) in theme.Colors)
        {
            if (!Color.TryParse(text, out var colour))
            {
                LogService.Warn($"Theme '{theme.Name}': '{key}' has an invalid colour '{text}'; ignored.");
                continue;
            }

            // Only Olympus's own colour keys are overlaid, so a theme file cannot put a brush on a size, font or
            // other non-colour token (e.g. "FontSizeBody": "#fff").
            if (baseColours.Count > 0 && !baseColours.ContainsKey(key))
            {
                LogService.Warn($"Theme '{theme.Name}': '{key}' is not one of Olympus's theme colours; ignored.");
                continue;
            }

            colours[key] = colour;
        }

        foreach (var (key, colour) in colours.ToList())
        foreach (var (suffix, alpha) in AlphaVariants)
            if (baseColours.ContainsKey(key + suffix))
                colours.TryAdd(key + suffix, Color.FromArgb(alpha, colour.R, colour.G, colour.B));

        var missing = baseColours.Keys.Where(k => !colours.ContainsKey(k)).ToList();
        if (missing.Count > 0)
            LogService.Warn(
                $"Theme '{theme.Name}' leaves out {string.Join(", ", missing)}; using the built-in {variant} colours.");

        var resources = new ResourceDictionary();
        foreach (var (key, colour) in colours)
            resources[key] = baseColours.TryGetValue(key, out var isColour) && isColour
                ? colour
                : new ImmutableSolidColorBrush(colour);
        return resources;
    }

    /// <summary>
    ///     The colour tokens of a colour family in dark or light, as a lookup: what a Style's materials are made from
    ///     (the Style picker draws each style's preview with it).
    /// </summary>
    internal static Func<string, Color> Palette(string? colours, bool light)
    {
        if (Application.Current is not { } app) return _ => Colors.Transparent;
        var variant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        IResourceDictionary themed = ThemeFor(_themes.Values, NormalizeColours(colours), light) is { } theme
            ? Build(app, theme, variant)
            : new ResourceDictionary();
        return key => Resolve(app, themed, key, variant);
    }

    /// <summary>A colour token as the theme being built has it, else as Styles/Theme.axaml has it for the variant.</summary>
    private static Color Resolve(Application app, IResourceDictionary themed, string key, ThemeVariant variant)
    {
        if (themed.TryGetValue(key, out var own))
        {
            if (own is ISolidColorBrush brush) return brush.Color;
            if (own is Color colour) return colour;
        }

        foreach (var provider in app.Resources.MergedDictionaries)
        {
            if (ReferenceEquals(provider, _overlay) || UiStyleService.IsMaterialDictionary(provider)) continue;
            var dictionary = provider as IResourceDictionary ?? (provider as ResourceInclude)?.Loaded as IResourceDictionary;
            if (dictionary is null
                || !dictionary.ThemeDictionaries.TryGetValue(variant, out var set)
                || set is not IResourceDictionary keys
                || !keys.TryGetResource(key, variant, out var value)) continue;
            if (value is ISolidColorBrush baseBrush) return baseBrush.Color;
            if (value is Color baseColour) return baseColour;
        }

        return Colors.Transparent;
    }

    /// <summary>Colour keys in Styles/Theme.axaml's set for a variant → true if stored as a Color, false if a brush.</summary>
    private static Dictionary<string, bool> BaseColours(Application app, ThemeVariant variant)
    {
        var result = new Dictionary<string, bool>();
        foreach (var provider in app.Resources.MergedDictionaries)
        {
            if (ReferenceEquals(provider, _overlay) || UiStyleService.IsMaterialDictionary(provider)) continue;
            var dictionary = provider as IResourceDictionary ?? (provider as ResourceInclude)?.Loaded as IResourceDictionary;
            if (dictionary is null
                || !dictionary.ThemeDictionaries.TryGetValue(variant, out var set)
                || set is not IResourceDictionary keys) continue;

            foreach (var key in keys.Keys.OfType<string>())
                if (keys.TryGetResource(key, variant, out var value) && value is Color or ISolidColorBrush)
                    result[key] = value is Color;
        }

        return result;
    }

    private static bool IsReserved(string name) =>
        name.Equals(Dark, StringComparison.OrdinalIgnoreCase)
        || name.Equals(Light, StringComparison.OrdinalIgnoreCase)
        || name.Equals(System, StringComparison.OrdinalIgnoreCase);

    private static ThemeDefinition? Parse(string json, string source)
    {
        try
        {
            var theme = JsonSerializer.Deserialize<ThemeDefinition>(json, Json);
            if (theme is null || string.IsNullOrWhiteSpace(theme.Name))
            {
                LogService.Warn($"Skipping theme {source}: it has no \"name\".");
                return null;
            }

            theme.Name = theme.Name.Trim();
            if (theme.Name.Equals(System, StringComparison.OrdinalIgnoreCase))
            {
                LogService.Warn($"Skipping theme {source}: \"System\" is reserved.");
                return null;
            }

            theme.Source = source;
            return theme;
        }
        catch (JsonException e)
        {
            LogService.Warn($"Skipping theme {source}", e);
            return null;
        }
    }

    private static void Add(Dictionary<string, ThemeDefinition> themes, ThemeDefinition? theme)
    {
        if (theme is not null) themes[theme.Name] = theme;
    }
}
