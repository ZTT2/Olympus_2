namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Deep Glass: Glass with real depth. Panels float high over the backdrop on a large two-layer shadow, are a little
///     clearer, and the wells inside them (tiles, group rows) are a second, lighter layer of glass. Like Glass, nothing is
///     blurred, and Reduce transparency makes the surfaces solid with the same shapes.
/// </summary>
public sealed class DeepGlass : StyleRecipe
{
    public override string Name => "Deep Glass";
    public override string Description => "Glass panels that float high over the backdrop, with layered depth.";
    public override bool Translucent => true;

    protected override void Define(StyleMaterials m, bool light)
    {
        const string white = "#FFFFFFFF", black = "#FF000000";
        var solid = StyleResources.TransparencyReduced();
        var window = Mix.Of("WindowBackgroundColor");
        var card = Mix.Of("CardBackgroundColor");
        var ink = Mix.Of("ForegroundColor");
        var highlight = new Shade(0, 1, 0, 0, Mix.Of(white).A(light ? 0.90 : 0.18), Inset: true);

        if (!solid)
            m.Brush(Material.WindowBackdrop, Paint.Diagonal(
                    window.To("AccentColor", light ? 0.18 : 0.26),
                    window.To("AccentColor", light ? 0.03 : 0.05),
                    window.To("InfoColor", light ? 0.14 : 0.20)))
                .Brush(Material.PanelSurface, card.A(light ? 0.60 : 0.55))
                .Brush(Material.SidebarSurface, card.A(light ? 0.54 : 0.48))
                .Brush(Material.DialogSurface, card.A(0.92))
                .Brush(Material.InsetSurface, Mix.Of(white).A(light ? 0.55 : 0.06))
                .Brush(Material.InputWell, window.A(0.42));

        m.Brush(Material.PanelEdge, Mix.Of(white).A(light ? 0.85 : 0.16))
            .Brush(Material.InsetEdge, light ? ink.A(0.12) : Mix.Of(white).A(0.12))
            .Brush(Material.HeaderSurface, ink.A(0.05))
            .Brush(Material.GroupRow, ink.A(0.05))
            .Brush(Material.Divider, ink.A(0.12))
            .Brush(Material.RowHover, ink.A(0.08))
            .Brush(Material.MenuHover, ink.A(0.08))
            .Brush(Material.RowSelected, Mix.Of("AccentColor").A(0.22))
            .Brush(Material.SidebarCurrent, Mix.Of("AccentColor").A(0.22))
            .Brush(Material.ButtonFace, ink.A(0.07))
            .Brush(Material.ButtonEdge, ink.A(0.24))
            .Brush(Material.PrimaryFace, Paint.Vertical(Mix.Of("PrimaryColor").To(white, light ? 0.06 : 0.14), Mix.Of("PrimaryColor")))
            .Shadow(Material.SurfaceShadow, highlight)
            .Shadow(Material.ControlShadow, highlight)
            .Shadow(Material.PanelShadow, highlight,
                new Shade(0, 2, 4, 0, Mix.Of(black).A(light ? 0.06 : 0.20)),
                new Shade(0, 18, 40, -8, Mix.Of(black).A(light ? 0.24 : 0.58)))
            .Shadow(Material.DialogShadow, highlight,
                new Shade(0, 4, 10, 0, Mix.Of(black).A(light ? 0.08 : 0.24)),
                new Shade(0, 24, 48, -6, Mix.Of(black).A(light ? 0.26 : 0.58)))
            .Radiuses(panel: 22, xl: 20, lg: 16, md: 14, sm: 10);
    }
}
