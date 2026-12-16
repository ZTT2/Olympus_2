namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Classic: square corners and hard two-tone bevels on one face colour, with sunken fields and tinted title bars.
///     The bevels are inset 1 px shadows, so nothing changes size.
/// </summary>
public sealed class Classic : StyleRecipe
{
    public override string Name => "Classic";
    public override string Description => "Square corners and hard two-tone bevels. Mostly for fun.";

    protected override void Define(StyleMaterials m, bool light)
    {
        const string white = "#FFFFFFFF", black = "#FF000000";
        var face = Mix.Of("SurfaceRaisedColor");
        var lit = light ? Mix.Of(white) : face.To(white, 0.30);     // the top and left of a raised edge
        var shade = face.To(black, light ? 0.45 : 0.55);            // the bottom and right
        var well = light ? Mix.Of(white) : Mix.Of("WindowBackgroundColor");
        var accent = Mix.Of("AccentColor");
        Shade[] raised = [new(1, 1, 0, 0, lit, Inset: true), new(-1, -1, 0, 0, shade.A(0.7), Inset: true)];
        Shade[] sunken = [new(1, 1, 0, 0, shade, Inset: true)];

        m.Brush(Material.WindowBackdrop, face)
            .Brush(Material.PanelSurface, face)
            .Brush(Material.SidebarSurface, face)
            .Brush(Material.DialogSurface, face)
            .Brush(Material.MenuSurface, face)
            .Brush(Material.PanelEdge, shade)
            .Brush(Material.HeaderSurface, Paint.Horizontal(accent.To("WindowBackgroundColor", 0.62), accent.To("WindowBackgroundColor", 0.86)))
            .Brush(Material.InsetSurface, well)
            .Brush(Material.InsetEdge, shade)
            .Brush(Material.GroupRow, face.To(black, light ? 0.06 : 0.14))
            .Brush(Material.Divider, shade.A(0.6))
            .Brush(Material.RowHover, Mix.Of("ForegroundColor").A(0.08))
            .Brush(Material.MenuHover, accent.A(0.35))
            .Brush(Material.RowSelected, accent.A(0.35))
            .Brush(Material.SidebarCurrent, accent.A(0.35))
            .Brush(Material.ButtonFace, face)
            .Brush(Material.ButtonEdge, shade)
            .Brush(Material.InputWell, well)
            .Shadow(Material.SurfaceShadow, raised)
            .Shadow(Material.ControlShadow, raised)
            .Shadow(Material.InputShadow, sunken)
            .Shadow(Material.DialogShadow, raised)
            .Shadow(Material.PanelShadow, raised)
            .Radiuses(panel: 0, xl: 0, lg: 0, md: 0, sm: 0);
    }
}
