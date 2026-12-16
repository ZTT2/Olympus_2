namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Glass: translucent panels over a soft backdrop tinted by the accent, with a light edge and a highlight along the
///     top. Nothing is blurred: the backdrop is smooth, so a translucent panel over it already reads as frosted, on every
///     platform and at no cost. Menus stay opaque (they can be windows of their own) and dialogs nearly so (real content
///     is behind them). With Reduce transparency the shapes stay and the surfaces are solid.
/// </summary>
public sealed class Glass : StyleRecipe
{
    public override string Name => "Glass";
    public override string Description => "Translucent panels over a soft backdrop tinted by the accent.";
    public override bool Translucent => true;

    protected override void Define(StyleMaterials m, bool light)
    {
        var solid = StyleResources.TransparencyReduced();
        var window = Mix.Of("WindowBackgroundColor");
        var card = Mix.Of("CardBackgroundColor");
        var ink = Mix.Of("ForegroundColor");
        var edge = Mix.Of("#FFFFFFFF").A(light ? 0.80 : 0.14);
        var highlight = new Shade(0, 1, 0, 0, Mix.Of("#FFFFFFFF").A(light ? 0.90 : 0.16), Inset: true);

        if (!solid)
            m.Brush(Material.WindowBackdrop, Paint.Diagonal(
                    window.To("AccentColor", light ? 0.16 : 0.24),
                    window.To("AccentColor", light ? 0.03 : 0.05),
                    window.To("InfoColor", light ? 0.12 : 0.18)))
                .Brush(Material.PanelSurface, card.A(light ? 0.68 : 0.62))
                .Brush(Material.SidebarSurface, card.A(light ? 0.60 : 0.54))
                .Brush(Material.DialogSurface, card.A(0.92))
                .Brush(Material.InsetSurface, window.A(0.42))
                .Brush(Material.InputWell, window.A(0.45));

        m.Brush(Material.PanelEdge, edge)
            .Brush(Material.InsetEdge, ink.A(0.14))
            .Brush(Material.HeaderSurface, ink.A(0.05))
            .Brush(Material.GroupRow, ink.A(0.05))
            .Brush(Material.Divider, ink.A(0.12))
            .Brush(Material.RowHover, ink.A(0.08))
            .Brush(Material.MenuHover, ink.A(0.08))
            .Brush(Material.RowSelected, Mix.Of("AccentColor").A(0.22))
            .Brush(Material.SidebarCurrent, Mix.Of("AccentColor").A(0.22))
            .Brush(Material.ButtonFace, ink.A(0.07))
            .Brush(Material.ButtonEdge, ink.A(0.24))
            .Brush(Material.PrimaryFace, Paint.Vertical(Mix.Of("PrimaryColor").To("#FFFFFFFF", light ? 0.06 : 0.14), Mix.Of("PrimaryColor")))
            .Shadow(Material.SurfaceShadow, highlight)
            .Shadow(Material.ControlShadow, highlight)
            .Shadow(Material.PanelShadow, highlight, new Shade(0, 10, 30, 0, Mix.Of("#FF000000").A(light ? 0.10 : 0.24)))
            .Shadow(Material.DialogShadow, highlight, new Shade(0, 20, 50, 0, Mix.Of("#FF000000").A(light ? 0.18 : 0.38)))
            .Radiuses(panel: 22, xl: 20, lg: 16, md: 14, sm: 10);
    }
}
