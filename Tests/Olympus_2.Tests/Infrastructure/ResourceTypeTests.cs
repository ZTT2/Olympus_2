using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
///     A number resource (<c>x:Double</c>) bound to a Thickness or CornerRadius property compiles, but Avalonia throws an
///     InvalidCastException when the control takes the value: when it is drawn, and again on every theme-variant change, which
///     re-reads each DynamicResource (Site Workspace forecast, 2.83.0). These tests find such a binding before it ships:
///     <list type="number">
///         <item>every Margin, Padding, BorderThickness and CornerRadius in every .axaml file (attributes and style setters, on one
///         line or many) whose resource key has a definition of another type in any dictionary, theme dictionary or style;</item>
///         <item>every resource key defined with two types (one in the Light dictionary, another in Dark, or one per file);</item>
///         <item>at run time, under every Style, colour coding level and theme (the built-in .json files) in Light and Dark,
///         every key those properties use resolves to a Thickness or CornerRadius (a Style's materials and the theme's
///         colours are set in code, so only the running app shows them).</item>
///     </list>
/// </summary>
public class ResourceTypeTests
{
    private static readonly string[] ThicknessProperties = ["Margin", "Padding", "BorderThickness", "CornerRadius"];

    private sealed record Usage(string Where, string Property, string Key)
    {
        /// <summary>The resource type the property takes.</summary>
        public string Expected => Property.EndsWith("CornerRadius", StringComparison.Ordinal) ? "CornerRadius" : "Thickness";
    }

    private sealed record Definition(string Where, string Type);

    private static readonly Lazy<(List<Usage> Usages, Dictionary<string, List<Definition>> Definitions)> Scan = new(ScanRepository);

    private static IEnumerable<string> AxamlFiles(string root) =>
        Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories).Where(file =>
            !Path.GetRelativePath(root, file).Replace('\\', '/').Split('/').Any(part => part is "bin" or "obj" or ".claude" or ".git"));

    private static (List<Usage>, Dictionary<string, List<Definition>>) ScanRepository()
    {
        var root = RepoRoot.Find();
        var property = string.Join('|', ThicknessProperties);
        // An attribute: Margin="{DynamicResource Key}", also attached (controls:Foo.Margin) and ResourceKey= forms.
        var attribute = new Regex($"\\s((?:[A-Za-z0-9_:]+\\.)?(?:{property}))=\"\\{{(?:Dynamic|Static)Resource\\s+(?:ResourceKey=)?([A-Za-z0-9_.]+)\\s*\\}}\"");
        // A style setter, Property and Value in either order and on separate lines.
        var setter = new Regex("<Setter\\b[^>]*>", RegexOptions.Singleline);
        var setterProperty = new Regex($"\\bProperty=\"((?:[A-Za-z0-9_:]+\\.)?(?:{property}))\"");
        var setterValue = new Regex("\\bValue=\"\\{(?:Dynamic|Static)Resource\\s+(?:ResourceKey=)?([A-Za-z0-9_.]+)\\s*\\}\"");
        // A definition in any dictionary, theme dictionary or style: <Thickness x:Key="…">, <x:Double x:Key="…">, <sys:Double …>.
        var definition = new Regex("<(?:[A-Za-z]+:)?([A-Za-z]+)\\s+x:Key=\"([^\"]+)\"");

        var usages = new List<Usage>();
        var definitions = new Dictionary<string, List<Definition>>(StringComparer.Ordinal);
        foreach (var file in AxamlFiles(root))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            var text = File.ReadAllText(file);
            string At(int index) => $"{relative}:{text.AsSpan(0, index).Count('\n') + 1}";

            foreach (Match m in attribute.Matches(text))
                usages.Add(new Usage(At(m.Index), m.Groups[1].Value, m.Groups[2].Value));
            foreach (Match m in setter.Matches(text))
                if (setterProperty.Match(m.Value) is { Success: true } p && setterValue.Match(m.Value) is { Success: true } v)
                    usages.Add(new Usage(At(m.Index), p.Groups[1].Value, v.Groups[1].Value));
            foreach (Match m in definition.Matches(text))
            {
                if (m.Groups[1].Value is "Style" or "ControlTheme" or "DataTemplate" or "ControlTemplate") continue;
                if (!definitions.TryGetValue(m.Groups[2].Value, out var list)) definitions[m.Groups[2].Value] = list = [];
                list.Add(new Definition(At(m.Index), m.Groups[1].Value));
            }
        }

        return (usages, definitions);
    }

    [Fact]
    public void No_resource_of_another_type_fills_a_thickness_or_corner_property()
    {
        var (usages, definitions) = Scan.Value;
        Assert.True(usages.Count > 100, $"only {usages.Count} Thickness and CornerRadius resource bindings found: the scan is broken");
        Assert.Contains(usages, u => u.Where.StartsWith("Olympus.Look/Styles/", StringComparison.Ordinal) && u.Property == "Padding");

        var problems = new List<string>();
        foreach (var usage in usages)
            if (definitions.TryGetValue(usage.Key, out var found))
                // An alias (<StaticResource x:Key="A" ResourceKey="B" />) is checked by the run-time test, which resolves it.
                foreach (var d in found.Where(d => d.Type != usage.Expected && d.Type is not ("StaticResource" or "DynamicResource")))
                    problems.Add($"{usage.Where} {usage.Property} uses {usage.Key}, a {d.Type} at {d.Where}");

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Every_resource_key_has_one_type_in_every_dictionary_and_variant()
    {
        var (_, definitions) = Scan.Value;
        var problems = definitions.Where(d => d.Value.Select(x => x.Type).Distinct().Count() > 1)
            .Select(d => $"{d.Key}: {string.Join(", ", d.Value.Select(x => $"{x.Type} at {x.Where}"))}").ToList();
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [AvaloniaFact]
    public void Every_thickness_key_resolves_to_its_type_under_every_style_coding_level_and_theme()
    {
        var app = Application.Current!;
        var keys = Scan.Value.Usages.GroupBy(u => u.Key).ToDictionary(g => g.Key, g => g.First().Expected);
        var level = ColourCodingService.Level;
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var problems = new SortedSet<string>(StringComparer.Ordinal);
        var checks = 0;

        void Check(string where)
        {
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            foreach (var (key, expected) in keys)
            {
                if (!app.TryGetResource(key, variant, out var value) || value is null) continue;
                checks++;
                var type = value.GetType().Name;
                if (type != expected) problems.Add($"{key} is a {type}, not a {expected} ({where}, {variant})");
            }
        }

        try
        {
            // The colour coding levels switch classes and page scopes, not the app's dictionaries: each once, then every Style
            // with every theme file.
            foreach (var coding in Enum.GetValues<ColourCodingLevel>())
            {
                ColourCodingService.Apply(coding);
                Check($"colour coding {coding}");
            }

            foreach (var style in UiStyleService.Options)
            {
                UiStyleService.Apply(style);
                foreach (var theme in ThemeService.Themes.Select(t => t.Name))
                {
                    ThemeService.Apply(theme);
                    Check($"Style {style}, theme {theme}");
                }
            }
        }
        finally
        {
            UiStyleService.Apply(UiStyleService.ModernName);
            ColourCodingService.Apply(level);
            ThemeService.Apply(mode, colours);
        }

        Assert.True(checks > 1000, $"only {checks} resolved keys checked: the run-time check is broken");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(40)));
    }
}
