namespace Olympus_2.Services.UiStyles;

/// <summary>
///     High Contrast: solid surfaces at the dark or light end of the palette, a strong edge on every panel and control,
///     no shadows and no tints. For bright rooms, projectors and tired eyes.
/// </summary>
public sealed class HighContrast : StyleRecipe
{
    public override string Name => "High Contrast";
    public override string Description => "Solid surfaces and strong edges on everything. For bright rooms and tired eyes.";

    protected override void Define(StyleMaterials m, bool light)
    {
        // The window colour pushed to the end of the scale: nearly black in dark mode, white in light mode.
        var ground = light ? Mix.Of("#FFFFFFFF") : Mix.Of("WindowBackgroundColor").To("#FF000000", 0.65);
        var ink = Mix.Of("ForegroundColor");
        // A second line inside the 1 px edge: a 2 px edge that takes no extra room.
        var heavy = new Shade(0, 0, 0, 1, ink, Inset: true);

        m.Brush(Material.WindowBackdrop, ground)
            .Brush(Material.PanelSurface, ground)
            .Brush(Material.SidebarSurface, ground)
            .Brush(Material.DialogSurface, ground)
            .Brush(Material.MenuSurface, ground)
            .Brush(Material.PanelEdge, ink)
            .Brush(Material.InsetEdge, ink)
            .Brush(Material.Divider, ink.A(0.6))
            .Brush(Material.HeaderSurface, ink.A(light ? 0.07 : 0.14))
            .Brush(Material.InsetSurface, ink.A(0.07))
            .Brush(Material.GroupRow, ink.A(light ? 0.08 : 0.11))
            .Brush(Material.RowHover, ink.A(0.16))
            .Brush(Material.MenuHover, ink.A(0.16))
            .Brush(Material.RowSelected, Mix.Of("AccentColor").A(0.30))
            .Brush(Material.SidebarCurrent, Mix.Of("AccentColor").A(0.30))
            .Brush(Material.ButtonFace, ground)
            .Brush(Material.ButtonEdge, ink)
            .Brush(Material.InputWell, ground)
            .Brush(Material.InputEdge, ink)
            .Shadow(Material.SurfaceShadow, heavy)
            .Shadow(Material.ControlShadow, heavy)
            .Shadow(Material.InputShadow, heavy)
            .Shadow(Material.DialogShadow, heavy)
            .Shadow(Material.PanelShadow)
            .Radiuses(panel: 6, xl: 6, lg: 5, md: 5, sm: 4);
    }
}
