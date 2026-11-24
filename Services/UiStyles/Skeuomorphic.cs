namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Skeuomorphic, as a tidy instrument console: panels are raised plates with a light top edge, buttons are convex,
///     fields and group rows are inset wells. Gradients and 1 px lines only, all made from the palette: no textures.
/// </summary>
public sealed class Skeuomorphic : StyleRecipe
{
    public override string Name => "Skeuomorphic";
    public override string Description => "Raised plates, convex buttons and inset fields, like an instrument console.";

    protected override void Define(StyleMaterials m, bool light)
    {
        const string white = "#FFFFFFFF", black = "#FF000000";
        var window = Mix.Of("WindowBackgroundColor");
        var card = Mix.Of("CardBackgroundColor");
        var raised = Mix.Of("SurfaceRaisedColor");
        var primary = Mix.Of("PrimaryColor");
        var hi = Mix.Of(white).A(light ? 0.95 : 0.09);                    // the lit top edge of a plate
        var lo = light ? Mix.Of("ForegroundColor").A(0.20) : Mix.Of(black).A(0.55);   // the shade under and inside things
        var well = light ? card.To(black, 0.05) : window.To(black, 0.28);
        var edge = Mix.Of("BorderColor").To(black, light ? 0.25 : 0.45);
        var lit = new Shade(0, 1, 0, 0, hi, Inset: true);

        m.Brush(Material.WindowBackdrop, light
                ? Paint.Vertical(window.To(white, 0.5), window, window.To(black, 0.05))
                : Paint.Vertical(window.To(white, 0.05), window, window.To(black, 0.12)))
            .Brush(Material.PanelSurface, Paint.Vertical(card.To(white, light ? 0 : 0.05), card, card.To(black, light ? 0.04 : 0.06)))
            .Brush(Material.DialogSurface, Paint.Vertical(card.To(white, light ? 0 : 0.05), card, card.To(black, light ? 0.04 : 0.06)))
            .Brush(Material.PanelEdge, edge)
            .Brush(Material.HeaderSurface, Paint.Vertical(raised.To(white, light ? 0.5 : 0.08), raised))
            .Brush(Material.SidebarSurface, Paint.Horizontal(Mix.Of("SidebarBackgroundColor").To(black, light ? 0.05 : 0.14), Mix.Of("SidebarBackgroundColor")))
            .Brush(Material.InsetSurface, well)
            .Brush(Material.InsetEdge, edge)
            .Brush(Material.GroupRow, well)
            .Brush(Material.Divider, edge)
            .Brush(Material.RowSelected, Mix.Of("AccentColor20").To(black, light ? 0.06 : 0.18))
            .Brush(Material.SidebarCurrent, well)
            .Brush(Material.ButtonFace, Paint.Vertical(raised.To(white, light ? 0.7 : 0.16), raised, raised.To(black, light ? 0.07 : 0.14)))
            .Brush(Material.ButtonEdge, edge)
            .Brush(Material.PrimaryFace, Paint.Vertical(primary.To(white, light ? 0.06 : 0.24), primary, primary.To(black, light ? 0.14 : 0.18)))
            .Brush(Material.InputWell, well)
            .Shadow(Material.SurfaceShadow, lit)
            .Shadow(Material.ControlShadow, lit, new Shade(0, 1, 2, 0, lo))
            .Shadow(Material.InputShadow, new Shade(0, 2, 4, 0, lo, Inset: true))
            .Shadow(Material.PanelShadow, lit, new Shade(0, 6, 14, 0, Mix.Of(black).A(light ? 0.14 : 0.32)))
            .Shadow(Material.DialogShadow, lit, new Shade(0, 14, 40, 0, Mix.Of(black).A(light ? 0.25 : 0.50)))
            .Radiuses(panel: 8, xl: 8, lg: 6, md: 6, sm: 5);
    }
}
