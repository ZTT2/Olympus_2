namespace Olympus_2.Services.UiStyles;

/// <summary>
///     Crystal: the glassiest style. A vibrant backdrop glows from the top left (accent) to the bottom right (info);
///     panels are clearer than Glass, with a frosted rim (a gradient edge, bright at two corners) and a liquid sheen in
///     the top-left corner; panels, buttons and fields have a lit top edge and a dark bottom edge, like thick glass.
///     Brushes and shadows only: nothing is blurred, so it costs no more to draw than Glass. Reduce transparency makes
///     the surfaces solid with the same shapes.
/// </summary>
public sealed class Crystal : StyleRecipe
{
    public override string Name => "Crystal";
    public override string Description => "Clear glass with frosted rims and a sheen, over a vibrant backdrop.";
    public override bool Translucent => true;

    protected override void Define(StyleMaterials m, bool light)
    {
        const string white = "#FFFFFFFF", black = "#FF000000";
        var solid = StyleResources.TransparencyReduced();
        var window = Mix.Of("WindowBackgroundColor");
        var card = Mix.Of("CardBackgroundColor");
        var ink = Mix.Of("ForegroundColor");
        var primary = Mix.Of("PrimaryColor");
        var shine = Mix.Of(white);
        // Thick glass: a lit top edge and a darker bottom edge, inside the control.
        Shade[] rims =
        [
            new(0, 1, 0, 0, shine.A(light ? 1.0 : 0.32), Inset: true),
            new(0, -1, 0, 0, Mix.Of(black).A(light ? 0.05 : 0.30), Inset: true)
        ];

        if (!solid)
        {
            var panel = card.A(light ? 0.52 : 0.46);
            // The glows are the accent and info colours themselves, moved away from the text (darker under light text,
            // paler under dark text) only as far as text on the window needs: more colour than a blend into the window
            // colour, at the same contrast. A blend would be pulled back by the legibility guard, losing the glow.
            m.Brush(Material.WindowBackdrop, Paint.Radial(new Glow(0.12, 0.06, 1.25),
                    Mix.Of("AccentColor").Away("ForegroundColor", light ? 0.83 : 0.70),
                    window.To("AccentColor", light ? 0.04 : 0.07),
                    Mix.Of("InfoColor").Away("ForegroundColor", light ? 0.83 : 0.56)))
                // The sheen: lighter in the top-left corner, fading out before the middle.
                .Brush(Material.PanelSurface, Paint.At(45,
                    (0, card.To(white, light ? 0.40 : 0.15).A(light ? 0.62 : 0.58)),
                    (0.30, panel),
                    (1, panel)))
                .Brush(Material.SidebarSurface, card.A(light ? 0.44 : 0.38))
                .Brush(Material.DialogSurface, card.A(light ? 0.88 : 0.86))
                .Brush(Material.InsetSurface, shine.A(light ? 0.38 : 0.05))
                .Brush(Material.InputWell, window.A(light ? 0.40 : 0.35));
        }

        m.Brush(Material.PanelEdge, Paint.At(45,
                (0, shine.A(light ? 1.0 : 0.55)),
                (0.45, shine.A(light ? 0.30 : 0.12)),
                (1, shine.A(light ? 0.55 : 0.18))))
            .Brush(Material.InsetEdge, shine.A(light ? 0.70 : 0.10))
            .Brush(Material.HeaderSurface, ink.A(0.05))
            .Brush(Material.GroupRow, ink.A(0.05))
            .Brush(Material.Divider, ink.A(0.12))
            .Brush(Material.RowHover, ink.A(0.08))
            .Brush(Material.MenuHover, ink.A(0.08))
            .Brush(Material.RowSelected, Mix.Of("AccentColor").A(0.22))
            .Brush(Material.SidebarCurrent, Mix.Of("AccentColor").A(0.24))
            .Brush(Material.ButtonFace, Paint.Vertical(shine.A(light ? 0.70 : 0.10), shine.A(light ? 0.25 : 0.03)))
            .Brush(Material.ButtonEdge, ink.A(light ? 0.16 : 0.20))
            .Brush(Material.PrimaryFace, Paint.At(90,
                (0, primary.To(white, light ? 0.18 : 0.30)),
                (0.55, primary),
                (1, primary.To(black, 0.12))))
            .Shadow(Material.SurfaceShadow, rims)
            .Shadow(Material.ControlShadow, rims)
            .Shadow(Material.PanelShadow, [.. rims,
                new Shade(0, 16, 36, -10, Mix.Of(black).A(light ? 0.22 : 0.55))])
            .Shadow(Material.DialogShadow, [.. rims,
                new Shade(0, 24, 60, 0, Mix.Of(black).A(light ? 0.20 : 0.45))])
            .Radiuses(panel: 24, xl: 22, lg: 18, md: 14, sm: 10);
    }
}
