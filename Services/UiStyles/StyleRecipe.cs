using System;
using System.Collections.Generic;

namespace Olympus_2.Services.UiStyles;

/// <summary>The material tokens a Style sets (resource keys used by Styles/Controls.axaml). Colour tokens are not among them.</summary>
public static class Material
{
    // Brushes
    public const string WindowBackdrop = "WindowBackdropBrush";
    public const string PanelSurface = "PanelSurfaceBrush";
    public const string PanelEdge = "PanelEdgeBrush";
    public const string HeaderSurface = "HeaderSurfaceBrush";
    public const string InsetSurface = "InsetSurfaceBrush";
    public const string InsetEdge = "InsetEdgeBrush";
    public const string GroupRow = "GroupRowBrush";
    public const string Divider = "DividerBrush";
    public const string RowHover = "RowHoverBrush";
    public const string RowSelected = "RowSelectedBrush";
    /// <summary>A card under the pointer. Cards can sit straight on the window, so this is a surface of its own, not the row hover tint.</summary>
    public const string CardHover = "CardHoverBrush";
    public const string MenuSurface = "MenuSurfaceBrush";
    public const string MenuHover = "MenuHoverBrush";
    public const string DialogSurface = "DialogSurfaceBrush";
    public const string SidebarSurface = "SidebarSurfaceBrush";
    public const string SidebarCurrent = "SidebarCurrentBrush";
    public const string ButtonFace = "ButtonFaceBrush";
    public const string ButtonEdge = "ButtonEdgeBrush";
    public const string PrimaryFace = "PrimaryFaceBrush";
    public const string InputWell = "InputWellBrush";
    public const string InputEdge = "InputEdgeBrush";

    // Shadows
    public const string SurfaceShadow = "SurfaceShadow";
    public const string PanelShadow = "PanelShadow";
    public const string ControlShadow = "ControlShadow";
    public const string InputShadow = "InputShadow";
    public const string DialogShadow = "DialogShadow";

    // Corner radii: the existing radius tokens, which a style may round more or less
    public const string PanelRadius = "PanelCornerRadius";
    public const string XlRadius = "XlCornerRadius";
    public const string LgRadius = "LgCornerRadius";
    public const string MdRadius = "MdCornerRadius";
    public const string SmRadius = "SmCornerRadius";

    public static readonly IReadOnlyList<string> Brushes =
    [
        WindowBackdrop, PanelSurface, PanelEdge, HeaderSurface, InsetSurface, InsetEdge, GroupRow, Divider, RowHover,
        RowSelected, CardHover, MenuSurface, MenuHover, DialogSurface, SidebarSurface, SidebarCurrent, ButtonFace, ButtonEdge,
        PrimaryFace, InputWell, InputEdge
    ];

    /// <summary>PanelShadow is not listed: its Modern value is the one in Styles/Theme.axaml, which differs between Dark and Light.</summary>
    public static readonly IReadOnlyList<string> Shadows = [SurfaceShadow, ControlShadow, InputShadow, DialogShadow];

    public static readonly IReadOnlyList<string> Radii = [PanelRadius, XlRadius, LgRadius, MdRadius, SmRadius];

    /// <summary>
    ///     The top corners of a panel's header strip, one less than the panel's radius. Worked out from
    ///     <see cref="PanelRadius" />; only the style sheets that stop panels clipping use it (Styles/StyleSheets).
    /// </summary>
    public const string PanelHeaderRadius = "PanelHeaderCornerRadius";
}

/// <summary>What a recipe has set for one variant (dark or light): only what differs from Modern.</summary>
public sealed class StyleMaterials
{
    public Dictionary<string, Paint> Brushes { get; } = new();
    public Dictionary<string, IReadOnlyList<Shade>> Shadows { get; } = new();
    public Dictionary<string, double> Radii { get; } = new();

    public StyleMaterials Brush(string key, Paint paint) { Brushes[key] = paint; return this; }
    public StyleMaterials Brush(string key, Mix colour) => Brush(key, Paint.Solid(colour));
    public StyleMaterials Brush(string key, string token) => Brush(key, Paint.Solid(token));
    public StyleMaterials Shadow(string key, params Shade[] shades) { Shadows[key] = shades; return this; }
    public StyleMaterials Radius(string key, double radius) { Radii[key] = radius; return this; }

    /// <summary>Sets every radius token from one base: panels, then extra large to small.</summary>
    public StyleMaterials Radiuses(double panel, double xl, double lg, double md, double sm) =>
        Radius(Material.PanelRadius, panel).Radius(Material.XlRadius, xl).Radius(Material.LgRadius, lg)
            .Radius(Material.MdRadius, md).Radius(Material.SmRadius, sm);
}

/// <summary>
///     A Style (Settings › Appearance › Style): how surfaces, buttons and inputs are drawn, worked out from whatever
///     palette Mode and Colours give. A recipe sets materials only; it never changes a colour token, a size or the type.
/// </summary>
public abstract class StyleRecipe
{
    /// <summary>The name saved in display-settings.json and shown in Settings.</summary>
    public abstract string Name { get; }

    /// <summary>One line under the name in the Style picker.</summary>
    public abstract string Description { get; }

    /// <summary>
    ///     avares:// URI of a style sheet with what material tokens cannot say (null = none). It is in
    ///     Application.Styles only while this style is the one in use.
    /// </summary>
    public virtual string? Sheet => null;

    /// <summary>True for a style with see-through surfaces: Settings then shows Reduce transparency, which makes them solid.</summary>
    public virtual bool Translucent => false;

    /// <summary>Sets what differs from Modern for the dark or the light variant.</summary>
    protected abstract void Define(StyleMaterials m, bool light);

    public StyleMaterials Materials(bool light)
    {
        var materials = new StyleMaterials();
        Modern.Fill(materials);
        Define(materials, light);
        return materials;
    }
}

/// <summary>Modern: the app's own look, and what every other style starts from. Each material is exactly the colour token Controls.axaml used before styles.</summary>
public sealed class Modern : StyleRecipe
{
    public override string Name => "Modern";
    public override string Description => "Flat surfaces, thin lines and a soft shadow. The standard look.";

    protected override void Define(StyleMaterials m, bool light) { }

    internal static void Fill(StyleMaterials m)
    {
        m.Brush(Material.WindowBackdrop, "WindowBackgroundColor")
            .Brush(Material.PanelSurface, "CardBackgroundColor")
            .Brush(Material.PanelEdge, "BorderColor")
            .Brush(Material.HeaderSurface, "SurfaceRaisedColor")
            .Brush(Material.InsetSurface, "SurfaceInsetColor")
            .Brush(Material.InsetEdge, "BorderColor")
            .Brush(Material.GroupRow, "SurfaceInsetColor")
            .Brush(Material.Divider, "BorderColor")
            .Brush(Material.RowHover, "SurfaceRaisedColor")
            .Brush(Material.RowSelected, "AccentColor20")
            .Brush(Material.CardHover, "SurfaceRaisedColor")
            .Brush(Material.MenuSurface, "CardBackgroundColor")
            .Brush(Material.MenuHover, "SurfaceRaisedColor")
            .Brush(Material.DialogSurface, "DialogBackgroundColor")
            .Brush(Material.SidebarSurface, "SidebarBackgroundColor")
            .Brush(Material.SidebarCurrent, "AccentColor10")
            .Brush(Material.ButtonFace, "SelectionColor")
            .Brush(Material.ButtonEdge, "InputBorderColor")
            .Brush(Material.PrimaryFace, "PrimaryColor")
            .Brush(Material.InputWell, "SelectionColor")
            .Brush(Material.InputEdge, "InputBorderColor");
        foreach (var key in Material.Shadows) m.Shadow(key);
    }
}
