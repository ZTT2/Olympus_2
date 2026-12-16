using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Lucide.Avalonia;

namespace Olympus_2.Services;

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

/// <summary>The shades made from one hue for one mode (see <see cref="PageHues.Shades" />).</summary>
public sealed record HueShades(Color Strong, Color Tint, Color Ink, Color Deep, Color Deep2, Color HeaderForeground, Color Label);

/// <summary>A sidebar section and its hue (section hue).</summary>
public sealed record SectionHue(string Key, string Name, Hue Hue, string Motif);

/// <summary>A sidebar page and its page hue: its section's hue turned by a few degrees, and its icon.</summary>
public sealed record PageHue(string Route, string Section, double Offset, LucideIconKind Icon);

/// <summary>
///     The hues of colour coding (D307) and how shades are made from them: the sidebar sections, the pages with their icons, and the
///     header motifs. The desktop app's ColourCodingService adds the levels, the modality tags and the colour families; the browser
///     client uses the page hues as they are.
/// </summary>
public static class PageHues
{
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

    /// <summary>Every sidebar page (by its route, a name of the desktop app's ApplicationPageNames) with its section, hue offset and icon.</summary>
    public static IReadOnlyList<PageHue> Pages { get; } =
    [
        new("Dashboard", "Work", 0, LucideIconKind.House),
        new("Boards", "Work", -10, LucideIconKind.SquareKanban),
        new("Messages", "Work", 24, LucideIconKind.MessagesSquare),
        new("SiteWorkspace", "Work", 13, LucideIconKind.Hospital),
        new("Compliance", "Work", 36, LucideIconKind.BadgeCheck),
        // Equipment Manager and QC sit 14° apart (they were 7°): the two most used cross-site lists.
        new("EquipmentManager", "AcrossAllSites", -22, LucideIconKind.Factory),
        new("QualityControl", "AcrossAllSites", -8, LucideIconKind.ClipboardCheck),
        new("FollowUps", "AcrossAllSites", 0, LucideIconKind.Wrench),
        new("HealthSystems", "AcrossAllSites", -15, LucideIconKind.Building),
        new("ServiceAgreements", "AcrossAllSites", 29, LucideIconKind.Handshake),
        new("TestEquipment", "AcrossAllSites", 8, LucideIconKind.Gauge),
        new("Shielding", "AcrossAllSites", 15, LucideIconKind.ShieldCheck),
        new("Dosimetry", "AcrossAllSites", 22, LucideIconKind.Activity),
        new("DicomViewer", "PhysicsTools", -10, LucideIconKind.ScanLine),
        new("Resource", "PhysicsTools", -3, LucideIconKind.Book),
        new("TestSuites", "PhysicsTools", 4, LucideIconKind.ListChecks),
        new("ReportTemplates", "PhysicsTools", 11, LucideIconKind.FileText),
        new("Simulation", "Education", -10, LucideIconKind.FlaskConical),
        new("SimPhysics", "Education", -3, LucideIconKind.Wrench),
        new("SimMed", "Education", 4, LucideIconKind.Stethoscope),
        new("Cbt", "Education", 11, LucideIconKind.GraduationCap),
        new("Logbook", "Education", 18, LucideIconKind.BookOpen),
        new("ClientDashboard", "ClientApplications", 0, LucideIconKind.LayoutDashboard),
        new("ClientReportViewer", "ClientApplications", 10, LucideIconKind.ClipboardList),
        new("DailyQc", "ClientApplications", -10, LucideIconKind.ClipboardCheck),
        new("Settings", Account, 0, LucideIconKind.Settings),
        new("Admin", Account, 12, LucideIconKind.UserCog)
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

    public static PageHue? FindPage(string? route) =>
        Pages.FirstOrDefault(p => string.Equals(p.Route, route?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static SectionHue? FindSection(string? key) =>
        Sections.FirstOrDefault(s => string.Equals(s.Key, key?.Trim(), StringComparison.OrdinalIgnoreCase));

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

    public static Hue HueOf(PageHue page)
    {
        var section = FindSection(page.Section)!;
        return new Hue(section.Hue.H + page.Offset, section.Hue.S);
    }

    // ------------------------------------------------------------------ scopes

    /// <summary>
    ///     Puts one hue's shades for one variant into a scope, as the <c>PageHue*</c>, <c>SectionHue*</c> or <c>ModalityHue*</c> keys that
    ///     Styles/ColourCoding.axaml reads (<paramref name="kind" />: Page, Section or Modality).
    /// </summary>
    public static void Fill(ResourceDictionary scope, ThemeVariant variant, HueShades s, string kind)
    {
        var prefix = kind + "Hue";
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

    /// <summary>Puts a page's icon and its section's motif into a scope, for the page header.</summary>
    public static void FillHeader(ResourceDictionary scope, PageHue page)
    {
        scope["PageHueIcon"] = page.Icon;
        scope["PageHueMotif"] = Motif(FindSection(page.Section)!.Motif);
    }

    private static IImmutableSolidColorBrush Brush(Color c) => new ImmutableSolidColorBrush(c);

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
