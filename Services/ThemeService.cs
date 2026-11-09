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
    /// <summary>Shown in Settings › Appearance and saved as the chosen theme (matched case-insensitively).</summary>
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>
    ///     "Dark" or "Light". Picks the Fluent/ShadUI variant, the matching set in Styles/Theme.axaml for any
    ///     colour the file leaves out, and dark/light artwork (IsDarkTheme, floor plans, charts).
    /// </summary>
    public string BaseVariant { get; set; } = ThemeService.Dark;

    /// <summary>Resource key → colour (#RGB, #RRGGBB, #AARRGGBB or a colour name). Keys match Styles/Theme.axaml.</summary>
    public Dictionary<string, string> Colors { get; set; } = new();

    /// <summary>Where the theme came from, for messages ("built-in nord-dark.json" or a file path).</summary>
    [JsonIgnore] public string Source { get; set; } = "";

    [JsonIgnore]
    public bool IsLight => string.Equals(BaseVariant, ThemeService.Light, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
///     Applies the colour theme. Themes are JSON files: the built-in ones (Themes/*.json, embedded in the app)
///     plus any in the data folder's Themes folder, which can add themes or replace a built-in one of the same
///     name. "System" follows the operating system using the Dark and Light themes.
/// </summary>
public static class ThemeService
{
    public const string Dark = "Dark";
    public const string Light = "Light";
    public const string System = "System";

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

    private static Dictionary<string, ThemeDefinition> _themes = new(StringComparer.OrdinalIgnoreCase);
    private static List<string> _options = [Dark, Light, System];
    private static IResourceProvider? _overlay;

    static ThemeService() => Reload();

    /// <summary>Where users can put their own theme files.</summary>
    public static string UserFolder => Path.Combine(GlobalConfig.appFolder, "Themes");

    /// <summary>Theme names for the picker: Dark, Light, other themes A–Z, then System.</summary>
    public static IReadOnlyList<string> Options => _options;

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

        try
        {
            if (Directory.Exists(UserFolder))
                foreach (var file in Directory.EnumerateFiles(UserFolder, "*.json").Order())
                    Add(themes, Parse(File.ReadAllText(file), file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Olympus] Could not read the themes in {UserFolder}: {e.Message}");
        }

        _themes = themes;
        _options = [Dark, Light,
            ..themes.Keys.Where(n => !IsReserved(n)).Order(StringComparer.OrdinalIgnoreCase), System];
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

    /// <summary>Raised on the UI thread after <see cref="Apply" /> has swapped in a theme's colours, even when the variant stays the same (Dark to Nord Dark).</summary>
    public static event Action? Changed;

    /// <summary>Switches the running app to a theme (does not save it). Call on the UI thread.</summary>
    public static void Apply(string? theme)
    {
        if (Application.Current is not { } app) return;

        var name = Normalize(theme);
        var variant = ToVariant(name);
        // Colours are filed under the theme's own variant, so if the variant is changed some other way the
        // matching set in Styles/Theme.axaml shows instead of this theme's colours in the wrong variant.
        var overlay = new ResourceDictionary();
        if (name == System)
        {
            // Follow the OS: each variant gets its own JSON theme.
            foreach (var (v, themeName) in new[] { (ThemeVariant.Dark, Dark), (ThemeVariant.Light, Light) })
                if (Find(themeName) is { } t)
                    overlay.ThemeDictionaries[v] = Build(app, t, v);
        }
        else if (Find(name) is { } t)
        {
            overlay.ThemeDictionaries[variant] = Build(app, t, variant);
        }

        app.RequestedThemeVariant = variant;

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
                Console.WriteLine($"[Olympus] Theme '{theme.Name}': '{key}' has an invalid colour '{text}'; ignored.");
                continue;
            }

            if (baseColours.Count > 0 && !baseColours.ContainsKey(key))
                Console.WriteLine($"[Olympus] Theme '{theme.Name}': '{key}' is not one of Olympus's theme colours.");
            colours[key] = colour;
        }

        foreach (var (key, colour) in colours.ToList())
        foreach (var (suffix, alpha) in AlphaVariants)
            if (baseColours.ContainsKey(key + suffix))
                colours.TryAdd(key + suffix, Color.FromArgb(alpha, colour.R, colour.G, colour.B));

        var missing = baseColours.Keys.Where(k => !colours.ContainsKey(k)).ToList();
        if (missing.Count > 0)
            Console.WriteLine(
                $"[Olympus] Theme '{theme.Name}' leaves out {string.Join(", ", missing)}; using the built-in {variant} colours.");

        var resources = new ResourceDictionary();
        foreach (var (key, colour) in colours)
            resources[key] = baseColours.TryGetValue(key, out var isColour) && isColour
                ? colour
                : new ImmutableSolidColorBrush(colour);
        return resources;
    }

    /// <summary>Colour keys in Styles/Theme.axaml's set for a variant → true if stored as a Color, false if a brush.</summary>
    private static Dictionary<string, bool> BaseColours(Application app, ThemeVariant variant)
    {
        var result = new Dictionary<string, bool>();
        foreach (var provider in app.Resources.MergedDictionaries)
        {
            if (ReferenceEquals(provider, _overlay)) continue;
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
                Console.WriteLine($"[Olympus] Skipping theme {source}: it has no \"name\".");
                return null;
            }

            theme.Name = theme.Name.Trim();
            if (theme.Name.Equals(System, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"[Olympus] Skipping theme {source}: \"System\" is reserved.");
                return null;
            }

            theme.Source = source;
            return theme;
        }
        catch (JsonException e)
        {
            Console.WriteLine($"[Olympus] Skipping theme {source}: {e.Message}");
            return null;
        }
    }

    private static void Add(Dictionary<string, ThemeDefinition> themes, ThemeDefinition? theme)
    {
        if (theme is not null) themes[theme.Name] = theme;
    }
}
