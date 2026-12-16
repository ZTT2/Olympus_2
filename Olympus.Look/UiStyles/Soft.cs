namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Soft: every surface has the window's colour and is told apart by a pair of soft shadows, light above and dark
///     below, as if pressed out of (or into) one sheet. Fields keep a thin edge: shadow alone does not reach the 3:1 a
///     field's boundary needs.
/// </summary>
public sealed class Soft : StyleRecipe
{
    public override string Name => "Soft";
    public override string Description => "Surfaces pressed out of one sheet, shaped by soft shadows.";

    public override string Sheet => "avares://Olympus.Look/Styles/StyleSheets/Soft.axaml";

    protected override void Define(StyleMaterials m, bool light)
    {
        var sheet = Mix.Of("WindowBackgroundColor");
        var ink = Mix.Of("ForegroundColor");
        var glow = Mix.Of("#FFFFFFFF").A(light ? 1.0 : 0.05);
        var dusk = light ? ink.A(0.16) : Mix.Of("#FF000000").A(0.60);
        Shade[] raised = [new(-6, -6, 14, 0, glow), new(7, 7, 16, 0, dusk)];
        Shade[] small = [new(-3, -3, 7, 0, glow), new(3, 3, 8, 0, dusk)];
        Shade[] pressed = [new(3, 3, 7, 0, dusk, Inset: true), new(-3, -3, 7, 0, glow, Inset: true)];

        m.Brush(Material.PanelSurface, sheet)
            .Brush(Material.SidebarSurface, sheet)
            .Brush(Material.DialogSurface, sheet)
            .Brush(Material.HeaderSurface, Mix.None)
            .Brush(Material.PanelEdge, Mix.None)
            .Brush(Material.InsetSurface, sheet)
            .Brush(Material.InsetEdge, Mix.None)
            .Brush(Material.GroupRow, ink.A(0.04))
            .Brush(Material.Divider, ink.A(0.08))
            .Brush(Material.RowHover, ink.A(0.06))
            .Brush(Material.RowSelected, Mix.Of("AccentColor").A(0.14))
            .Brush(Material.SidebarCurrent, Mix.Of("AccentColor").A(0.14))
            .Brush(Material.ButtonFace, sheet)
            .Brush(Material.ButtonEdge, Mix.None)
            .Brush(Material.InputWell, sheet)
            .Shadow(Material.SurfaceShadow, raised)
            .Shadow(Material.PanelShadow, raised)
            .Shadow(Material.ControlShadow, small)
            .Shadow(Material.InputShadow, pressed)
            .Shadow(Material.DialogShadow, new Shade(0, 20, 50, 0, Mix.Of("#FF000000").A(light ? 0.22 : 0.55)))
            .Radiuses(panel: 20, xl: 18, lg: 14, md: 14, sm: 10);
    }
}
