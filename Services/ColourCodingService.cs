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

/// <summary>
///     How a colour family bends the colour coding hues (Themes/*.json "hues"). A family states a rule, not the 129 colours
///     per mode: the shades are made from the hue and saturation pairs below (D307).
/// </summary>
public sealed class ThemeHues
{
    /// <summary>Saturation × this (Neutral 0.45, Synthwave 1.3); never above 95 %.</summary>
    public double Saturation { get; set; } = 1;

    /// <summary>Degrees added to every hue (Nord 4, Synthwave 6).</summary>
    public double HueShift { get; set; }

    /// <summary>Lightness of the tints in percent; left out = 93 (light) and 18 (dark). Reading Room: 14.</summary>
    public double? TintLightness { get; set; }
}

/// <summary>One colour coding hue: a hue and a saturation (percent), before the family bends it.</summary>
public readonly record struct Hue(double H, double S);

/// <summary>The shades made from one hue for one mode (see <see cref="ColourCodingService.Shades" />).</summary>
public sealed record HueShades(Color Strong, Color Tint, Color Ink, Color Deep, Color Deep2, Color HeaderForeground, Color Label);

/// <summary>A sidebar section and its hue (section hue).</summary>
public sealed record SectionHue(string Key, string Name, Hue Hue, string Motif);

/// <summary>A sidebar page and its page hue: its section's hue turned by a few degrees, and its icon.</summary>
public sealed record PageHue(string Route, string Section, double Offset, LucideIconKind Icon);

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

    public const string Account = "Account";

    /// <summary>The sidebar sections (glossary "Sidebar section"), each with its hue and its header motif.</summary>
    public static IReadOnlyList<SectionHue> Sections { get; } =
    [
        new("Work", "Work", new Hue(173, 75), "Peak"),
        new("AcrossAllSites", "Across all sites", new Hue(250, 55), "Plan"),
        new("PhysicsTools", "Physics tools", new Hue(296, 48), "Rings"),
        new("Education", "Education and training", new Hue(338, 60), "Book"),
        new("ClientApplications", "Client applications", new Hue(205, 70), "Pages"),
        new(Account, "Your account", new Hue(200, 14), "Pages")
    ];

    /// <summary>Every sidebar page (by its route, <see cref="ApplicationPageNames" />) with its section, hue offset and icon.</summary>
    public static IReadOnlyList<PageHue> Pages { get; } =
    [
        new(nameof(ApplicationPageNames.Dashboard), "Work", 0, LucideIconKind.House),
        new(nameof(ApplicationPageNames.Boards), "Work", -10, LucideIconKind.SquareKanban),
        new(nameof(ApplicationPageNames.Messages), "Work", 24, LucideIconKind.MessagesSquare),
        new(nameof(ApplicationPageNames.SiteWorkspace), "Work", 13, LucideIconKind.Hospital),
        new(nameof(ApplicationPageNames.Compliance), "Work", 36, LucideIconKind.BadgeCheck),
        // Equipment Manager and QC sit 14° apart (they were 7°): the two most used cross-site lists.
        new(nameof(ApplicationPageNames.EquipmentManager), "AcrossAllSites", -22, LucideIconKind.Factory),
        new(nameof(ApplicationPageNames.QualityControl), "AcrossAllSites", -8, LucideIconKind.ClipboardCheck),
        new(nameof(ApplicationPageNames.FollowUps), "AcrossAllSites", 0, LucideIconKind.Wrench),
        new(nameof(ApplicationPageNames.HealthSystems), "AcrossAllSites", -15, LucideIconKind.Building),
        new(nameof(ApplicationPageNames.ServiceAgreements), "AcrossAllSites", 29, LucideIconKind.Handshake),
        new(nameof(ApplicationPageNames.TestEquipment), "AcrossAllSites", 8, LucideIconKind.Gauge),
        new(nameof(ApplicationPageNames.Shielding), "AcrossAllSites", 15, LucideIconKind.ShieldCheck),
        new(nameof(ApplicationPageNames.Dosimetry), "AcrossAllSites", 22, LucideIconKind.Activity),
        new(nameof(ApplicationPageNames.DicomViewer), "PhysicsTools", -10, LucideIconKind.ScanLine),
        new(nameof(ApplicationPageNames.Resource), "PhysicsTools", -3, LucideIconKind.Book),
        new(nameof(ApplicationPageNames.TestSuites), "PhysicsTools", 4, LucideIconKind.ListChecks),
        new(nameof(ApplicationPageNames.ReportTemplates), "PhysicsTools", 11, LucideIconKind.FileText),
        new(nameof(ApplicationPageNames.Simulation), "Education", -10, LucideIconKind.FlaskConical),
        new(nameof(ApplicationPageNames.SimPhysics), "Education", -3, LucideIconKind.Wrench),
        new(nameof(ApplicationPageNames.SimMed), "Education", 4, LucideIconKind.Stethoscope),
        new(nameof(ApplicationPageNames.Cbt), "Education", 11, LucideIconKind.GraduationCap),
        new(nameof(ApplicationPageNames.Logbook), "Education", 18, LucideIconKind.BookOpen),
        new(nameof(ApplicationPageNames.ClientDashboard), "ClientApplications", 0, LucideIconKind.LayoutDashboard),
        new(nameof(ApplicationPageNames.ClientReportViewer), "ClientApplications", 10, LucideIconKind.ClipboardList),
        new(nameof(ApplicationPageNames.DailyQc), "ClientApplications", -10, LucideIconKind.ClipboardCheck),
        new(nameof(ApplicationPageNames.Settings), Account, 0, LucideIconKind.Settings),
        new(nameof(ApplicationPageNames.Admin), Account, 12, LucideIconKind.UserCog)
    ];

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

    /// <summary>The header motifs, one per section, in a 300 × 116 box (drawn as strokes).</summary>
    public static IReadOnlyDictionary<string, string> Motifs { get; } = new Dictionary<string, string>
    {
        ["Peak"] = "M0,105 c45,0 58,-5 78,-45 s28,-55 42,-55 s22,15 42,55 s33,45 78,45 h60",
        ["Plan"] = "M70,10 h200 v90 h-200 Z M70,55 h90 M160,10 v90 M210,55 h60 M210,55 v45 M120,55 v45 M160,30 a20,20 0 0 1 20,20",
        ["Rings"] = "M184,58 a16,16 0 1 0 32,0 a16,16 0 1 0 -32,0 Z M166,58 a34,34 0 1 0 68,0 a34,34 0 1 0 -68,0 Z " +
                    "M146,58 a54,54 0 1 0 108,0 a54,54 0 1 0 -108,0 Z M124,58 a76,76 0 1 0 152,0 a76,76 0 1 0 -152,0 Z M200,0 v116 M110,58 h180",
        ["Book"] = "M150,20 c-30,-12 -70,-12 -100,0 v80 c30,-12 70,-12 100,0 c30,-12 70,-12 100,0 V20 c-30,-12 -70,-12 -100,0 Z M150,20 v80 " +
                   "M70,40 h60 M70,55 h60 M170,40 h60 M170,55 h60",
        ["Pages"] = "M120,14 h70 v90 h-70 Z M150,4 h70 v90 h-70 Z M162,24 h46 M162,38 h46 M162,52 h30"
    };

    private static readonly Dictionary<string, Geometry> MotifGeometry = new();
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

    public static PageHue? FindPage(string? route) =>
        Pages.FirstOrDefault(p => string.Equals(p.Route, route?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static SectionHue? FindSection(string? key) =>
        Sections.FirstOrDefault(s => string.Equals(s.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));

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

    // ------------------------------------------------------------------ shades

    /// <summary>
    ///     The shades of one hue in one mode, after the family's bend: Strong (icons, outlines, 3:1 on the card and the
    ///     sidebar), Tint (chip and fill), Ink (text on the tint and on the card, 4.5:1), Deep and Deep2 (the header gradient,
    ///     under <see cref="HueShades.HeaderForeground" /> at 4.5:1) and Label (section labels on the sidebar, 4.5:1).
    /// </summary>
    public static HueShades Shades(Hue hue, bool light, ThemeHues? bend, Func<string, Color> surface, bool translucent = false)
    {
        var h = hue.H + (bend?.HueShift ?? 0);
        var s = Math.Min(95, hue.S * (bend?.Saturation ?? 1));
        var card = surface("CardBackgroundColor");
        var sidebar = surface("SidebarBackgroundColor");
        var window = surface("WindowBackgroundColor");
        double tintL = bend?.TintLightness ?? (light ? 93 : 18);
        if (translucent) tintL = light ? Math.Min(97, tintL + 2) : Math.Max(10, tintL - 3);

        if (light)
        {
            var tint = Hsl(h, Math.Min(s, 70), tintL);
            var strong = Fit(l => Hsl(h, s, l), 31, -1, c => Min(c, 3, card, sidebar, window));
            var ink = Fit(l => Hsl(h, s, l), 23, -1, c => Min(c, 4.5, tint, card, sidebar, window));
            var deep = Fit(l => Hsl(h, Math.Min(s, 60), l), 23, -1, c => Ratio(Colors.White, c) >= 4.5);
            var deep2 = Fit(l => Hsl(h + 20, Math.Min(s, 60), l), 28, -1, c => Ratio(Colors.White, c) >= 4.5);
            return new HueShades(strong, tint, ink, deep, deep2, Colors.White, ink);
        }
        else
        {
            var tint = Hsl(h, s * .45, tintL);
            var strong = Fit(l => Hsl(h, s * .8, l), 64, 1, c => Min(c, 3, card, sidebar, window));
            var ink = Fit(l => Hsl(h, s * .75, l), 81, 1, c => Min(c, 4.5, tint, card, sidebar, window));
            var deep = Fit(l => Hsl(h, s * .5, l), 19, -1, c => Ratio(ink, c) >= 4.5);
            var deep2 = Fit(l => Hsl(h + 20, s * .5, l), 25, -1, c => Ratio(ink, c) >= 4.5);
            var label = Fit(l => Hsl(h, s * .8, l), 64, 1, c => Min(c, 4.5, sidebar));
            return new HueShades(strong, tint, ink, deep, deep2, ink, label);
        }
    }

    private static bool Min(Color c, double ratio, params Color[] under) => under.All(u => Ratio(c, u) >= ratio);

    /// <summary>The colour at lightness <paramref name="start" />, stepped by <paramref name="step" /> until it passes.</summary>
    private static Color Fit(Func<double, Color> make, double start, double step, Func<Color, bool> passes)
    {
        var l = start;
        var colour = make(l);
        for (var i = 0; i < 60 && !passes(colour) && l is > 0 and < 100; i++)
        {
            l += step;
            colour = make(l);
        }

        return colour;
    }

    /// <summary>HSL (degrees, percent, percent) to RGB, rounded as the design page rounds it.</summary>
    public static Color Hsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 100) / 100;
        l = Math.Clamp(l, 0, 100) / 100;
        var a = s * Math.Min(l, 1 - l);
        double K(int n) => (n + h / 30) % 12;
        double F(int n) => l - a * Math.Max(-1, Math.Min(K(n) - 3, Math.Min(9 - K(n), 1)));
        byte To(double x) => (byte)Math.Round(Math.Clamp(x, 0, 1) * 255, MidpointRounding.AwayFromZero);
        return Color.FromRgb(To(F(0)), To(F(8)), To(F(4)));
    }

    /// <summary>WCAG 2.x contrast ratio of two opaque colours.</summary>
    public static double Ratio(Color a, Color b)
    {
        static double L(Color c)
        {
            static double Ch(byte v)
            {
                var x = v / 255.0;
                return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }

        var (x1, y1) = (L(a), L(b));
        return (Math.Max(x1, y1) + 0.05) / (Math.Min(x1, y1) + 0.05);
    }

    public static Hue PageHueOf(PageHue page)
    {
        var section = FindSection(page.Section)!;
        return new Hue(section.Hue.H + page.Offset, section.Hue.S);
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

        var prefix = kind + "Hue";
        SetSet(scope, ThemeVariant.Light, prefix, light, kind);
        SetSet(scope, ThemeVariant.Dark, prefix, dark, kind);

        if (kind == "Page" && FindPage(name) is { } page)
        {
            scope["PageHueIcon"] = page.Icon;
            scope["PageHueMotif"] = Motif(FindSection(page.Section)!.Motif);
        }
        else if (kind == "Modality" && FindModality(name) is { } modality)
        {
            scope["ModalityHueCode"] = modality.Code;
        }
    }

    private static void SetSet(ResourceDictionary scope, ThemeVariant variant, string prefix, HueShades s, string kind)
    {
        if (!scope.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not ResourceDictionary set)
        {
            set = new ResourceDictionary();
            scope.ThemeDictionaries[variant] = set;
        }

        set[prefix + "Color"] = Brush(s.Strong);
        set[prefix + "TintColor"] = Brush(s.Tint);
        set[prefix + "InkColor"] = Brush(s.Ink);
        if (kind == "Section") set[prefix + "LabelColor"] = Brush(s.Label);
        if (kind != "Page") return;

        set["PageHueDeepColor"] = Brush(s.Deep);
        set["PageHueDeep2Color"] = Brush(s.Deep2);
        set["PageHueHeaderForegroundColor"] = Brush(s.HeaderForeground);
        set["PageHueHeaderChipColor"] = Brush(Color.FromArgb(0x29, s.HeaderForeground.R, s.HeaderForeground.G, s.HeaderForeground.B));
        set["PageHueHeaderEdgeColor"] = Brush(Color.FromArgb(0x73, s.HeaderForeground.R, s.HeaderForeground.G, s.HeaderForeground.B));
        // The illustrated header: the page's deep shade to its section's next hue, at 115° as in the design.
        set["PageHueGradientBrush"] = new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, s.Deep), new ImmutableGradientStop(1, s.Deep2)],
            startPoint: new RelativePoint(0, 0.2, RelativeUnit.Relative), endPoint: new RelativePoint(1, 0.8, RelativeUnit.Relative));
        // The Quiet header's 4 px line.
        set["PageHueStripeBrush"] = new ImmutableLinearGradientBrush(
            [new ImmutableGradientStop(0, s.Deep), new ImmutableGradientStop(1, s.Deep2)],
            startPoint: new RelativePoint(0, 0.5, RelativeUnit.Relative), endPoint: new RelativePoint(1, 0.5, RelativeUnit.Relative));
    }

    /// <summary>A section motif as geometry (cached).</summary>
    public static Geometry Motif(string name)
    {
        lock (MotifGeometry)
        {
            if (!MotifGeometry.TryGetValue(name, out var geometry))
                MotifGeometry[name] = geometry = StreamGeometry.Parse(Motifs.TryGetValue(name, out var path) ? path : Motifs["Pages"]);
            return geometry;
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
