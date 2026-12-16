using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Lucide.Avalonia;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>Settings › Appearance › Colour coding: how much colour marks places, status and modalities.</summary>
public enum ColourCodingLevel
{
    /// <summary>The look before colour coding: teal is the only accent.</summary>
    Off,

    /// <summary>Page colours on icons, a thin line over the page header, soft status pills.</summary>
    Quiet,

    /// <summary>The default: icon chips, illustrated page headers, filled status tiles and solid status pills.</summary>
    Balanced,

    /// <summary>Balanced, and the current page and panel headers in the page colour, filled modality tags.</summary>
    Bold
}

/// <summary>A modality group's tag: the short code (CT, MR, MG …) and its hue.</summary>
public sealed record ModalityHue(string Group, string Code, Hue Hue);

/// <summary>
///     Colour coding (item 9, D307): section hues, page hues, modality tags and status-rich surfaces, at the level the account
///     picked in Settings › Appearance › Colour coding (<see cref="ColourCodingLevel" />). The shades are made here from hue and
///     saturation pairs, bent by the colour family's <see cref="ThemeHues" />, and checked for contrast against the family's own
///     surfaces. They go into the app's resources (<c>Section*</c>, <c>Page*</c>, <c>Modality*</c> keys, light and dark sets)
///     and, as the scoped <c>PageHue*</c>, <c>SectionHue*</c> and <c>ModalityHue*</c> keys, into any control that names a page,
///     section or modality (<see cref="Controls.ColourCoding" />). The level is shown by classes on every window (cc…): the
///     styles in Styles/ColourCoding.axaml match them, and with Off none match, so the app looks as before.
/// </summary>
public static class ColourCodingService
{
    public const string Off = nameof(ColourCodingLevel.Off);
    public const string Quiet = nameof(ColourCodingLevel.Quiet);
    public const string Balanced = nameof(ColourCodingLevel.Balanced);
    public const string Bold = nameof(ColourCodingLevel.Bold);

    /// <summary>Settings › Appearance › Colour coding, in the order the segments show.</summary>
    public static IReadOnlyList<string> Levels { get; } = [Off, Quiet, Balanced, Bold];

    // The hues, the shades and the motifs are shared with the browser client (Olympus.Look, PageHues).
    public const string Account = PageHues.Account;
    public static IReadOnlyList<SectionHue> Sections => PageHues.Sections;
    public static IReadOnlyList<PageHue> Pages => PageHues.Pages;
    public static IReadOnlyDictionary<string, string> Motifs => PageHues.Motifs;
    public static PageHue? FindPage(string? route) => PageHues.FindPage(route);
    public static SectionHue? FindSection(string? key) => PageHues.FindSection(key);
    public static Hue PageHueOf(PageHue page) => PageHues.HueOf(page);
    public static Color Hsl(double h, double s, double l) => PageHues.Hsl(h, s, l);
    public static double Ratio(Color a, Color b) => PageHues.Ratio(a, b);
    public static Geometry Motif(string name) => PageHues.Motif(name);

    /// <inheritdoc cref="PageHues.Shades" />
    public static HueShades Shades(Hue hue, bool light, ThemeHues? bend, Func<string, Color> surface, bool translucent = false) =>
        PageHues.Shades(hue, light, bend, surface, translucent);

    /// <summary>The modality groups' tags (glossary "Modality tag"): never a status colour, always the code in an outline.</summary>
    public static IReadOnlyList<ModalityHue> Modalities { get; } =
    [
        new(Models.ModalityGroup.CT, "CT", new Hue(195, 70)),
        new(Models.ModalityGroup.MRI, "MR", new Hue(262, 50)),
        new(Models.ModalityGroup.Mammography, "MG", new Hue(330, 60)),
        new(Models.ModalityGroup.XRay, "DX", new Hue(60, 70)),
        new(Models.ModalityGroup.Fluoroscopy, "RF", new Hue(18, 75)),
        new(Models.ModalityGroup.NuclearMedicine, "NM", new Hue(95, 50)),
        new(Models.ModalityGroup.Ultrasound, "US", new Hue(172, 50)),
        new(Models.ModalityGroup.Dental, "DEN", new Hue(228, 50)),
        new(Models.ModalityGroup.BoneDensitometry, "BMD", new Hue(135, 45))
    ];

    private static readonly List<WeakReference<TopLevel>> Windows = new();
    private static readonly Dictionary<string, List<WeakReference<ResourceDictionary>>> Scopes = new();
    private static ColourCodingLevel _level = ColourCodingLevel.Balanced;
    private static ResourceDictionary? _resources;
    private static bool _installed;

    /// <summary>The level in use.</summary>
    public static ColourCodingLevel Level => _level;

    /// <summary>Raised after the level or the shades changed.</summary>
    public static event Action? Changed;

    /// <summary>Unknown or missing levels give Balanced (the default).</summary>
    public static ColourCodingLevel Parse(string? level) =>
        Enum.TryParse<ColourCodingLevel>(level?.Trim(), true, out var parsed) && Enum.IsDefined(parsed) ? parsed : ColourCodingLevel.Balanced;

    public static string Normalize(string? level) => Parse(level).ToString();

    /// <summary>The tag of a unit modality (any spelling), a modality group name or a code (CT, MR …); null when unknown.</summary>
    public static ModalityHue? FindModality(string? modality)
    {
        if (string.IsNullOrWhiteSpace(modality)) return null;
        var text = modality.Trim();
        return Modalities.FirstOrDefault(m => string.Equals(m.Code, text, StringComparison.OrdinalIgnoreCase)
                                              || string.Equals(m.Group, text, StringComparison.OrdinalIgnoreCase))
               ?? (Models.ModalityGroup.ForModality(text) is { } group
                   ? Modalities.FirstOrDefault(m => m.Group == group.Name)
                   : text.Equals("MR", StringComparison.OrdinalIgnoreCase) ? Modalities[1] : null);
    }

    /// <summary>
    ///     Puts the shades into the app's resources and starts following the theme and style. Called once from App.Initialize
    ///     (before any view loads, in headless tests too).
    /// </summary>
    public static void Install(Application app)
    {
        if (!_installed)
        {
            _installed = true;
            ThemeService.Changed += Rebuild;
            UiStyleService.Changed += Rebuild;
            Control.LoadedEvent.AddClassHandler<TopLevel>((top, _) => Track(top));
            Avalonia.Controls.Primitives.TemplatedControl.TemplateAppliedEvent.AddClassHandler<TopLevel>((top, _) => Track(top));
        }

        Rebuild();
    }

    /// <summary>Switches the running app to a level (does not save it). Call on the UI thread.</summary>
    public static void Apply(ColourCodingLevel level)
    {
        if (level == _level) return;
        _level = level;
        foreach (var top in LiveWindows()) SetClasses(top);
        Changed?.Invoke();
    }

    /// <summary>The account's saved level (Balanced when it has none), applied.</summary>
    public static void ApplyFor(int? userId)
    {
        if (userId is not { } id)
        {
            Apply(ColourCodingLevel.Balanced);
            return;
        }

        // Saved before the current design system: Balanced once (D333); the account's later choices stand.
        var state = ColourCodingStore.Default.Load(id);
        if (DesignSystem.Migrate(state)) ColourCodingStore.Default.Save(id, state);
        Apply(Parse(state.Level));
    }

    /// <summary>The classes a window carries at a level: Off none; the styles in Styles/ColourCoding.axaml match them.</summary>
    public static IReadOnlyList<string> ClassesFor(ColourCodingLevel level) => level switch
    {
        ColourCodingLevel.Quiet => ["ccOn", "ccQuiet"],
        ColourCodingLevel.Balanced => ["ccOn", "ccRich", "ccBalanced"],
        ColourCodingLevel.Bold => ["ccOn", "ccRich", "ccBold"],
        _ => []
    };

    private static readonly string[] AllClasses = ["ccOn", "ccQuiet", "ccRich", "ccBalanced", "ccBold"];

    private static void Track(TopLevel top)
    {
        lock (Windows)
        {
            Windows.RemoveAll(w => !w.TryGetTarget(out var t) || ReferenceEquals(t, top));
            Windows.Add(new WeakReference<TopLevel>(top));
        }

        SetClasses(top);
    }

    private static List<TopLevel> LiveWindows()
    {
        lock (Windows)
        {
            Windows.RemoveAll(w => !w.TryGetTarget(out _));
            return Windows.Select(w => w.TryGetTarget(out var t) ? t : null).OfType<TopLevel>().ToList();
        }
    }

    private static void SetClasses(TopLevel top)
    {
        var wanted = ClassesFor(_level);
        foreach (var c in AllClasses)
            if (!wanted.Contains(c))
                top.Classes.Remove(c);
        foreach (var c in wanted)
            if (!top.Classes.Contains(c))
                top.Classes.Add(c);
    }

    /// <summary>Every coding hue of a family in one mode, by key (Section…, Page…, Modality…).</summary>
    public static Dictionary<string, HueShades> AllShades(string? colours, bool light, bool translucent = false)
    {
        var family = ThemeService.NormalizeColours(colours);
        var theme = ThemeService.ThemeFor(ThemeService.Themes, family, light);
        var bend = theme?.Hues;
        var palette = ThemeService.Palette(family, light);
        Color Surface(string key)
        {
            var c = palette(key);
            return c.A == 0 ? (light ? Colors.White : Color.FromRgb(0x17, 0x21, 0x24)) : Color.FromRgb(c.R, c.G, c.B);
        }

        var result = new Dictionary<string, HueShades>();
        foreach (var s in Sections) result["Section" + s.Key] = Shades(s.Hue, light, bend, Surface, translucent);
        foreach (var p in Pages) result["Page" + p.Route] = Shades(PageHueOf(p), light, bend, Surface, translucent);
        foreach (var m in Modalities) result["Modality" + m.Code] = Shades(m.Hue, light, bend, Surface, translucent);
        return result;
    }

    private static Dictionary<string, HueShades> _light = new(), _dark = new();

    /// <summary>Makes the shades again for the colour family and style in use, and refreshes every scope.</summary>
    public static void Rebuild()
    {
        if (Application.Current is not { } app) return;
        var translucent = UiStyleService.Current.Translucent && !UiStyleService.TransparencyReduced;
        _light = AllShades(ThemeService.CurrentColours, true, translucent);
        _dark = AllShades(ThemeService.CurrentColours, false, translucent);

        var resources = new ResourceDictionary();
        resources.ThemeDictionaries[ThemeVariant.Light] = Flat(_light);
        resources.ThemeDictionaries[ThemeVariant.Dark] = Flat(_dark);
        var merged = app.Resources.MergedDictionaries;
        var index = _resources is null ? -1 : merged.IndexOf(_resources);
        if (index >= 0) merged[index] = resources;
        else merged.Add(resources);
        _resources = resources;

        lock (Scopes)
            foreach (var (key, list) in Scopes)
            {
                list.RemoveAll(w => !w.TryGetTarget(out _));
                foreach (var weak in list)
                    if (weak.TryGetTarget(out var scope))
                        Fill(scope, key);
            }

        Changed?.Invoke();
    }

    private static ResourceDictionary Flat(Dictionary<string, HueShades> shades)
    {
        var d = new ResourceDictionary();
        foreach (var (key, s) in shades)
        {
            d[key + "Color"] = Brush(s.Strong);
            d[key + "TintColor"] = Brush(s.Tint);
            d[key + "InkColor"] = Brush(s.Ink);
            if (!key.StartsWith("Modality", StringComparison.Ordinal))
            {
                d[key + "DeepColor"] = Brush(s.Deep);
                d[key + "Deep2Color"] = Brush(s.Deep2);
                d[key + "HeaderForegroundColor"] = Brush(s.HeaderForeground);
            }

            if (key.StartsWith("Section", StringComparison.Ordinal)) d[key + "LabelColor"] = Brush(s.Label);
        }

        return d;
    }

    private static IImmutableSolidColorBrush Brush(Color c) => new ImmutableSolidColorBrush(c);

    // ------------------------------------------------------------------ scopes

    /// <summary>
    ///     A new scope dictionary for a page ("Page:Dashboard"), section ("Section:Work") or modality ("Modality:CT"): the
    ///     generic PageHue*, SectionHue* or ModalityHue* keys, in light and dark, kept up to date when the shades change.
    /// </summary>
    public static ResourceDictionary? CreateScope(string kind, string? name)
    {
        var key = kind switch
        {
            "Page" when FindPage(name) is { } p => "Page:" + p.Route,
            "Section" when FindSection(name) is { } s => "Section:" + s.Key,
            "Modality" when FindModality(name) is { } m => "Modality:" + m.Code,
            _ => null
        };
        if (key is null) return null;
        var scope = new ResourceDictionary();
        Fill(scope, key);
        lock (Scopes)
        {
            if (!Scopes.TryGetValue(key, out var list)) Scopes[key] = list = new List<WeakReference<ResourceDictionary>>();
            list.RemoveAll(w => !w.TryGetTarget(out _));
            list.Add(new WeakReference<ResourceDictionary>(scope));
        }

        return scope;
    }

    private static void Fill(ResourceDictionary scope, string key)
    {
        var kind = key[..key.IndexOf(':')];
        var name = key[(key.IndexOf(':') + 1)..];
        if (_light.Count == 0) Rebuild();
        var shadesKey = kind + name;
        if (!_light.TryGetValue(shadesKey, out var light) || !_dark.TryGetValue(shadesKey, out var dark)) return;

        PageHues.Fill(scope, ThemeVariant.Light, light, kind);
        PageHues.Fill(scope, ThemeVariant.Dark, dark, kind);

        if (kind == "Page" && FindPage(name) is { } page)
        {
            PageHues.FillHeader(scope, page);
        }
        else if (kind == "Modality" && FindModality(name) is { } modality)
        {
            scope["ModalityHueCode"] = modality.Code;
        }
    }
}

/// <summary>An account's colour coding level on this computer.</summary>
public sealed class ColourCodingState
{
    /// <summary>Off, Quiet, Balanced (default) or Bold.</summary>
    public string Level { get; set; } = ColourCodingService.Balanced;

    /// <summary>The design system version this level was saved under (<see cref="Services.DesignSystem" />); 0 before it.</summary>
    public int DesignSystem { get; set; }

    /// <summary>A level chosen now, under the current design system.</summary>
    public static ColourCodingState Chosen(ColourCodingLevel level) => new() { Level = level.ToString(), DesignSystem = Services.DesignSystem.Version };
}

/// <summary>
///     Keeps each account's <see cref="ColourCodingState" /> in <c>colour-coding.json</c> in the data folder
///     (<see cref="AccountStateStore{T}" />: local to this computer, never synced).
/// </summary>
public sealed class ColourCodingStore(Func<string> path) : AccountStateStore<ColourCodingState>(path, FileName)
{
    public const string FileName = "colour-coding.json";

    public static ColourCodingStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
